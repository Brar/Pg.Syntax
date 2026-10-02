# gram19-rd-spec / verify 3: hash_partbound_elem…

> Verbatim rendering of agent `a598f151316b1406c` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`18-verify-3-hash-partbound-elem.json`](18-verify-3-hash-partbound-elem.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (2)

#### refutedDecisionPoints [1]

**nonterminal**: OptTemp (CREATE dispatch)

**counterexample**:

CREATE OR REPLACE TEMP TABLE t (a int)   (also: CREATE OR REPLACE TEMP SEQUENCE s; CREATE OR REPLACE UNLOGGED MATERIALIZED VIEW v AS SELECT 1)

**why**:

Only ViewStmt has the form CREATE OR REPLACE OptTemp (11540, 11573). After CREATE OR REPLACE <OptTemp>, the only viable tokens are VIEW and RECURSIVE (checked against the LALR viable set). Bison reports: syntax error at or near "TABLE" @24, at "SEQUENCE", and at "MATERIALIZED" @28. The procedure says 'After CREATE [OR REPLACE] ... dispatch on TABLE|SEQUENCE|VIEW|RECURSIVE', so it accepts TABLE and SEQUENCE after OR REPLACE TEMP. It also treats UNLOGGED+MATERIALIZED as OptNoLog regardless of OR REPLACE.

**fixedProcedure**:

Record whether OR REPLACE was consumed. Without OR REPLACE, keep the spec's procedure: TEMP|TEMPORARY, LOCAL/GLOBAL + TEMP|TEMPORARY (WARNING right after it for GLOBAL), or UNLOGGED (OptNoLog if peek==MATERIALIZED); then TABLE|SEQUENCE|VIEW|RECURSIVE, else error at that token. With OR REPLACE, a non-empty OptTemp (TEMP, TEMPORARY, LOCAL/GLOBAL TEMP[ORARY] with the GLOBAL warning, or UNLOGGED, never OptNoLog) must be followed by VIEW or RECURSIVE. Any other token (TABLE, SEQUENCE, MATERIALIZED, FUNCTION, ...) is a syntax error at that token. With an empty OptTemp, the normal CREATE OR REPLACE dispatch applies.

#### refutedDecisionPoints [2]

**nonterminal**: ColConstraintElem DEFAULT b_expr

**counterexample**:

CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT)  and  CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3)  -> both ACCEPTED by Bison

**why**:

The procedure lists 'IS [NOT] DISTINCT FROM / IS [NOT] DOCUMENT (%nonassoc IS)'. b_expr IS [NOT] DOCUMENT_P is postfix. Its final state is consistent, so Bison reduces it without consulting the lookahead. A following IS, '=' or other operator is then shifted onto a fresh b_expr, and no nonassoc conflict ever arises. The explicit nonassoc error occurs only in the state 'b_expr IS [NOT] DISTINCT FROM b_expr .' with lookahead IS: 'DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT' errors at the 2nd IS (@52), and 'DEFAULT 1 IS DOCUMENT IS DISTINCT FROM 2 IS DOCUMENT' errors at the 3rd IS. Two implementations get this wrong: a climbing loop that treats every IS form as one non-associative level, and one that keeps the 'previous operator was =' flag across a postfix IS DOCUMENT. Both reject the accepted inputs.

**fixedProcedure**:

In the b_expr climbing loop, IS [NOT] DOCUMENT is a postfix operator at IS precedence. It wraps the current left operand and clears any pending non-associativity state, and the loop then continues with any operator of sufficient precedence (IS, comparisons, + - * / % ^, Op/qual_Op, TYPECAST). Raise non-associativity errors only in two cases. (a) The right operand of an infix comparison (< > = <= >= <>/!=) is complete and the next token is another comparison: error at that token. (b) The right operand of an infix IS [NOT] DISTINCT FROM is complete and the next token is IS: error at IS. After IS [NOT], only DISTINCT or DOCUMENT is legal (error at the token otherwise). Higher-precedence operators after IS DISTINCT FROM's right operand bind into it: 'DEFAULT 1 IS DISTINCT FROM 2 = 3' is accepted.


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: CreateStmt / CreateAsStmt / ExecuteStmt-CTAS inside EXPLAIN (ExplainableStmt, 12339)

**line**: 3692

**problem**:

ExplainableStmt admits CreateAsStmt and ExecuteStmt but not CreateStmt. After EXPLAIN [options] CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name, the viable set is only '(' '.' '[' AS ON USING WITH WITHOUT TABLESPACE (no OF, no PARTITION). After '(' only a ColId is viable (IDENT, unreserved or col_name keyword). The spec's three-way '(' decision (DP 'OptTableElementList vs create_as_target') and its note 'exists only at top level' therefore give wrong error tokens in this context.

**procedure**:

Pass a context flag (stmt | schema_stmt | explain) into the shared CREATE [OptTemp] TABLE parser. In the explain context, after the name: '(' -> CTAS column list only. The first token must be a ColId: ')', LIKE, CONSTRAINT, CHECK, UNIQUE, PRIMARY, FOREIGN, NOT or any non-ColId is an error at that token. After each ColId only ',' (then another ColId) or ')' is legal. A type name, USING, or '(' after EXCLUDE is an error at that token. Then the create_as_target tail, AS, and SelectStmt or EXECUTE. OF, PARTITION or any other token after the name is an error at that token. Examples: 'EXPLAIN CREATE TABLE t (a int) AS SELECT 1' -> error at "int"; 'EXPLAIN CREATE TABLE t () AS SELECT 1' -> error at ")"; 'EXPLAIN CREATE TABLE t (LIKE x)' -> error at "LIKE"; 'EXPLAIN CREATE TABLE t OF typ' -> error at "OF"; 'EXPLAIN CREATE TABLE t (exclude USING gist (a WITH =)) AS SELECT 1' -> error at "USING"; 'EXPLAIN CREATE TABLE IF NOT EXISTS t (a, b) AS SELECT 1, 2' -> accepted.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: EXPLAIN CREATE TABLE t (a int) AS SELECT 1

**expect**: reject

**reason**:

ExplainableStmt has CreateAsStmt but not CreateStmt, so after '(' only the CTAS column list is viable: syntax error at or near "int" (@27).

#### extraTests [2]

**sql**: CREATE OR REPLACE TEMP TABLE t (a int)

**expect**: reject

**reason**: Only ViewStmt has OR REPLACE OptTemp, and the viable tokens are VIEW|RECURSIVE: syntax error at or near "TABLE" (@24).

#### extraTests [3]

**sql**: CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT)

**expect**: accept

**reason**: Postfix b_expr IS DOCUMENT is reduced in a consistent state, and the next IS is shifted with no nonassoc conflict.

#### extraTests [4]

**sql**: CREATE TABLE t (a int DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT)

**expect**: reject

**reason**: Infix IS DISTINCT FROM is %nonassoc IS, so the following IS is an explicit error: syntax error at or near "IS" (@52).

#### extraTests [5]

**sql**: CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3)

**expect**: accept

**reason**:

(1 = 2) IS DOCUMENT is a fresh operand, so the second '=' is shifted without a nonassoc error. This catches climbing loops that keep the nonassoc flag across a postfix operator.

#### extraTests [6]

**sql**: COPY t TO STDOUT WHERE a = 1 AND

**expect**: reject

**reason**:

AND is shifted as an a_expr continuation, so CopyStmt is never reduced: syntax error at end of input, not 'WHERE clause not allowed with COPY TO'.

#### extraTests [7]

**sql**: CREATE TABLE t (format json)

**expect**: reject

**reason**:

base_yylex turns FORMAT before JSON into FORMAT_LA, which is not a ColId: syntax error at or near "format" (@17). 'CREATE TABLE t (format jsonb)' is accepted.

#### extraTests [8]

**sql**: ALTER TYPE a.b.c.d ADD ATTRIBUTE x int COLLATE "C" COLLATE "C"

**expect**: reject

**reason**:

On the 2nd COLLATE, opt_drop_behavior, alter_type_cmd and AlterCompositeTypeStmt are default-reduced: 42601 'improper qualified name (too many dotted names): a.b.c.d' at 'a' (@12), not a syntax error at the second COLLATE.

#### extraTests [9]

**sql**: CREATE TABLE t (a int, UNIQUE (a) NO INHERIT DEFERRABLE NOT DEFERRABLE)

**expect**: reject

**reason**:

The per-element ConstraintAttributeSpec check fires before processCASbits: 42601 'conflicting constraint properties' at NOT (@57), not 'UNIQUE constraints cannot be marked NO INHERIT'.

#### extraTests [10]

**sql**: CREATE TABLE t (LIKE s[1] INCLUDING ALL)

**expect**: reject

**reason**:

check_qualified_name's parser_yyerror reports at the lookahead read to reduce qualified_name: syntax error at or near "INCLUDING" (@27).


### otherCorrections (6)

