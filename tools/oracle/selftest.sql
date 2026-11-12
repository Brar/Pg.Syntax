-- build.sh runs this at top level: psql -X -v ON_ERROR_STOP=1 -v variant=<oracle|capture|trace> -d oracle -f selftest.sql
\set ON_ERROR_STOP 1
CREATE TEMP TABLE pgo_vectors (n int, mode int, src text, ok bool, sqlstate text, pos int,
                               message text, hint text, notices text,
                               detail text, bq text NOT NULL DEFAULT 'safe_encoding');
INSERT INTO pgo_vectors (n, mode, src, ok, sqlstate, pos, message, hint, notices) VALUES
 ( 1,0,'SELECT NULL IS NULL IS NULL', true,NULL,NULL,NULL,NULL,NULL),
 ( 2,0,'SELECT 1 select', true,NULL,NULL,NULL,NULL,NULL),
 ( 3,0,'SELECT x NOT NULL', false,'42601',14,'syntax error at or near "NULL"',NULL,NULL),
 ( 4,0,'WITH ordinality AS (SELECT 1) SELECT * FROM ordinality', true,NULL,NULL,NULL,NULL,NULL),
 ( 5,0,'SELECT 1 WITH ORDINALITY', false,'42601',10,'syntax error at or near "WITH"',NULL,NULL),
 ( 6,0,'SELECT * FROM NOT ''abc', false,'42601',19,'unterminated quoted string at or near "''abc"',NULL,NULL),
 ( 7,0,'SELECT 1 U&''x'' UESCAPE ''!''', false,'42601',10,'syntax error at or near "U&''x'' UESCAPE ''!''"',NULL,NULL),
 ( 8,0,'SELECT U&''\0041'' UESCAPE ''+''', false,'42601',26,'invalid Unicode escape character at or near "''+''"',NULL,NULL),
 ( 9,0,'SELECT U&''\D800''', false,'42601',16,'invalid Unicode surrogate pair',NULL,NULL),
 (10,0,'SELECT U&''''''\0000''', false,'42601',12,'invalid Unicode escape value',NULL,NULL),
 (11,0,'SELECT E''\u00''', false,'22025',10,'invalid Unicode escape','Unicode escapes must be \uXXXX or \UXXXXXXXX.',NULL),
 (12,0,'SELECT E''\000''', false,'22021',0,'invalid byte sequence for encoding "UTF8": 0x00',NULL,NULL),
 (13,0,'SELECT 0b102', false,'42601',8,'trailing junk after numeric literal at or near "0b102"',NULL,NULL),
 (14,0,'SELECT 1..2', false,'42601',9,'syntax error at or near ".."',NULL,NULL),
 (15,0,'SELECT ''a'' ''b''', false,'42601',12,'syntax error at or near "''b''"',NULL,NULL),
 (16,0,'SELECT ''😀'' x y', false,'42601',14,'syntax error at or near "y"',NULL,NULL),
 (17,0,'SELECT 1 + -- trailing comment', false,'42601',31,'syntax error at end of input',NULL,NULL),
 (18,0,'CREATE TABLE a[1] (x int)', false,'42601',19,'syntax error at or near "("',NULL,NULL),
 (19,0,'SELECT a.*.b FROM t', false,'42601',14,'improper use of "*" at or near "FROM"',NULL,NULL),
 (20,0,'SELECT 1 FETCH FIRST ROW WITH TIES x', false,'42601',26,'WITH TIES cannot be specified without ORDER BY clause',NULL,NULL),
 (21,0,'SELECT sum(x) OVER (ROWS UNBOUNDED FOLLOWING) FROM t', false,'42P20',26,'frame start cannot be UNBOUNDED FOLLOWING',NULL,NULL),
 (22,0,'CREATE GLOBAL TEMP TABLE t (x int)', true,NULL,NULL,NULL,NULL,
       E'!WARNING 01000 8 GLOBAL is deprecated in temporary table creation\n'),
 (23,0,'SELECT 1 AS ' || repeat('a',64), true,NULL,NULL,NULL,NULL,
       '!NOTICE 42622 0 identifier "' || repeat('a',64) || '" will be truncated to "' || repeat('a',63) || '"' || E'\n'),
 (24,2,'SELECT 1', false,'42601',1,'syntax error at or near "SELECT"',NULL,NULL),
 (25,0,'SELECT ' || repeat('(',9994) || '1' || repeat(')',9994), false,'42601',10003,'memory exhausted at or near ")"',NULL,NULL);
