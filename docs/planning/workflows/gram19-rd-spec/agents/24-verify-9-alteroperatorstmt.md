# gram19-rd-spec / verify 9: AlterOperatorStmt…

> Verbatim rendering of agent `a5d13fee55d171297` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`24-verify-9-alteroperatorstmt.json`](24-verify-9-alteroperatorstmt.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: ViewStmt

**counterexample**: CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1

**why**:

Without OR, the procedure always parses OptTemp first and then accepts only VIEW, RECURSIVE VIEW, TABLE, SEQUENCE or the empty-OptTemp statements. But UNLOGGED is also OptNoLog of CreateMatViewStmt (4948, OptNoLog 4993). Bison handles this in two states. State 13 (after CREATE) has 'MATERIALIZED reduce using rule 647 (OptNoLog)'. State 712 (after CREATE UNLOGGED) has items 'OptTemp: UNLOGGED • [RECURSIVE, SEQUENCE, TABLE, VIEW]' and 'OptNoLog: UNLOGGED • [MATERIALIZED]', with 'MATERIALIZED reduce using rule 646 (OptNoLog)' and $default OptTemp. Bison therefore accepts the statement, while the procedure reports a syntax error at MATERIALIZED. The problem text mentions the UNLOGGED/CreateMatViewStmt overlap, but the procedure never resolves it.

**fixedProcedure**:

Top level, after CREATE without OR. (1) If tok==UNLOGGED and peek(1)==MATERIALIZED: CreateMatViewStmt with OptNoLog=UNLOGGED. (2) Else if tok is TEMPORARY, TEMP, LOCAL, GLOBAL or UNLOGGED: parse OptTemp. LOCAL and GLOBAL need TEMP|TEMPORARY next. GLOBAL TEMP[ORARY] emits its WARNING as soon as OptTemp is complete (state 1110 is consistent). Then require TABLE (CreateStmt, CreateAsStmt, or ExecuteStmt's CREATE TABLE ... AS EXECUTE: state 714 holds rules 1633/1634), SEQUENCE, VIEW or RECURSIVE VIEW; anything else is the error token. (3) Otherwise OptTemp is empty: dispatch on tok. VIEW or RECURSIVE gives ViewStmt; MATERIALIZED gives CreateMatViewStmt with empty OptNoLog; RULE, PUBLICATION, SUBSCRIPTION, DATABASE etc. go to their own statements. The OR REPLACE branch is correct as written (state 1119). In a CREATE SCHEMA element (state 3116), UNLOGGED is always OptTemp (state 1897 is consistent), so MATERIALIZED is the error token there; see the missing decision point.


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: ViewStmt

**line**: 11526

**problem**:

ViewStmt is also a schema_stmt (1637-1643). Inside CREATE SCHEMA, the CREATE dispatch is a different LALR state (3116). It holds only CreateStmt, IndexStmt, CreateSeqStmt, CreateTrigStmt and ViewStmt items, with $default = reduce OptTemp. UNLOGGED there is always OptTemp (state 1897, consistent). State 3953 (after OptTemp) has no CreateAsStmt or ExecuteStmt items, so TABLE leads only to CreateStmt. After CREATE OR REPLACE (shared state 1119), opt_or_replace leads to state 3954, which accepts only TRIGGER or CONSTRAINT. The spec gives only the top-level dispatch; its notes merely say that all four ViewStmt forms are accepted inside CREATE SCHEMA.

**procedure**:

In schema-element context, after CREATE: UNIQUE or INDEX gives IndexStmt; TRIGGER or CONSTRAINT gives CreateTrigStmt. OR requires REPLACE; then TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED, VIEW or RECURSIVE gives ViewStmt, TRIGGER or CONSTRAINT gives CreateTrigStmt, and anything else (RULE, FUNCTION, AGGREGATE, ...) is the error token. Otherwise parse OptTemp (may be empty; the GLOBAL warning fires as usual). Then TABLE gives CreateStmt only (so 'CREATE TABLE t AS ...' fails at AS), SEQUENCE gives CreateSeqStmt, and VIEW or RECURSIVE gives ViewStmt. Any other token (MATERIALIZED, RULE, PUBLICATION, DATABASE, ...) is a syntax error at that token. Examples: 'CREATE SCHEMA s CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1' fails at MATERIALIZED; 'CREATE SCHEMA s CREATE OR REPLACE RULE r AS ON INSERT TO t DO NOTHING' fails at RULE.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1

**expect**: accept

**reason**:

State 712 reduces UNLOGGED to OptNoLog before MATERIALIZED. The spec's CREATE dispatch parses OptTemp first and would reject at MATERIALIZED.

#### extraTests [2]

**sql**: CREATE SCHEMA s CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1

**expect**: reject

**reason**:

In a schema element (state 3116, then 1897), UNLOGGED is always OptTemp, and CreateMatViewStmt is not a schema_stmt: syntax error at or near "MATERIALIZED", 42601, position 33.

#### extraTests [3]

**sql**: CREATE PUBLICATION p FOR t WITH (publish = 'insert') 'x

**expect**: reject

**reason**:

States 3914 (definition), 3112 (opt_definition) and 3948 are consistent. The statement reduces and preprocess_pubobj_list fires before the unterminated literal is lexed: invalid publication object list, DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.', 42601, position 26.

#### extraTests [4]

**sql**: CREATE PUBLICATION p FOR t 'x

**expect**: reject

**reason**:

Counterpart to the previous test. State 2942 must fetch a lookahead before any reduction, so the lexer error wins: unterminated quoted string at or near "'x", 42601, position 28. preprocess_pubobj_list never runs.

#### extraTests [5]

**sql**: CREATE PUBLICATION p FOR TABLE t WITH ordinality

**expect**: reject

**reason**:

The token filter turns this WITH into WITH_LA, and opt_definition accepts only plain WITH (state 3110 shifts only WITH and ','). Default reductions complete the statement and the preprocess check passes, then: syntax error at or near "WITH", position 34.

#### extraTests [6]

**sql**: ALTER PUBLICATION p ADD TABLES IN SCHEMA s, ONLY t

**expect**: reject

**reason**:

The ONLY continuation inherits TABLES_IN_SCHEMA and has pubtable set, so preprocess_pubobj_list raises 'invalid schema name', 42601. Its location is 0 because extended_relation_expr objects never set it, so the cursor is at position 1.

#### extraTests [7]

**sql**: CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, t (a) WHERE (a > 0)

**expect**: reject

**reason**: The WHERE check comes before the column-list check: WHERE clause not allowed for schema, 42601, position 47 (@1 of t).

#### extraTests [8]

**sql**: CREATE PUBLICATION p FOR TABLE x, s.* WHERE (true)

**expect**: reject

**reason**:

'.*' is an indirection_el (A_Star). check_qualified_name runs when rule 10868 reduces, and that happens without a lookahead after the WHERE clause's ')' (states 5737 and 5066): syntax error at or near ")", 42601, position 50.

#### extraTests [9]

**sql**: CREATE RULE r AS ON INSERT TO t DO INSTEAD ((SELECT 1); NOTIFY x)

**expect**: accept

**reason**:

The first item is a select_with_parens followed by ';'. State 6425 reduces SelectStmt on ';', so this is a two-item RuleActionMulti, not a parenthesized select. It exercises branch (d) of the RuleActionList procedure with ';'.

#### extraTests [10]

**sql**: CREATE VIEW v AS SELECT 1 FETCH FIRST 1 ROW WITH CHECK OPTION

**expect**: reject

**reason**:

After ROW, only ONLY or WITH TIES can follow (limit_clause), so the select parser consumes the plain WITH: syntax error at or near "CHECK", 42601, position 50. This contradicts the spec's claim that only IS [NOT] JSON steals a plain WITH.


### otherCorrections (8)

- CST inconsistency. TransactionStmtLegacy's proposedSyntax maps END to 'CommitStatementSyntax (END keyword variant)', and TransactionStmt's class list has no Abort or End classes. The CST note, however, requires distinct classes for BEGIN vs START, END vs COMMIT and ABORT vs ROLLBACK. Pick one model.
- actionChecks 10800, 'invalid schema name': the position text mentions subscripted names, but such names never reach this check. A continuation with [..] or '.*' already fails with 'syntax error' from check_qualified_name when rule 10868 reduces. 'invalid schema name' is reachable only from ColId plus 1 or 2 plain attribute names (3 or more fail earlier with 'improper qualified name') and from the ONLY / 'rel *' forms (position 1).
- The notes list the checks that 'fire without fetching a lookahead', but the list is incomplete. When CREATE PUBLICATION ends with WITH (...), states 3914 (definition), 3112 (opt_definition) and 3948/3949 (CreatePublicationStmt) are all consistent. preprocess_pubobj_list / preprocess_pub_all_objtype_list therefore run before the next token is lexed, so even a trailing lexer error loses. Without the WITH clause, state 2942/3110 fetches the lookahead first, so the lexer error wins.
- opt_check_option decision: the claim that 'the select parser never consumes plain WITH, except after IS [NOT] JSON' is wrong. FETCH FIRST|NEXT [n] ROW|ROWS WITH TIES (limit_clause, 13562) also consumes a plain WITH, because only ONLY or WITH can follow ROW/ROWS.
- PublicationObjSpec 10841 procedure: the '*' branch stops after consuming '*'. But extended_relation_expr opt_column_list OptWhereClause (10879) still allows a column list and a WHERE clause there, e.g. 'FOR TABLE x, s.t * (a) WHERE (a > 0)'.
- ViewStmt dispatch problem text: OptTemp is also used by ExecuteStmt's 'CREATE OptTemp TABLE create_as_target AS EXECUTE' (12397/12415; state 714 contains rules 1633/1634). TABLE after OptTemp can therefore lead to CreateStmt, CreateAsStmt or ExecuteStmt.
- AlterOwnerStmt CST: the LARGE OBJECT designator is NumericOnly, which can be signed ('+' or '-' followed by FCONST or ICONST). The proposed NumericLiteral designator needs an optional sign token.
- CreatePublicationStmt, CreateSubscriptionStmt and AlterSubscriptionStmt use opt_definition, which takes only a plain WITH. WITH_LA (WITH before TIME or ORDINALITY) ends the statement instead: preprocess checks run, then the error lands on WITH. CreatedbStmt's opt_with does accept WITH_LA. The procedures should state this explicitly.

### verdict

Highly reliable: I checked every cited LALR state number, default reduction, precedence resolution and line number, plus all 30 test expectations, against a bison 3.8.2 --report of REL_19 gram.y, and all hold (no server was built because this session ran in read-only plan mode); the one real defect is the CREATE dispatch, which wrongly rejects CREATE UNLOGGED MATERIALIZED VIEW, and the rest are minor omissions or inconsistencies.