- COPY WHERE error ordering is overstated in three places: precedenceUses for line 3458 ('Any other trailing junk lets CopyStmt reduce first, so its WHERE/PROGRAM errors win'), actionChecks 3477 ('Fires even if junk follows the WHERE expression'), and notes ('Only %nonassoc explicit-error tokens inside expressions pre-empt these checks'). Any token Bison shifts as a continuation of the WHERE a_expr pre-empts both CopyStmt checks once the expression then fails: AND, OR, IS, ISNULL/NOTNULL, NOT_LA, BETWEEN, IN, LIKE/ILIKE/SIMILAR, COLLATE, AT, operators, '::', '['. 'COPY t TO STDOUT WHERE a = 1 AND' -> syntax error at end of input; 'COPY t TO STDOUT WHERE a = 1 IS garbage' -> syntax error at "garbage"; 'COPY t TO PROGRAM STDOUT WHERE a = 1 AND' -> syntax error at end of input, with no PROGRAM error. The checks win only when the next token cannot continue a complete a_expr ('WHERE a = 1 garbage', 'WHERE a = 1 ORDER BY a', 'WHERE a').
- The note 'The CTAS-vs-CreateStmt decision after '(' exists only at top level (stmt)' is incomplete. There are three contexts: stmt allows both forms, schema_stmt allows CreateStmt only, and ExplainableStmt (EXPLAIN) allows only CreateAsStmt/ExecuteStmt. See the missing decision point.
- The filtered-token note says 'NOT_LA, NULLS_LA, WITH_LA and WITHOUT_LA are not ColId, ColLabel or NonReservedWord' but omits FORMAT_LA, and DP 'TableElement / TypedTableElement' mentions only NOT_LA. The realistic failures are unreserved column names followed by their lookahead partner. 'CREATE TABLE t (format json)', 'CREATE TABLE t (a int, format json)' and 'ALTER TYPE t ADD ATTRIBUTE format json' -> syntax error at "format". 'CREATE TABLE t (nulls first)' -> error at "nulls". 'CREATE TABLE t (a int, without time)' -> error at "without". These are fine: 'CREATE TABLE t (format) AS SELECT 1', 'CREATE TABLE t OF typ (format WITH OPTIONS NOT NULL)' and 'ALTER TYPE t ALTER ATTRIBUTE format TYPE json'. ColId, type_function_name and NonReservedWord tests must use the filtered kinds.
- precedenceUses for 4085 says 'AND, OR, NOT, IS NULL, IN, LIKE, BETWEEN, COLLATE and AT end the default'. IS does not end the default: b_expr shifts it, so 'DEFAULT 1 IS NULL' errors at NULL, as the spec's own test says. '%nonassoc IS' applies only to infix IS [NOT] DISTINCT FROM, not to postfix IS [NOT] DOCUMENT (see the refuted decision point). Also note that qual_Op includes OPERATOR(...), so 'DEFAULT 1 OPERATOR(pg_catalog.+) 2 NOT NULL' is accepted.
- ALTER TYPE dispatch: the 'DROP VALUE_P: enum DROP VALUE' branch is AlterEnumStmt (6685ff), and its action always raises 0A000 'dropping an enum value is not implemented' at @4 = DROP once the Sconst is parsed. 'ALTER TYPE t DROP VALUE 'x'' is therefore always rejected, unlike ADD VALUE. It is outside this chunk but shares this dispatch, so a cross-ref is worth adding.
- The cross-ref 'ExecuteStmt CTAS (12396)' should be 12397; line 12396 is the closing brace of the preceding alternative. All other line numbers checked out against REL_19 gram.y: nonterminals 3311-4455, action checks 3342/3471/3477/3506/3911/3932/3951/4123/4291-4479, notices 3835/3842, YYLLOC_DEFAULT 72, and every other cross-ref.

### verdict

The spec is highly reliable but needs a small set of fixes. All 49 nonterminals are present, every action check, SQLSTATE and position rule is correct, and all 30 tests plus every decision-point example match a Bison-table LALR(1) simulation of REL_19 gram.y (default reductions, YYLLOC_DEFAULT, base_yylex filter and the chunk's actions). The defects are: two over-broad procedures (OptTemp after OR REPLACE, and IS DOCUMENT non-associativity in DEFAULT b_expr), the missing EXPLAIN (CTAS-only) context, and a few imprecise notes (COPY WHERE error ordering, FORMAT_LA missing from the non-ColId filtered tokens, one cross-ref line number).
