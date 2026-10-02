# gram19-rd-spec / spec 8: DoStmt…

> Verbatim rendering of agent `a465d52eb77750a8e` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`08-spec-8-dostmt.json`](08-spec-8-dostmt.json). Review fixes from later agents are NOT applied here.

### nonterminals (20)

#### nonterminals [1]

**name**: DoStmt

**line**: 9284

**role**: statement

**summary**:

Anonymous code block: DO followed by one or more items (code string or LANGUAGE name), in any order; builds a DefElem list.

**proposedSyntax**: DoStatementSyntax

**first**: DO

#### nonterminals [2]

**name**: dostmt_opt_list

**line**: 9293

**role**: list

**summary**:

Non-empty, separator-less, left-recursive list of dostmt_opt_item. It ends at the first token that is neither SCONST nor LANGUAGE.

**proposedSyntax**: SyntaxList<DoOptionSyntax>

**first**: SCONST | LANGUAGE

#### nonterminals [3]

**name**: dostmt_opt_item

**line**: 9298

**role**: option

**summary**: Either a string constant (code, DefElem 'as') or LANGUAGE followed by NonReservedWord_or_Sconst (DefElem 'language').

**proposedSyntax**: DoOptionSyntax (closed: DoCodeOptionSyntax{String} | DoLanguageOptionSyntax{LanguageKeyword, NameOrString token})

**first**: SCONST | LANGUAGE

#### nonterminals [4]

**name**: CreateCastStmt

**line**: 9315

**role**: statement

**summary**:

CREATE CAST (Typename AS Typename), then WITH FUNCTION function_with_argtypes, WITHOUT FUNCTION or WITH INOUT, then optional cast_context.

**proposedSyntax**:

CreateCastStatementSyntax + closed CastMethodSyntax (CastWithFunctionSyntax | CastWithoutFunctionSyntax | CastWithInOutSyntax)

**first**: CREATE (then CAST)

#### nonterminals [5]

**name**: cast_context

**line**: 9353

**role**: clause

**summary**: Optional AS IMPLICIT or AS ASSIGNMENT. Empty means an explicit-only cast.

**proposedSyntax**: CastContextClauseSyntax {AsKeyword, ContextKeyword} (optional)

**first**: AS | empty (follow: ';' / EOF)

#### nonterminals [6]

**name**: DropCastStmt

**line**: 9359

**role**: statement

**summary**: DROP CAST [IF EXISTS] (Typename AS Typename) [CASCADE|RESTRICT].

**proposedSyntax**: DropCastStatementSyntax

**first**: DROP (then CAST)

#### nonterminals [7]

**name**: opt_if_exists

**line**: 9372

**role**: option

**summary**: Optional IF EXISTS. Used only by DropCastStmt and DropTransformStmt.

**proposedSyntax**: IfExistsClauseSyntax (optional; same node as the inline IF_P EXISTS used elsewhere)

**first**: IF_P | empty (follow: '(' or FOR)

#### nonterminals [8]

**name**: CreateTransformStmt

**line**: 9383

**role**: statement

**summary**: CREATE [OR REPLACE] TRANSFORM FOR Typename LANGUAGE name ( transform_element_list ).

**proposedSyntax**: CreateTransformStatementSyntax (optional OrReplaceClauseSyntax)

**first**: CREATE (then OR REPLACE | TRANSFORM)

#### nonterminals [9]

**name**: transform_element_list

**line**: 9396

**role**: list

**summary**:

One or two elements of the form FROM|TO SQL WITH FUNCTION f. Two elements are comma-separated and must have opposite directions, in either order.

**proposedSyntax**:

SeparatedSyntaxList<TransformElementSyntax> (1-2 items; TransformElementSyntax{Direction, SQL, WITH, FUNCTION, FunctionWithArgTypesSyntax})

**first**: FROM | TO

#### nonterminals [10]

**name**: DropTransformStmt

**line**: 9415

**role**: statement

**summary**: DROP TRANSFORM [IF EXISTS] FOR Typename LANGUAGE name [CASCADE|RESTRICT].

**proposedSyntax**: DropTransformStatementSyntax

**first**: DROP (then TRANSFORM)

#### nonterminals [11]

**name**: ReindexStmt

**line**: 9436

**role**: statement

**summary**:

REINDEX [(options)], then INDEX|TABLE [CONCURRENTLY] qualified_name, or SCHEMA [CONCURRENTLY] name, or SYSTEM|DATABASE [CONCURRENTLY] [name].

**proposedSyntax**: ReindexStatementSyntax

**first**: REINDEX

#### nonterminals [12]

**name**: reindex_target_relation

**line**: 9477

**role**: option

**summary**: Keyword INDEX or TABLE selecting a relation-level REINDEX.

**proposedSyntax**: token (inline in ReindexStatementSyntax.TargetKeyword)

**first**: INDEX | TABLE

#### nonterminals [13]

**name**: reindex_target_all

**line**: 9481

**role**: option

**summary**: Keyword SYSTEM or DATABASE selecting a database-wide REINDEX with an optional name.

**proposedSyntax**: token (inline in ReindexStatementSyntax.TargetKeyword)

**first**: SYSTEM_P | DATABASE

#### nonterminals [14]

**name**: AlterTblSpcStmt

**line**: 9492

**role**: statement

**summary**: ALTER TABLESPACE name SET (reloptions) or RESET (reloptions).

**proposedSyntax**: AlterTablespaceOptionsStatementSyntax

**first**: ALTER (then TABLESPACE)

#### nonterminals [15]

**name**: RenameStmt

**line**: 9521

**role**: statement

**summary**:

55 alternatives: ALTER <kind> [IF EXISTS] <designator> RENAME [COLUMN|CONSTRAINT|ATTRIBUTE old] TO new. Only the ATTRIBUTE form allows CASCADE/RESTRICT.

**proposedSyntax**:

RenameStatementSyntax (ObjectKind tokens, IfExistsClauseSyntax?, closed ObjectDesignatorSyntax union, RenameSubjectSyntax?, TO, NewName, drop-behavior token?)

**first**:

ALTER (then AGGREGATE COLLATION CONVERSION_P DATABASE DOMAIN_P EVENT FOREIGN FUNCTION GROUP_P INDEX LANGUAGE MATERIALIZED OPERATOR POLICY PROCEDURAL PROCEDURE PUBLICATION ROLE ROUTINE RULE SCHEMA SEQUENCE SERVER STATISTICS SUBSCRIPTION TABLE TABLESPACE TEXT_P TRIGGER TYPE_P USER VIEW)

