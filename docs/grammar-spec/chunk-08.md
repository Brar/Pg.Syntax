# Grammar spec, chunk 08: `DoStmt` … `AlterObjectSchemaStmt`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 8](../planning/workflows/gram19-rd-spec/agents/08-spec-8-dostmt.md) and its adversarial review [verify 8](../planning/workflows/gram19-rd-spec/agents/23-verify-8-dostmt.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-08-nn`, `PREC-08-nn`, `CHK-08-nn`, `T-08-nnn`, `N-08-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **20 nonterminals** (gram.y lines 9284–10197), 21 decision procedures, 0 precedence entries, 1 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `DoStmt`

gram.y 9284 · role: statement

- **Summary:** Anonymous code block: DO followed by one or more items (code string or LANGUAGE name), in any order; builds a DefElem list.
- **Node mapping:** DoStatementSyntax
- **FIRST:** DO

### `dostmt_opt_list`

gram.y 9293 · role: list

- **Summary:** Non-empty, separator-less, left-recursive list of dostmt_opt_item. It ends at the first token that is neither SCONST nor LANGUAGE.
- **Node mapping:** SyntaxList\<DoOptionSyntax>
- **FIRST:** SCONST | LANGUAGE

### `dostmt_opt_item`

gram.y 9298 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26). For function and DO options the plan's M6 fixes the shape: an ordered option list that keeps duplicates, with the LANGUAGE name and the AS strings kept as raw tokens.*

- **Summary:** Either a string constant (code, DefElem 'as') or LANGUAGE followed by NonReservedWord_or_Sconst (DefElem 'language').
- **Node mapping:** DoOptionSyntax (closed: DoCodeOptionSyntax{String} | DoLanguageOptionSyntax{LanguageKeyword, NameOrString token})
- **FIRST:** SCONST | LANGUAGE

### `CreateCastStmt`

gram.y 9315 · role: statement

- **Summary:** CREATE CAST (Typename AS Typename), then WITH FUNCTION function_with_argtypes, WITHOUT FUNCTION or WITH INOUT, then optional cast_context.
- **Node mapping:** CreateCastStatementSyntax + closed CastMethodSyntax (CastWithFunctionSyntax | CastWithoutFunctionSyntax | CastWithInOutSyntax)
- **FIRST:** CREATE (then CAST)

### `cast_context`

gram.y 9353 · role: clause

- **Summary:** Optional AS IMPLICIT or AS ASSIGNMENT. Empty means an explicit-only cast.
- **Node mapping:** CastContextClauseSyntax {AsKeyword, ContextKeyword} (optional)
- **FIRST:** AS | empty (follow: ';' / EOF)

### `DropCastStmt`

gram.y 9359 · role: statement

- **Summary:** DROP CAST [IF EXISTS] (Typename AS Typename) [CASCADE|RESTRICT].
- **Node mapping:** DropCastStatementSyntax
- **FIRST:** DROP (then CAST)

### `opt_if_exists`

gram.y 9372 · role: option

- **Summary:** Optional IF EXISTS. Used only by DropCastStmt and DropTransformStmt.
- **Node mapping:** IfExistsClauseSyntax (optional; same node as the inline IF_P EXISTS used elsewhere)
- **FIRST:** IF_P | empty (follow: '(' or FOR)

### `CreateTransformStmt`

gram.y 9383 · role: statement

- **Summary:** CREATE [OR REPLACE] TRANSFORM FOR Typename LANGUAGE name ( transform_element_list ).
- **Node mapping:** CreateTransformStatementSyntax (optional OrReplaceClauseSyntax)
- **FIRST:** CREATE (then OR REPLACE | TRANSFORM)

### `transform_element_list`

gram.y 9396 · role: list

- **Summary:** One or two elements of the form FROM|TO SQL WITH FUNCTION f. Two elements are comma-separated and must have opposite directions, in either order.
- **Node mapping:** SeparatedSyntaxList\<TransformElementSyntax> (1-2 items; TransformElementSyntax{Direction, SQL, WITH, FUNCTION, FunctionWithArgTypesSyntax})
- **FIRST:** FROM | TO

### `DropTransformStmt`

gram.y 9415 · role: statement

- **Summary:** DROP TRANSFORM [IF EXISTS] FOR Typename LANGUAGE name [CASCADE|RESTRICT].
- **Node mapping:** DropTransformStatementSyntax
- **FIRST:** DROP (then TRANSFORM)

### `ReindexStmt`

gram.y 9436 · role: statement

- **Summary:** REINDEX [(options)], then INDEX|TABLE [CONCURRENTLY] qualified_name, or SCHEMA [CONCURRENTLY] name, or SYSTEM|DATABASE [CONCURRENTLY] [name].
- **Node mapping:** ReindexStatementSyntax
- **FIRST:** REINDEX

### `reindex_target_relation`

gram.y 9477 · role: option

- **Summary:** Keyword INDEX or TABLE selecting a relation-level REINDEX.
- **Node mapping:** token (inline in ReindexStatementSyntax.TargetKeyword)
- **FIRST:** INDEX | TABLE

### `reindex_target_all`

gram.y 9481 · role: option

- **Summary:** Keyword SYSTEM or DATABASE selecting a database-wide REINDEX with an optional name.
- **Node mapping:** token (inline in ReindexStatementSyntax.TargetKeyword)
- **FIRST:** SYSTEM_P | DATABASE

### `AlterTblSpcStmt`

gram.y 9492 · role: statement

- **Summary:** ALTER TABLESPACE name SET (reloptions) or RESET (reloptions).
- **Node mapping:** AlterTablespaceOptionsStatementSyntax
- **FIRST:** ALTER (then TABLESPACE)

### `RenameStmt`

gram.y 9521 · role: statement

- **Summary:** 55 alternatives: ALTER \<kind> [IF EXISTS] \<designator> RENAME [COLUMN|CONSTRAINT|ATTRIBUTE old] TO new. Only the ATTRIBUTE form allows CASCADE/RESTRICT.
- **Node mapping:** RenameStatementSyntax (ObjectKind tokens, IfExistsClauseSyntax?, closed ObjectDesignatorSyntax union, RenameSubjectSyntax?, TO, NewName, drop-behavior token?)
- **FIRST:** ALTER (then AGGREGATE COLLATION CONVERSION_P DATABASE DOMAIN_P EVENT FOREIGN FUNCTION GROUP_P INDEX LANGUAGE MATERIALIZED OPERATOR POLICY PROCEDURAL PROCEDURE PUBLICATION ROLE ROUTINE RULE SCHEMA SEQUENCE SERVER STATISTICS SUBSCRIPTION TABLE TABLESPACE TEXT_P TRIGGER TYPE_P USER VIEW)

### `opt_column`

gram.y 10109 · role: option

*Corrected by review item R-08-OC-1.*

- **Summary:** Optional noise keyword COLUMN. Used by RenameStmt column renames and by alter_table_cmd ALTER/DROP [COLUMN].
- **Node mapping:** token (optional COLUMN keyword)
- **FIRST:** COLUMN | empty (follow: ColId or ICONST; alter_table_cmd 2564 is 'ALTER opt_column Iconst SET STATISTICS set_statistics_value', and LALR state 1597 reduces opt_column to empty on ICONST)

### `opt_set_data`

gram.y 10113 · role: option

- **Summary:** Optional SET DATA before TYPE in ALTER [COLUMN] col / ALTER ATTRIBUTE type changes (alter_table_cmd 2692, alter_type_cmd 3388).
- **Node mapping:** inline in AlterColumnTypeCommandSyntax / AlterAttributeTypeCommandSyntax (optional SET + DATA tokens)
- **FIRST:** SET | empty (follow: TYPE_P)

### `AlterObjectDependsStmt`

