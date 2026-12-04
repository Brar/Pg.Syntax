/*-------------------------------------------------------------------------
 * pgo_main.c -- pg_parse_oracle: SQL-callable oracle around raw_parser().
 *
 * Errors from raw_parser()/core_yylex()/base_yylex() are caught with
 * PG_TRY/PG_CATCH and swallowed WITHOUT a subtransaction.  That is safe only
 * because in a UTF8 database the raw parsing path acquires nothing but palloc'd
 * memory (no locks, buffers, files, catalog/syscache access; reentrant flex
 * scanner and pure bison parser, so no static state), errfinish() resets the
 * interrupt holdoff counters, and FlushErrorState() resets the error stack.
 *
 * The CALLER's error context must not run: errfinish() calls every callback
 * on error_context_stack before it longjmps (and before NOTICEs reach
 * emit_log_hook), and the callbacks of SPI, PL/pgSQL and SQL functions turn
 * cursorpos into internalpos.  Restoring the stack in PG_CATCH is too late.
 * So every PG_TRY around the parser sets error_context_stack = NULL first;
 * PG_CATCH and PG_END_TRY restore the caller's stack (elog.h), and the
 * scanner's own errposition callbacks push onto the empty stack.
 *-------------------------------------------------------------------------
 */
#include "postgres.h"

#include <fcntl.h>
#include <unistd.h>

#include "access/htup_details.h"
#include "fmgr.h"
#include "funcapi.h"
#include "mb/pg_wchar.h"
#include "miscadmin.h"
#include "nodes/nodes.h"
#include "parser/parser.h"
#include "pgo.h"
#include "portability/instr_time.h"
#include "tcop/cmdtag.h"
#include "tcop/tcopprot.h"
#include "tcop/utility.h"
#include "utils/builtins.h"
#include "utils/guc.h"
#include "utils/memutils.h"
#include "utils/tuplestore.h"
#include "varatt.h"

PG_MODULE_MAGIC_EXT(.name = "pg_parse_oracle", .version = "1.0");

StringInfo	pgo_notice_sink = NULL;
static int	pgo_notice_internalpos = 0;	/* first nonzero internalpos of a captured NOTICE/WARNING */
static emit_log_hook_type pgo_prev_emit_log_hook = NULL;

static Datum pgo_text_datum(const char *s);

#define PGO_TEXT(i, s)	(values[i] = pgo_text_datum(s), nulls[i] = false)
#define PGO_INT(i, v)	(values[i] = Int32GetDatum(v), nulls[i] = false)
#define PGO_BOOL(i, v)	(values[i] = BoolGetDatum(v), nulls[i] = false)

/* ------------------------------ helpers ------------------------------ */

/* text datum in which every byte that does not start a valid UTF-8 sequence became U+FFFD */
static Datum
pgo_text_datum(const char *s)
{
	int			len = strlen(s);
	StringInfoData buf;

	if (pg_verify_mbstr(PG_UTF8, s, len, true))
		return CStringGetTextDatum(s);
	initStringInfo(&buf);
	for (int i = 0; i < len;)
	{
		int			l = pg_utf_mblen((const unsigned char *) s + i);

		if (l <= len - i && pg_utf8_islegal((const unsigned char *) s + i, l))
		{
			appendBinaryStringInfo(&buf, s + i, l);
			i += l;
		}
		else
		{
			appendStringInfoString(&buf, "\xEF\xBF\xBD");	/* U+FFFD, one per byte */
			i++;
		}
	}
	return CStringGetTextDatum(buf.data);
}

static inline uint32
pgo_get_u32(const unsigned char *p)
{
	return (uint32) p[0] | ((uint32) p[1] << 8) | ((uint32) p[2] << 16) | ((uint32) p[3] << 24);
}

static inline void
pgo_put_u32(unsigned char *p, uint32 v)
{
	p[0] = v & 0xFF; p[1] = (v >> 8) & 0xFF; p[2] = (v >> 16) & 0xFF; p[3] = (v >> 24) & 0xFF;
}

void
pgo_posmap_init(PgoPosMap *m, const char *src, int srclen)
{
	m->src = src; m->srclen = srclen; m->byte = 0; m->chr = 0;
}

