# gram19-rd-spec / verify 8: DoStmt…

> Verbatim rendering of agent `a23b542d8b36a7993` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`23-verify-8-dostmt.json`](23-verify-8-dostmt.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (0)


### missingDecisionPoints (3)

#### missingDecisionPoints [1]

**nonterminal**: ALTER dispatcher, designator step for TABLE / INDEX / MATERIALIZED VIEW (AlterTableMoveAllStmt)

**line**: 2206

**problem**:

Step (4) lists every designator shape but leaves out the reserved ALL. After ALTER TABLE, ALTER INDEX and ALTER MATERIALIZED VIEW, ALL starts AlterTableMoveAllStmt (2206/2218, 2260/2272, 2344/2356). Without this, an RD dispatcher that follows the spec reports a syntax error at ALL on valid input.

**procedure**:

After the kind token(s) and before the IF EXISTS check, for TABLE, INDEX or MATERIALIZED VIEW only: if peek == ALL, consume it and require IN_P TABLESPACE name, then optionally OWNED BY role_list, then SET TABLESPACE name and opt_nowait. LALR states 1032, 989 and 1625 shift only IN_P after ALL. ALL is reserved, so it never starts a qualified_name or relation_expr and one token decides. After IF EXISTS, and after VIEW, SEQUENCE or FOREIGN TABLE, ALL is a syntax error at ALL.

#### missingDecisionPoints [2]

**nonterminal**: ALTER dispatcher, SEQUENCE suffix NO (AlterSeqStmt SeqOptElem vs AlterTableStmt alter_table_cmd)

**line**: 5052

**problem**:

After ALTER SEQUENCE [IF EXISTS] qualified_name, NO is in both suffix sets the spec unions: NO CYCLE|MAXVALUE|MINVALUE (SeqOptList) and NO INHERIT|FORCE (alter_table_cmds). The spec specifies the 2-token NO split only for INDEX and MATVIEW.

**procedure**:

On NO: peek2 INHERIT or FORCE leads to alter_table_cmds (a comma-separated list). peek2 CYCLE, MAXVALUE or MINVALUE leads to SeqOptList (no commas). Any other peek2 is a syntax error at peek2: LALR state 1670 has no default reduction, so the error is never at NO. The first suffix element fixes the statement, so 'ALTER SEQUENCE s NO CYCLE, OWNER TO r' is an error at ','.

#### missingDecisionPoints [3]

**nonterminal**: ALTER dispatcher, DATABASE SET TABLESPACE (AlterDatabaseStmt 11713 vs AlterDatabaseSetStmt 11732)

**line**: 11713

**problem**:

This has the same LL(3) shape as the FUNCTION SET SCHEMA case. TABLESPACE is unreserved, so after SET it is either AlterDatabaseStmt's keyword or a generic_set var_name. The spec's DATABASE suffix list only says 'SET'.

**procedure**:

On SET with peek2 == TABLESPACE: if peek3 is a ColId (IDENT, unreserved or col_name keyword), this is AlterDatabaseStmt: SET TABLESPACE name, and the statement ends after the name. If peek3 is TO, '=', FROM or '.', this is SetResetClause (generic_set or var_name FROM CURRENT). Anything else is a syntax error at peek3, including SCONST: there is no 'TABLESPACE Sconst', unlike 'SCHEMA Sconst'. LALR state 2783 default-reduces TABLESPACE to unreserved_keyword. Without TABLESPACE, SET is SetResetClause.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: ALTER GROUP "public"

**expect**: reject

**reason**:

RoleSpec compares the identifier value, not the token text, so a quoted "public" is still ROLESPEC_PUBLIC. State 984 default-reduces RoleId at EOF: 42939 'role name "public" is reserved', position 13. 'ALTER GROUP "PUBLIC"' does not raise this error.

#### extraTests [2]

**sql**: ALTER ROLE public RENAME TO x

**expect**: reject

**reason**:

State 1020 reduces RoleId only on lookahead RENAME, so the check fires here even though 'ALTER ROLE public' alone is accepted: 42939 'role name "public" is reserved', position 12.

#### extraTests [3]

**sql**: ALTER GROUP public ADD USER u

**expect**: accept

**reason**:

State 984 shifts ADD_P, so RoleId is never reduced on the AlterGroupStmt path. An RD parser that applies the RoleId check eagerly would wrongly reject this.

#### extraTests [4]

**sql**: ALTER ROLE r RENAME TO none

**expect**: reject

**reason**:

The RoleSpec action rejects 'none' (a col_name keyword) as soon as it is reduced, in consistent states before any further token is read: 42939 'role name "none" is reserved', position 24.

#### extraTests [5]

**sql**: ALTER FUNCTION f(int) IMMUTABLE SET SCHEMA x

**expect**: reject

**reason**:

'SET SCHEMA <ColId>' is AlterObjectSchemaStmt only as the first suffix after the designator. Inside alterfunc_opt_list, SET leads only to set_rest_more, where SCHEMA needs SCONST, '.', TO, '=' or FROM: syntax error at or near "x", position 44.

#### extraTests [6]

**sql**: DO LANGUAGE format json

**expect**: reject

**reason**:

The filter turns FORMAT before JSON into FORMAT_LA, which is not a NonReservedWord: syntax error at or near "format", position 13. This catches an RD parser that classifies keywords by their text.

#### extraTests [7]

**sql**: ALTER TYPE a.b.c.d RENAME ATTRIBUTE x TO y CASCADE

**expect**: reject

**reason**:

opt_drop_behavior: CASCADE and state 5492 are consistent, so makeRangeVarFromAnyName runs without reading another token: 42601 'improper qualified name (too many dotted names): a.b.c.d', position 12.

#### extraTests [8]

**sql**: ALTER FUNCTION a[1] RENAME TO b

**expect**: reject

**reason**:

State 1591 default-reduces 'function_with_argtypes: ColId indirection' on RENAME. check_func_name then calls parser_yyerror at the lookahead, even though RENAME would be valid there: syntax error at or near "RENAME", position 21.

#### extraTests [9]

**sql**: ALTER INDEX IF EXISTS i ATTACH PARTITION p

**expect**: reject

**reason**:

index_partition_cmd exists only without IF EXISTS (2250), while ALTER TABLE IF EXISTS keeps partition_cmd (2196): syntax error at or near "ATTACH", position 25.

#### extraTests [10]

**sql**: CREATE CAST (int AS text) WITH FUNCTION char(int)

**expect**: reject

**reason**:

CHAR is a col_name keyword. It is a ColId but not a type_function_name, so it has no 'func_name func_args' form. State 977 default-reduces the bare ColId: syntax error at or near "(", position 45.


### otherCorrections (5)

- opt_column 'first' field: the follow set omits ICONST. alter_table_cmd 2564 is 'ALTER opt_column Iconst SET STATISTICS set_statistics_value', and LALR state 1597 reduces opt_column to empty on ICONST. IF_P is already a ColId, so the parenthetical should read 'follow: ColId or ICONST'.
- Notes, 'From other chunks, reached from here': the list of reachable cross-chunk action checks is incomplete. Missing: (a) oper_argtypes '(' Typename ')' gives 42601 'missing argument' with hint 'Use NONE to denote the missing argument of a unary operator.' at @3 (the ')'), for example 'ALTER OPERATOR + (int4) SET SCHEMA s' at position 23. (b) aggr_arg 'aggregates cannot have output arguments' (0A000, @1) and makeOrderedSetArgs (0A000), reachable via ALTER AGGREGATE. (c) Typename opt_float 'precision for type float must be at least 1 bit' / 'less than 54 bits' (22023, @2), reachable via CREATE/DROP CAST and CREATE/DROP TRANSFORM. (d) The RoleSpec 'none' check (42939), which appears in a decision point but not in this list.
- RoleSpec special names are underspecified: 'public' and 'none' are detected by strcmp on the normalized identifier value (downcased if unquoted, dequoted if quoted), not on the source text. "public" and "none" in quotes trigger the checks; "PUBLIC" in quotes does not.
- Wording only, behaviour unchanged: state 2845 default-reduces SCHEMA to unreserved_keyword (rule 2772), not directly to var_name. State 998 default-reduces CLASS to unreserved_keyword (rule 2553), which then becomes ColId.
- Note 1 says 514 states; the REL_19_STABLE automaton (4a80214270a, bison 3.8.2) has 513 states that contain items of rules 1262-1384. This is trivial. No state in either count has a precedence-resolved conflict, which is correct.

### verdict

The spec is highly reliable. All 20 nonterminals, line numbers and keyword facts match REL_19_STABLE. I rebuilt the LALR automaton (bison 3.8.2, report to stdout only) and every cited state and every decision procedure agrees with it, and all 30 tests have the correct outcome, message and position. The remaining gaps are minor: three LL(2)/LL(3) suffix decisions in the shared ALTER dispatcher that belong to statements from other chunks, an incomplete follow set for opt_column, and an incomplete list of cross-chunk action checks reachable from this chunk.
