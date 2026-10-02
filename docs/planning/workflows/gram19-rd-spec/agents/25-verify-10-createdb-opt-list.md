# gram19-rd-spec / verify 10: createdb_opt_list…

> Verbatim rendering of agent `a879e2284abea165c` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`25-verify-10-createdb-opt-list.json`](25-verify-10-createdb-opt-list.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: ExecuteStmt (CTAS alts) / ExplainableStmt CREATE (line 12397)

**counterexample**:

CREATE TEMP VIEW v AS SELECT 1   (also: CREATE UNLOGGED SEQUENCE s; CREATE GLOBAL TEMP SEQUENCE s; CREATE TEMP RECURSIVE VIEW v (a) AS SELECT 1; the raw parser even accepts CREATE UNLOGGED VIEW v AS SELECT 1)

**why**:

The procedure is correct inside ExplainableStmt, where EXPLAIN CREATE TEMP VIEW ... is rejected at VIEW (char 21). But the problem statement applies it to the top level too ("at top level with CreateStmt up to qualified_name"), and ExecuteStmt alts 12397/12415 are top-level statements. At top level, the CREATE OptTemp prefix is shared with more statements. CreateSeqStmt has CREATE OptTemp SEQUENCE (5027/5038). ViewStmt has CREATE OptTemp [RECURSIVE] VIEW (11526/11554, plus the OR REPLACE forms 11540/11573). After TABLE qualified_name, CreateStmt also continues with OF any_name and PARTITION OF (3732-3795) and with '(' OptTableElementList ')'. Read literally, 'Else expect TABLE ... parse create_as_target; expect AS' rejects at VIEW, SEQUENCE, RECURSIVE or OF, but Bison accepts all the counterexamples (checked on the REL_19 automaton). The GLOBAL WARNING is emitted on all these paths too.

**fixedProcedure**:

Context A, inside ExplainableStmt: keep the procedure as written. Consume the OptTemp tokens and emit the GLOBAL WARNING right after TEMP/TEMPORARY is consumed, before the next token is fetched. If cur==MATERIALIZED and the prefix is none or UNLOGGED, parse CreateMatViewStmt. Otherwise expect TABLE, then [IF_P NOT EXISTS when cur==IF_P && Peek1==NOT], create_as_target, AS, then (EXECUTE name execute_param_clause | SelectStmt) and opt_with_data. Any other token is a syntax error at that token. Context B, top-level CREATE: consume the OptTemp tokens the same way (emit the WARNING at GLOBAL with SQLSTATE 01000, before fetching the next token). Then switch(cur). SEQUENCE: CreateSeqStmt. VIEW or RECURSIVE: ViewStmt, which accepts every OptTemp form including UNLOGGED. MATERIALIZED: CreateMatViewStmt only if the prefix is none or UNLOGGED, else a syntax error at MATERIALIZED. TABLE: [IF NOT EXISTS], qualified_name, then OF goes to the typed-table CreateStmt and PARTITION to the partition CreateStmt. '(' must be decided between the CreateStmt element list and the CTAS column list (rule from the CreateStmt/CreateAsStmt chunk: ')' or ColId followed by ',' or ')' means CTAS). Any other token continues create_as_target ... AS, then EXECUTE gives the ExecuteStmt CTAS and anything else gives SelectStmt (CreateAsStmt). After a non-empty prefix, any other token is a syntax error at that token. With an empty prefix, fall through to the remaining CREATE statements.


### missingDecisionPoints (0)


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: CREATE TEMP VIEW v AS SELECT 1

**expect**: accept

**reason**:

At top level, CREATE OptTemp is shared with ViewStmt (11526). The CTAS/EXECUTE procedure's 'else expect TABLE' would wrongly reject at VIEW.

#### extraTests [2]

**sql**: EXPLAIN CREATE TEMP VIEW v AS SELECT 1

**expect**: reject

**reason**:

Inside ExplainableStmt, only TABLE (CTAS or AS EXECUTE) or MATERIALIZED may follow CREATE OptTemp: syntax error at or near "VIEW" (char 21).

#### extraTests [3]

**sql**: CREATE DATABASE d OWNER nulls first

**expect**: reject

**reason**:

NULLS before FIRST is filtered to NULLS_LA, which is not a NonReservedWord value: syntax error at or near "nulls" (char 25), not at "first". The value check must use filtered token kinds.

#### extraTests [4]

**sql**: INSERT INTO t (a.*.b, c) VALUES (1, 2)

**expect**: reject

**reason**:

check_indirection runs when insert_column_item is reduced with lookahead ',': ERROR 42601 improper use of "*" at or near "," (char 21).

#### extraTests [5]

**sql**: ALTER DOMAIN d ADD NOT NULL NOT VALID garbage

**expect**: reject

**reason**:

DomainConstraintElem is reduced by default with lookahead 'garbage'. processCASbits then raises 0A000 'NOT NULL constraints cannot be marked NOT VALID' at the second NOT (char 29), before the syntax error at 'garbage'.

#### extraTests [6]

**sql**: CLUSTER VERBOSE a.b.c.d ON t

**expect**: reject

**reason**:

Peek1 is '.', so this takes the qualified_name path. qualified_name is reduced with lookahead ON, and makeRangeVarFromQualifiedName raises 42601 'improper qualified name (too many dotted names): a.b.c.d' at char 17 instead of a syntax error at ON.

#### extraTests [7]

**sql**: ALTER TEXT SEARCH DICTIONARY d (x = operator(1))

**expect**: reject

**reason**:

In def_arg (state 4583), '(' after OPERATOR is shifted as qual_all_Op because OPERATOR < '(', so operator(1) is not read as a type with a typmod: syntax error at or near "1" (char 46). ALTER TEXT SEARCH DICTIONARY d (x = operator) is accepted.

#### extraTests [8]

**sql**: CREATE DOMAIN d int COLLATE a COLLATE b NOT garbage

**expect**: reject

**reason**:

NOT is shifted as the start of another ColConstraint, so the syntax error at "garbage" (char 45) comes first and SplitColQualList never runs.

#### extraTests [9]

**sql**: CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops

**expect**: reject

**reason**:

To classify the lookahead WITH, base_yylex lexes the next token. That raises 42601 'unterminated quoted string at or near "'oops"' (char 46) before CreateDomainStmt is reduced. With an IDENT x in place of WITH, 'multiple COLLATE clauses not allowed' (char 31) comes first.

#### extraTests [10]

**sql**: MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE

**expect**: reject

**reason**:

relation_expr_opt_alias state 1514 is shared with MERGE, and SET < UMINUS removes the alias shift: syntax error at or near "set" (char 14).


### otherCorrections (8)

- RepackStmt (CLUSTER alts) problem text: 'opt_verbose being empty competes with VERBOSE alone (12152)' is inaccurate. In state 9 the empty opt_verbose (the default reduction) competes with the empty opt_utility_option_list of alt 12126, which is reduced only on ';' and $end. After VERBOSE (state 674), 'CLUSTER VERBOSE .' (12152) is reduced on ';' and $end and 'opt_verbose: VERBOSE .' otherwise. The procedure itself is unaffected.
- The notes list of statements that share prefixes is incomplete for CREATE OptTemp. It also covers CreateSeqStmt (5027/5038), ViewStmt (11526/11554 and the OR REPLACE forms 11540/11573), and CreateStmt's OF and PARTITION OF forms (3732-3795). The GLOBAL WARNING is reachable through all of them, not only through ExecuteStmt and EXPLAIN.
- The action-check timing claims ('fires before any syntax error at that token', 'before the next token is checked') need a caveat. The check runs only after the lookahead has been lexed, so a lexical error in that token comes first. So does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST. Example: CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops reports the unterminated string first. The RD token source must mirror base_yylex's lazy one-token lookahead.
- precedenceUses: no chunk rule other than 1905 has a precedence-resolved conflict (verified against all 1455 resolutions). Two crossRef resolutions are still reachable from this chunk and the crossRef parsers must honour them. (a) In def_arg state 4583, rule 2707 unreserved_keyword: OPERATOR loses to '(', reached through AlterTSDictionaryStmt's definition. (b) At a_expr starts (state 1342), 'operator(' always begins qual_Op, so EXECUTE p (operator(1)) and UPDATE t SET a = operator(1) are rejected at '1'.
- The crossRef action-error note for ALTER DOMAIN ... ADD is incomplete. ConstraintAttributeSpec's own checks are also reachable: 'constraint declared INITIALLY DEFERRED must be DEFERRABLE' and 'conflicting constraint properties' (42601, at the offending ConstraintAttributeElem). They fire at the ConstraintAttributeSpec reduction, without reading a lookahead, before processCASbits. The cursor for processCASbits is the first attribute keyword: YYLLOC_DEFAULT skips the -1 location of the empty leading ConstraintAttributeSpec.
- The 'improper qualified name (too many dotted names)' note lists only INSERT, REPACK, CLUSTER and LOCK. It also applies to VACUUM/ANALYZE relations and to UPDATE/DELETE targets. It is raised when qualified_name is reduced, after the lookahead has been read, so it can pre-empt a syntax error (CLUSTER VERBOSE a.b.c.d ON t).
- Usage completeness: opt_nowait is also used by ALTER TABLE/INDEX/MATERIALIZED VIEW ALL IN TABLESPACE ... SET TABLESPACE name opt_nowait (2206-2356). insert_column_list, override_kind, set_clause_list and returning_clause are reused by MergeStmt and its merge_insert and merge_update actions (12843, 12929, 12973, 12982). Shared RD routines must not assume an INSERT or UPDATE context.
- Notice entry: the GLOBAL warning comes from ereport(WARNING) with no errcode, so its SQLSTATE is 01000 (ERRCODE_WARNING). The cursor is at GLOBAL.

### verdict

The spec is highly reliable but has one real defect: the CTAS/EXECUTE CREATE procedure is correct only inside ExplainableStmt and does not cover the top-level CREATE OptTemp dispatch (ViewStmt, CreateSeqStmt, and CreateStmt's OF/PARTITION forms). Everything else checks out against the bison 3.8.2 automaton built from origin/REL_19_STABLE (4a80214): all 63 nonterminals with correct line numbers, all 30 tests, every decision-point example, the cited states 968/3917/4927/1514/9/1110/1111 with the lookahead set of 1514, and both in-chunk action checks. The remaining corrections are minor wording issues and lexer-timing caveats.