#### nonterminals [16]

**name**: opt_column

**line**: 10109

**role**: option

**summary**: Optional noise keyword COLUMN. Used by RenameStmt column renames and by alter_table_cmd ALTER/DROP [COLUMN].

**proposedSyntax**: token (optional COLUMN keyword)

**first**: COLUMN | empty (follow: ColId, or IF_P in alter_table_cmd DROP)

#### nonterminals [17]

**name**: opt_set_data

**line**: 10113

**role**: option

**summary**:

Optional SET DATA before TYPE in ALTER [COLUMN] col / ALTER ATTRIBUTE type changes (alter_table_cmd 2692, alter_type_cmd 3388).

**proposedSyntax**: inline in AlterColumnTypeCommandSyntax / AlterAttributeTypeCommandSyntax (optional SET + DATA tokens)

**first**: SET | empty (follow: TYPE_P)

#### nonterminals [18]

**name**: AlterObjectDependsStmt

**line**: 10123

**role**: statement

**summary**:

ALTER FUNCTION|PROCEDURE|ROUTINE f, TRIGGER t ON rel, MATERIALIZED VIEW mv or INDEX i, then [NO] DEPENDS ON EXTENSION name.

**proposedSyntax**: AlterObjectDependsStatementSyntax

**first**: ALTER (then FUNCTION PROCEDURE ROUTINE TRIGGER MATERIALIZED INDEX)

#### nonterminals [19]

**name**: opt_no

**line**: 10187

**role**: option

**summary**: Optional NO before DEPENDS ON EXTENSION, meaning remove the dependency. Used only by AlterObjectDependsStmt.

**proposedSyntax**: token (optional NO keyword)

**first**: NO | empty (follow: DEPENDS)

#### nonterminals [20]

**name**: AlterObjectSchemaStmt

**line**: 10197

**role**: statement

**summary**: 27 alternatives: ALTER <kind> [IF EXISTS] <designator> SET SCHEMA name.

**proposedSyntax**: AlterObjectSchemaStatementSyntax

**first**:

ALTER (then AGGREGATE COLLATION CONVERSION_P DOMAIN_P EXTENSION FOREIGN FUNCTION MATERIALIZED OPERATOR PROCEDURE ROUTINE SEQUENCE STATISTICS TABLE TEXT_P TYPE_P VIEW)


### decisionPoints (18)

#### decisionPoints [1]

**nonterminal**: DoStmt / dostmt_opt_list / dostmt_opt_item

**line**: 9284

**problem**:

A left-recursive list with no separator and at least one item. Its end is visible only as a token that cannot start an item. A LANGUAGE item consumes exactly one following word or string.

**procedure**:

After DO: if peek is not SCONST or LANGUAGE, raise a syntax error at peek (state 17 has no default reduction). Loop while peek is SCONST or LANGUAGE. SCONST gives a code item. LANGUAGE: consume it, then require exactly one NonReservedWord (IDENT, unreserved, col_name or type_func_name keyword) or SCONST, else error at that token. Leave the loop on any other token and return. The statement-list caller reports a token that is not ';' or EOF; Bison default-reduces DoStmt in state 730, so the error token is the same.

**lookahead**: 1 token

##### examples (3)

- DO $$BEGIN END$$ LANGUAGE plpgsql
- DO LANGUAGE 'plpgsql' 'code' 'more'  (accepted: 3 items)
- DO LANGUAGE  (syntax error at end of input)

#### decisionPoints [2]

**nonterminal**: CreateCastStmt

**line**: 9315

**problem**:

Three alternatives share CREATE CAST ( Typename AS Typename ). The choice is made after ')': WITH FUNCTION, WITHOUT FUNCTION or WITH INOUT.

**procedure**:

Parse the common prefix once. Typename cannot absorb AS (reserved). After ')': WITH -> consume, then FUNCTION -> function_with_argtypes, INOUT -> inout form, otherwise error at peek. WITHOUT -> consume, then require FUNCTION. Anything else -> error at peek (state 4578 shifts only WITH/WITHOUT). Compare filtered kinds. WITH_LA (WITH before TIME/ORDINALITY) and WITHOUT_LA (WITHOUT before TIME) are not acceptable here and must raise the error at that token, whose text is 'WITH'/'WITHOUT'. Then parse cast_context.

**lookahead**: 1 token (applied sequentially)

##### examples (3)

- CREATE CAST (int AS text) WITH INOUT
- CREATE CAST (int AS text) WITH ORDINALITY  (error at WITH: filtered to WITH_LA)
- CREATE CAST (int AS text) WITHOUT INOUT  (error at INOUT)

#### decisionPoints [3]

**nonterminal**: cast_context

**line**: 9353

**problem**:

An empty alternative plus two alternatives sharing AS. It follows function_with_argtypes, whose bare-name forms must stop before AS.

**procedure**:

If peek == AS: consume it, then require IMPLICIT_P or ASSIGNMENT, else error at that token. Otherwise the clause is absent, with no check here. function_with_argtypes rules: an IDENT or unreserved keyword followed by '(' is func_name func_args; followed by '.' or '[' it is ColId indirection (optionally followed by func_args); otherwise it is a bare ColId (LALR state 237 reduces IDENT->ColId on AS). A col_name keyword has no '(' form. A type_func_name keyword alone is the type_func_name_keyword alternative, or takes '(' args.

**lookahead**: 1 token

##### examples (3)

- CREATE CAST (int4 AS text) WITH FUNCTION f AS IMPLICIT  (bare name, args unspecified)
- CREATE CAST (int4 AS text) WITH FUNCTION f(int4) AS ASSIGNMENT
- CREATE CAST (int AS text) WITHOUT FUNCTION AS EXPLICIT  (error at EXPLICIT)

#### decisionPoints [4]

**nonterminal**: opt_if_exists (DropCastStmt, DropTransformStmt)

**line**: 9372

**problem**: An optional prefix with an empty alternative.

**procedure**:

If peek == IF_P: consume IF, then require EXISTS, else error at that token. Otherwise the clause is absent (states 735/763 default-reduce it). No name can follow DROP CAST or DROP TRANSFORM, so IF never needs a second lookahead token here, unlike ALTER ... IF EXISTS. DROP CAST and DROP TRANSFORM are themselves picked by one token after DROP.

