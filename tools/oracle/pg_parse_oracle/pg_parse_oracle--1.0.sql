\echo Use "CREATE EXTENSION pg_parse_oracle" to load this file. \quit

-- One row per record.  ok IS NULL => record not parsed (invalid UTF-8, NUL, bad mode or flags).
-- backslash_quote is the profile (per-record overrides come from the batch flags); internalpos must be 0.
CREATE FUNCTION pgo_parse(batch bytea, tree_format int DEFAULT 0,
    backslash_quote text DEFAULT 'safe_encoding', with_trace bool DEFAULT false,
    OUT id int, OUT mode int, OUT ok bool, OUT sqlstate text, OUT cursorpos int, OUT internalpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text, OUT trace text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_parse_one(src text, mode int DEFAULT 0, tree_format int DEFAULT 0,
    backslash_quote text DEFAULT 'safe_encoding', with_trace bool DEFAULT false,
    OUT id int, OUT mode_out int, OUT ok bool, OUT sqlstate text, OUT cursorpos int, OUT internalpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text, OUT trace text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse_one' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_lex(batch bytea, with_values bool DEFAULT true,
    backslash_quote text DEFAULT 'safe_encoding',
    OUT id int, OUT mode int, OUT core text, OUT base text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_lex' LANGUAGE C STRICT VOLATILE;

-- The core lexer over PL/pgSQL's reserved keywords (pl_scanner.c): keyword tokens are named K_<WORD>.
CREATE FUNCTION pgo_lex_pl(batch bytea, with_values bool DEFAULT true,
    backslash_quote text DEFAULT 'safe_encoding',
    OUT id int, OUT mode int, OUT core text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_lex_pl' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_bench(batch bytea, npasses int DEFAULT 10,
    backslash_quote text DEFAULT 'safe_encoding',
    OUT records int, OUT bytes bigint, OUT passes int, OUT errors bigint,
    OUT total_ns bigint, OUT ns_per_record float8, OUT mb_per_sec float8)
RETURNS record AS 'MODULE_PATHNAME', 'pgo_bench' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_token_names(OUT code int, OUT name text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_token_names' LANGUAGE C STRICT IMMUTABLE;

-- convenience: per-token rows parsed from the canonical dumps
CREATE FUNCTION pgo_lex_rows(batch bytea, OUT id int, OUT stage text, OUT seq int,
    OUT name text, OUT start_cp int, OUT end_cp int, OUT value text)
RETURNS SETOF record LANGUAGE sql AS $$
  SELECT l.id, s.stage, t.n::int, m[1], m[2]::int, m[3]::int, m[4]
    FROM pgo_lex(batch, true) l
   CROSS JOIN LATERAL (VALUES ('core', l.core), ('base', l.base)) s(stage, dump)
   CROSS JOIN LATERAL regexp_split_to_table(rtrim(s.dump, E'\n'), E'\n') WITH ORDINALITY t(line, n)
   CROSS JOIN LATERAL regexp_match(t.line, '^([^ !][^ ]*) (\d+) (\d+)(?: (.*))?$') m
   WHERE m IS NOT NULL $$;

REVOKE ALL ON FUNCTION pgo_parse(bytea,int,text,bool), pgo_parse_one(text,int,int,text,bool),
                       pgo_lex(bytea,bool,text), pgo_lex_pl(bytea,bool,text), pgo_bench(bytea,int,text),
                       pgo_lex_rows(bytea) FROM PUBLIC;