gram.y 10123 · role: statement

- **Summary:** ALTER FUNCTION|PROCEDURE|ROUTINE f, TRIGGER t ON rel, MATERIALIZED VIEW mv or INDEX i, then [NO] DEPENDS ON EXTENSION name.
- **Node mapping:** AlterObjectDependsStatementSyntax
- **FIRST:** ALTER (then FUNCTION PROCEDURE ROUTINE TRIGGER MATERIALIZED INDEX)

### `opt_no`

gram.y 10187 · role: option

- **Summary:** Optional NO before DEPENDS ON EXTENSION, meaning remove the dependency. Used only by AlterObjectDependsStmt.
- **Node mapping:** token (optional NO keyword)
- **FIRST:** NO | empty (follow: DEPENDS)

### `AlterObjectSchemaStmt`

gram.y 10197 · role: statement

- **Summary:** 27 alternatives: ALTER \<kind> [IF EXISTS] \<designator> SET SCHEMA name.
- **Node mapping:** AlterObjectSchemaStatementSyntax
- **FIRST:** ALTER (then AGGREGATE COLLATION CONVERSION_P DOMAIN_P EXTENSION FOREIGN FUNCTION MATERIALIZED OPERATOR PROCEDURE ROUTINE SEQUENCE STATISTICS TABLE TEXT_P TYPE_P VIEW)

## Decision procedures

### DP-08-01 · DoStmt / dostmt_opt_list / dostmt_opt_item · gram.y 9284

- **Problem:** A left-recursive list with no separator and at least one item. Its end is visible only as a token that cannot start an item. A LANGUAGE item consumes exactly one following word or string.
- **Lookahead:** 1 token
- **Procedure:** After DO: if peek is not SCONST or LANGUAGE, raise a syntax error at peek (state 17 has no default reduction). Loop while peek is SCONST or LANGUAGE. SCONST gives a code item. LANGUAGE: consume it, then require exactly one NonReservedWord (IDENT, unreserved, col_name or type_func_name keyword) or SCONST, else error at that token. Leave the loop on any other token and return. The statement-list caller reports a token that is not ';' or EOF; Bison default-reduces DoStmt in state 730, so the error token is the same.
- **Examples:**
  - DO $$BEGIN END$$ LANGUAGE plpgsql
  - DO LANGUAGE 'plpgsql' 'code' 'more'  (accepted: 3 items)
  - DO LANGUAGE  (syntax error at end of input)

### DP-08-02 · CreateCastStmt · gram.y 9315

- **Problem:** Three alternatives share CREATE CAST ( Typename AS Typename ). The choice is made after ')': WITH FUNCTION, WITHOUT FUNCTION or WITH INOUT.
- **Lookahead:** 1 token (applied sequentially)
- **Procedure:** Parse the common prefix once. Typename cannot absorb AS (reserved). After ')': WITH -> consume, then FUNCTION -> function_with_argtypes, INOUT -> inout form, otherwise error at peek. WITHOUT -> consume, then require FUNCTION. Anything else -> error at peek (state 4578 shifts only WITH/WITHOUT). Compare filtered kinds. WITH_LA (WITH before TIME/ORDINALITY) and WITHOUT_LA (WITHOUT before TIME) are not acceptable here and must raise the error at that token, whose text is 'WITH'/'WITHOUT'. Then parse cast_context.
- **Examples:**
  - CREATE CAST (int AS text) WITH INOUT
  - CREATE CAST (int AS text) WITH ORDINALITY  (error at WITH: filtered to WITH_LA)
  - CREATE CAST (int AS text) WITHOUT INOUT  (error at INOUT)

### DP-08-03 · cast_context · gram.y 9353

- **Problem:** An empty alternative plus two alternatives sharing AS. It follows function_with_argtypes, whose bare-name forms must stop before AS.
- **Lookahead:** 1 token
- **Procedure:** If peek == AS: consume it, then require IMPLICIT_P or ASSIGNMENT, else error at that token. Otherwise the clause is absent, with no check here. function_with_argtypes rules: an IDENT or unreserved keyword followed by '(' is func_name func_args; followed by '.' or '[' it is ColId indirection (optionally followed by func_args); otherwise it is a bare ColId (LALR state 237 reduces IDENT->ColId on AS). A col_name keyword has no '(' form. A type_func_name keyword alone is the type_func_name_keyword alternative, or takes '(' args.
- **Examples:**
  - CREATE CAST (int4 AS text) WITH FUNCTION f AS IMPLICIT  (bare name, args unspecified)
  - CREATE CAST (int4 AS text) WITH FUNCTION f(int4) AS ASSIGNMENT
  - CREATE CAST (int AS text) WITHOUT FUNCTION AS EXPLICIT  (error at EXPLICIT)

### DP-08-04 · opt_if_exists (DropCastStmt, DropTransformStmt) · gram.y 9372

- **Problem:** An optional prefix with an empty alternative.
- **Lookahead:** 1 token
- **Procedure:** If peek == IF_P: consume IF, then require EXISTS, else error at that token. Otherwise the clause is absent (states 735/763 default-reduce it). No name can follow DROP CAST or DROP TRANSFORM, so IF never needs a second lookahead token here, unlike ALTER ... IF EXISTS. DROP CAST and DROP TRANSFORM are themselves picked by one token after DROP.
- **Examples:**
  - DROP CAST IF EXISTS (int AS text) CASCADE
  - DROP TRANSFORM FOR int LANGUAGE sql
  - DROP CAST IF (int AS text)  (error at '(')

### DP-08-05 · CreateTransformStmt (opt_or_replace) · gram.y 9383

- **Problem:** Shares CREATE [OR REPLACE] with the function, procedure, aggregate, trigger, rule, language and view statements. opt_or_replace has an empty alternative.
- **Lookahead:** 1 token after REPLACE
- **Procedure:** In the CREATE dispatcher, if peek == OR: consume OR, require REPLACE, then peek must be TRANSFORM, FUNCTION, PROCEDURE, AGGREGATE, TRIGGER, CONSTRAINT, RULE, TRUSTED, PROCEDURAL, LANGUAGE, TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED, RECURSIVE or VIEW (LALR states 1119 and 718). Any other token, e.g. CAST, is an error at that token. TRANSFORM continues with FOR Typename LANGUAGE name '(' transform_element_list ')'. Typename can never absorb LANGUAGE: state 3171 shifts only LANGUAGE.
- **Examples:**
  - CREATE OR REPLACE TRANSFORM FOR int LANGUAGE sql (FROM SQL WITH FUNCTION f(internal))
  - CREATE TRANSFORM FOR language LANGUAGE x (TO SQL WITH FUNCTION g(internal))  (type named 'language')
  - CREATE OR REPLACE CAST (int AS text) WITH INOUT  (error at CAST)

### DP-08-06 · transform_element_list · gram.y 9396

- **Problem:** Four alternatives. Each FROM/TO pair shares a 5-symbol prefix and differs only by an optional ', \<opposite element>' tail.
- **Lookahead:** 1 token
- **Procedure:** peek FROM -> dir = FROM; TO -> dir = TO; else error at peek. Consume dir, SQL_P, WITH (always plain WITH, because FUNCTION is not a filter trigger), FUNCTION and function_with_argtypes. If peek == ',': consume it, then require the opposite keyword (TO after FROM, FROM after TO), else error at that token; then parse SQL_P WITH FUNCTION function_with_argtypes. Return; the caller requires ')'. States 6352/6353 default-reduce the one-element form on any token other than ','.
- **Examples:**
  - (TO SQL WITH FUNCTION g(internal), FROM SQL WITH FUNCTION f(internal))  (accepted)
  - (FROM SQL WITH FUNCTION f(internal), FROM SQL WITH FUNCTION g(internal))  (error at 2nd FROM)
  - ()  (error at ')')