**lookahead**: 1 token

##### examples (3)

- DROP CAST IF EXISTS (int AS text) CASCADE
- DROP TRANSFORM FOR int LANGUAGE sql
- DROP CAST IF (int AS text)  (error at '(')

#### decisionPoints [5]

**nonterminal**: CreateTransformStmt (opt_or_replace)

**line**: 9383

**problem**:

Shares CREATE [OR REPLACE] with the function, procedure, aggregate, trigger, rule, language and view statements. opt_or_replace has an empty alternative.

**procedure**:

In the CREATE dispatcher, if peek == OR: consume OR, require REPLACE, then peek must be TRANSFORM, FUNCTION, PROCEDURE, AGGREGATE, TRIGGER, CONSTRAINT, RULE, TRUSTED, PROCEDURAL, LANGUAGE, TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED, RECURSIVE or VIEW (LALR states 1119 and 718). Any other token, e.g. CAST, is an error at that token. TRANSFORM continues with FOR Typename LANGUAGE name '(' transform_element_list ')'. Typename can never absorb LANGUAGE: state 3171 shifts only LANGUAGE.

**lookahead**: 1 token after REPLACE

##### examples (3)

- CREATE OR REPLACE TRANSFORM FOR int LANGUAGE sql (FROM SQL WITH FUNCTION f(internal))
- CREATE TRANSFORM FOR language LANGUAGE x (TO SQL WITH FUNCTION g(internal))  (type named 'language')
- CREATE OR REPLACE CAST (int AS text) WITH INOUT  (error at CAST)

#### decisionPoints [6]

**nonterminal**: transform_element_list

**line**: 9396

**problem**:

Four alternatives. Each FROM/TO pair shares a 5-symbol prefix and differs only by an optional ', <opposite element>' tail.

**procedure**:

peek FROM -> dir = FROM; TO -> dir = TO; else error at peek. Consume dir, SQL_P, WITH (always plain WITH, because FUNCTION is not a filter trigger), FUNCTION and function_with_argtypes. If peek == ',': consume it, then require the opposite keyword (TO after FROM, FROM after TO), else error at that token; then parse SQL_P WITH FUNCTION function_with_argtypes. Return; the caller requires ')'. States 6352/6353 default-reduce the one-element form on any token other than ','.

**lookahead**: 1 token

##### examples (3)

- (TO SQL WITH FUNCTION g(internal), FROM SQL WITH FUNCTION f(internal))  (accepted)
- (FROM SQL WITH FUNCTION f(internal), FROM SQL WITH FUNCTION g(internal))  (error at 2nd FROM)
- ()  (error at ')')

#### decisionPoints [7]

**nonterminal**: ReindexStmt / reindex_target_relation / reindex_target_all

**line**: 9436

**problem**:

Three alternatives share REINDEX opt_utility_option_list and are chosen by the target keyword. opt_concurrently and opt_single_name can be empty.

**procedure**:

After REINDEX: '(' -> utility_option_list ')', otherwise the list is absent. Then the target: INDEX|TABLE -> [CONCURRENTLY] qualified_name (required). SCHEMA -> [CONCURRENTLY] name (ColId, required). SYSTEM_P|DATABASE -> [CONCURRENTLY], then a ColId only if peek is IDENT, an unreserved keyword or a col_name keyword; otherwise no name. Any other target token -> error at it. CONCURRENTLY is a type_func_name keyword and never a ColId, so one token decides. A second CONCURRENTLY ends the statement, and the caller reports it.

**lookahead**: 1 token

##### examples (3)

- REINDEX (VERBOSE) SYSTEM
- REINDEX DATABASE CONCURRENTLY mydb
- REINDEX TABLE CONCURRENTLY  (error at end of input)

#### decisionPoints [8]

**nonterminal**: AlterTblSpcStmt vs RenameStmt (10024) vs AlterOwnerStmt

**line**: 9492

**problem**: Shared prefix ALTER TABLESPACE name.

**procedure**:

After name: SET|RESET -> reloptions ('(' required, else error at that token) -> AlterTblSpcStmt. RENAME -> TO name. OWNER -> TO RoleSpec. Anything else -> error at peek (state 1035 has no default reduction).

**lookahead**: 1 token

##### examples (3)

- ALTER TABLESPACE ts SET (random_page_cost = 1.1)
- ALTER TABLESPACE ts RENAME TO ts2
- ALTER TABLESPACE ts SET SCHEMA s  (error at SCHEMA)

#### decisionPoints [9]

**nonterminal**: RenameStmt / AlterObjectSchemaStmt / AlterObjectDependsStmt (ALTER dispatcher)

**line**: 9521

**problem**:

The 55+27+6 alternatives, plus about 30 ALTER statements from other chunks, share ALTER <kind> <designator>. Bison defers the choice until the token(s) after the designator.

**procedure**:

Left-factor the ALTER parser. (1) Consume ALTER. (2) Pick the kind by one token. Multi-token kinds: FOREIGN -> DATA_P WRAPPER|TABLE; MATERIALIZED -> VIEW; EVENT -> TRIGGER; TEXT_P -> SEARCH -> PARSER|DICTIONARY|TEMPLATE|CONFIGURATION; PROCEDURAL -> LANGUAGE. LANGUAGE is also accepted directly. Single-token kinds: AGGREGATE, COLLATION, CONVERSION_P, DATABASE, DOMAIN_P, EXTENSION, FUNCTION, GROUP_P, INDEX, OPERATOR, POLICY, PROCEDURE, PUBLICATION, ROLE, ROUTINE, RULE, SCHEMA, SEQUENCE, SERVER, STATISTICS, SUBSCRIPTION, TABLE, TABLESPACE, TRIGGER, TYPE_P, USER, VIEW; DEFAULT, LARGE_P and SYSTEM_P belong to other chunks. Any other token is an error at it; state 2 default-reduces opt_procedural, which gives the same token. (3) Parse the optional IF EXISTS (next decision point). (4) Parse the kind's designator exactly once: aggregate_with_argtypes, any_name, name, function_with_argtypes, operator_with_argtypes, qualified_name, relation_expr, RoleSpec, name ON qualified_name, or any_name USING name. (5) Switch on the suffix using the union of that kind's suffix sets (see notes). A token outside the set is a syntax error at that token. Build the statement node only after the suffix decides.