/* byte offset -> 0-based code point offset; src is valid UTF-8 without NULs */
int
pgo_cp(PgoPosMap *m, int byteoff)
{
	if (byteoff < 0)
		return -1;
	if (byteoff > m->srclen)
		byteoff = m->srclen;
	if (byteoff < m->byte)
		m->byte = m->chr = 0;
	m->chr += pg_mbstrlen_with_len(m->src + m->byte, byteoff - m->byte);
	m->byte = byteoff;
	return m->chr;
}

/* \ -> \\, LF -> \n, CR -> \r, TAB -> \t, other C0 and DEL -> \xHH; UTF-8 passes through */
void
pgo_append_escaped(StringInfo out, const char *s)
{
	for (; *s; s++)
	{
		unsigned char c = (unsigned char) *s;

		if (c == '\\') appendStringInfoString(out, "\\\\");
		else if (c == '\n') appendStringInfoString(out, "\\n");
		else if (c == '\r') appendStringInfoString(out, "\\r");
		else if (c == '\t') appendStringInfoString(out, "\\t");
		else if (c < 0x20 || c == 0x7f) appendStringInfo(out, "\\x%02X", c);
		else appendStringInfoChar(out, (char) c);
	}
}

void
pgo_append_event(StringInfo out, const char *level, int sqlerrcode, int cursorpos, const char *message)
{
	appendStringInfo(out, "!%s %s %d ", level, unpack_sql_state(sqlerrcode), cursorpos);
	pgo_append_escaped(out, message ? message : "");
	appendStringInfoChar(out, '\n');
}

static void
pgo_check_environment(void)
{
	if (GetDatabaseEncoding() != PG_UTF8)
		ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
						errmsg("pg_parse_oracle requires a UTF8 database")));
	if (pg_get_client_encoding() != PG_UTF8)	/* scan.l's \' check consults it */
		ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
						errmsg("pg_parse_oracle requires client_encoding UTF8")));
}

/* ------------------------------ batches ------------------------------ */

typedef struct PgoBatch
{
	const unsigned char *data;
	Size		len;
	Size		pos;
} PgoBatch;

static void
pgo_batch_init(PgoBatch *b, bytea *batch)
{
	b->data = (const unsigned char *) VARDATA_ANY(batch);
	b->len = VARSIZE_ANY_EXHDR(batch);
	b->pos = PGO_MAGIC_LEN;
	if (b->len < PGO_MAGIC_LEN || memcmp(b->data, PGO_MAGIC, PGO_MAGIC_LEN) != 0)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
						errmsg("batch does not start with the PGOB1 magic")));
}

/* Returns false at end of batch; the text copy goes to CurrentMemoryContext. */
static bool
pgo_batch_next(PgoBatch *b, PgoRecord *r)
{
	const unsigned char *h;
	uint32		len;

	if (b->pos == b->len)
		return false;
	if (b->len - b->pos < PGO_HDR_LEN)
		ereport(ERROR, (errcode(ERRCODE_DATA_CORRUPTED),
						errmsg("truncated record header at batch offset %zu", b->pos)));
	h = b->data + b->pos;
	r->id = (int32) pgo_get_u32(h);
	r->mode = h[4];
	r->bq = (h[5] & 3) - 1;		/* 0 -> -1 (profile), 1 -> OFF, 2 -> ON, 3 -> SAFE_ENCODING */
	len = pgo_get_u32(h + 8);
	if (len > b->len - b->pos - PGO_HDR_LEN)
		ereport(ERROR, (errcode(ERRCODE_DATA_CORRUPTED),
						errmsg("record %d overruns the batch", r->id)));
	r->len = (int) len;
	r->text = palloc(len + 1);
	memcpy(r->text, h + PGO_HDR_LEN, len);
	r->text[len] = '\0';
	b->pos += PGO_HDR_LEN + len;

	r->invalid = NULL;
	if (r->mode > RAW_PARSE_PLPGSQL_ASSIGN3)
		r->invalid = "invalid mode";
	else if ((h[5] & ~3) != 0)
		r->invalid = "invalid flags";
	else if (memchr(r->text, '\0', len) != NULL)
		r->invalid = "record contains NUL";
	else if (!pg_verify_mbstr(PG_UTF8, r->text, (int) len, true))
		r->invalid = "record is not valid UTF-8";
	return true;
}

