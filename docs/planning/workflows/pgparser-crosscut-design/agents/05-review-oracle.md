# pgparser-crosscut-design / review:oracle

> Verbatim rendering of agent `a414a35278991bf60` (phase: Review) from workflow run `wf_15eeea19-233`.
> Raw result: [`05-review-oracle.json`](05-review-oracle.json). Review fixes from later agents are NOT applied here.

### defects (15)

#### defects [1]

**severity**: critical

**issue**:

The self-test, and any SQL-level wrapper around pgo_parse, records the wrong cursor position. selftest.sql runs pgo_parse_one inside a DO block, so the query executes through PL/pgSQL and SPI. _SPI_execute_plan keeps _SPI_error_callback on error_context_stack for the whole execution (spi.c 2429-2432 to 2825). errfinish() calls every context callback before the longjmp (elog.c:522). Whenever geterrposition() > 0, that callback runs errposition(0); internalerrposition(n) (spi.c:2974-2980). CopyErrorData() then returns cursorpos=0, and the real position sits in internalpos. NOTICE/WARNING go through the same callbacks before EmitErrorReport, so the hook also sees 0. sql_exec_error_callback (functions.c:1930) does the same for LANGUAGE sql wrappers. pgo_lex_rows is VOLATILE and is therefore never inlined, and the planned 'SQL wrappers for file paths' would be affected too. The module comment says that PG_CATCH restoring error_context_stack is enough; that is wrong because the caller's callbacks have already run by then.

**counterexample**:

Vector #3 'SELECT x NOT NULL' inside the DO block: PG raises 42601 with errposition 14. _SPI_error_callback moves it, so p.cursorpos=0 and internalpos=14. The check `coalesce(p.cursorpos,0) <> 14` fires, RAISE EXCEPTION follows, psql exits 3, and build.sh aborts before it writes STAMP. The same happens on every build for #5-11, #13-21, #24 and #25. #22 fails because its notice is recorded as '!WARNING 01000 0 GLOBAL is deprecated…'. The gate can never pass, and someone who 'fixes' the expected values would lock in wrong data.

**fix**:

In pgo_parse_record, pgo_lex_stream and pgo_bench_pass, isolate the parser from the caller's error context. Save error_context_stack, set it to NULL immediately before scanner_init/raw_parser, and restore it on the success path; PG_CATCH/PG_FINALLY already restore it on error. The scanner's own errposition callbacks still work because they push onto the empty stack. Add an internalpos output column and assert it is 0. Make selftest.sql compare at top level (e.g. SELECT count(*) AS nfail … \gset; \if :nfail … \quit with a nonzero exit). Then run the same vectors inside a DO block and inside a LANGUAGE sql function and require identical rows, to prove the result does not depend on the calling context.

#### defects [2]

**severity**: major

**issue**:

Crash triage under concurrency can mark innocent records as crashes. Exit code 2 from psql covers two cases: 'connection lost mid-query' and 'could not connect'. The second includes 'the database system is in recovery mode' during the postmaster restart after any crash, and 'too many clients'. When one backend crashes, the postmaster SIGQUITs every other backend. With up to 16 shards and an immediate retry-once-then-bisect policy, every in-flight batch can 'fail twice'.

**counterexample**:

A real crash input exists in REL_19. `(SELECT 1 ORDER BY 1) ORDER BY 1+1+…+1` with about 10^6 terms makes insertSelectOptions call exprLocation(sortClause). exprLocation (nodeFuncs.c) has no check_stack_depth and recurses down the left spine, so the backend gets SIGSEGV with an 8 MB stack. The other 15 shards get exit 2, retry at once, and either hit recovery mode or are killed again when the guilty shard's retry crashes. All 16 shards then bisect concurrently, the steps keep killing each other, and innocent single records are committed as '=skip crash'. Their expectations are lost and they silently leave the statistics.

**fix**:

After any exit 2, stop dispatching and wait for pg_isready with a time limit. Re-run the failed batches one at a time (J=1) and bisect serially. Write '=skip crash' only when one record kills a fresh backend twice in isolation and server.log shows 'terminated by signal' for that backend's PID. Make oracle.sh exit with its own code (e.g. 5) when it cannot connect before sending SQL, and report skip counts in every statistic.

#### defects [3]

**severity**: major

**issue**:

Starting the server is racy, and some exit codes are not mapped. Every oracle.sh call runs `is_running || pg_ctl start` with no lock. The design acknowledges that WSL stops idle distros, which happens whenever no wsl.exe is attached. That makes cold starts with 16 concurrent shards common. Under set -e, a failed pg_ctl exits with 1, which is not in the documented 0/2/3/4 table. wsl.exe can also return its own codes when the distro fails to start.

**counterexample**:

The distro has idled out. The runner launches 16 shards, all 16 see 'stopped', and all run pg_ctl start. The postmasters that lose the race fail on postmaster.pid ('lock file … already exists'), pg_ctl -w returns 1, and those shards end with exit 1, which the runner cannot classify. This repeats on every cold start.

**fix**:

Wrap start() in `flock "$SOCK/start.lock"` and re-check is_running inside the lock. Have the runner call `oracle.sh start` once before fanning out. Keep the distro and the postmaster alive for the whole run with a `wsl.exe --exec sleep infinity` process that is killed at the end. Map every exit code not in the table to 'infrastructure failure, retry after start'.

#### defects [4]

**severity**: major

**issue**:

build.sh reuses PGDATA when the major version matches, even after a REL_19_STABLE bump. It only compares PG_VERSION, so the data directory survives a catalog version change. CATALOG_VERSION_NO can still be bumped before GA, and the server then refuses to start. This is exactly the drift event the design's re-recording workflow is built around.

**counterexample**:

REL_19_STABLE bumps catversion. The STAMP differs, so a rebuild runs, but PG_VERSION is still '19' and PGDATA is kept. pg_ctl start then fails with 'database files are incompatible with server … initialized with CATALOG_VERSION_NO X, but the server was compiled with … Y'. set -e aborts the build, and nothing can be recorded until someone deletes data/ by hand.

**fix**:

Re-run initdb whenever the pg= commit in STAMP changes. The cluster holds nothing of value and initdb -N takes about 2 s. Alternatively, compare `pg_controldata | Catalog version number` with CATALOG_VERSION_NO in catversion.h. Also regenerate the postgresql.conf block on every build rather than only after initdb.

#### defects [5]

**severity**: major

**issue**:

The projected reduction traces (§6.9b) cannot detect associativity errors. The design claims that 'both are post-order, so equal sequences mean equal precedence and associativity'. A post-order sequence that contains only operator rules does not determine the tree when the same rule repeats.

**counterexample**:

`SELECT a - b - c`. On the REL_19 tables, PG reduces columnref/c_expr/a_expr for a, then for b, then `a_expr: a_expr '-' a_expr` (gram.y:15256), then the leaves for c, then 15256 again. Projected onto operator rules, that is [15256, 15256]. A C# parser that wrongly builds a-(b-c) also emits [15256, 15256], so the check passes on a wrong tree.

**fix**:

Emit each projected reduction with its token span (first/last base-token index, i.e. @$ and the end location), or include the leaf reductions (a_expr: c_expr and so on) together with each rule's arity. Compare the resulting sequences.

#### defects [6]

**severity**: major

**issue**:

The provenance of expectations and agreement figures is mixed. In §6.4, LR-state records without a flagged rule are 'expected' to give the grammar oracle's prediction. §6.7 sends only disagreements, uncertain cases and a 2% sample of mutants to PostgreSQL. The grammar oracle is not independent of the product: it applies the C# base_yylex filter to tokens that come from the C# lexer after M1. So 'C# parser equals grammar oracle' does not mean 'equals PostgreSQL', and one C# lexer or filter bug can make both sides agree. Minimization against the grammar oracle can also drift into inputs where that oracle is no longer certain.

**counterexample**:

Suppose a C# filter bug leaves NULLS as NULLS_P before FIRST in some context. The grammar oracle, fed the same filtered tokens, predicts the same outcome. The mutant is screened out as agreeing, is not in the 2% sample, and counts as a pass toward a '100%' gate. PostgreSQL itself would have given NULLS_LA and a different result.

**fix**:

Record every committed expectation with the real oracle; raw_parser runs at tens of MB/s, so 50k LR-state inputs take seconds. Add a provenance field to each record (~by pg|lalr) and compute PG-agreement statistics only from pg-provenance records. Run every mutant through pgo_lex in hash mode at least. Make the ddmin predicate also require that the grammar oracle is certain.

#### defects [7]

**severity**: major

**issue**:

The psql emulator diverges from psql 19 in ways that break its stated purpose as ground truth for SqlScript.Split. (a) mainloop.c drops empty lines unless psql_scan_in_quote() reports an open quote or comment, but rule 1 appends '\n' for every line. (b) mainloop.c strips a UTF-8 BOM on line 1. (c) psqlscan_track_identifier returns early when paren_depth != 0, so BEGIN/CASE/END are counted only outside parentheses; rule 2 applies the paren condition only to init_idents. (d) Whole-line meta-commands also include \sv, \ef and \ev, and restricted mode makes every command except \unrestrict whole-line. (e) §4.7(a) says the static records must equal the captured top-level sequence, but that sequence also contains queries psql generates itself (\d*, \gdesc, \gexec cells, \lo_*, \sf …), sent through exec_simple_query with the same application_name.

**counterexample**:

(a) The file 'SELECT 1\n\n;\n' is sent by psql as 'SELECT 1\n;', but the emulator emits 'SELECT 1\n\n;'. The ids differ and the capture comparison fails. (c) In `CREATE FUNCTION f() … BEGIN ATOMIC SELECT (x).end; END;` psql ignores the 'end' inside the parentheses, while the emulator decrements begin_depth and splits early. (e) Any regress file containing `\d t` produces captured describe queries that no static record matches, so the 'must equal' rule fails for most of the regress suite.

**fix**:

Add these rules to the emulator: skip line[0]=='\0' unless the scanner is in a quote or comment state; strip a BOM on line 1; count BEGIN/CASE/END only at paren_depth 0; add \sv, \ef and \ev to the whole-line set. Compare against the capture as an ordered subsequence, after removing captured top-level queries that have no static counterpart and arrive between meta-commands. Alternatively, have capture.sh run psql with ECHO_HIDDEN so internal queries can be identified.

#### defects [8]

**severity**: major

**issue**:

The LR-state error suite (§6.4) both overstates and under-tests its coverage. 2948 of the 6574 states are consistent states (yypact == YYPACT_NINF): they never fetch a token, so 'parser is in state s when the next token is fetched' cannot hold for 45% of the states. In 1238 of the 3626 fetching states, a default reduction runs before an error is detected. The fixed token classes (one reserved and one unreserved keyword) do not exercise col_name_keyword, type_func_name_keyword or bare-label versus AS-label behaviour, which is exactly where a hand-written parser's name predicates go wrong.

**counterexample**:

Take a state whose valid lookaheads include ColId. A col_name_keyword such as BETWEEN or ROW, or a type_func_name_keyword such as LEFT or ILIKE, behaves differently from both the reserved and the unreserved representative. A C# predicate that wrongly accepts type_func_name_keyword as ColId therefore passes every LR-state case. The suite's denominator of 6574 also makes its pass rate look lower than it really is.

**fix**:

Use the 3626 fetching states as the denominator. For each fetching state, group the terminals by their yytable/yydefact action and pick representatives for each group from every keyword category × {BARE_LABEL, AS_LABEL}, plus the five filter-trigger keywords with and without their triggers. Add a separate matrix of every kwlist keyword × every name nonterminal (ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel, attr_name, …), about 8k inputs, recorded with the real oracle.

#### defects [9]

**severity**: minor

**issue**:

§4.3 describes isolation-spec extraction wrongly. In specscanner.l, `space` is [ \t\r\f] and does not include \n. The rules are "{"{space}* and <sql>{space}*"}", so newlines after '{' and before '}' are kept, and '{' does not need to be followed by whitespace. The design says 'leading and trailing whitespace is trimmed'.

**counterexample**:

`setup\n{\n  CREATE TABLE t (a int);\n}` is sent by isolationtester as '\n  CREATE TABLE t (a int);\n'. The design's record would be 'CREATE TABLE t (a int);'. The id and all positions differ, including the end-of-input position.

**fix**: Copy the rules exactly: strip only [ \t\r\f]* directly after '{' and directly before '}', and keep newlines.

#### defects [10]

**severity**: minor

**issue**:

Rule numbers differ by one between gram.output and the yacc.c tables. The report (--report=state) numbers rules from 0, with `0 $accept`, `1 parse_toplevel: stmtmulti`. The yacc.c tables (yyr1, yyr2, yyrline, yydefact, -yytable) have a padding entry at index 0, so table index = report number + 1, and the arrays have 3478 entries. The design says 'rule 0 is $accept' for the reader cross-check, and its origins (`r<rule>`) and triage both use gram.output, so an off-by-one is built in.

**counterexample**:

Piping REL_19 gram.y through bison 3.8.2: yyr1[2]/yyrline[2] is parse_toplevel at gram.y:924, while gram.output prints it as rule 1. A reader that numbers $accept as 0 and compares rule n with yyr1[n] fails the cross-check, or worse, mislabels every trace and triage link.

**fix**:

Choose one numbering, preferably the table index. Convert gram.output numbers by adding 1 when importing, and document that index 0 is padding.

#### defects [11]

**severity**: minor

**issue**:

The golden files churn and can grow very large. The `#oracle … recorded <date>` header makes 're-record deterministically' false. `~src` stores gram.y/scan.l line numbers, so any backpatch to gram.y shifts thousands of lines. Every bison syntax error, every parser_yyerror (7 sites), every lexer yyerror and 'memory exhausted' has the same errsource, `scan.l:<n> scanner_yyerror`, so clustering on errsource lumps them all together. Messages of the form 'at or near "…"' and identifier-truncation notices contain the raw token text. For the planned 10 MB pathological literals that puts 10 MB into an =err or =notice line, which defeats the generator-spec scheme.

**counterexample**:

An unterminated generated 10 MB literal gives `=err 42601 8 unterminated quoted string at or near "'aaaa…(10 MB)"`, so the .pgo line is 10 MB even though the text is stored as gen:…. A one-line change near the top of gram.y rewrites every `~src gram.y:NNNN` line in the corpus.

**fix**:

Drop the recorded date. Move ~src to an uncommitted sidecar, or store it as function name plus rule id. Cluster syntax errors on the grammar oracle's error state instead of errsource. For messages or notices longer than N bytes, store the template, the length and a SHA-256 of the full text.

#### defects [12]

**severity**: minor

**issue**:

Session state that affects lexing is not pinned. scanner_init() copies backslash_quote, and the \' safe_encoding check uses pg_get_client_encoding(). pgo_push_gucs sets neither and does not check the client encoding. oracle.sh does not unset PGOPTIONS or other PG* variables, which matters for LocalLinuxHost on CI. The planned BackslashQuote 'oracle profile' has no way to be selected.

**counterexample**:

On CI with PGOPTIONS='-c backslash_quote=off', `SELECT E'\''` is recorded as 22P06 'unsafe use of \' in a string literal' instead of being accepted. Every E'…\'…' record then drifts without any change to the STAMP.

**fix**:

In pgo_push_gucs, set backslash_quote explicitly, by default to safe_encoding, and accept it as an optional parameter for the profile. In pgo_check_environment, fail unless the client encoding is UTF8. Unset PG* variables in oracle.sh, and record the profile in each .pgo header.

#### defects [13]

**severity**: minor

**issue**:

Several build.sh details make the STAMP and the build state unreliable. MODSUM hashes neither build.sh nor oracle.sh, so changes to the configure flags or the postgresql.conf block do not trigger a rebuild, and the conf block is only appended after a fresh initdb. `${PGO_CASSERT:+--enable-cassert}` turns cassert on when PGO_CASSERT=0, even though the STAMP records cassert=0. Artifacts and BUILDINFO are exported before the self-test passes, so GrammarTools can import tables from a failed build. fsync=off, full_page_writes=off and synchronous_commit=off gain nothing for a read-only workload, but they risk corrupting the cluster when WSL terminates the VM.

**counterexample**: `PGO_CASSERT=0 build.sh` builds with --enable-cassert, yet the STAMP says cassert=0.

**fix**:

Hash every file under tools/oracle into MODSUM. Use `[[ ${PGO_CASSERT:-0} == 1 ]]`. Export the artifacts only after the self-test passes. Keep the default durability settings.

#### defects [14]

**severity**: minor

**issue**:

Statistics attribute and count records misleadingly. A record's area is the CommandTag of its first statement, so whole extension scripts, isolation blocks and \; chains are charged to their first statement's milestone. Extension scripts are counted twice, once as a whole-script record and once as split records. Records with =skip, ok IS NULL or known-diffs entries leave the denominators silently. Generated suites (~45k LR-state inputs, 20k fuzz) outweigh the ~171 natural rejections in any 'overall' rate.

**counterexample**:

A btree_gist extension script fails in an ALTER OPERATOR FAMILY statement deep inside. Because the script starts with CREATE FUNCTION, the failure is charged to the M6 'functions' area and blocks that gate, while the M7 area where the actual mismatch lives reports green.

**fix**:

Attribute each mismatch to the statement that contains PG's error position, using ~stmts spans or the C# split. Count whole-script records separately. Publish explicit counts for skipped, invalid and known-diff records next to every rate. Report generated, fuzz and natural corpora as separate strata instead of one overall percentage.

#### defects [15]

**severity**: minor

**issue**:

The capture variant has gaps. src/test/modules are never installed, so their installcheck fails at CREATE EXTENSION and their extension scripts never reach raw_parser. When a PID is reused, the new backend appends to the old backend's cap-<pid>.pgoc and seq restarts at 0. The files have no magic, and a backend killed mid-write leaves a truncated last record. ErrorFlags (§6.1) is a blacklist of helper names; a single helper missing from the list makes the grammar oracle wrongly 'certain'.

**counterexample**:

`make -C src/test/modules installcheck` against an install that lacks those modules: test_ddl_deparse, test_regex and others fail at CREATE EXTENSION, so their extension-script statements never appear in the capture.

**fix**:

Run `make -C src/test/modules install` before installcheck. Name capture files cap-<pid>-<backend start time>.pgoc, write a file magic, and make the reader tolerate a truncated tail. Flag every rule whose action calls any function not on a reviewed list of pure helpers (a whitelist), and re-validate that list on each import.


### wrongTestVectors (0)


### missing (13)

- Isolate the error context in the module (save error_context_stack, set it to NULL, restore) and add an internalpos column asserted to be 0. Add a self-test that runs the same vectors at top level, inside a DO block and inside a LANGUAGE sql function, and requires identical rows.
- Add an errdetail vector and make the self-test compare `detail`; today it never does. Grammar acceptance was checked on the REL_19 tables, and message, detail and position come from the action's source: `CREATE PUBLICATION p FOR t` gives 42601 @26 'invalid publication object list', DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.'
- Add an explicit server-readiness and crash protocol: pg_isready wait, serial retry and bisection, a distinct 'cannot connect' exit code, and server.log evidence before '=skip crash'.
- Add a single-flight start (flock) and a keep-alive wsl.exe process for the duration of a run.
- Re-run initdb when the commit or catversion changes.
- Add a provenance field (pg or lalr) to every expectation, and a manifest (per-file SHA-256 plus stamp) written by `record` and verified by the tests, so that hand edits to .pgo files are detected.
- Add oracle self-consistency checks: for 'syntax error at or near'/'at end of input', the cursorpos must equal a base-stream token start or the $end position from pgo_lex, and the ~stmts spans must fall on token boundaries. These catch module bugs such as NUL-placement assumptions.
- Add a backslash_quote parameter (an oracle profile) to pgo_parse/pgo_lex, and pin the default.
- Generate a keyword × name-position matrix from kwlist categories and label kinds, recorded by the real oracle.
- Add corpus sources from the capture cluster: `pg_dump --schema-only`/pg_dumpall of the regression database, and pg_get_viewdef/ruledef/functiondef/triggerdef output. These provide canonical, deparsed spellings of almost every object type; a dump starts with `\restrict`, which the emulator must handle.
- Include token spans in the PGPARSER_TRACE projection.
- Define one rule-numbering convention (table index) for GrammarTools, origins and triage.
- Store very long messages and notices in the golden files as template + length + hash.