INSERT INTO pgo_vectors (n, mode, src, ok, sqlstate, pos, message, hint, notices, detail, bq) VALUES
 (26,0,'CREATE PUBLICATION p FOR t', false,'42601',26,'invalid publication object list',NULL,NULL,
       'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.','safe_encoding'),
 (27,0,'SELECT E''\''''', true,NULL,NULL,NULL,NULL,NULL,NULL,'safe_encoding'),
 (28,0,'SELECT E''\''''', false,'22P06',8,'unsafe use of \'' in a string literal',
       'Use '''' to write quotes in strings. \'' is insecure in client-only encodings.',NULL,NULL,'off');

-- 1. Top level.
CREATE TEMP VIEW pgo_run AS
  SELECT v.n, p.ok, p.sqlstate, p.cursorpos, p.internalpos, p.message, p.detail, p.hint, p.notices
    FROM pgo_vectors v CROSS JOIN LATERAL pgo_parse_one(v.src, v.mode, 0, v.bq) p;
CREATE TEMP TABLE pgo_top AS SELECT * FROM pgo_run;
-- 2. Inside PL/pgSQL (SPI) and inside a LANGUAGE sql function: identical rows required.
CREATE TEMP TABLE pgo_do (LIKE pgo_top);
DO $$ BEGIN INSERT INTO pgo_do SELECT * FROM pgo_run; END $$;
CREATE FUNCTION pg_temp.pgo_run_sql() RETURNS SETOF pgo_top
  LANGUAGE sql VOLATILE AS 'SELECT * FROM pgo_run';                  -- VOLATILE: never inlined
CREATE TEMP TABLE pgo_sqlfn AS SELECT * FROM pg_temp.pgo_run_sql();

CREATE TEMP TABLE pgo_fail (probe text, n int);
INSERT INTO pgo_fail
  SELECT 'expected', t.n FROM pgo_top t JOIN pgo_vectors v USING (n)
   WHERE t.ok IS DISTINCT FROM v.ok OR t.sqlstate IS DISTINCT FROM v.sqlstate
      OR coalesce(t.cursorpos, 0) <> coalesce(v.pos, 0) OR coalesce(t.internalpos, 0) <> 0
      OR t.message IS DISTINCT FROM v.message OR t.detail IS DISTINCT FROM v.detail
      OR t.hint IS DISTINCT FROM v.hint OR t.notices IS DISTINCT FROM v.notices;
INSERT INTO pgo_fail SELECT 'DO block', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_do) UNION ALL (TABLE pgo_do EXCEPT ALL TABLE pgo_top)) d;
INSERT INTO pgo_fail SELECT 'SQL function', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_sqlfn) UNION ALL (TABLE pgo_sqlfn EXCEPT ALL TABLE pgo_top)) s;

-- 3. Trace build: tracing changes no outcome, and every trace ends with its Z line.
SELECT :'variant' = 'trace' AS is_trace \gset
\if :is_trace
CREATE TEMP TABLE pgo_traced AS
  SELECT v.n, p.ok, p.sqlstate, p.cursorpos, p.internalpos, p.message, p.detail, p.hint, p.notices
    FROM pgo_vectors v CROSS JOIN LATERAL pgo_parse_one(v.src, v.mode, 0, v.bq, true) p
   WHERE p.trace ~ '(^|\n)Z [^\n]*\n$';
INSERT INTO pgo_fail SELECT 'trace build', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_traced) UNION ALL (TABLE pgo_traced EXCEPT ALL TABLE pgo_top)) t;
\endif

SELECT count(*) > 0 AS failed FROM pgo_fail \gset
\if :failed
SELECT f.probe, t.* FROM pgo_fail f JOIN pgo_top t USING (n) ORDER BY f.n, f.probe;   -- into the build log
DO $$ BEGIN RAISE EXCEPTION 'pg_parse_oracle self-test failed'; END $$;              -- ON_ERROR_STOP: exit 3
\endif