/* ------------------------- notices and GUCs -------------------------- */

static void
pgo_emit_log_hook(ErrorData *edata)
{
	if (pgo_notice_sink != NULL && (edata->elevel == NOTICE || edata->elevel == WARNING))
	{
		pgo_append_event(pgo_notice_sink, edata->elevel == NOTICE ? "NOTICE" : "WARNING",
						 edata->sqlerrcode, edata->cursorpos, edata->message);
		if (pgo_notice_internalpos == 0)
			pgo_notice_internalpos = edata->internalpos;	/* asserted 0 via the internalpos column */
		edata->output_to_server = false;	/* hook may only turn this off: keep log clean */
	}
	if (pgo_prev_emit_log_hook)
		pgo_prev_emit_log_hook(edata);
}

/*
 * emit_log_hook only sees messages with output_to_server set.  In PG 19
 * log_min_messages is a string GUC (optionally per backend type), so set it
 * through the GUC machinery, scoped to this call by a GUC nest level.
 * client_min_messages=error keeps NOTICE/WARNING away from psql.  The settings
 * that affect raw parsing are pinned in the same level: lc_messages and
 * backslash_quote (the profile; scanner_init() copies it).  Per-record
 * overrides assign the backslash_quote variable directly; the GUC level
 * restores it at pgo_pop_gucs() or at abort.
 */
