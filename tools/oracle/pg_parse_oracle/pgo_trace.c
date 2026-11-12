/*-------------------------------------------------------------------------
 * pgo_trace.c -- the canonical reduction trace (section 1.6), condensed from
 * bison's YYDEBUG output in trace builds (patches/0002-yydebug-trace.patch).
 * The hook dispatches on the format strings of bison 3.8.2's yacc.c.
 *-------------------------------------------------------------------------
 */
#include "postgres.h"

#include "parser/parser.h"
#include "pgo.h"

#ifdef PGO_HAVE_RAW_PARSER_TRACE

extern int	base_yydebug;			/* gram.c; gram.h declares it only when YYDEBUG is set */

typedef struct PgoSpan
{
	int			first;				/* base-token indices; -1: empty */
	int			last;
} PgoSpan;

static struct
{
	StringInfo	out;				/* NULL: not tracing */
	int			next;				/* index of the next fetched token (-1: the MODE_* token) */
	int			lookahead;
	bool		have_lookahead, in_stack, shift_pending;
	int			state, height, peak, rule, nrhs;
	PgoSpan    *spans;				/* mirror of bison's symbol stack */
	int			nspans, maxspans;
} pt;

static void
pgo_trace_push(PgoSpan s)
{
	if (pt.nspans == pt.maxspans)
	{
		pt.maxspans = Max(64, pt.maxspans * 2);
		pt.spans = pt.spans ? repalloc_array(pt.spans, PgoSpan, pt.maxspans)
			: palloc_array(PgoSpan, pt.maxspans);
	}
	pt.spans[pt.nspans++] = s;
}

static void
pgo_trace_hook(const char *fmt, va_list args)
{
	if (strcmp(fmt, "Reading a token\n") == 0)
	{
		pt.lookahead = pt.next++;
		pt.have_lookahead = true;
		appendStringInfo(pt.out, "F %d\n", pt.lookahead);
	}
	else if (strcmp(fmt, "Entering state %d\n") == 0)
		pt.state = va_arg(args, int);
	else if (strcmp(fmt, "Stack now") == 0)
	{
		pt.in_stack = true;
		pt.height = 0;
	}
	else if (pt.in_stack && strcmp(fmt, " %d") == 0)
		pt.height++;
	else if (pt.in_stack && strcmp(fmt, "\n") == 0)
	{
		pt.in_stack = false;
		pt.peak = Max(pt.peak, pt.height);
		if (pt.shift_pending)
		{
			appendStringInfo(pt.out, "S %d %d %d\n", pt.lookahead, pt.height, pt.peak);
			pt.shift_pending = false;
			pt.peak = 0;
		}
	}
	else if (strcmp(fmt, "Reducing stack by rule %d (line %d):\n") == 0)
	{
		pt.rule = va_arg(args, int) + 1;	/* report number -> table index (section 6.1) */
		pt.nrhs = 0;
	}
	else if (strcmp(fmt, "   $%d = ") == 0)
		pt.nrhs++;
	else if (strcmp(fmt, "%s ") == 0)
	{
		const char *title = va_arg(args, const char *);

		if (strcmp(title, "Shifting") == 0)
		{
			pgo_trace_push((PgoSpan) {pt.lookahead, pt.lookahead});	/* MODE_* token: {-1, -1} */
			pt.have_lookahead = false;
			pt.shift_pending = true;
		}
		else if (strcmp(title, "-> $$ =") == 0)		/* the action completed */
		{
			PgoSpan		u = {-1, -1};

			for (int i = pt.nspans - pt.nrhs; i < pt.nspans; i++)
			{
				if (pt.spans[i].first < 0)
					continue;
				if (u.first < 0)
					u.first = pt.spans[i].first;
				u.last = pt.spans[i].last;
			}
			if (u.first < 0)
				appendStringInfo(pt.out, "R %d - - %d\n", pt.rule, pt.height);
			else
				appendStringInfo(pt.out, "R %d %d %d %d\n", pt.rule, u.first, u.last, pt.height);
			pt.nspans -= pt.nrhs;
			pgo_trace_push(u);
			pt.rule = 0;
		}
	}
}

void
pgo_trace_begin(StringInfo out, int mode)
{
	memset(&pt, 0, sizeof(pt));
	pt.out = out;
	pt.next = mode == RAW_PARSE_DEFAULT ? 0 : -1;		/* raw_parser injects the MODE_* token first */
	raw_parser_trace_hook = pgo_trace_hook;
	base_yydebug = 1;
}

void
pgo_trace_end(void)
{
	char		la[16] = "-", rule[16] = "-";

	if (pt.out == NULL)
		return;
	base_yydebug = 0;
	raw_parser_trace_hook = NULL;
	if (pt.have_lookahead)
		snprintf(la, sizeof(la), "%d", pt.lookahead);
	if (pt.rule != 0)							/* announced, but its action raised */
		snprintf(rule, sizeof(rule), "%d", pt.rule);
	appendStringInfo(pt.out, "Z %d %s %d %s\n", pt.state, la, pt.height, rule);
	pt.out = NULL;
}

#else							/* not a trace build */

void
pgo_trace_begin(StringInfo out, int mode)
{
	ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
					errmsg("with_trace needs the trace build (PGO_VARIANT=trace)")));
}

void
pgo_trace_end(void)
{
}

#endif
