#ifndef PGO_H
#define PGO_H
#include "lib/stringinfo.h"

#define PGO_MAGIC		"PGOB1\0\0\0"
#define PGO_MAGIC_LEN	8
#define PGO_HDR_LEN		12		/* u32 id, u8 mode, u8 flags, u16 pad, u32 len (little-endian);
								 * flags bits 0-1: backslash_quote override (0 = the call's
								 * profile, 1 off, 2 on, 3 safe_encoding); other bits are 0 */

typedef struct PgoRecord
{
	int32		id;
	int			mode;			/* RawParseMode 0..5 */
	int			bq;				/* BACKSLASH_QUOTE_* override, or -1: the call's profile */
	int			len;			/* bytes, excluding NUL */
	char	   *text;			/* palloc'd NUL-terminated copy */
	const char *invalid;		/* non-NULL: why the record is not parsed */
} PgoRecord;

typedef struct PgoPosMap
{
	const char *src;
	int			srclen;
	int			byte;			/* last converted byte offset */
	int			chr;			/* its code-point offset */
} PgoPosMap;

extern StringInfo pgo_notice_sink;	/* where emit_log_hook appends NOTICE/WARNING */
extern void pgo_posmap_init(PgoPosMap *m, const char *src, int srclen);
extern int	pgo_cp(PgoPosMap *m, int byteoff);
extern void pgo_append_escaped(StringInfo out, const char *s);
extern void pgo_append_event(StringInfo out, const char *level, int sqlerrcode,
							 int cursorpos, const char *message);
/* pgo_lex.c */
#define PGO_STREAM_CORE 0		/* core_yylex() with SQL's keywords */
#define PGO_STREAM_BASE 1		/* base_yylex(): the stream the SQL parser reads */
#define PGO_STREAM_PL	2		/* core_yylex() with PL/pgSQL's reserved keywords, as pl_scanner.c runs it */
extern void pgo_lex_stream(const PgoRecord *r, int stream, bool with_values, StringInfo out);
extern int	pgo_token_count(void);
extern void pgo_token_at(int i, int *code, const char **name);
/* pgo_trace.c: canonical trace (section 1.6); pgo_trace_begin raises an error unless this is the trace build */
extern void pgo_trace_begin(StringInfo out, int mode);
extern void pgo_trace_end(void);	/* appends the Z line and stops tracing; no-op when not tracing */
#endif