static int
pgo_push_gucs(bool capture_notices, const char *bq)
{
	int			nest = NewGUCNestLevel();

	(void) set_config_option("log_min_messages", capture_notices ? "notice" : "error",
							 PGC_SUSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("client_min_messages", "error",
							 PGC_USERSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("lc_messages", "C",
							 PGC_SUSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("backslash_quote", bq,		/* an invalid profile raises an error */
							 PGC_USERSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	return nest;
}

static void
pgo_pop_gucs(int nest)
{
	AtEOXact_GUC(true, nest);
}

/* ------------------------------- parse ------------------------------- */

#define PGO_PARSE_NCOLS 15

static char *
pgo_stmt_summary(List *tree, PgoPosMap *map)
{
	StringInfoData buf;
	ListCell   *lc;

	initStringInfo(&buf);
	foreach(lc, tree)
	{
		Node	   *n = (Node *) lfirst(lc);

		if (buf.len > 0)
			appendStringInfoChar(&buf, ';');
		if (IsA(n, RawStmt))
		{
			RawStmt    *rs = (RawStmt *) n;
			int			start = pgo_cp(map, rs->stmt_location);
			int			end = pgo_cp(map, rs->stmt_len > 0 ? rs->stmt_location + rs->stmt_len : map->srclen);

			appendStringInfo(&buf, "%s|%d|%d", GetCommandTagName(CreateCommandTag(rs->stmt)), start, end);
		}
		else if (IsA(n, TypeName))
		{
			int			start = pgo_cp(map, ((TypeName *) n)->location);

			appendStringInfo(&buf, "TYPENAME|%d|%d", start, pgo_cp(map, map->srclen));
		}
		else
			appendStringInfo(&buf, "?%d|-1|-1", (int) nodeTag(n));
	}
	return buf.data;
}

static char *
pgo_tree_to_string(List *tree, int tree_format, char **err)
{
	MemoryContext cxt = CurrentMemoryContext;
	char	   *volatile result = NULL;

	PG_TRY();
	{
		result = tree_format == 2 ? nodeToStringWithLocations(tree) : nodeToString(tree);
	}
	PG_CATCH();
	{
		ErrorData  *e;

		MemoryContextSwitchTo(cxt);
		e = CopyErrorData();
		FlushErrorState();
		*err = psprintf("%s %s", unpack_sql_state(e->sqlerrcode), e->message);
		result = NULL;
	}
	PG_END_TRY();
	return result;
}

static void
pgo_parse_record(const PgoRecord *r, int tree_format, bool with_trace, Datum *values, bool *nulls)
{
	MemoryContext reccxt = CurrentMemoryContext;
	StringInfoData notices;
	StringInfoData trace;
	List	   *volatile tree = NIL;
	ErrorData  *volatile edata = NULL;
	PgoPosMap	map;

	initStringInfo(&notices);
	pgo_notice_sink = &notices;
	pgo_notice_internalpos = 0;
	if (with_trace)
	{
		initStringInfo(&trace);
		pgo_trace_begin(&trace, r->mode);
	}
	PG_TRY();
	{
		error_context_stack = NULL;		/* no caller callbacks (section 2.6); PG_CATCH/PG_END_TRY restore it */
		tree = raw_parser(r->text, (RawParseMode) r->mode);
	}
	PG_CATCH();
	{
		MemoryContextSwitchTo(reccxt);	/* errfinish() leaves us in ErrorContext */
		edata = CopyErrorData();		/* must not run in ErrorContext */
		FlushErrorState();
	}
	PG_END_TRY();
	pgo_notice_sink = NULL;
	if (with_trace)
	{
		pgo_trace_end();
		PGO_TEXT(14, trace.data);
	}

	pgo_posmap_init(&map, r->text, r->len);
	PGO_BOOL(2, edata == NULL);
	PGO_INT(5, edata != NULL && edata->internalpos != 0 ? edata->internalpos : pgo_notice_internalpos);
	if (edata != NULL)
	{
		PGO_TEXT(3, unpack_sql_state(edata->sqlerrcode));
		PGO_INT(4, edata->cursorpos);
		PGO_TEXT(6, edata->message ? edata->message : "");
		if (edata->detail)
			PGO_TEXT(7, edata->detail);
		if (edata->hint)
			PGO_TEXT(8, edata->hint);
		PGO_TEXT(9, psprintf("%s:%d %s", edata->filename ? edata->filename : "?",
							 edata->lineno, edata->funcname ? edata->funcname : "?"));
	}
	if (notices.len > 0)
		PGO_TEXT(10, notices.data);
	if (edata == NULL)
	{
		PGO_TEXT(11, pgo_stmt_summary(tree, &map));
		if (tree_format > 0)
		{
			char	   *err = NULL;
			char	   *s = pgo_tree_to_string(tree, tree_format, &err);

			if (s != NULL)
				PGO_TEXT(12, s);
			else
				PGO_TEXT(13, err);
		}
	}
}

static Datum
pgo_parse_impl(FunctionCallInfo fcinfo, bytea *batch, int tree_format, const char *bq, bool with_trace)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;
	int			profile_bq;

	if (tree_format < 0 || tree_format > 2)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
						errmsg("tree_format must be 0 (none), 1 (nodeToString) or 2 (with locations)")));
	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle record", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true, bq);
	profile_bq = backslash_quote;
	PG_TRY();
	{
		for (;;)
		{
			Datum		values[PGO_PARSE_NCOLS];
			bool		nulls[PGO_PARSE_NCOLS];
			MemoryContext oldcxt;
			PgoRecord	r;

			CHECK_FOR_INTERRUPTS();		/* raw_parser itself never checks */
			MemoryContextReset(reccxt);
			oldcxt = MemoryContextSwitchTo(reccxt);
			if (!pgo_batch_next(&b, &r))
			{
				MemoryContextSwitchTo(oldcxt);
				break;
			}
			memset(values, 0, sizeof(values));
			memset(nulls, true, sizeof(nulls));
			PGO_INT(0, r.id);
			PGO_INT(1, r.mode);
			if (r.invalid != NULL)
				PGO_TEXT(6, r.invalid);			/* ok stays NULL */
			else
			{
				backslash_quote = r.bq >= 0 ? r.bq : profile_bq;	/* scanner_init() copies it */
				pgo_parse_record(&r, tree_format, with_trace, values, nulls);
			}
			tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);	/* copies */
			MemoryContextSwitchTo(oldcxt);
		}
	}
	PG_FINALLY();
	{
		pgo_notice_sink = NULL;		/* on error the xact abort also unwinds the GUC level */
		pgo_trace_end();			/* no-op unless an error left a trace open */
	}
	PG_END_TRY();
	pgo_pop_gucs(nest);
	MemoryContextDelete(reccxt);
	return (Datum) 0;
}