### DP-08-07 · ReindexStmt / reindex_target_relation / reindex_target_all · gram.y 9436

- **Problem:** Three alternatives share REINDEX opt_utility_option_list and are chosen by the target keyword. opt_concurrently and opt_single_name can be empty.
- **Lookahead:** 1 token
- **Procedure:** After REINDEX: '(' -> utility_option_list ')', otherwise the list is absent. Then the target: INDEX|TABLE -> [CONCURRENTLY] qualified_name (required). SCHEMA -> [CONCURRENTLY] name (ColId, required). SYSTEM_P|DATABASE -> [CONCURRENTLY], then a ColId only if peek is IDENT, an unreserved keyword or a col_name keyword; otherwise no name. Any other target token -> error at it. CONCURRENTLY is a type_func_name keyword and never a ColId, so one token decides. A second CONCURRENTLY ends the statement, and the caller reports it.
- **Examples:**
  - REINDEX (VERBOSE) SYSTEM
  - REINDEX DATABASE CONCURRENTLY mydb
  - REINDEX TABLE CONCURRENTLY  (error at end of input)

### DP-08-08 · AlterTblSpcStmt vs RenameStmt (10024) vs AlterOwnerStmt · gram.y 9492

- **Problem:** Shared prefix ALTER TABLESPACE name.
- **Lookahead:** 1 token
- **Procedure:** After name: SET|RESET -> reloptions ('(' required, else error at that token) -> AlterTblSpcStmt. RENAME -> TO name. OWNER -> TO RoleSpec. Anything else -> error at peek (state 1035 has no default reduction).
- **Examples:**
  - ALTER TABLESPACE ts SET (random_page_cost = 1.1)
  - ALTER TABLESPACE ts RENAME TO ts2
  - ALTER TABLESPACE ts SET SCHEMA s  (error at SCHEMA)

### DP-08-09 · RenameStmt / AlterObjectSchemaStmt / AlterObjectDependsStmt (ALTER dispatcher) · gram.y 9521

- **Problem:** The 55+27+6 alternatives, plus about 30 ALTER statements from other chunks, share ALTER \<kind> \<designator>. Bison defers the choice until the token(s) after the designator.
- **Lookahead:** 1-3 tokens (see the sub-decisions)
- **Procedure:** Left-factor the ALTER parser. (1) Consume ALTER. (2) Pick the kind by one token. Multi-token kinds: FOREIGN -> DATA_P WRAPPER|TABLE; MATERIALIZED -> VIEW; EVENT -> TRIGGER; TEXT_P -> SEARCH -> PARSER|DICTIONARY|TEMPLATE|CONFIGURATION; PROCEDURAL -> LANGUAGE. LANGUAGE is also accepted directly. Single-token kinds: AGGREGATE, COLLATION, CONVERSION_P, DATABASE, DOMAIN_P, EXTENSION, FUNCTION, GROUP_P, INDEX, OPERATOR, POLICY, PROCEDURE, PUBLICATION, ROLE, ROUTINE, RULE, SCHEMA, SEQUENCE, SERVER, STATISTICS, SUBSCRIPTION, TABLE, TABLESPACE, TRIGGER, TYPE_P, USER, VIEW; DEFAULT, LARGE_P and SYSTEM_P belong to other chunks. Any other token is an error at it; state 2 default-reduces opt_procedural, which gives the same token. (3) Parse the optional IF EXISTS (next decision point). (4) Parse the kind's designator exactly once: aggregate_with_argtypes, any_name, name, function_with_argtypes, operator_with_argtypes, qualified_name, relation_expr, RoleSpec, name ON qualified_name, or any_name USING name. (5) Switch on the suffix using the union of that kind's suffix sets (see notes). A token outside the set is a syntax error at that token. Build the statement node only after the suffix decides.
- **Examples:**
  - ALTER EXTENSION e RENAME TO f  (error at RENAME)
  - ALTER OPERATOR + (int4, int4) RENAME TO x  (error at RENAME)
  - ALTER AGGREGATE myagg RENAME TO x  (error at RENAME: aggr_args required)

### DP-08-10 · RenameStmt / AlterObjectSchemaStmt IF EXISTS alternatives · gram.y 9734

- **Problem:** IF_P is an unreserved keyword, so IF can start the designator (a ColId) or the IF EXISTS option. This applies to TABLE, SEQUENCE, VIEW, MATERIALIZED VIEW, INDEX, FOREIGN TABLE and POLICY, and to STATISTICS through AlterStatsStmt.
- **Lookahead:** 2 tokens (IF_P, EXISTS)
- **Procedure:** If peek == IF_P and peek2 == EXISTS: consume IF EXISTS, then the designator. Otherwise IF is the first ColId of the designator; LALR states 1033, 1014 and 1027 reduce IF to unreserved_keyword on every token except EXISTS. EXISTS is a col_name keyword, so it may itself be a name after IF EXISTS. After IF EXISTS, use the restricted suffix set: no [NO] DEPENDS (INDEX, MATVIEW), no ATTACH (INDEX), POLICY only RENAME, STATISTICS only SET STATISTICS.
- **Examples:**
  - ALTER TABLE if RENAME TO x  (table named 'if')
  - ALTER TABLE IF EXISTS RENAME TO x  (relation 'rename'; error at TO)
  - ALTER STATISTICS IF EXISTS s RENAME TO t  (error at RENAME)

### DP-08-11 · RenameStmt RENAME suffix / opt_column · gram.y 9855

- **Problem:** After RENAME, the next token can be TO (rename the object), CONSTRAINT (TABLE, DOMAIN), ATTRIBUTE (TYPE), VALUE_P (TYPE, AlterEnumStmt), or COLUMN or a bare ColId (column rename with opt_column empty) for TABLE, VIEW, MATVIEW and FOREIGN TABLE.
- **Lookahead:** 1 token after RENAME
- **Procedure:** Peek after RENAME: TO -> rename the object. CONSTRAINT, ATTRIBUTE and VALUE_P are accepted only for kinds that allow them. COLUMN -> consume, then require a ColId. A ColId start (IDENT, unreserved or col_name keyword) -> column rename with the COLUMN token absent, only for TABLE, VIEW, MATVIEW and FOREIGN TABLE; COLUMN, CONSTRAINT and TO are reserved, so these sets are disjoint. Otherwise error at peek. For INDEX, SEQUENCE and every other kind only TO is valid (states 1709, 1736, 2831, 1610, 1672, 1553, 1726).
- **Examples:**
  - ALTER TABLE t RENAME a TO b
  - ALTER TABLE t RENAME COLUMN TO x  (error at TO)
  - ALTER FOREIGN TABLE ft RENAME CONSTRAINT c TO d  (error at CONSTRAINT)

### DP-08-12 · AlterObjectSchemaStmt: SET SCHEMA vs other SET forms · gram.y 10197