**lookahead**: 1-3 tokens (see the sub-decisions)

##### examples (3)

- ALTER EXTENSION e RENAME TO f  (error at RENAME)
- ALTER OPERATOR + (int4, int4) RENAME TO x  (error at RENAME)
- ALTER AGGREGATE myagg RENAME TO x  (error at RENAME: aggr_args required)

#### decisionPoints [10]

**nonterminal**: RenameStmt / AlterObjectSchemaStmt IF EXISTS alternatives

**line**: 9734

**problem**:

IF_P is an unreserved keyword, so IF can start the designator (a ColId) or the IF EXISTS option. This applies to TABLE, SEQUENCE, VIEW, MATERIALIZED VIEW, INDEX, FOREIGN TABLE and POLICY, and to STATISTICS through AlterStatsStmt.

**procedure**:

If peek == IF_P and peek2 == EXISTS: consume IF EXISTS, then the designator. Otherwise IF is the first ColId of the designator; LALR states 1033, 1014 and 1027 reduce IF to unreserved_keyword on every token except EXISTS. EXISTS is a col_name keyword, so it may itself be a name after IF EXISTS. After IF EXISTS, use the restricted suffix set: no [NO] DEPENDS (INDEX, MATVIEW), no ATTACH (INDEX), POLICY only RENAME, STATISTICS only SET STATISTICS.

**lookahead**: 2 tokens (IF_P, EXISTS)

##### examples (3)

- ALTER TABLE if RENAME TO x  (table named 'if')
- ALTER TABLE IF EXISTS RENAME TO x  (relation 'rename'; error at TO)
- ALTER STATISTICS IF EXISTS s RENAME TO t  (error at RENAME)

#### decisionPoints [11]

**nonterminal**: RenameStmt RENAME suffix / opt_column

**line**: 9855

**problem**:

After RENAME, the next token can be TO (rename the object), CONSTRAINT (TABLE, DOMAIN), ATTRIBUTE (TYPE), VALUE_P (TYPE, AlterEnumStmt), or COLUMN or a bare ColId (column rename with opt_column empty) for TABLE, VIEW, MATVIEW and FOREIGN TABLE.

**procedure**:

Peek after RENAME: TO -> rename the object. CONSTRAINT, ATTRIBUTE and VALUE_P are accepted only for kinds that allow them. COLUMN -> consume, then require a ColId. A ColId start (IDENT, unreserved or col_name keyword) -> column rename with the COLUMN token absent, only for TABLE, VIEW, MATVIEW and FOREIGN TABLE; COLUMN, CONSTRAINT and TO are reserved, so these sets are disjoint. Otherwise error at peek. For INDEX, SEQUENCE and every other kind only TO is valid (states 1709, 1736, 2831, 1610, 1672, 1553, 1726).

**lookahead**: 1 token after RENAME

##### examples (3)

- ALTER TABLE t RENAME a TO b
- ALTER TABLE t RENAME COLUMN TO x  (error at TO)
- ALTER FOREIGN TABLE ft RENAME CONSTRAINT c TO d  (error at CONSTRAINT)

#### decisionPoints [12]

**nonterminal**: AlterObjectSchemaStmt: SET SCHEMA vs other SET forms

**line**: 10197

**problem**: SET after the designator starts either SET SCHEMA or another statement's SET clause.

**procedure**:

On SET, if peek2 == SCHEMA and the kind has a SET SCHEMA alternative -> SET SCHEMA name (a ColId); the statement ends after the name. Kinds with SET SCHEMA: AGGREGATE, COLLATION, CONVERSION, DOMAIN, EXTENSION, OPERATOR (operator, CLASS, FAMILY), STATISTICS, all TEXT SEARCH kinds, TYPE, and TABLE, SEQUENCE, VIEW, MATVIEW, FOREIGN TABLE including their IF EXISTS forms. Otherwise use the kind's other SET forms: DOMAIN SET DEFAULT|NOT; TYPE and OPERATOR SET '('; STATISTICS SET STATISTICS; table-like kinds SET TABLESPACE|'('|LOGGED|UNLOGGED|WITHOUT|ACCESS (alter_table_cmd). INDEX has no SET SCHEMA, so the error is at SCHEMA. FUNCTION-like kinds: see the next decision point (states 1554, 1633, 1689, 1710, 1727).

**lookahead**: 2 tokens (SET, next)

##### examples (3)

- ALTER DOMAIN d SET SCHEMA s
- ALTER TYPE t SET (STORAGE = plain)
- ALTER INDEX i SET SCHEMA s  (error at SCHEMA)

#### decisionPoints [13]

**nonterminal**: AlterObjectSchemaStmt FUNCTION/PROCEDURE/ROUTINE (10248/10288/10298) vs AlterFunctionStmt FunctionSetResetClause

**line**: 10248

**problem**:

SET SCHEMA x moves the function to schema x. SET SCHEMA 'x' is set_rest_more (search_path). SET schema TO|=|FROM CURRENT and SET schema.x ... are generic_set with var_name 'schema'.

**procedure**:

On SET with peek2 == SCHEMA: if peek3 is in the ColId set (IDENT, unreserved or col_name keyword) -> AlterObjectSchemaStmt, which allows no further options. Otherwise -> the alterfunc_opt_list path, where set_rest_more takes SCHEMA SCONST, or SCHEMA as var_name followed by '.', TO, '=' or FROM. Any other peek3 is an error at peek3 in both Bison (state 2845 default-reduces SCHEMA to var_name) and the RD parser. Without SCHEMA, SET is always FunctionSetResetClause.

**lookahead**: 3 tokens (SET, SCHEMA, next)

##### examples (3)

- ALTER FUNCTION f(int) SET SCHEMA x
- ALTER FUNCTION f(int) SET SCHEMA 'x' RESTRICT  (function option, accepted)
- ALTER FUNCTION f(int) SET SCHEMA x RESTRICT  (error at RESTRICT)

#### decisionPoints [14]

**nonterminal**: opt_no / AlterObjectDependsStmt

**line**: 10187

**problem**:

opt_no has an empty alternative before DEPENDS. For INDEX and MATERIALIZED VIEW, NO also starts alter_table_cmd NO INHERIT and NO FORCE ROW LEVEL SECURITY.

**procedure**:

FUNCTION, PROCEDURE, ROUTINE and TRIGGER .. ON: NO -> opt_no, then require DEPENDS; DEPENDS directly -> opt_no absent (states 975, 1571, 3020). INDEX and MATERIALIZED VIEW without IF EXISTS: NO with peek2 INHERIT or FORCE -> alter_table_cmd. Any other NO -> opt_no, then require DEPENDS; the error is at that token, because Bison state 1605 default-reduces opt_no. Then ON EXTENSION name. These forms do not exist for TABLE, VIEW, SEQUENCE, FOREIGN TABLE or any IF EXISTS form.

**lookahead**: 2 tokens (NO, next)

##### examples (3)

- ALTER INDEX i NO DEPENDS ON EXTENSION e
- ALTER MATERIALIZED VIEW mv NO INHERIT p  (alter_table_cmd; accepted by the grammar)
- ALTER TRIGGER t ON r NO RENAME  (error at RENAME)

#### decisionPoints [15]

**nonterminal**: RenameStmt GROUP/ROLE/USER (RoleId at 9601, 10004, 10014)

**line**: 9601

**problem**:

RoleSpec is reduced to RoleId, which raises reserved-name errors, only on some paths. After ALTER GROUP RoleSpec, Bison reduces RoleId by default.

**procedure**:

ALTER GROUP: parse RoleSpec; its own action rejects 'none' immediately. If peek is ADD_P or DROP -> AlterGroupStmt, with no RoleId check. Otherwise apply the RoleId check first and only then require RENAME; state 984 reduces RoleId by default, even at EOF. The check raises 42939 at the role token: 'role name "public" is reserved' for public, or '%s cannot be used as a role name here' for CURRENT_USER, CURRENT_ROLE and SESSION_USER. ALTER ROLE/USER: apply the RoleId check only if peek == RENAME (states 1020/1042); otherwise this is AlterRoleStmt/AlterRoleSetStmt without the check. For the new name after RENAME TO, parse RoleSpec and apply the RoleId check immediately, before reading the next token (states 1113 and 3771 are consistent).

**lookahead**: 1 token

##### examples (3)

- ALTER GROUP public  (role name "public" is reserved)
- ALTER ROLE public  (accepted: AlterRoleStmt)
- ALTER USER u RENAME TO current_user  (CURRENT_USER cannot be used as a role name here)

#### decisionPoints [16]

**nonterminal**: RenameStmt ALTER USER (10014) vs AlterUserMappingStmt; ALTER ROLE/USER ALL

**line**: 10014

**problem**: MAPPING is unreserved: ALTER USER mapping ... names a role, while ALTER USER MAPPING FOR ... is a user mapping.

**procedure**:

After ALTER USER: if peek == MAPPING and peek2 == FOR -> AlterUserMappingStmt. Otherwise parse RoleSpec, with MAPPING as a NonReservedWord; state 1040 reduces MAPPING on every token except FOR. ALL is reserved and leads only to AlterRoleSetStmt, so RENAME after ALL is an error at RENAME.

**lookahead**: 2 tokens (MAPPING, FOR)

##### examples (3)

- ALTER USER mapping RENAME TO m2
- ALTER USER MAPPING FOR u SERVER s OPTIONS (DROP a)
- ALTER ROLE ALL RENAME TO x  (error at RENAME)

#### decisionPoints [17]

**nonterminal**: RenameStmt / AlterObjectSchemaStmt: OPERATOR CLASS/FAMILY vs operator_with_argtypes

**line**: 9621

**problem**: CLASS and FAMILY are unreserved, so class.+ is an operator qualified by a schema named class.

**procedure**:

After ALTER OPERATOR: if peek is CLASS or FAMILY and peek2 == '.' -> operator_with_argtypes (any_operator: ColId '.' any_operator). If peek is CLASS or FAMILY otherwise -> any_name USING name, then RENAME, SET SCHEMA or OWNER, plus ADD|DROP for FAMILY. Anything else -> operator_with_argtypes, then SET (SCHEMA or '(') or OWNER; there is no RENAME. Errors match Bison: state 998 reduces CLASS to ColId on '.' and by default; see also states 1010, 3741, 3742.

**lookahead**: 2 tokens (CLASS|FAMILY, next)

##### examples (3)

- ALTER OPERATOR class.+ (int4, int4) SET SCHEMA s
- ALTER OPERATOR FAMILY f USING btree RENAME TO g
- ALTER OPERATOR CLASS USING btree RENAME TO x  (error at USING)

#### decisionPoints [18]

**nonterminal**: opt_set_data (used by alter_table_cmd 2692 and alter_type_cmd 3388)

**line**: 10113

**problem**: opt_set_data has an empty alternative, and SET also starts other ALTER COLUMN subcommands.

**procedure**:

In alter_table_cmd, after ALTER [COLUMN] ColId: TYPE_P -> opt_set_data absent. SET with peek2 == DATA_P -> SET DATA, then require TYPE_P. SET with any other peek2 -> SET DEFAULT, NOT NULL, EXPRESSION, STATISTICS, '(', STORAGE, COMPRESSION, GENERATED or a SeqOptElem (state 4424). In alter_type_cmd, after ALTER ATTRIBUTE ColId: TYPE_P -> absent. SET must be followed by DATA_P, else error at that token (state 4544), and then TYPE_P.

**lookahead**: 2 tokens (SET, next)

##### examples (3)

- ALTER TABLE t ALTER COLUMN c SET DATA TYPE bigint
- ALTER TABLE t ALTER c SET DEFAULT 1
- ALTER TYPE comp ALTER ATTRIBUTE a SET TYPE int  (error at TYPE)


### precedenceUses (0)


### actionChecks (1)

#### actionChecks [1]

**line**: 10100

**nonterminal**: RenameStmt (alternative ALTER TYPE_P any_name RENAME ATTRIBUTE name TO name opt_drop_behavior, 10094)

**message**:

improper qualified name (too many dotted names): %s   (%s = NameListToString(any_name): the components joined by '.', unquoted, as lexed, i.e. lowercased unless quoted)

**sqlstate**: 42601

**position**: @3 = start of the first token of any_name (the type name)

**condition**:

makeRangeVarFromAnyName($3, @3) when any_name has more than 3 components. The error is raised when RenameStmt is reduced: right after CASCADE/RESTRICT, or, without them, after the following token has been read and opt_drop_behavior default-reduced (states 5110/5492). It therefore takes precedence over any syntax error at that following token. ALTER TYPE a.b.c.d RENAME TO e does not run this check and is accepted.


### notices (0)


### crossRefs (18)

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

### tests (30)

#### tests [1]

**sql**: DO 'a' 'b'

**expect**: accept

**reason**:

Two SCONST tokens on one line are not concatenated (no newline), so this is two dostmt_opt_items. Duplicate items are only rejected at execution.

#### tests [2]

**sql**: DO LANGUAGE SELECT 'x'

**expect**: reject

**reason**: LANGUAGE needs NonReservedWord_or_Sconst and SELECT is reserved: 42601 syntax error at or near "SELECT", position 13.

#### tests [3]

**sql**: CREATE CAST (int4 AS text) WITH FUNCTION f AS IMPLICIT

**expect**: accept

**reason**: Bare ColId alternative of function_with_argtypes (IDENT reduces to ColId before AS); AS IMPLICIT is cast_context.

#### tests [4]

**sql**: CREATE CAST (int AS timestamp with time zone) WITH INOUT AS ASSIGNMENT

**expect**: accept

**reason**: WITH before TIME is WITH_LA inside Typename (opt_timezone); WITH before INOUT stays plain WITH.

#### tests [5]

**sql**: CREATE CAST (int AS text) WITH ORDINALITY

**expect**: reject

**reason**:

The filter rewrites WITH to WITH_LA (next token ORDINALITY), and after ')' only WITH/WITHOUT are valid: syntax error at or near "WITH", position 27.

#### tests [6]

**sql**: CREATE CAST (int AS text) WITHOUT FUNCTION AS EXPLICIT

**expect**: reject

**reason**:

In cast_context, AS must be followed by IMPLICIT or ASSIGNMENT, and EXPLICIT is a plain IDENT: syntax error at or near "EXPLICIT", position 47.

#### tests [7]

**sql**: CREATE OR REPLACE CAST (int AS text) WITH INOUT

**expect**: reject

**reason**: CreateCastStmt has no opt_or_replace: syntax error at or near "CAST", position 19.

#### tests [8]

**sql**: DROP CAST IF EXISTS (int AS text) CASCADE

**expect**: accept

**reason**: opt_if_exists followed by opt_drop_behavior.

#### tests [9]

**sql**:

CREATE OR REPLACE TRANSFORM FOR int LANGUAGE plpgsql (TO SQL WITH FUNCTION g(internal), FROM SQL WITH FUNCTION f(internal))

**expect**: accept

**reason**: TO-first alternative (9400) with OR REPLACE.

#### tests [10]

**sql**: CREATE TRANSFORM FOR int LANGUAGE plpgsql (FROM SQL WITH FUNCTION f(internal), FROM SQL WITH FUNCTION g(internal))

**expect**: reject

**reason**: After 'FROM ... ,' only TO is valid: syntax error at or near "FROM" (the second FROM), position 80.

#### tests [11]

**sql**: REINDEX (VERBOSE) DATABASE CONCURRENTLY

**expect**: accept

**reason**: opt_single_name is empty after CONCURRENTLY, and the options list holds one bare option.

#### tests [12]

**sql**: REINDEX DATABASE CONCURRENTLY CONCURRENTLY

**expect**: reject

**reason**:

CONCURRENTLY is a type_func_name keyword, not a ColId, so opt_single_name is empty and the statement ends: syntax error at or near "CONCURRENTLY", position 31.

#### tests [13]

**sql**: REINDEX TABLE CONCURRENTLY

**expect**: reject

**reason**: CONCURRENTLY is taken as opt_concurrently and the qualified_name is missing: syntax error at end of input, position 27.

#### tests [14]

**sql**: ALTER TABLE if RENAME TO x

**expect**: accept

**reason**: IF not followed by EXISTS is the unreserved keyword used as the table name.

#### tests [15]

**sql**: ALTER TABLE IF EXISTS RENAME TO x

**expect**: reject

**reason**:

IF EXISTS is consumed and 'rename' becomes the relation name; TO cannot follow relation_expr: syntax error at or near "TO", position 30.

#### tests [16]

**sql**: ALTER TABLE t RENAME COLUMN TO x

**expect**: reject

**reason**: COLUMN is opt_column, so a ColId must follow, and TO is reserved: syntax error at or near "TO", position 29.

#### tests [17]

**sql**: ALTER FOREIGN TABLE ft RENAME CONSTRAINT c TO d

**expect**: reject

**reason**: FOREIGN TABLE only has RENAME TO and RENAME [COLUMN] col: syntax error at or near "CONSTRAINT", position 31.

#### tests [18]

**sql**: ALTER INDEX i SET SCHEMA s

**expect**: reject

**reason**:

There is no AlterObjectSchemaStmt alternative for INDEX, and SET leads only to alter_table_cmd SET forms: syntax error at or near "SCHEMA", position 19.

#### tests [19]

**sql**: ALTER FUNCTION f(int) SET SCHEMA x RESTRICT

**expect**: reject

**reason**:

SET SCHEMA followed by a ColId is AlterObjectSchemaStmt, which ends after the name: syntax error at or near "RESTRICT", position 36.

#### tests [20]

**sql**: ALTER FUNCTION f(int) SET SCHEMA 'x' RESTRICT

**expect**: accept

**reason**: SET SCHEMA followed by SCONST is set_rest_more inside AlterFunctionStmt, and RESTRICT is opt_restrict.

#### tests [21]

**sql**: ALTER AGGREGATE myagg RENAME TO x

**expect**: reject

**reason**: aggregate_with_argtypes requires aggr_args '(...)': syntax error at or near "RENAME", position 23.

#### tests [22]

**sql**: ALTER OPERATOR class.+ (int4, int4) SET SCHEMA s

**expect**: accept

**reason**: CLASS followed by '.' is a schema name in any_operator, not OPERATOR CLASS.

#### tests [23]

**sql**: ALTER MATERIALIZED VIEW IF EXISTS mv DEPENDS ON EXTENSION e

**expect**: reject

**reason**: AlterObjectDependsStmt has no IF EXISTS forms: syntax error at or near "DEPENDS", position 38.

#### tests [24]

**sql**: ALTER POLICY IF EXISTS p ON t USING (true)

**expect**: reject

**reason**: IF EXISTS exists only in the RENAME alternative (9652): syntax error at or near "USING", position 31.

#### tests [25]

**sql**: ALTER TYPE a.b.c.d RENAME ATTRIBUTE x TO y garbage

**expect**: reject

**reason**:

The RenameStmt action makeRangeVarFromAnyName runs on reduction, after opt_drop_behavior is default-reduced on 'garbage': 42601 'improper qualified name (too many dotted names): a.b.c.d', position 12. The syntax error at 'garbage' is never reported.

#### tests [26]

**sql**: ALTER TYPE a.b.c.d RENAME TO e

**expect**: accept

**reason**: Plain RENAME TO keeps any_name as a list; the parser has no length check here.

#### tests [27]

**sql**: ALTER TYPE comp ALTER ATTRIBUTE a SET TYPE int

**expect**: reject

**reason**: In alter_type_cmd, SET can only start opt_set_data 'SET DATA': syntax error at or near "TYPE", position 39.

#### tests [28]

**sql**: ALTER GROUP public

**expect**: reject

**reason**:

After ALTER GROUP RoleSpec, Bison default-reduces RoleId even at end of input: 42939 'role name "public" is reserved', position 13. This is not a syntax error.

#### tests [29]

**sql**: ALTER ROLE public

**expect**: accept

**reason**: For ROLE, RoleId is reduced only before RENAME; this is AlterRoleStmt with no options.

#### tests [30]

**sql**: ALTER USER u RENAME TO current_user

**expect**: reject

**reason**: RoleId check on the new name: 42939 'CURRENT_USER cannot be used as a role name here', position 24.


### notes (14)

- Verification: decisions and default reductions were checked against the REL_19_STABLE (4a80214270a) LALR automaton with bison 3.8.2 in WSL Ubuntu-26.04, with the report piped to stdout so no files were written. State numbers cited refer to that report. There is no %prec in 9284-10475, and bison --report=solved shows no precedence-resolved conflict in any of the 514 states that contain items of this chunk's rules (1262-1384). precedenceUses and notices are therefore empty.
- Statement entry points: DoStmt (DO), CreateCastStmt (CREATE CAST), DropCastStmt (DROP CAST), CreateTransformStmt (CREATE [OR REPLACE] TRANSFORM), DropTransformStmt (DROP TRANSFORM) and ReindexStmt (REINDEX) are fixed by their first 1-2 tokens. RenameStmt, AlterObjectSchemaStmt, AlterObjectDependsStmt and AlterTblSpcStmt can only be reached through a left-factored ALTER parser shared with the other ALTER statements. Create their CST node only after the suffix token(s) decide.
- Suffix sets after the designator, part 1 (any other token is a syntax error at it): AGGREGATE agg(args): RENAME|SET SCHEMA|OWNER. COLLATION: RENAME|SET SCHEMA|OWNER|REFRESH. CONVERSION: RENAME|SET SCHEMA|OWNER. DOMAIN: RENAME (TO|CONSTRAINT)|SET (SCHEMA|DEFAULT|NOT)|OWNER|ADD|DROP|VALIDATE. EXTENSION: SET SCHEMA|UPDATE|ADD|DROP, with no RENAME or OWNER. FOREIGN DATA WRAPPER: RENAME|OWNER|HANDLER|NO|VALIDATOR|CONNECTION|OPTIONS. [PROCEDURAL] LANGUAGE and SCHEMA: RENAME|OWNER. SERVER: RENAME|OWNER|VERSION|OPTIONS. PUBLICATION: RENAME|OWNER|SET|ADD|DROP. SUBSCRIPTION: RENAME|OWNER|SET|ADD|DROP|CONNECTION|SERVER|REFRESH|ENABLE|DISABLE|SKIP. EVENT TRIGGER: RENAME|OWNER|ENABLE|DISABLE. TABLESPACE: SET|RESET|RENAME|OWNER. DATABASE: RENAME|OWNER (OWNER TO is AlterOwnerStmt, OWNER [=] value is a createdb option)|SET|RESET|WITH|REFRESH|IDENT|CONNECTION|ENCODING|LOCATION|TABLESPACE|TEMPLATE|end of statement.
- Suffix sets, part 2: FUNCTION/PROCEDURE/ROUTINE: RENAME|OWNER|NO|DEPENDS|SET|RESET|CALLED|COST|EXTERNAL|IMMUTABLE|LEAKPROOF|NOT|PARALLEL|RETURNS|ROWS|SECURITY|STABLE|STRICT_P|SUPPORT|VOLATILE. OPERATOR op(args): SET (SCHEMA|'(')|OWNER, with no RENAME. OPERATOR CLASS x USING m: RENAME|SET SCHEMA|OWNER; OPERATOR FAMILY adds ADD|DROP. STATISTICS: RENAME|SET (SCHEMA|STATISTICS)|OWNER; STATISTICS IF EXISTS allows only SET STATISTICS. TEXT SEARCH PARSER/TEMPLATE: RENAME|SET SCHEMA; DICTIONARY adds OWNER|'('; CONFIGURATION adds OWNER|ADD|ALTER|DROP. TYPE: RENAME (TO|ATTRIBUTE|VALUE)|SET (SCHEMA|'(')|OWNER|ADD|ALTER|DROP. RULE x ON t: RENAME only. TRIGGER x ON t: RENAME|NO|DEPENDS. POLICY x ON t: RENAME|TO|USING|WITH|end of statement; POLICY IF EXISTS allows only RENAME. GROUP r: ADD|DROP, otherwise RoleId check then RENAME. ROLE/USER r: RENAME (with RoleId check)|IN|WITH|WITH_LA|SET|RESET|role options|end of statement.
- Suffix sets, part 3 (relations): TABLE [IF EXISTS] relation_expr: RENAME (TO|CONSTRAINT|COLUMN|ColId)|SET|ADD|ALTER|ATTACH|CLUSTER|DETACH|DISABLE|DROP|ENABLE|FORCE|INHERIT|NO|NOT|OF|OPTIONS|OWNER|REPLICA|RESET|VALIDATE. VIEW (qualified_name) and FOREIGN TABLE (relation_expr): the same without ATTACH/DETACH and without RENAME CONSTRAINT. MATERIALIZED VIEW: as VIEW, plus [NO] DEPENDS when there is no IF EXISTS. SEQUENCE: RENAME TO only, SET, the alter_table_cmd starters, and AS CACHE CYCLE INCREMENT LOGGED MAXVALUE MINVALUE OWNED RESTART SEQUENCE START UNLOGGED. INDEX: RENAME TO only, ATTACH, the alter_table_cmd starters, and [NO] DEPENDS; INDEX IF EXISTS drops ATTACH and DEPENDS. SET SCHEMA exists for TABLE, SEQUENCE, VIEW, MATVIEW and FOREIGN TABLE (including IF EXISTS) but not for INDEX.
- Default reductions never move the syntax-error token, but they let semantic actions run first. In this chunk, the RENAME ATTRIBUTE check (10100) fires before a syntax error on the next token. From other chunks, reached from here: RoleId after ALTER GROUP is a default reduction, so 'ALTER GROUP public' raises 42939 even at EOF. qualified_name (makeRangeVarFromQualifiedName/check_qualified_name) and function_with_argtypes ColId indirection (check_func_name) reduce on any lookahead. Example: 'ALTER TABLE a.b.c.d RENAME TO e' gives 'improper qualified name (too many dotted names): a.b.c.d' at position 13. 'ALTER INDEX a[1] RENAME TO b' gives 'syntax error at or near "RENAME"' via parser_yyerror at the lookahead.
- Lexer-error timing: Bison reads a lookahead only in non-consistent states. After CASCADE in RENAME ATTRIBUTE, and after the role in 'RENAME TO <role>', the check therefore fires before the next token is lexed. An RD parser with an eagerly filled lookahead buffer must keep lexer errors as error tokens and raise them only when the parser inspects that token. The base_yylex filter itself reads one token ahead after WITH/WITHOUT/NOT/NULLS/FORMAT/UIDENT/USCONST, exactly as PostgreSQL does.
- Lookahead-filter interactions: after CREATE CAST (...) only plain WITH/WITHOUT are valid. WITH_LA (before TIME/ORDINALITY) and WITHOUT_LA (before TIME) give an error at that token, whose text is 'WITH'/'WITHOUT'. The Typename inside a cast or transform may contain WITH_LA/WITHOUT_LA TIME ZONE. The transform 'WITH FUNCTION' is always plain WITH. FORMAT_LA is accepted as a utility_option_name in REINDEX (...). USCONST (converted to SCONST) is valid wherever Sconst is, e.g. DO code and DO LANGUAGE 'x'.
- Here 'accept' means raw_parser succeeds. These forms parse but fail later: DO with duplicate or missing code/LANGUAGE items ('DO LANGUAGE plpgsql' parses); bare function names without an argument list in CREATE CAST, CREATE TRANSFORM and ALTER FUNCTION/PROCEDURE/ROUTINE (args_unspecified); any_name with more than 3 parts in every RENAME/SET SCHEMA form except RENAME ATTRIBUTE; REINDEX SYSTEM CONCURRENTLY; ALTER ROLE public; ALTER TABLE ONLY t / t* RENAME|SET SCHEMA (relation_expr; VIEW, INDEX, SEQUENCE and MATVIEW take qualified_name, so ONLY and '*' are errors there); CREATE CAST (SETOF int AS text).
- Clause order: CONCURRENTLY comes before the name ('REINDEX TABLE t CONCURRENTLY' is an error at CONCURRENTLY). IF EXISTS comes before the designator. opt_no directly precedes DEPENDS. CASCADE/RESTRICT is allowed only after RENAME ATTRIBUTE ('ALTER TABLE t RENAME TO u CASCADE' is an error at CASCADE). In DropCastStmt and DropTransformStmt opt_drop_behavior comes last.
- CST: opt_column, opt_no, the reindex targets, CONCURRENTLY and PROCEDURAL are single (optional) tokens. opt_if_exists and the inline IF_P EXISTS of RenameStmt/AlterObjectSchemaStmt can share one IfExistsClauseSyntax. Alternatives within RenameStmt, AlterObjectSchemaStmt and AlterObjectDependsStmt differ only in kind tokens and designator shape. One node per statement with ObjectKind derived from the tokens and a closed ObjectDesignatorSyntax union (AnyName, Name, QualifiedName, RelationExpr, FunctionWithArgs, AggregateWithArgs, OperatorWithArgs, RoleSpec, NameOnTable, NameUsingMethod) is enough. DefElem locations: DO items use @1 of each item; ReindexStmt's synthetic 'concurrently' DefElem uses the CONCURRENTLY token.
- Definition lines of cross-referenced nonterminals: opt_single_name 1133, opt_concurrently 1143, opt_drop_behavior 1153, opt_utility_option_list 1159, NonReservedWord_or_Sconst 1963, reloptions 3139, opt_procedural 5241, any_name 7206, opt_or_replace 8559, function_with_argtypes 8579, aggregate_with_argtypes 8834, operator_with_argtypes 9264, relation_expr 14192, Typename 14729, qualified_name 17607, name 17625, Sconst 17751, RoleId 17759 (RoleSpec 17800). Usage of this chunk's helpers: opt_if_exists is used only by DropCastStmt/DropTransformStmt, opt_no only by AlterObjectDependsStmt, opt_column also by alter_table_cmd (2497-2708), opt_set_data by alter_table_cmd 2692 and alter_type_cmd 3388. AlterOperatorStmt (next chunk, from 10476) shares the prefix 'ALTER OPERATOR operator_with_argtypes SET' with 10258.
- Keyword facts used above (kwlist.h, identical in REL_19): IF, CLASS, FAMILY, MAPPING, SCHEMA, RENAME, DEPENDS, NO, SET, DATA, INDEX, SYSTEM, DATABASE, LANGUAGE, SQL, TRANSFORM, ATTRIBUTE, IMPLICIT and ASSIGNMENT are unreserved. INOUT, NONE and EXISTS are col_name keywords. CONCURRENTLY is a type_func_name keyword. TABLE, COLUMN, CONSTRAINT and TO are reserved. EXPLICIT is not a keyword.
- The relayed user message says libreadline-dev and pkg-config are now available. WSL Ubuntu-26.04 also has bison 3.8.2, flex, gcc and make, which is enough to build REL_19 and verify these tests against raw_parser. Nothing was built or written in this read-only task.