PG_FUNCTION_INFO_V1(pgo_parse);
Datum
pgo_parse(PG_FUNCTION_ARGS)
{
	return pgo_parse_impl(fcinfo, PG_GETARG_BYTEA_PP(0), PG_GETARG_INT32(1),
						  text_to_cstring(PG_GETARG_TEXT_PP(2)), PG_GETARG_BOOL(3));
}

PG_FUNCTION_INFO_V1(pgo_parse_one);
Datum
pgo_parse_one(PG_FUNCTION_ARGS)
{
	text	   *src = PG_GETARG_TEXT_PP(0);
	int32		mode = PG_GETARG_INT32(1);
	int			len = VARSIZE_ANY_EXHDR(src);
	Size		total = VARHDRSZ + PGO_MAGIC_LEN + PGO_HDR_LEN + len;
	bytea	   *batch = (bytea *) palloc0(total);
	unsigned char *p = (unsigned char *) VARDATA(batch);

	if (mode < 0 || mode > RAW_PARSE_PLPGSQL_ASSIGN3)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE), errmsg("invalid mode %d", mode)));
	SET_VARSIZE(batch, total);
	memcpy(p, PGO_MAGIC, PGO_MAGIC_LEN);
	p += PGO_MAGIC_LEN;
	p[4] = (unsigned char) mode;				/* flags stay 0: the call's profile */
	pgo_put_u32(p + 8, (uint32) len);
	memcpy(p + PGO_HDR_LEN, VARDATA_ANY(src), len);
	return pgo_parse_impl(fcinfo, batch, PG_GETARG_INT32(2),
						  text_to_cstring(PG_GETARG_TEXT_PP(3)), PG_GETARG_BOOL(4));
}

/* -------------------------------- lex -------------------------------- */

/* pl: one stream, the core lexer over PL/pgSQL's reserved keywords; else the SQL lexer's two streams */
static Datum
pgo_lex_impl(FunctionCallInfo fcinfo, bool pl)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	bytea	   *batch = PG_GETARG_BYTEA_PP(0);
	bool		with_values = PG_GETARG_BOOL(1);
	char	   *bq = text_to_cstring(PG_GETARG_TEXT_PP(2));
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;
	int			profile_bq;

	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle lex", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true, bq);
	profile_bq = backslash_quote;
	PG_TRY();
	{
		for (;;)
		{
			Datum		values[4];
			bool		nulls[4] = {false, false, true, true};
			MemoryContext oldcxt;
			PgoRecord	r;

			CHECK_FOR_INTERRUPTS();
			MemoryContextReset(reccxt);
			oldcxt = MemoryContextSwitchTo(reccxt);
			if (!pgo_batch_next(&b, &r))
			{
				MemoryContextSwitchTo(oldcxt);
				break;
			}
			values[0] = Int32GetDatum(r.id);
			values[1] = Int32GetDatum(r.mode);
			if (r.invalid == NULL)
			{
				StringInfoData core, base;

				backslash_quote = r.bq >= 0 ? r.bq : profile_bq;	/* scanner_init() copies it */
				initStringInfo(&core);
				initStringInfo(&base);
				pgo_lex_stream(&r, pl ? PGO_STREAM_PL : PGO_STREAM_CORE, with_values, &core);
				if (!pl)
					pgo_lex_stream(&r, PGO_STREAM_BASE, with_values, &base);
				values[2] = pgo_text_datum(core.data);
				values[3] = pgo_text_datum(base.data);		/* the function's row type has no such column if pl */
				nulls[2] = nulls[3] = false;
			}
			tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);
			MemoryContextSwitchTo(oldcxt);
		}
	}
	PG_FINALLY();
	{
		pgo_notice_sink = NULL;
	}
	PG_END_TRY();
	pgo_pop_gucs(nest);
	MemoryContextDelete(reccxt);
	return (Datum) 0;
}

PG_FUNCTION_INFO_V1(pgo_lex);
Datum
pgo_lex(PG_FUNCTION_ARGS)
{
	return pgo_lex_impl(fcinfo, false);
}

PG_FUNCTION_INFO_V1(pgo_lex_pl);
Datum
pgo_lex_pl(PG_FUNCTION_ARGS)
{
	return pgo_lex_impl(fcinfo, true);
}

/* ------------------------------- bench ------------------------------- */