- **Problem:** SET after the designator starts either SET SCHEMA or another statement's SET clause.
- **Lookahead:** 2 tokens (SET, next)
- **Procedure:** On SET, if peek2 == SCHEMA and the kind has a SET SCHEMA alternative -> SET SCHEMA name (a ColId); the statement ends after the name. Kinds with SET SCHEMA: AGGREGATE, COLLATION, CONVERSION, DOMAIN, EXTENSION, OPERATOR (operator, CLASS, FAMILY), STATISTICS, all TEXT SEARCH kinds, TYPE, and TABLE, SEQUENCE, VIEW, MATVIEW, FOREIGN TABLE including their IF EXISTS forms. Otherwise use the kind's other SET forms: DOMAIN SET DEFAULT|NOT; TYPE and OPERATOR SET '('; STATISTICS SET STATISTICS; table-like kinds SET TABLESPACE|'('|LOGGED|UNLOGGED|WITHOUT|ACCESS (alter_table_cmd). INDEX has no SET SCHEMA, so the error is at SCHEMA. FUNCTION-like kinds: see the next decision point (states 1554, 1633, 1689, 1710, 1727).
- **Examples:**
  - ALTER DOMAIN d SET SCHEMA s
  - ALTER TYPE t SET (STORAGE = plain)
  - ALTER INDEX i SET SCHEMA s  (error at SCHEMA)

### DP-08-13 · AlterObjectSchemaStmt FUNCTION/PROCEDURE/ROUTINE (10248/10288/10298) vs AlterFunctionStmt FunctionSetResetClause · gram.y 10248

*Corrected by review item R-08-OC-4.*

- **Problem:** SET SCHEMA x moves the function to schema x. SET SCHEMA 'x' is set_rest_more (search_path). SET schema TO|=|FROM CURRENT and SET schema.x ... are generic_set with var_name 'schema'.
- **Lookahead:** 3 tokens (SET, SCHEMA, next)
- **Procedure:** On SET with peek2 == SCHEMA: if peek3 is in the ColId set (IDENT, unreserved or col_name keyword) -> AlterObjectSchemaStmt, which allows no further options. Otherwise -> the alterfunc_opt_list path, where set_rest_more takes SCHEMA SCONST, or SCHEMA as var_name followed by '.', TO, '=' or FROM. Any other peek3 is an error at peek3 in both Bison (state 2845 default-reduces SCHEMA to unreserved_keyword (rule 2772), not directly to var_name) and the RD parser. Without SCHEMA, SET is always FunctionSetResetClause.
- **Examples:**
  - ALTER FUNCTION f(int) SET SCHEMA x
  - ALTER FUNCTION f(int) SET SCHEMA 'x' RESTRICT  (function option, accepted)
  - ALTER FUNCTION f(int) SET SCHEMA x RESTRICT  (error at RESTRICT)

### DP-08-14 · opt_no / AlterObjectDependsStmt · gram.y 10187

- **Problem:** opt_no has an empty alternative before DEPENDS. For INDEX and MATERIALIZED VIEW, NO also starts alter_table_cmd NO INHERIT and NO FORCE ROW LEVEL SECURITY.
- **Lookahead:** 2 tokens (NO, next)
- **Procedure:** FUNCTION, PROCEDURE, ROUTINE and TRIGGER .. ON: NO -> opt_no, then require DEPENDS; DEPENDS directly -> opt_no absent (states 975, 1571, 3020). INDEX and MATERIALIZED VIEW without IF EXISTS: NO with peek2 INHERIT or FORCE -> alter_table_cmd. Any other NO -> opt_no, then require DEPENDS; the error is at that token, because Bison state 1605 default-reduces opt_no. Then ON EXTENSION name. These forms do not exist for TABLE, VIEW, SEQUENCE, FOREIGN TABLE or any IF EXISTS form.
- **Examples:**
  - ALTER INDEX i NO DEPENDS ON EXTENSION e
  - ALTER MATERIALIZED VIEW mv NO INHERIT p  (alter_table_cmd; accepted by the grammar)
  - ALTER TRIGGER t ON r NO RENAME  (error at RENAME)

### DP-08-15 · RenameStmt GROUP/ROLE/USER (RoleId at 9601, 10004, 10014) · gram.y 9601

*Corrected by review item R-08-OC-3.*

- **Problem:** RoleSpec is reduced to RoleId, which raises reserved-name errors, only on some paths. After ALTER GROUP RoleSpec, Bison reduces RoleId by default.
- **Lookahead:** 1 token
- **Procedure:** ALTER GROUP: parse RoleSpec; its own action rejects 'none' immediately. If peek is ADD_P or DROP -> AlterGroupStmt, with no RoleId check. Otherwise apply the RoleId check first and only then require RENAME; state 984 reduces RoleId by default, even at EOF. The check raises 42939 at the role token: 'role name "public" is reserved' for public, or '%s cannot be used as a role name here' for CURRENT_USER, CURRENT_ROLE and SESSION_USER. 'public' and 'none' are detected by strcmp on the normalized identifier value (downcased if unquoted, dequoted if quoted), not on the source text: "public" and "none" in quotes trigger the checks; "PUBLIC" in quotes does not. ALTER ROLE/USER: apply the RoleId check only if peek == RENAME (states 1020/1042); otherwise this is AlterRoleStmt/AlterRoleSetStmt without the check. For the new name after RENAME TO, parse RoleSpec and apply the RoleId check immediately, before reading the next token (states 1113 and 3771 are consistent).
- **Examples:**
  - ALTER GROUP public  (role name "public" is reserved)
  - ALTER ROLE public  (accepted: AlterRoleStmt)
  - ALTER USER u RENAME TO current_user  (CURRENT_USER cannot be used as a role name here)

### DP-08-16 · RenameStmt ALTER USER (10014) vs AlterUserMappingStmt; ALTER ROLE/USER ALL · gram.y 10014

- **Problem:** MAPPING is unreserved: ALTER USER mapping ... names a role, while ALTER USER MAPPING FOR ... is a user mapping.
- **Lookahead:** 2 tokens (MAPPING, FOR)
- **Procedure:** After ALTER USER: if peek == MAPPING and peek2 == FOR -> AlterUserMappingStmt. Otherwise parse RoleSpec, with MAPPING as a NonReservedWord; state 1040 reduces MAPPING on every token except FOR. ALL is reserved and leads only to AlterRoleSetStmt, so RENAME after ALL is an error at RENAME.
- **Examples:**
  - ALTER USER mapping RENAME TO m2
  - ALTER USER MAPPING FOR u SERVER s OPTIONS (DROP a)
  - ALTER ROLE ALL RENAME TO x  (error at RENAME)

### DP-08-17 · RenameStmt / AlterObjectSchemaStmt: OPERATOR CLASS/FAMILY vs operator_with_argtypes · gram.y 9621

*Corrected by review item R-08-OC-4.*

- **Problem:** CLASS and FAMILY are unreserved, so class.+ is an operator qualified by a schema named class.
- **Lookahead:** 2 tokens (CLASS|FAMILY, next)
- **Procedure:** After ALTER OPERATOR: if peek is CLASS or FAMILY and peek2 == '.' -> operator_with_argtypes (any_operator: ColId '.' any_operator). If peek is CLASS or FAMILY otherwise -> any_name USING name, then RENAME, SET SCHEMA or OWNER, plus ADD|DROP for FAMILY. Anything else -> operator_with_argtypes, then SET (SCHEMA or '(') or OWNER; there is no RENAME. Errors match Bison: state 998 default-reduces CLASS to unreserved_keyword (rule 2553), which then becomes ColId; see also states 1010, 3741, 3742.
- **Examples:**
  - ALTER OPERATOR class.+ (int4, int4) SET SCHEMA s
  - ALTER OPERATOR FAMILY f USING btree RENAME TO g
  - ALTER OPERATOR CLASS USING btree RENAME TO x  (error at USING)

### DP-08-18 · opt_set_data (used by alter_table_cmd 2692 and alter_type_cmd 3388) · gram.y 10113

- **Problem:** opt_set_data has an empty alternative, and SET also starts other ALTER COLUMN subcommands.
- **Lookahead:** 2 tokens (SET, next)
- **Procedure:** In alter_table_cmd, after ALTER [COLUMN] ColId: TYPE_P -> opt_set_data absent. SET with peek2 == DATA_P -> SET DATA, then require TYPE_P. SET with any other peek2 -> SET DEFAULT, NOT NULL, EXPRESSION, STATISTICS, '(', STORAGE, COMPRESSION, GENERATED or a SeqOptElem (state 4424). In alter_type_cmd, after ALTER ATTRIBUTE ColId: TYPE_P -> absent. SET must be followed by DATA_P, else error at that token (state 4544), and then TYPE_P.
- **Examples:**
  - ALTER TABLE t ALTER COLUMN c SET DATA TYPE bigint
  - ALTER TABLE t ALTER c SET DEFAULT 1
  - ALTER TYPE comp ALTER ATTRIBUTE a SET TYPE int  (error at TYPE)

### DP-08-19 · ALTER dispatcher, designator step for TABLE / INDEX / MATERIALIZED VIEW (AlterTableMoveAllStmt) · gram.y 2206

*Source: added from review item R-08-MDP-1.*

- **Problem:** Step (4) lists every designator shape but leaves out the reserved ALL. After ALTER TABLE, ALTER INDEX and ALTER MATERIALIZED VIEW, ALL starts AlterTableMoveAllStmt (2206/2218, 2260/2272, 2344/2356). Without this, an RD dispatcher that follows the spec reports a syntax error at ALL on valid input.
- **Procedure:** After the kind token(s) and before the IF EXISTS check, for TABLE, INDEX or MATERIALIZED VIEW only: if peek == ALL, consume it and require IN_P TABLESPACE name, then optionally OWNED BY role_list, then SET TABLESPACE name and opt_nowait. LALR states 1032, 989 and 1625 shift only IN_P after ALL. ALL is reserved, so it never starts a qualified_name or relation_expr and one token decides. After IF EXISTS, and after VIEW, SEQUENCE or FOREIGN TABLE, ALL is a syntax error at ALL.

### DP-08-20 · ALTER dispatcher, SEQUENCE suffix NO (AlterSeqStmt SeqOptElem vs AlterTableStmt alter_table_cmd) · gram.y 5052

*Source: added from review item R-08-MDP-2.*

- **Problem:** After ALTER SEQUENCE [IF EXISTS] qualified_name, NO is in both suffix sets the spec unions: NO CYCLE|MAXVALUE|MINVALUE (SeqOptList) and NO INHERIT|FORCE (alter_table_cmds). The spec specifies the 2-token NO split only for INDEX and MATVIEW.
- **Procedure:** On NO: peek2 INHERIT or FORCE leads to alter_table_cmds (a comma-separated list). peek2 CYCLE, MAXVALUE or MINVALUE leads to SeqOptList (no commas). Any other peek2 is a syntax error at peek2: LALR state 1670 has no default reduction, so the error is never at NO. The first suffix element fixes the statement, so 'ALTER SEQUENCE s NO CYCLE, OWNER TO r' is an error at ','.

### DP-08-21 · ALTER dispatcher, DATABASE SET TABLESPACE (AlterDatabaseStmt 11713 vs AlterDatabaseSetStmt 11732) · gram.y 11713

*Source: added from review item R-08-MDP-3.*

- **Problem:** This has the same LL(3) shape as the FUNCTION SET SCHEMA case. TABLESPACE is unreserved, so after SET it is either AlterDatabaseStmt's keyword or a generic_set var_name. The spec's DATABASE suffix list only says 'SET'.
- **Procedure:** On SET with peek2 == TABLESPACE: if peek3 is a ColId (IDENT, unreserved or col_name keyword), this is AlterDatabaseStmt: SET TABLESPACE name, and the statement ends after the name. If peek3 is TO, '=', FROM or '.', this is SetResetClause (generic_set or var_name FROM CURRENT). Anything else is a syntax error at peek3, including SCONST: there is no 'TABLESPACE Sconst', unlike 'SCHEMA Sconst'. LALR state 2783 default-reduces TABLESPACE to unreserved_keyword. Without TABLESPACE, SET is SetResetClause.

## Precedence

None in this chunk.

## Action checks

### CHK-08-01 · RenameStmt (alternative ALTER TYPE_P any_name RENAME ATTRIBUTE name TO name opt_drop_behavior, 10094) · gram.y 10100

- **Message:** `improper qualified name (too many dotted names): %s   (%s = NameListToString(any_name): the components joined by '.', unquoted, as lexed, i.e. lowercased unless quoted)`
- **SQLSTATE:** `42601`
- **Position:** @3 = start of the first token of any_name (the type name)
- **Condition:** makeRangeVarFromAnyName($3, @3) when any_name has more than 3 components. The error is raised when RenameStmt is reduced: right after CASCADE/RESTRICT, or, without them, after the following token has been read and opt_drop_behavior default-reduced (states 5110/5492). It therefore takes precedence over any syntax error at that following token. ALTER TYPE a.b.c.d RENAME TO e does not run this check and is accepted.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-08-001** · accept · `DO 'a' 'b'`  
  Two SCONST tokens on one line are not concatenated (no newline), so this is two dostmt_opt_items. Duplicate items are only rejected at execution.
- **T-08-002** · reject · `DO LANGUAGE SELECT 'x'`  
  LANGUAGE needs NonReservedWord_or_Sconst and SELECT is reserved: 42601 syntax error at or near "SELECT", position 13.
- **T-08-003** · accept · `CREATE CAST (int4 AS text) WITH FUNCTION f AS IMPLICIT`  
  Bare ColId alternative of function_with_argtypes (IDENT reduces to ColId before AS); AS IMPLICIT is cast_context.
- **T-08-004** · accept · `CREATE CAST (int AS timestamp with time zone) WITH INOUT AS ASSIGNMENT`  
  WITH before TIME is WITH_LA inside Typename (opt_timezone); WITH before INOUT stays plain WITH.
- **T-08-005** · reject · `CREATE CAST (int AS text) WITH ORDINALITY`  
  The filter rewrites WITH to WITH_LA (next token ORDINALITY), and after ')' only WITH/WITHOUT are valid: syntax error at or near "WITH", position 27.
- **T-08-006** · reject · `CREATE CAST (int AS text) WITHOUT FUNCTION AS EXPLICIT`  
  In cast_context, AS must be followed by IMPLICIT or ASSIGNMENT, and EXPLICIT is a plain IDENT: syntax error at or near "EXPLICIT", position 47.
- **T-08-007** · reject · `CREATE OR REPLACE CAST (int AS text) WITH INOUT`  
  CreateCastStmt has no opt_or_replace: syntax error at or near "CAST", position 19.
- **T-08-008** · accept · `DROP CAST IF EXISTS (int AS text) CASCADE`  
  opt_if_exists followed by opt_drop_behavior.
- **T-08-009** · accept · `CREATE OR REPLACE TRANSFORM FOR int LANGUAGE plpgsql (TO SQL WITH FUNCTION g(internal), FROM SQL WITH FUNCTION f(internal))`  
  TO-first alternative (9400) with OR REPLACE.
- **T-08-010** · reject · `CREATE TRANSFORM FOR int LANGUAGE plpgsql (FROM SQL WITH FUNCTION f(internal), FROM SQL WITH FUNCTION g(internal))`  
  After 'FROM ... ,' only TO is valid: syntax error at or near "FROM" (the second FROM), position 80.
- **T-08-011** · accept · `REINDEX (VERBOSE) DATABASE CONCURRENTLY`  
  opt_single_name is empty after CONCURRENTLY, and the options list holds one bare option.
- **T-08-012** · reject · `REINDEX DATABASE CONCURRENTLY CONCURRENTLY`  
  CONCURRENTLY is a type_func_name keyword, not a ColId, so opt_single_name is empty and the statement ends: syntax error at or near "CONCURRENTLY", position 31.
- **T-08-013** · reject · `REINDEX TABLE CONCURRENTLY`  
  CONCURRENTLY is taken as opt_concurrently and the qualified_name is missing: syntax error at end of input, position 27.
- **T-08-014** · accept · `ALTER TABLE if RENAME TO x`  
  IF not followed by EXISTS is the unreserved keyword used as the table name.
- **T-08-015** · reject · `ALTER TABLE IF EXISTS RENAME TO x`  
  IF EXISTS is consumed and 'rename' becomes the relation name; TO cannot follow relation_expr: syntax error at or near "TO", position 30.
- **T-08-016** · reject · `ALTER TABLE t RENAME COLUMN TO x`  
  COLUMN is opt_column, so a ColId must follow, and TO is reserved: syntax error at or near "TO", position 29.
- **T-08-017** · reject · `ALTER FOREIGN TABLE ft RENAME CONSTRAINT c TO d`  
  FOREIGN TABLE only has RENAME TO and RENAME [COLUMN] col: syntax error at or near "CONSTRAINT", position 31.
- **T-08-018** · reject · `ALTER INDEX i SET SCHEMA s`  
  There is no AlterObjectSchemaStmt alternative for INDEX, and SET leads only to alter_table_cmd SET forms: syntax error at or near "SCHEMA", position 19.
- **T-08-019** · reject · `ALTER FUNCTION f(int) SET SCHEMA x RESTRICT`  
  SET SCHEMA followed by a ColId is AlterObjectSchemaStmt, which ends after the name: syntax error at or near "RESTRICT", position 36.
- **T-08-020** · accept · `ALTER FUNCTION f(int) SET SCHEMA 'x' RESTRICT`  
  SET SCHEMA followed by SCONST is set_rest_more inside AlterFunctionStmt, and RESTRICT is opt_restrict.
- **T-08-021** · reject · `ALTER AGGREGATE myagg RENAME TO x`  
  aggregate_with_argtypes requires aggr_args '(...)': syntax error at or near "RENAME", position 23.
- **T-08-022** · accept · `ALTER OPERATOR class.+ (int4, int4) SET SCHEMA s`  
  CLASS followed by '.' is a schema name in any_operator, not OPERATOR CLASS.
- **T-08-023** · reject · `ALTER MATERIALIZED VIEW IF EXISTS mv DEPENDS ON EXTENSION e`  
  AlterObjectDependsStmt has no IF EXISTS forms: syntax error at or near "DEPENDS", position 38.
- **T-08-024** · reject · `ALTER POLICY IF EXISTS p ON t USING (true)`  
  IF EXISTS exists only in the RENAME alternative (9652): syntax error at or near "USING", position 31.
- **T-08-025** · reject · `ALTER TYPE a.b.c.d RENAME ATTRIBUTE x TO y garbage`  
  The RenameStmt action makeRangeVarFromAnyName runs on reduction, after opt_drop_behavior is default-reduced on 'garbage': 42601 'improper qualified name (too many dotted names): a.b.c.d', position 12. The syntax error at 'garbage' is never reported.
- **T-08-026** · accept · `ALTER TYPE a.b.c.d RENAME TO e`  
  Plain RENAME TO keeps any_name as a list; the parser has no length check here.
- **T-08-027** · reject · `ALTER TYPE comp ALTER ATTRIBUTE a SET TYPE int`  
  In alter_type_cmd, SET can only start opt_set_data 'SET DATA': syntax error at or near "TYPE", position 39.
- **T-08-028** · reject · `ALTER GROUP public`  
  After ALTER GROUP RoleSpec, Bison default-reduces RoleId even at end of input: 42939 'role name "public" is reserved', position 13. This is not a syntax error.
- **T-08-029** · accept · `ALTER ROLE public`  
  For ROLE, RoleId is reduced only before RENAME; this is AlterRoleStmt with no options.
- **T-08-030** · reject · `ALTER USER u RENAME TO current_user`  
  RoleId check on the new name: 42939 'CURRENT_USER cannot be used as a role name here', position 24.
- **T-08-031** · reject · `ALTER GROUP "public"` · *review R-08-XT-1*  
  RoleSpec compares the identifier value, not the token text, so a quoted "public" is still ROLESPEC_PUBLIC. State 984 default-reduces RoleId at EOF: 42939 'role name "public" is reserved', position 13. 'ALTER GROUP "PUBLIC"' does not raise this error.
- **T-08-032** · reject · `ALTER ROLE public RENAME TO x` · *review R-08-XT-2*  
  State 1020 reduces RoleId only on lookahead RENAME, so the check fires here even though 'ALTER ROLE public' alone is accepted: 42939 'role name "public" is reserved', position 12.
- **T-08-033** · accept · `ALTER GROUP public ADD USER u` · *review R-08-XT-3*  
  State 984 shifts ADD_P, so RoleId is never reduced on the AlterGroupStmt path. An RD parser that applies the RoleId check eagerly would wrongly reject this.
- **T-08-034** · reject · `ALTER ROLE r RENAME TO none` · *review R-08-XT-4*  
  The RoleSpec action rejects 'none' (a col_name keyword) as soon as it is reduced, in consistent states before any further token is read: 42939 'role name "none" is reserved', position 24.
- **T-08-035** · reject · `ALTER FUNCTION f(int) IMMUTABLE SET SCHEMA x` · *review R-08-XT-5*  
  'SET SCHEMA \<ColId>' is AlterObjectSchemaStmt only as the first suffix after the designator. Inside alterfunc_opt_list, SET leads only to set_rest_more, where SCHEMA needs SCONST, '.', TO, '=' or FROM: syntax error at or near "x", position 44.
- **T-08-036** · reject · `DO LANGUAGE format json` · *review R-08-XT-6*  
  The filter turns FORMAT before JSON into FORMAT_LA, which is not a NonReservedWord: syntax error at or near "format", position 13. This catches an RD parser that classifies keywords by their text.
- **T-08-037** · reject · `ALTER TYPE a.b.c.d RENAME ATTRIBUTE x TO y CASCADE` · *review R-08-XT-7*  
  opt_drop_behavior: CASCADE and state 5492 are consistent, so makeRangeVarFromAnyName runs without reading another token: 42601 'improper qualified name (too many dotted names): a.b.c.d', position 12.
- **T-08-038** · reject · `ALTER FUNCTION a[1] RENAME TO b` · *review R-08-XT-8*  
  State 1591 default-reduces 'function_with_argtypes: ColId indirection' on RENAME. check_func_name then calls parser_yyerror at the lookahead, even though RENAME would be valid there: syntax error at or near "RENAME", position 21.
- **T-08-039** · reject · `ALTER INDEX IF EXISTS i ATTACH PARTITION p` · *review R-08-XT-9*  
  index_partition_cmd exists only without IF EXISTS (2250), while ALTER TABLE IF EXISTS keeps partition_cmd (2196): syntax error at or near "ATTACH", position 25.
- **T-08-040** · reject · `CREATE CAST (int AS text) WITH FUNCTION char(int)` · *review R-08-XT-10*  
  CHAR is a col_name keyword. It is a ColId but not a type_function_name, so it has no 'func_name func_args' form. State 977 default-reduces the bare ColId: syntax error at or near "(", position 45.

## Notes

- **N-08-01:** Verification: decisions and default reductions were checked against the REL_19_STABLE (4a80214270a) LALR automaton with bison 3.8.2 in WSL Ubuntu-26.04, with the report piped to stdout so no files were written. State numbers cited refer to that report. There is no %prec in 9284-10475, and bison --report=solved shows no precedence-resolved conflict in any of the 513 states that contain items of this chunk's rules (1262-1384). precedenceUses and notices are therefore empty. *(corrected by R-08-OC-5)*
- **N-08-02:** Statement entry points: DoStmt (DO), CreateCastStmt (CREATE CAST), DropCastStmt (DROP CAST), CreateTransformStmt (CREATE [OR REPLACE] TRANSFORM), DropTransformStmt (DROP TRANSFORM) and ReindexStmt (REINDEX) are fixed by their first 1-2 tokens. RenameStmt, AlterObjectSchemaStmt, AlterObjectDependsStmt and AlterTblSpcStmt can only be reached through a left-factored ALTER parser shared with the other ALTER statements. Create their CST node only after the suffix token(s) decide.
- **N-08-03:** Suffix sets after the designator, part 1 (any other token is a syntax error at it): AGGREGATE agg(args): RENAME|SET SCHEMA|OWNER. COLLATION: RENAME|SET SCHEMA|OWNER|REFRESH. CONVERSION: RENAME|SET SCHEMA|OWNER. DOMAIN: RENAME (TO|CONSTRAINT)|SET (SCHEMA|DEFAULT|NOT)|OWNER|ADD|DROP|VALIDATE. EXTENSION: SET SCHEMA|UPDATE|ADD|DROP, with no RENAME or OWNER. FOREIGN DATA WRAPPER: RENAME|OWNER|HANDLER|NO|VALIDATOR|CONNECTION|OPTIONS. [PROCEDURAL] LANGUAGE and SCHEMA: RENAME|OWNER. SERVER: RENAME|OWNER|VERSION|OPTIONS. PUBLICATION: RENAME|OWNER|SET|ADD|DROP. SUBSCRIPTION: RENAME|OWNER|SET|ADD|DROP|CONNECTION|SERVER|REFRESH|ENABLE|DISABLE|SKIP. EVENT TRIGGER: RENAME|OWNER|ENABLE|DISABLE. TABLESPACE: SET|RESET|RENAME|OWNER. DATABASE: RENAME|OWNER (OWNER TO is AlterOwnerStmt, OWNER [=] value is a createdb option)|SET|RESET|WITH|REFRESH|IDENT|CONNECTION|ENCODING|LOCATION|TABLESPACE|TEMPLATE|end of statement.
- **N-08-04:** Suffix sets, part 2: FUNCTION/PROCEDURE/ROUTINE: RENAME|OWNER|NO|DEPENDS|SET|RESET|CALLED|COST|EXTERNAL|IMMUTABLE|LEAKPROOF|NOT|PARALLEL|RETURNS|ROWS|SECURITY|STABLE|STRICT_P|SUPPORT|VOLATILE. OPERATOR op(args): SET (SCHEMA|'(')|OWNER, with no RENAME. OPERATOR CLASS x USING m: RENAME|SET SCHEMA|OWNER; OPERATOR FAMILY adds ADD|DROP. STATISTICS: RENAME|SET (SCHEMA|STATISTICS)|OWNER; STATISTICS IF EXISTS allows only SET STATISTICS. TEXT SEARCH PARSER/TEMPLATE: RENAME|SET SCHEMA; DICTIONARY adds OWNER|'('; CONFIGURATION adds OWNER|ADD|ALTER|DROP. TYPE: RENAME (TO|ATTRIBUTE|VALUE)|SET (SCHEMA|'(')|OWNER|ADD|ALTER|DROP. RULE x ON t: RENAME only. TRIGGER x ON t: RENAME|NO|DEPENDS. POLICY x ON t: RENAME|TO|USING|WITH|end of statement; POLICY IF EXISTS allows only RENAME. GROUP r: ADD|DROP, otherwise RoleId check then RENAME. ROLE/USER r: RENAME (with RoleId check)|IN|WITH|WITH_LA|SET|RESET|role options|end of statement.
- **N-08-05:** Suffix sets, part 3 (relations): TABLE [IF EXISTS] relation_expr: RENAME (TO|CONSTRAINT|COLUMN|ColId)|SET|ADD|ALTER|ATTACH|CLUSTER|DETACH|DISABLE|DROP|ENABLE|FORCE|INHERIT|NO|NOT|OF|OPTIONS|OWNER|REPLICA|RESET|VALIDATE. VIEW (qualified_name) and FOREIGN TABLE (relation_expr): the same without ATTACH/DETACH and without RENAME CONSTRAINT. MATERIALIZED VIEW: as VIEW, plus [NO] DEPENDS when there is no IF EXISTS. SEQUENCE: RENAME TO only, SET, the alter_table_cmd starters, and AS CACHE CYCLE INCREMENT LOGGED MAXVALUE MINVALUE OWNED RESTART SEQUENCE START UNLOGGED. INDEX: RENAME TO only, ATTACH, the alter_table_cmd starters, and [NO] DEPENDS; INDEX IF EXISTS drops ATTACH and DEPENDS. SET SCHEMA exists for TABLE, SEQUENCE, VIEW, MATVIEW and FOREIGN TABLE (including IF EXISTS) but not for INDEX.
- **N-08-06:** Default reductions never move the syntax-error token, but they let semantic actions run first. In this chunk, the RENAME ATTRIBUTE check (10100) fires before a syntax error on the next token. From other chunks, reached from here: RoleId after ALTER GROUP is a default reduction, so 'ALTER GROUP public' raises 42939 even at EOF. qualified_name (makeRangeVarFromQualifiedName/check_qualified_name) and function_with_argtypes ColId indirection (check_func_name) reduce on any lookahead. Example: 'ALTER TABLE a.b.c.d RENAME TO e' gives 'improper qualified name (too many dotted names): a.b.c.d' at position 13. 'ALTER INDEX a[1] RENAME TO b' gives 'syntax error at or near "RENAME"' via parser_yyerror at the lookahead. Also reachable from here: (a) oper_argtypes '(' Typename ')' gives 42601 'missing argument' with hint 'Use NONE to denote the missing argument of a unary operator.' at @3 (the ')'), for example 'ALTER OPERATOR + (int4) SET SCHEMA s' at position 23. (b) aggr_arg 'aggregates cannot have output arguments' (0A000, @1) and makeOrderedSetArgs (0A000), reachable via ALTER AGGREGATE. (c) Typename opt_float 'precision for type float must be at least 1 bit' / 'less than 54 bits' (22023, @2), reachable via CREATE/DROP CAST and CREATE/DROP TRANSFORM. (d) The RoleSpec 'none' check (42939), see DP-08-15. *(corrected by R-08-OC-2)*
- **N-08-07:** Lexer-error timing: Bison reads a lookahead only in non-consistent states. After CASCADE in RENAME ATTRIBUTE, and after the role in 'RENAME TO \<role>', the check therefore fires before the next token is lexed. An RD parser with an eagerly filled lookahead buffer must keep lexer errors as error tokens and raise them only when the parser inspects that token. The base_yylex filter itself reads one token ahead after WITH/WITHOUT/NOT/NULLS/FORMAT/UIDENT/USCONST, exactly as PostgreSQL does.
- **N-08-08:** Lookahead-filter interactions: after CREATE CAST (...) only plain WITH/WITHOUT are valid. WITH_LA (before TIME/ORDINALITY) and WITHOUT_LA (before TIME) give an error at that token, whose text is 'WITH'/'WITHOUT'. The Typename inside a cast or transform may contain WITH_LA/WITHOUT_LA TIME ZONE. The transform 'WITH FUNCTION' is always plain WITH. FORMAT_LA is accepted as a utility_option_name in REINDEX (...). USCONST (converted to SCONST) is valid wherever Sconst is, e.g. DO code and DO LANGUAGE 'x'.
- **N-08-09:** Here 'accept' means raw_parser succeeds. These forms parse but fail later: DO with duplicate or missing code/LANGUAGE items ('DO LANGUAGE plpgsql' parses); bare function names without an argument list in CREATE CAST, CREATE TRANSFORM and ALTER FUNCTION/PROCEDURE/ROUTINE (args_unspecified); any_name with more than 3 parts in every RENAME/SET SCHEMA form except RENAME ATTRIBUTE; REINDEX SYSTEM CONCURRENTLY; ALTER ROLE public; ALTER TABLE ONLY t / t\* RENAME|SET SCHEMA (relation_expr; VIEW, INDEX, SEQUENCE and MATVIEW take qualified_name, so ONLY and '\*' are errors there); CREATE CAST (SETOF int AS text).
- **N-08-10:** Clause order: CONCURRENTLY comes before the name ('REINDEX TABLE t CONCURRENTLY' is an error at CONCURRENTLY). IF EXISTS comes before the designator. opt_no directly precedes DEPENDS. CASCADE/RESTRICT is allowed only after RENAME ATTRIBUTE ('ALTER TABLE t RENAME TO u CASCADE' is an error at CASCADE). In DropCastStmt and DropTransformStmt opt_drop_behavior comes last.
- **N-08-11:** CST: opt_column, opt_no, the reindex targets, CONCURRENTLY and PROCEDURAL are single (optional) tokens. opt_if_exists and the inline IF_P EXISTS of RenameStmt/AlterObjectSchemaStmt can share one IfExistsClauseSyntax. Alternatives within RenameStmt, AlterObjectSchemaStmt and AlterObjectDependsStmt differ only in kind tokens and designator shape. One node per statement with ObjectKind derived from the tokens and a closed ObjectDesignatorSyntax union (AnyName, Name, QualifiedName, RelationExpr, FunctionWithArgs, AggregateWithArgs, OperatorWithArgs, RoleSpec, NameOnTable, NameUsingMethod) is enough. DefElem locations: DO items use @1 of each item; ReindexStmt's synthetic 'concurrently' DefElem uses the CONCURRENTLY token.
- **N-08-12:** Definition lines of cross-referenced nonterminals: opt_single_name 1133, opt_concurrently 1143, opt_drop_behavior 1153, opt_utility_option_list 1159, NonReservedWord_or_Sconst 1963, reloptions 3139, opt_procedural 5241, any_name 7206, opt_or_replace 8559, function_with_argtypes 8579, aggregate_with_argtypes 8834, operator_with_argtypes 9264, relation_expr 14192, Typename 14729, qualified_name 17607, name 17625, Sconst 17751, RoleId 17759 (RoleSpec 17800). Usage of this chunk's helpers: opt_if_exists is used only by DropCastStmt/DropTransformStmt, opt_no only by AlterObjectDependsStmt, opt_column also by alter_table_cmd (2497-2708), opt_set_data by alter_table_cmd 2692 and alter_type_cmd 3388. AlterOperatorStmt (next chunk, from 10476) shares the prefix 'ALTER OPERATOR operator_with_argtypes SET' with 10258.
- **N-08-13:** Keyword facts used above (kwlist.h, identical in REL_19): IF, CLASS, FAMILY, MAPPING, SCHEMA, RENAME, DEPENDS, NO, SET, DATA, INDEX, SYSTEM, DATABASE, LANGUAGE, SQL, TRANSFORM, ATTRIBUTE, IMPLICIT and ASSIGNMENT are unreserved. INOUT, NONE and EXISTS are col_name keywords. CONCURRENTLY is a type_func_name keyword. TABLE, COLUMN, CONSTRAINT and TO are reserved. EXPLICIT is not a keyword.
- **N-08-14:** The relayed user message says libreadline-dev and pkg-config are now available. WSL Ubuntu-26.04 also has bison 3.8.2, flex, gcc and make, which is enough to build REL_19 and verify these tests against raw_parser. Nothing was built or written in this read-only task.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- NonReservedWord_or_Sconst
- Sconst
- Typename
- function_with_argtypes
- opt_drop_behavior
- opt_or_replace
- name
- opt_utility_option_list
- opt_concurrently
- qualified_name
- opt_single_name
- reloptions
- aggregate_with_argtypes
- any_name
- RoleId
- opt_procedural
- relation_expr
- operator_with_argtypes

## Review items

Every item of the adversarial review ([verify 8](../planning/workflows/gram19-rd-spec/agents/23-verify-8-dostmt.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable. All 20 nonterminals, line numbers and keyword facts match REL_19_STABLE. I rebuilt the LALR automaton (bison 3.8.2, report to stdout only) and every cited state and every decision procedure agrees with it, and all 30 tests have the correct outcome, message and position. The remaining gaps are minor: three LL(2)/LL(3) suffix decisions in the shared ALTER dispatcher that belong to statements from other chunks, an incomplete follow set for opt_column, and an incomplete list of cross-chunk action checks reachable from this chunk.

### Refuted decision procedures

None.

### Missing decision procedures

- **R-08-MDP-1:** added verbatim as DP-08-19.
- **R-08-MDP-2:** added verbatim as DP-08-20.
- **R-08-MDP-3:** added verbatim as DP-08-21.

### Missing action checks

None.


### Extra tests

R-08-XT-1 … R-08-XT-10 are added verbatim as T-08-031 … T-08-040.

### Other corrections

#### R-08-OC-1

> opt_column 'first' field: the follow set omits ICONST. alter_table_cmd 2564 is 'ALTER opt_column Iconst SET STATISTICS set_statistics_value', and LALR state 1597 reduces opt_column to empty on ICONST. IF_P is already a ColId, so the parenthetical should read 'follow: ColId or ICONST'.

- **Applied:** opt_column. The follow set in its FIRST field now reads 'ColId or ICONST', with the alter_table_cmd 2564 reason.

#### R-08-OC-2

> Notes, 'From other chunks, reached from here': the list of reachable cross-chunk action checks is incomplete. Missing: (a) oper_argtypes '(' Typename ')' gives 42601 'missing argument' with hint 'Use NONE to denote the missing argument of a unary operator.' at @3 (the ')'), for example 'ALTER OPERATOR + (int4) SET SCHEMA s' at position 23. (b) aggr_arg 'aggregates cannot have output arguments' (0A000, @1) and makeOrderedSetArgs (0A000), reachable via ALTER AGGREGATE. (c) Typename opt_float 'precision for type float must be at least 1 bit' / 'less than 54 bits' (22023, @2), reachable via CREATE/DROP CAST and CREATE/DROP TRANSFORM. (d) The RoleSpec 'none' check (42939), which appears in a decision point but not in this list.

- **Applied:** N-08-06. The list of cross-chunk checks reachable from this chunk now includes oper_argtypes 'missing argument', aggr_arg and makeOrderedSetArgs, opt_float, and RoleSpec 'none'.

#### R-08-OC-3

> RoleSpec special names are underspecified: 'public' and 'none' are detected by strcmp on the normalized identifier value (downcased if unquoted, dequoted if quoted), not on the source text. "public" and "none" in quotes trigger the checks; "PUBLIC" in quotes does not.

- **Applied:** DP-08-15. The procedure now states that 'public' and 'none' are matched on the normalized identifier value, not on the source text (chunk 15's CHK-15-01 and CHK-15-05 already say the same for RoleId and RoleSpec themselves).

#### R-08-OC-4

> Wording only, behaviour unchanged: state 2845 default-reduces SCHEMA to unreserved_keyword (rule 2772), not directly to var_name. State 998 default-reduces CLASS to unreserved_keyword (rule 2553), which then becomes ColId.

- **Applied:** DP-08-13, DP-08-17, DP-09-02. The state 2845 and state 998 reductions now name unreserved_keyword (rules 2772 and 2553); DP-09-02 in chunk 09 had the same state 998 wording.

#### R-08-OC-5

> Note 1 says 514 states; the REL_19_STABLE automaton (4a80214270a, bison 3.8.2) has 513 states that contain items of rules 1262-1384. This is trivial. No state in either count has a precedence-resolved conflict, which is correct.

- **Applied:** N-08-01. The state count is corrected from 514 to 513.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