### planChanges (15)

- Module: around raw_parser/core_yylex/base_yylex, set error_context_stack to NULL and restore it afterwards. Add an internalpos column asserted to be 0. Never call the oracle through PL/pgSQL, SPI or LANGUAGE sql without that isolation.
- selftest.sql: compare at top level (\gset + \if + a nonzero exit), then repeat the vectors inside a DO block and a SQL function and require identical results. Add the CREATE PUBLICATION detail vector and compare detail.
- oracle.sh: start() under flock with a re-check, unset PG* variables, and a distinct exit code when no connection can be made. The runner calls start once and keeps a `wsl.exe --exec sleep infinity` alive during a run.
- Crash handling: after exit 2, pause, wait for pg_isready, retry failed batches with J=1, bisect serially, and require two isolated crashes plus server.log evidence before writing '=skip crash'.
- build.sh: run initdb whenever the pg= commit changes (or the catversion differs); always regenerate the conf block; include every tools/oracle file in MODSUM; make PGO_CASSERT=1 the only way to enable cassert; export artifacts only after the self-test passes; keep the default fsync, full_page_writes and synchronous_commit.
- pgo_push_gucs: pin backslash_quote (default safe_encoding, optional parameter) and require a UTF8 client encoding.
- Expectations: every committed record is produced by the real oracle and tagged with its provenance. The grammar oracle only selects, screens and minimizes. Fuzz statistics count only PG-validated mutants, and every mutant also gets a pgo_lex hash.
- §6.9b: project reduction traces with token spans (or with leaf reductions plus arity) so that associativity is checked.
- §6.4: denominator = 3626 fetching states. Choose token representatives by grouping each state's terminals by table action, across keyword category × label kind × filter-trigger pairs. Add the keyword × name-position matrix.
- §6.1/§6.2: use table rule numbering (report number + 1; index 0 is padding) everywhere. ErrorFlags becomes a whitelist of vetted pure helpers.
- §4.2 psql emulator: skip empty lines outside quotes and comments, strip a BOM on line 1, count BEGIN/CASE/END only at paren depth 0, add \sv, \ef and \ev to the whole-line set, and handle \restrict/\unrestrict.
- §4.7: the capture is compared with the static extraction as an ordered subsequence, after removing psql-internal queries. Install src/test/modules before installcheck. Name capture files by PID plus start time and tolerate a truncated tail.
- §4.3: copy specscanner.l exactly, stripping only [ \t\r\f] next to the braces and keeping newlines.
- §5.1: drop the recorded date, move ~src to a sidecar or a function+rule id, and hash long messages and notices.
- §7: attribute mismatches per statement using ~stmts spans, count whole-script records separately, publish skip, invalid and known-diff counts, and report generated, fuzz and natural corpora as separate strata.

### verdict

The design is technically strong, and all 25 gate vectors, the extras and the nesting limits are correct: I checked them against the REL_19 bison tables (bison 3.8.2 output piped to a yacc.c port), scan.l and parser.c. As written, though, the build gate always fails, because the self-test runs inside PL/pgSQL and SPI's error callback moves every cursor position to internalpos. Error-context isolation, the crash/start/initdb handling and the expectation-provenance issues must be fixed before M0 sign-off.