static int64
pgo_bench_pass(const PgoRecord *recs, int nrecs, MemoryContext parsecxt, int profile_bq)
{
	int64		errors = 0;

	for (int i = 0; i < nrecs; i++)
	{
		MemoryContext oldcxt = MemoryContextSwitchTo(parsecxt);
		volatile bool failed = false;

		backslash_quote = recs[i].bq >= 0 ? recs[i].bq : profile_bq;
		PG_TRY();
		{
			error_context_stack = NULL;		/* as in pgo_parse_record (section 2.6) */
			(void) raw_parser(recs[i].text, (RawParseMode) recs[i].mode);
		}
		PG_CATCH();
		{
			MemoryContextSwitchTo(parsecxt);
			FlushErrorState();
			failed = true;
		}
		PG_END_TRY();
		MemoryContextSwitchTo(oldcxt);
		MemoryContextReset(parsecxt);		/* frees scanner, literal buffer, tree */
		if (failed)
			errors++;
		CHECK_FOR_INTERRUPTS();
	}
	return errors;
}

PG_FUNCTION_INFO_V1(pgo_bench);
Datum
pgo_bench(PG_FUNCTION_ARGS)
{
	bytea	   *batch = PG_GETARG_BYTEA_PP(0);
	int32		npasses = PG_GETARG_INT32(1);
	char	   *bq = text_to_cstring(PG_GETARG_TEXT_PP(2));
	TupleDesc	tupdesc;
	PgoBatch	b;
	PgoRecord  *recs;
	int			nrecs = 0, cap = 1024, nest, profile_bq;
	int64		bytes = 0, errors = 0, total_ns;
	MemoryContext parsecxt;
	instr_time	start, elapsed;
	Datum		values[7];
	bool		nulls[7] = {false, false, false, false, false, false, false};

	if (get_call_result_type(fcinfo, NULL, &tupdesc) != TYPEFUNC_COMPOSITE)
		elog(ERROR, "return type must be a row type");
	if (npasses < 1)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE), errmsg("npasses must be >= 1")));
	pgo_check_environment();
	pgo_batch_init(&b, batch);
	recs = palloc_array(PgoRecord, cap);
	for (;;)
	{
		if (nrecs == cap)
			recs = repalloc_array(recs, PgoRecord, cap *= 2);
		if (!pgo_batch_next(&b, &recs[nrecs]))
			break;
		if (recs[nrecs].invalid != NULL)
			continue;
		bytes += recs[nrecs].len;
		nrecs++;
	}
	parsecxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle bench", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(false, bq);				/* no NOTICE/WARNING noise anywhere */
	profile_bq = backslash_quote;
	(void) pgo_bench_pass(recs, nrecs, parsecxt, profile_bq);	/* warm-up */
	INSTR_TIME_SET_CURRENT(start);
	for (int pass = 0; pass < npasses; pass++)
		errors += pgo_bench_pass(recs, nrecs, parsecxt, profile_bq);
	INSTR_TIME_SET_CURRENT(elapsed);
	INSTR_TIME_SUBTRACT(elapsed, start);
	pgo_pop_gucs(nest);
	MemoryContextDelete(parsecxt);

	total_ns = (int64) INSTR_TIME_GET_NANOSEC(elapsed);
	values[0] = Int32GetDatum(nrecs);
	values[1] = Int64GetDatum(bytes);
	values[2] = Int32GetDatum(npasses);
	values[3] = Int64GetDatum(errors / npasses);
	values[4] = Int64GetDatum(total_ns);
	values[5] = Float8GetDatum(nrecs > 0 ? (double) total_ns / ((double) nrecs * npasses) : 0.0);
	values[6] = Float8GetDatum(total_ns > 0 ? ((double) bytes * npasses / 1e6) / ((double) total_ns / 1e9) : 0.0);
	PG_RETURN_DATUM(HeapTupleGetDatum(heap_form_tuple(BlessTupleDesc(tupdesc), values, nulls)));
}

/* ---------------------------- token names ---------------------------- */

