#include "postgres.h"

#include "common/keywords.h"
#include "common/kwlookup.h"
#include "gramparse.h"			/* base_yy_extra_type, base_yylex(), gram.h token codes */
#include "parser/scanner.h"
#include "pgo.h"

/*
 * PL/pgSQL's reserved keywords: the list pl_scanner.c hands to scanner_init().
 * The generated header defines it as static data (src/pl/plpgsql/src).  Its
 * tokens get codes of our own, above every token of gram.h, and are dumped as
 * K_<WORD>, the names pl_reserved_kwlist.h gives them.
 */
#include "pl_reserved_kwlist_d.h"

#define PGO_PL_TOKEN_BASE 20000
static uint16 pgo_pl_tokens[RESERVEDPLKEYWORDS_NUM_KEYWORDS];

typedef struct PgoToken { int code; const char *name; } PgoToken;

static const PgoToken pgo_tokens[] = {
#define PGO_TOKEN(code_, name_) {code_, name_},
#include "pgo_tokens.h"
#undef PGO_TOKEN
};

int  pgo_token_count(void) { return lengthof(pgo_tokens); }
void pgo_token_at(int i, int *code, const char **name)
{ *code = pgo_tokens[i].code; *name = pgo_tokens[i].name; }

static const char *
pgo_token_name(int tok, char *buf, size_t buflen)
{
	int			lo = 0, hi = lengthof(pgo_tokens) - 1;

	if (tok == 0)
		return "$end";
	if (tok >= PGO_PL_TOKEN_BASE && tok < PGO_PL_TOKEN_BASE + RESERVEDPLKEYWORDS_NUM_KEYWORDS)
	{
		snprintf(buf, buflen, "K_%s", GetScanKeyword(tok - PGO_PL_TOKEN_BASE, &ReservedPLKeywords));
		for (char *p = buf + 2; *p; p++)
			*p = pg_toupper((unsigned char) *p);
		return buf;
	}
	if (tok > 0 && tok < 256)		/* {self}/{other}/dolqfailed single-char tokens */
	{
		if (tok > 0x20 && tok < 0x7f && tok != '\'' && tok != '\\')
			snprintf(buf, buflen, "'%c'", tok);
		else
			snprintf(buf, buflen, "'\\x%02X'", tok);
		return buf;
	}
	while (lo <= hi)
	{
		int			mid = lo + (hi - lo) / 2;

		if (pgo_tokens[mid].code == tok)
			return pgo_tokens[mid].name;
		if (pgo_tokens[mid].code < tok)
			lo = mid + 1;
		else
			hi = mid - 1;
	}
	snprintf(buf, buflen, "?%d", tok);
	return buf;
}

static void
pgo_append_token(StringInfo out, PgoPosMap *map, int tok, int loc, int len,
				 const core_YYSTYPE *val, bool with_values)
{
	char		buf[16];
	int			start = pgo_cp(map, loc);
	int			end = pgo_cp(map, loc + len);

	appendStringInfo(out, "%s %d %d", pgo_token_name(tok, buf, sizeof(buf)), start, end);
	if (with_values)
	{
		switch (tok)
		{
			case IDENT: case UIDENT: case FCONST: case SCONST:
			case USCONST: case BCONST: case XCONST: case Op:
				appendStringInfoString(out, " s:");
				pgo_append_escaped(out, val->str);
				break;
			case ICONST: case PARAM:
				appendStringInfo(out, " i:%d", val->ival);
				break;
			default:
				break;
		}
	}
	appendStringInfoChar(out, '\n');
}

/*
 * Canonical dump of one record.  base=false: core_yylex() (scan.l);
 * base=true: base_yylex() (parser.c: *_LA lookahead replacement, U& + UESCAPE
 * merging and decoding).  Token extents rely on flex keeping a NUL after the
 * token just returned (base_yylex re-establishes it after its lookahead, see
 * parser.c), so strlen(scanbuf + loc) is the token's byte length (string
 * continuations and merged U&...UESCAPE '.' included).  Offsets are converted
 * on the ORIGINAL text (scanbuf contains flex's temporary NULs).  NOTICEs are
 * interleaved via the emit_log_hook sink; the first ERROR ends the dump.
 * The caller sets backslash_quote (scanner_init copies it).
 */
void
pgo_lex_stream(const PgoRecord *r, int stream, bool with_values, StringInfo out)
{
	MemoryContext cxt = CurrentMemoryContext;
	PgoPosMap	map;

	pgo_posmap_init(&map, r->text, r->len);
	pgo_notice_sink = out;
	PG_TRY();
	{
		base_yy_extra_type extra;
		core_yyscan_t scanner;

		error_context_stack = NULL;		/* no caller callbacks (section 2.6); PG_CATCH/PG_END_TRY restore it */
		if (stream == PGO_STREAM_PL)
		{
			for (int i = 0; i < RESERVEDPLKEYWORDS_NUM_KEYWORDS; i++)
				pgo_pl_tokens[i] = PGO_PL_TOKEN_BASE + i;
			scanner = scanner_init(r->text, &extra.core_yy_extra, &ReservedPLKeywords, pgo_pl_tokens);
		}
		else
			scanner = scanner_init(r->text, &extra.core_yy_extra, &ScanKeywords, ScanKeywordTokens);
		extra.have_lookahead = false;	/* what raw_parser() does for RAW_PARSE_DEFAULT */
		for (;;)
		{
			YYSTYPE		lval;
			YYLTYPE		lloc = 0;
			int			tok;
			int			len;

			tok = stream == PGO_STREAM_BASE ? base_yylex(&lval, &lloc, scanner)
				: core_yylex(&lval.core_yystype, &lloc, scanner);
			len = (int) strlen(extra.core_yy_extra.scanbuf + lloc);
			pgo_append_token(out, &map, tok, lloc, len, &lval.core_yystype, with_values);
			if (tok == 0)
				break;
		}
		scanner_finish(scanner);
	}
	PG_CATCH();
	{
		ErrorData  *edata;

		MemoryContextSwitchTo(cxt);		/* errfinish() left us in ErrorContext */
		edata = CopyErrorData();
		FlushErrorState();
		pgo_append_event(out, "ERROR", edata->sqlerrcode, edata->cursorpos, edata->message);
	}
	PG_END_TRY();
	pgo_notice_sink = NULL;
}