PG_FUNCTION_INFO_V1(pgo_token_names);
Datum
pgo_token_names(PG_FUNCTION_ARGS)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;

	InitMaterializedSRF(fcinfo, 0);
	for (int i = 0; i < pgo_token_count(); i++)
	{
		int			code;
		const char *name;
		Datum		values[2];
		bool		nulls[2] = {false, false};

		pgo_token_at(i, &code, &name);
		values[0] = Int32GetDatum(code);
		values[1] = CStringGetTextDatum(name);
		tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);
	}
	return (Datum) 0;
}

/* ---------------------- capture (patched builds) ---------------------- */

#ifdef PGO_HAVE_RAW_PARSER_HOOK
static char *pgo_capture_dir = NULL;
static int	pgo_capture_fd = -1;
static uint32 pgo_capture_seq = 0;
static raw_parser_hook_type pgo_prev_raw_parser_hook = NULL;

/*
 * File cap-<pid>-<backend start, MyStartTimestamp>.pgoc: a reused PID starts a new file.
 * It begins with the magic "PGOC1\0\0\0"; then one record per raw_parser() call:
 *   u32 seq | u8 mode | u8 toplevel | u8 backslash_quote | u8 client encoding (pg_enc)
 *   | u8 applen | u8 0 | u16 0 | u32 len | app | text          (16-byte header, little-endian)
 * One write() per record; a backend killed mid-write leaves a truncated last record, which
 * the reader drops.  Never ereport from here.
 */
static void
pgo_raw_parser_hook(const char *str, RawParseMode mode)
{
	if (pgo_capture_dir != NULL && pgo_capture_dir[0] != '\0')
	{
		if (pgo_capture_fd == -1)		/* first call in this backend; -2: gave up */
		{
			char		path[MAXPGPATH];

			snprintf(path, sizeof(path), "%s/cap-%d-" INT64_FORMAT ".pgoc", pgo_capture_dir,
					 (int) MyProcPid, (int64) MyStartTimestamp);
			pgo_capture_fd = open(path, O_WRONLY | O_CREAT | O_EXCL | O_APPEND | PG_BINARY, 0600);
			if (pgo_capture_fd < 0)
				pgo_capture_fd = -2;
			else if (write(pgo_capture_fd, "PGOC1\0\0\0", 8) != 8)
			{
				close(pgo_capture_fd);
				pgo_capture_fd = -2;
			}
		}
		if (pgo_capture_fd >= 0)
		{
			const char *app = application_name ? application_name : "";
			size_t		applen = Min(strlen(app), 255);
			size_t		len = strlen(str);
			size_t		total = 16 + applen + len;
			unsigned char *buf = palloc_extended(total, MCXT_ALLOC_NO_OOM);

			if (buf != NULL)
			{
				memset(buf, 0, 16);
				pgo_put_u32(buf, pgo_capture_seq++);
				buf[4] = (unsigned char) mode;
				buf[5] = (str == debug_query_string);	/* top-level: exec_simple_query/exec_parse_message */
				buf[6] = (unsigned char) backslash_quote;	/* what scanner_init() is about to copy */
				buf[7] = (unsigned char) pg_get_client_encoding();
				buf[8] = (unsigned char) applen;
				pgo_put_u32(buf + 12, (uint32) len);
				memcpy(buf + 16, app, applen);
				memcpy(buf + 16 + applen, str, len);
				if (write(pgo_capture_fd, buf, total) < 0)
				{
					/* ignore: capture is best effort */
				}
				pfree(buf);
			}
		}
	}
	if (pgo_prev_raw_parser_hook)
		pgo_prev_raw_parser_hook(str, mode);
}
#endif

void
_PG_init(void)
{
	pgo_prev_emit_log_hook = emit_log_hook;
	emit_log_hook = pgo_emit_log_hook;		/* passive unless pgo_notice_sink != NULL */
#ifdef PGO_HAVE_RAW_PARSER_HOOK
	DefineCustomStringVariable("pg_parse_oracle.capture_dir",
							   "Directory receiving raw_parser() capture files.",
							   NULL, &pgo_capture_dir, "", PGC_SUSET, 0, NULL, NULL, NULL);
	MarkGUCPrefixReserved("pg_parse_oracle");
	pgo_prev_raw_parser_hook = raw_parser_hook;
	raw_parser_hook = pgo_raw_parser_hook;
#endif
}
