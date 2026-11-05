# Grammar spec, chunk 05: `generic_option_elem` … `CreateOpClassStmt`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 5](../planning/workflows/gram19-rd-spec/agents/05-spec-5-generic-option-elem.md) and its adversarial review [verify 5](../planning/workflows/gram19-rd-spec/agents/20-verify-5-generic-option-elem.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-05-nn`, `PREC-05-nn`, `CHK-05-nn`, `T-05-nnn`, `N-05-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **67 nonterminals** (gram.y lines 5641–6779), 28 decision procedures, 2 precedence entries, 13 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `generic_option_elem`

gram.y 5641 · role: option

- **Summary:** One FDW generic option: ColLabel name followed by a string literal. Element of OPTIONS (...) lists; also reused by alter_generic_option_elem (5620).
- **Node mapping:** GenericOptionSyntax(Name: ColLabel token, Value: SCONST token)
- **FIRST:** IDENT | any keyword (ColLabel)

### `generic_option_name`

gram.y 5648 · role: name

*Corrected by review item R-05-OC-8.*

- **Summary:** Option name = ColLabel: an identifier or ANY keyword, including reserved ones (user, from) and unreserved ones (set, drop).
- **Node mapping:** token (inline in GenericOptionSyntax / AlterGenericOptionSyntax)
- **FIRST:** IDENT | any keyword

### `generic_option_arg`

gram.y 5653 · role: other

- **Summary:** Option value. Only Sconst is allowed; numbers and identifiers are syntax errors.
- **Node mapping:** token (SCONST), inline in GenericOptionSyntax
- **FIRST:** SCONST

### `CreateForeignServerStmt`

gram.y 5664 · role: statement

- **Summary:** CREATE SERVER [IF NOT EXISTS] name [TYPE 's'] [VERSION 's'|NULL] FOREIGN DATA WRAPPER name [OPTIONS (...)], in fixed order.
- **Node mapping:** CreateServerStatementSyntax
- **FIRST:** CREATE (then SERVER)

### `opt_type`

gram.y 5692 · role: clause

- **Summary:** Optional TYPE Sconst clause of CREATE SERVER.
- **Node mapping:** ServerTypeClauseSyntax? (TypeKeyword, SCONST)
- **FIRST:** TYPE_P | ε (follow: VERSION_P, FOREIGN)

### `foreign_server_version`

gram.y 5698 · role: clause

- **Summary:** VERSION followed by a string constant or NULL.
- **Node mapping:** ServerVersionClauseSyntax(VersionKeyword, Value: SCONST | NULL_P token)
- **FIRST:** VERSION_P

### `opt_foreign_server_version`

gram.y 5703 · role: clause

- **Summary:** Optional foreign_server_version in CREATE SERVER.
- **Node mapping:** inline in CreateServerStatementSyntax (ServerVersionClauseSyntax?)
- **FIRST:** VERSION_P | ε (follow: FOREIGN)

### `AlterForeignServerStmt`

gram.y 5715 · role: statement

- **Summary:** ALTER SERVER name VERSION ... [OPTIONS (...)] or ALTER SERVER name OPTIONS (...). At least one clause is required.
- **Node mapping:** AlterServerStatementSyntax(Version?: ServerVersionClauseSyntax, Options?: AlterGenericOptionsClauseSyntax)
- **FIRST:** ALTER (then SERVER name VERSION_P | OPTIONS)

### `CreateForeignTableStmt`

gram.y 5751 · role: statement

- **Summary:** CREATE FOREIGN TABLE [IF NOT EXISTS] qname, then either ([elems]) [INHERITS (...)] or PARTITION OF qname [(...)] bound, then SERVER name [OPTIONS].
- **Node mapping:** CreateForeignTableStatementSyntax (body: TableElementListSyntax + InheritsClauseSyntax? | PartitionOfClauseSyntax)
- **FIRST:** CREATE (then FOREIGN TABLE)

### `ImportForeignSchemaStmt`

gram.y 5849 · role: statement

- **Summary:** IMPORT FOREIGN SCHEMA name [LIMIT TO|EXCEPT (rels)] FROM SERVER name INTO name [OPTIONS (...)].
- **Node mapping:** ImportForeignSchemaStatementSyntax
- **FIRST:** IMPORT_P

### `import_qualification_type`

gram.y 5865 · role: option

- **Summary:** LIMIT TO (two tokens) or EXCEPT.
- **Node mapping:** inline in ImportQualificationSyntax (KindKeyword, ToKeyword?)
- **FIRST:** LIMIT | EXCEPT

### `import_qualification`

gram.y 5870 · role: clause

- **Summary:** Optional table filter: kind '(' relation_expr_list ')'. relation_expr accepts ONLY x, ONLY (x) and x \*.
- **Node mapping:** ImportQualificationSyntax? (kind tokens, '(' SeparatedSyntaxList\<RelationExpressionSyntax> ')')
- **FIRST:** LIMIT | EXCEPT | ε (follow: FROM)

### `CreateUserMappingStmt`

gram.y 5895 · role: statement

- **Summary:** CREATE USER MAPPING [IF NOT EXISTS] FOR auth_ident SERVER name [OPTIONS (...)].
- **Node mapping:** CreateUserMappingStatementSyntax
- **FIRST:** CREATE USER MAPPING (then FOR | IF_P)

### `auth_ident`

gram.y 5918 · role: name

- **Summary:** RoleSpec (name/public, CURRENT_ROLE, CURRENT_USER, SESSION_USER) or reserved USER, which means CURRENT_USER.
- **Node mapping:** RoleSpecificationSyntax (single token; USER allowed only in this context)
- **FIRST:** IDENT | unreserved | col_name | type_func_name | CURRENT_ROLE | CURRENT_USER | SESSION_USER | USER

### `DropUserMappingStmt`

gram.y 5931 · role: statement

- **Summary:** DROP USER MAPPING [IF EXISTS] FOR auth_ident SERVER name. There is no CASCADE/RESTRICT.
- **Node mapping:** DropUserMappingStatementSyntax
- **FIRST:** DROP USER MAPPING (then FOR | IF_P)

### `AlterUserMappingStmt`

gram.y 5958 · role: statement

- **Summary:** ALTER USER MAPPING FOR auth_ident SERVER name OPTIONS (...). OPTIONS is mandatory and there is no IF EXISTS form.
- **Node mapping:** AlterUserMappingStatementSyntax
- **FIRST:** ALTER USER MAPPING FOR

### `CreatePolicyStmt`

gram.y 5982 · role: statement

- **Summary:** CREATE POLICY name ON qualified_name [AS ident] [FOR cmd] [TO roles] [USING (e)] [WITH CHECK (e)], in strict order.
- **Node mapping:** CreatePolicyStatementSyntax
- **FIRST:** CREATE (then POLICY)

### `AlterPolicyStmt`

gram.y 6000 · role: statement

- **Summary:** ALTER POLICY name ON qualified_name [TO roles] [USING (e)] [WITH CHECK (e)]. All clauses are optional, so the bare form is accepted.
- **Node mapping:** AlterPolicyStatementSyntax
- **FIRST:** ALTER (then POLICY)

### `RowSecurityOptionalExpr`

gram.y 6015 · role: clause

- **Summary:** Optional USING ( a_expr ).
- **Node mapping:** PolicyUsingClauseSyntax?
- **FIRST:** USING | ε

### `RowSecurityOptionalWithCheck`

gram.y 6020 · role: clause

- **Summary:** Optional WITH CHECK ( a_expr ). WITH stays plain WITH (not WITH_LA) before CHECK.
- **Node mapping:** PolicyWithCheckClauseSyntax?
- **FIRST:** WITH | ε

### `RowSecurityDefaultToRole`

gram.y 6025 · role: clause

- **Summary:** Optional TO role_list in CREATE POLICY. Absent means PUBLIC, but only as a semantic default.
- **Node mapping:** PolicyRolesClauseSyntax? (ToKeyword, SeparatedSyntaxList\<RoleSpecificationSyntax>)
- **FIRST:** TO | ε

### `RowSecurityOptionalToRole`

gram.y 6030 · role: clause

- **Summary:** Optional TO role_list in ALTER POLICY. Absent means unchanged.
- **Node mapping:** PolicyRolesClauseSyntax? (shared with CREATE POLICY)
- **FIRST:** TO | ε

### `RowSecurityDefaultPermissive`

gram.y 6035 · role: clause

- **Summary:** Optional AS IDENT. The IDENT must be permissive or restrictive and is checked at once; keywords are syntax errors.
- **Node mapping:** PolicyKindClauseSyntax? (AsKeyword, Identifier token)
- **FIRST:** AS | ε

### `RowSecurityDefaultForCmd`

gram.y 6053 · role: clause

- **Summary:** Optional FOR row_security_cmd. Semantic default is 'all'.
- **Node mapping:** PolicyCommandClauseSyntax? (ForKeyword, CommandKeyword)
- **FIRST:** FOR | ε

### `row_security_cmd`

gram.y 6058 · role: option

- **Summary:** ALL | SELECT | INSERT | UPDATE | DELETE.
- **Node mapping:** token
- **FIRST:** ALL, SELECT, INSERT, UPDATE, DELETE_P

### `CreateAmStmt`

gram.y 6073 · role: statement

- **Summary:** CREATE ACCESS METHOD name TYPE {INDEX|TABLE} HANDLER handler_name. The handler is name plus any number of .ColLabel parts.
- **Node mapping:** CreateAccessMethodStatementSyntax
- **FIRST:** CREATE (then ACCESS METHOD)

### `am_type`

gram.y 6084 · role: option

- **Summary:** INDEX or TABLE.
- **Node mapping:** token
- **FIRST:** INDEX, TABLE

### `CreateTrigStmt`

gram.y 6096 · role: statement

- **Summary:** CREATE [OR REPLACE] TRIGGER ... EXECUTE f(args), or CREATE [OR REPLACE] CONSTRAINT TRIGGER name AFTER ... FOR EACH ROW ..., which has action checks.
- **Node mapping:** CreateTriggerStatementSyntax | CreateConstraintTriggerStatementSyntax (both share TriggerEventSyntax list, TriggerWhenClauseSyntax, TriggerExecuteClauseSyntax)
- **FIRST:** CREATE (then [OR REPLACE] TRIGGER | CONSTRAINT)

### `TriggerActionTime`

gram.y 6172 · role: option

- **Summary:** BEFORE | AFTER | INSTEAD OF.
- **Node mapping:** TriggerTimingSyntax(Keyword, OfKeyword?)
- **FIRST:** BEFORE, AFTER, INSTEAD

### `TriggerEvents`

gram.y 6178 · role: list

- **Summary:** OR-separated TriggerOneEvent list. A repeated event kind raises parser_yyerror("duplicate trigger events specified").
- **Node mapping:** SeparatedSyntaxList\<TriggerEventSyntax> (separator OR)
- **FIRST:** INSERT, DELETE_P, UPDATE, TRUNCATE

### `TriggerOneEvent`

gram.y 6202 · role: clause

- **Summary:** INSERT | DELETE | UPDATE [OF columnList] | TRUNCATE.
- **Node mapping:** TriggerEventSyntax(EventKeyword, OfKeyword?, SeparatedSyntaxList\<ColumnNameSyntax>)
- **FIRST:** INSERT, DELETE_P, UPDATE, TRUNCATE

### `TriggerReferencing`

gram.y 6215 · role: clause

- **Summary:** Optional REFERENCING followed by one or more transition-relation declarations.
- **Node mapping:** TriggerReferencingClauseSyntax?
- **FIRST:** REFERENCING | ε (follow: FOR, WHEN, EXECUTE)

### `TriggerTransitions`

gram.y 6220 · role: list

- **Summary:** One or more TriggerTransition, with no separator.
- **Node mapping:** SyntaxList\<TriggerTransitionSyntax>
- **FIRST:** NEW, OLD

### `TriggerTransition`

gram.y 6225 · role: clause

- **Summary:** {NEW|OLD} {TABLE|ROW} [AS] ColId.
- **Node mapping:** TriggerTransitionSyntax(OldOrNew, TableOrRow, AsKeyword?, Name)
- **FIRST:** NEW, OLD

### `TransitionOldOrNew`

gram.y 6237 · role: option

- **Summary:** NEW or OLD.
- **Node mapping:** token
- **FIRST:** NEW, OLD

### `TransitionRowOrTable`

gram.y 6242 · role: option

- **Summary:** TABLE or ROW. ROW parses and is rejected later; leaving it out is a syntax error.
- **Node mapping:** token
- **FIRST:** TABLE, ROW

### `TransitionRelName`

gram.y 6255 · role: name

- **Summary:** Transition relation name. It is a ColId, so NEW and OLD are themselves valid names.
- **Node mapping:** token (ColId)
- **FIRST:** IDENT | unreserved | col_name

### `TriggerForSpec`

gram.y 6259 · role: clause

- **Summary:** Optional FOR [EACH] {ROW|STATEMENT}. Absent means statement level.
- **Node mapping:** TriggerForEachClauseSyntax? (ForKeyword, EachKeyword?, RowOrStatementKeyword)
- **FIRST:** FOR | ε (follow: WHEN, EXECUTE)

### `TriggerForOptEach`

gram.y 6274 · role: option

- **Summary:** Optional noise word EACH.
- **Node mapping:** token? (inline in TriggerForEachClauseSyntax)
- **FIRST:** EACH | ε

### `TriggerForType`

gram.y 6279 · role: option

- **Summary:** ROW or STATEMENT.
- **Node mapping:** token
- **FIRST:** ROW, STATEMENT

### `TriggerWhen`

gram.y 6284 · role: clause

- **Summary:** Optional WHEN ( a_expr ).
- **Node mapping:** TriggerWhenClauseSyntax?
- **FIRST:** WHEN | ε (follow: EXECUTE)

### `FUNCTION_or_PROCEDURE`

gram.y 6289 · role: option

- **Summary:** FUNCTION, or legacy PROCEDURE, after EXECUTE in triggers and event triggers.
- **Node mapping:** token
- **FIRST:** FUNCTION, PROCEDURE

### `TriggerFuncArgs`

gram.y 6294 · role: list

- **Summary:** Possibly empty comma list of TriggerFuncArg. Because the left recursion sits on an empty base, a leading comma is legal: f(, 'a').
- **Node mapping:** SeparatedSyntaxList\<TriggerArgumentSyntax> plus an optional LeadingComma token in TriggerExecuteClauseSyntax
- **FIRST:** ICONST, FCONST, SCONST, IDENT, any keyword, ',' | ε (follow: ')')

### `TriggerFuncArg`

gram.y 6300 · role: other

- **Summary:** Unsigned ICONST (re-printed with %d), FCONST, Sconst, or any ColLabel. All are stored as strings.
- **Node mapping:** TriggerArgumentSyntax(Token)
- **FIRST:** ICONST, FCONST, SCONST, IDENT, any keyword

### `OptConstrFromTable`

gram.y 6310 · role: clause

- **Summary:** Optional FROM qualified_name (the referenced table) of a constraint trigger.
- **Node mapping:** ConstraintTriggerFromClauseSyntax?
- **FIRST:** FROM | ε

### `ConstraintAttributeSpec`

gram.y 6315 · role: list

- **Summary:** Zero or more ConstraintAttributeElem. The bitmask is checked for conflicts after each element (6320-6342).
- **Node mapping:** SyntaxList\<ConstraintAttributeSyntax>
- **FIRST:** NOT, DEFERRABLE, INITIALLY, NO, ENFORCED | ε

### `ConstraintAttributeElem`

gram.y 6345 · role: option

- **Summary:** NOT DEFERRABLE | DEFERRABLE | INITIALLY IMMEDIATE | INITIALLY DEFERRED | NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED.
- **Node mapping:** ConstraintAttributeSyntax(FirstKeyword, SecondKeyword?)
- **FIRST:** NOT (raw NOT only, never NOT_LA), DEFERRABLE, INITIALLY, NO, ENFORCED

### `CreateEventTrigStmt`

gram.y 6365 · role: statement

- **Summary:** CREATE EVENT TRIGGER name ON ColLabel [WHEN filters] EXECUTE {FUNCTION|PROCEDURE} func_name '(' ')'. No arguments are allowed.
- **Node mapping:** CreateEventTriggerStatementSyntax
- **FIRST:** CREATE (then EVENT TRIGGER)

### `event_trigger_when_list`

gram.y 6391 · role: list

- **Summary:** AND-separated filter items.
- **Node mapping:** SeparatedSyntaxList\<EventTriggerFilterSyntax> (separator AND)
- **FIRST:** ColId (IDENT | unreserved | col_name)

### `event_trigger_when_item`

gram.y 6398 · role: clause

- **Summary:** ColId IN ( SCONST, ... ).
- **Node mapping:** EventTriggerFilterSyntax(Variable, InKeyword, '(' values ')')
- **FIRST:** IDENT | unreserved | col_name

### `event_trigger_value_list`

gram.y 6403 · role: list

- **Summary:** Non-empty comma list of SCONST.
- **Node mapping:** SeparatedSyntaxList\<StringLiteralSyntax>
- **FIRST:** SCONST

### `AlterEventTrigStmt`

gram.y 6410 · role: statement

- **Summary:** ALTER EVENT TRIGGER name {ENABLE [REPLICA|ALWAYS] | DISABLE}.
- **Node mapping:** AlterEventTriggerStatementSyntax
- **FIRST:** ALTER (then EVENT TRIGGER name ENABLE_P | DISABLE_P)

### `enable_trigger`

gram.y 6421 · role: option

- **Summary:** ENABLE | ENABLE REPLICA | ENABLE ALWAYS | DISABLE.
- **Node mapping:** inline in AlterEventTriggerStatementSyntax (StateKeyword, ModeKeyword?)
- **FIRST:** ENABLE_P, DISABLE_P

### `CreateAssertionStmt`

gram.y 6435 · role: statement

- **Summary:** CREATE ASSERTION any_name CHECK ( a_expr ) ConstraintAttributeSpec. Reducing it always raises 'not yet implemented'.
- **Node mapping:** CreateAssertionStatementSyntax
- **FIRST:** CREATE (then ASSERTION)

### `DefineStmt`

gram.y 6455 · role: statement

- **Summary:** CREATE [OR REPLACE] AGGREGATE (new or old style), CREATE OPERATOR, CREATE TYPE (base/shell/composite/enum/range), CREATE TEXT SEARCH x, CREATE COLLATION.
- **Node mapping:** CreateAggregateStatementSyntax | CreateOperatorStatementSyntax | CreateTypeStatementSyntax (Body?: BaseTypeBody | CompositeTypeBody | EnumTypeBody | RangeTypeBody) | CreateTextSearchObjectStatementSyntax | CreateCollationStatementSyntax
- **FIRST:** CREATE (then OR REPLACE AGGREGATE | AGGREGATE | OPERATOR | TYPE_P | TEXT_P SEARCH | COLLATION)

### `definition`

gram.y 6624 · role: clause

- **Summary:** '(' def_list ')' with at least one element.
- **Node mapping:** DefinitionListSyntax(OpenParen, SeparatedSyntaxList\<DefinitionElementSyntax>, CloseParen)
- **FIRST:** '('

### `def_list`

gram.y 6627 · role: list

- **Summary:** Comma list of def_elem.
- **Node mapping:** SeparatedSyntaxList\<DefinitionElementSyntax>
- **FIRST:** IDENT | any keyword

### `def_elem`

gram.y 6631 · role: option

- **Summary:** ColLabel [ '=' def_arg ].
- **Node mapping:** DefinitionElementSyntax(Name, EqualsToken?, Value?: DefinitionArgumentSyntax)
- **FIRST:** IDENT | any keyword

### `def_arg`

gram.y 6642 · role: expression

- **Summary:** Option value: func_type (including %TYPE and SETOF), a reserved keyword, an operator or OPERATOR(op), a signed number, a string, or NONE.
- **Node mapping:** DefinitionArgumentSyntax (closed: TypeNameDefinitionArgument | KeywordDefinitionArgument | OperatorDefinitionArgument | NumericDefinitionArgument | StringDefinitionArgument)
- **FIRST:** IDENT, unreserved (incl. OPERATOR, DOUBLE_P), type_func_name, all reserved keywords, NONE, SETOF, BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR, Op, + - \* / % ^ \< > =, LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS, ICONST, FCONST, SCONST

### `old_aggr_definition`

gram.y 6650 · role: clause

- **Summary:** Pre-8.2 aggregate body: '(' old_aggr_list ')'.
- **Node mapping:** DefinitionListSyntax (in CreateAggregateStatementSyntax with Arguments absent)
- **FIRST:** '('

### `old_aggr_list`

gram.y 6653 · role: list

- **Summary:** Comma list of old_aggr_elem.
- **Node mapping:** SeparatedSyntaxList\<DefinitionElementSyntax>
- **FIRST:** IDENT

### `old_aggr_elem`

gram.y 6662 · role: option

- **Summary:** IDENT '=' def_arg. The name must be a plain or quoted identifier, never a keyword.
- **Node mapping:** DefinitionElementSyntax (Name is IDENT; '=' and Value required)
- **FIRST:** IDENT

### `opt_enum_val_list`

gram.y 6668 · role: list

- **Summary:** Possibly empty list of enum labels.
- **Node mapping:** inline in EnumTypeBodySyntax (possibly empty SeparatedSyntaxList\<StringLiteralSyntax>)
- **FIRST:** SCONST | ε (follow: ')')

### `enum_val_list`

gram.y 6673 · role: list

- **Summary:** Comma list of Sconst labels.
- **Node mapping:** SeparatedSyntaxList\<StringLiteralSyntax>
- **FIRST:** SCONST

### `AlterEnumStmt`

gram.y 6685 · role: statement

- **Summary:** ALTER TYPE any_name: ADD VALUE [IF NOT EXISTS] 's' [BEFORE|AFTER 's'], or RENAME VALUE 's' TO 's', or DROP VALUE 's' (always an error).
- **Node mapping:** AlterEnumStatementSyntax(Action: AddEnumValueSyntax | RenameEnumValueSyntax | DropEnumValueSyntax)
- **FIRST:** ALTER (then TYPE_P any_name {ADD_P|RENAME|DROP} VALUE_P)

### `opt_if_not_exists`

gram.y 6763 · role: clause

- **Summary:** Optional IF NOT EXISTS. Only ALTER TYPE ... ADD VALUE uses it.
- **Node mapping:** IfNotExistsClauseSyntax?
- **FIRST:** IF_P | ε (follow: SCONST)

### `CreateOpClassStmt`

gram.y 6779 · role: statement

- **Summary:** CREATE OPERATOR CLASS any_name [DEFAULT] FOR TYPE Typename USING name [FAMILY any_name] AS opclass_item_list.
- **Node mapping:** CreateOperatorClassStatementSyntax
- **FIRST:** CREATE OPERATOR CLASS (next token not '.')

## Decision procedures

### DP-05-01 · generic_option_name / generic_option_elem (consumed by alter_generic_option_elem 5620) · gram.y 5648

*Corrected by review item R-05-OC-9.*

- **Problem:** SET, ADD_P and DROP are unreserved keywords, so they are valid option names (ColLabel) and also action prefixes in ALTER ... OPTIONS. Bison states 3710 (DROP .) and 3711 (SET .) default-reduce the keyword to unreserved_keyword on every token they do not shift; they do not reduce only when the next token is SCONST. The RD procedure still reports errors at the same token.
- **Lookahead:** 2
- **Procedure:** For an alter option element: if cur is SET or ADD_P and peek(1) is SCONST, parse GenericOption(name=cur, value). If cur is SET or ADD_P otherwise, consume cur as the action keyword and parse ColLabel SCONST. If cur is DROP and peek(1) is SCONST, parse GenericOption(name=drop, value); otherwise consume DROP and require a ColLabel only. Any other cur starts a plain GenericOption. When peek(1) is invalid, both branches report it at peek(1), as Bison does.
- **Examples:**
  - ALTER SERVER s OPTIONS (SET 'v')  -- option named set
  - ALTER SERVER s OPTIONS (SET set 'q', DROP drop)
  - ALTER SERVER s OPTIONS (DROP a 'b')  -- syntax error at or near "'b'"

### DP-05-02 · CreateForeignServerStmt / CreateForeignTableStmt / DefineStmt(COLLATION) · gram.y 5677

- **Problem:** IF_P is unreserved, so it either starts IF NOT EXISTS or is the object name (ColId). Bison states 1126/1891/1101 shift NOT after IF; otherwise they reduce IF to ColId.
- **Lookahead:** 2
- **Procedure:** After CREATE SERVER, CREATE FOREIGN TABLE or CREATE COLLATION: if cur is IF_P and peek(1) is NOT (raw NOT; NOT_LA does not count), consume IF and NOT, expect EXISTS, then parse the name. Otherwise parse name / qualified_name / any_name with IF as an ordinary ColId.
- **Examples:**
  - CREATE SERVER if FOREIGN DATA WRAPPER w  -- server named if
  - CREATE COLLATION if FROM "C"
  - CREATE SERVER IF NOT s FOREIGN DATA WRAPPER w  -- syntax error at or near "s"

### DP-05-03 · CreateForeignTableStmt · gram.y 5751

- **Problem:** Two bodies share the prefix CREATE FOREIGN TABLE [IF NOT EXISTS] qualified_name, and CREATE FOREIGN also starts CreateFdwStmt (5530).
- **Lookahead:** 1
- **Procedure:** After CREATE FOREIGN: TABLE selects this rule; DATA_P selects CreateFdwStmt. After qualified_name: '(' parses OptTableElementList ')' then an optional INHERITS '(' qualified_name_list ')'. PARTITION parses OF qualified_name, an optional '(' TypedTableElementList ')', then PartitionBoundSpec. Any other token is a syntax error at cur. Then require SERVER name and an optional OPTIONS (...). No other CREATE TABLE clauses exist here.
- **Examples:**
  - CREATE FOREIGN TABLE t () SERVER s
  - CREATE FOREIGN TABLE ft PARTITION OF p DEFAULT SERVER s
  - CREATE FOREIGN TABLE t (a int) INHERITS (p) PARTITION BY RANGE (a) SERVER s  -- syntax error at or near "PARTITION"

### DP-05-04 · CreateUserMappingStmt (vs CreateUserStmt 1373) · gram.y 5895

- **Problem:** MAPPING is unreserved, so CREATE USER MAPPING ... can create a role named mapping. Bison state 1135 shifts FOR/IF_P after MAPPING and otherwise reduces MAPPING to RoleId.
- **Lookahead:** 2
- **Procedure:** After CREATE USER: if cur is MAPPING and peek(1) is FOR or IF_P, parse CreateUserMappingStmt (IF must be followed by NOT EXISTS). Otherwise parse CreateUserStmt with the role name token MAPPING.
- **Examples:**
  - CREATE USER mapping
  - CREATE USER mapping WITH superuser
  - CREATE USER MAPPING IF NOT EXISTS FOR USER SERVER s

### DP-05-05 · DropUserMappingStmt (vs DropRoleStmt 1483/1491) · gram.y 5931

- **Problem:** DROP USER MAPPING can also start a role list. Bison state 1203 shifts FOR/IF_P after MAPPING and otherwise reduces it to RoleSpec.
- **Lookahead:** 2
- **Procedure:** After DROP USER: if cur is MAPPING and peek(1) is FOR or IF_P, parse DropUserMappingStmt; otherwise parse DropRoleStmt. DROP USER IF EXISTS mapping is DropRoleStmt because IF_P comes before MAPPING. DropUserMappingStmt ends after SERVER name.
- **Examples:**
  - DROP USER mapping, x
  - DROP USER MAPPING IF EXISTS FOR public SERVER s
  - DROP USER MAPPING FOR u SERVER s CASCADE  -- syntax error at or near "CASCADE"

### DP-05-06 · AlterUserMappingStmt (vs AlterRoleStmt 1401, AlterRoleSetStmt 1436, RenameStmt) · gram.y 5958

- **Problem:** ALTER USER MAPPING can name a role called mapping. Only FOR selects the user mapping (state 1040); there is no IF EXISTS form.
- **Lookahead:** 2
- **Procedure:** After ALTER USER: if cur is MAPPING and peek(1) is FOR, parse AlterUserMappingStmt. Otherwise parse the role statements with MAPPING as the RoleSpec.
- **Examples:**
  - ALTER USER mapping RENAME TO m2
  - ALTER USER MAPPING FOR CURRENT_USER SERVER s OPTIONS (DROP password)
  - ALTER USER MAPPING IF EXISTS FOR u SERVER s OPTIONS (x 'y')  -- syntax error at or near "IF"

### DP-05-07 · AlterForeignServerStmt · gram.y 5715

- **Problem:** ALTER SERVER name is shared with AlterOwnerStmt (10713) and RenameStmt (9703). VERSION and OPTIONS are each optional, but at least one is required.
- **Lookahead:** 1
- **Procedure:** After ALTER SERVER name: VERSION_P parses foreign_server_version and then an optional OPTIONS. OPTIONS parses alter_generic_options. OWNER and RENAME go to other chunks. Anything else, including end of input, is a syntax error at cur.
- **Examples:**
  - ALTER SERVER s VERSION '2'
  - ALTER SERVER s VERSION '1' OPTIONS (ADD a 'b')
  - ALTER SERVER s  -- syntax error at end of input

### DP-05-08 · import_qualification · gram.y 5870

- **Problem:** Optional element whose FIRST set is {LIMIT, EXCEPT} and whose follower is FROM. LIMIT must be followed by TO.
- **Lookahead:** 1
- **Procedure:** If cur is LIMIT, consume it and expect TO. If cur is EXCEPT, consume it. Then parse '(' relation_expr_list ')'; relation_expr allows qualified_name, qualified_name '\*', ONLY qualified_name and ONLY '(' qualified_name ')'. Any other cur means the clause is empty.
- **Examples:**
  - IMPORT FOREIGN SCHEMA rs EXCEPT (a) FROM SERVER s INTO public
  - IMPORT FOREIGN SCHEMA rs LIMIT TO (ONLY a, b \*, ONLY (c)) FROM SERVER s INTO public
  - IMPORT FOREIGN SCHEMA rs LIMIT (a) FROM SERVER s INTO public  -- syntax error at or near "("

### DP-05-09 · AlterPolicyStmt (vs RenameStmt 9641/9652) · gram.y 6000

- **Problem:** ALTER POLICY IF EXISTS ... RENAME is a RenameStmt, but IF_P is also a valid policy name. After ON qualified_name, RENAME selects RenameStmt, and every AlterPolicy clause is optional.
- **Lookahead:** 2
- **Procedure:** After ALTER POLICY: if cur is IF_P and peek(1) is EXISTS, parse the RenameStmt IF EXISTS form (state 1014); otherwise parse a name. After ON qualified_name: RENAME selects RenameStmt (RENAME TO name). Otherwise parse AlterPolicyStmt: optional TO role_list, optional USING '(' a_expr ')', optional WITH CHECK '(' a_expr ')', in that order; all may be absent.
- **Examples:**
  - ALTER POLICY p ON t
  - ALTER POLICY if ON t RENAME TO q
  - ALTER POLICY IF EXISTS p ON t RENAME TO q

### DP-05-10 · CreatePolicyStmt / RowSecurityDefaultPermissive · gram.y 5982

*Corrected by review item R-05-OC-5.*

- **Problem:** Five optional clauses in fixed order, with disjoint FIRST tokens. AS accepts only an IDENT token (not a ColId), and the action validates its value.
- **Lookahead:** 1
- **Procedure:** After ON qualified_name: if cur is AS, consume it and require token kind IDENT (any keyword, even unreserved, is a syntax error at that keyword). Immediately, before peeking further, check that the value is permissive or restrictive; otherwise raise the 6043 error. (When the IDENT is a U& identifier, base_yylex has already lexed the next token to look for UESCAPE, so a lexer error there comes first: CHK-05-01, T-05-035.) Then, if cur is FOR, require ALL, SELECT, INSERT, UPDATE or DELETE_P. If TO, parse role_list. If USING, parse '(' a_expr ')'. If WITH, expect CHECK '(' a_expr ')'. Then return; an out-of-order clause is reported at its keyword by the statement-terminator check.
- **Examples:**
  - CREATE POLICY p ON t AS restrictive FOR DELETE TO CURRENT_USER, public USING (a > 0) WITH CHECK (true)
  - CREATE POLICY p ON t AS ALL  -- syntax error at or near "ALL"
  - CREATE POLICY p ON t FOR SELECT AS PERMISSIVE  -- syntax error at or near "AS"

### DP-05-11 · CreateTrigStmt / DefineStmt (CREATE [OR REPLACE] dispatch) · gram.y 6097

*Corrected by review item R-05-OC-1.*

- **Problem:** opt_or_replace (8559) is shared with FUNCTION, PROCEDURE, LANGUAGE, TRANSFORM and RULE. ViewStmt (11526) spells OR REPLACE explicitly in its alternatives at 11540 and 11573. CONSTRAINT TRIGGER competes with TRIGGER.
- **Lookahead:** 1 (after OR REPLACE)
- **Procedure:** After CREATE: if cur is OR, expect REPLACE, then dispatch on cur. TRIGGER selects the plain trigger. CONSTRAINT expects TRIGGER and selects the constraint trigger. AGGREGATE selects DefineStmt. FUNCTION, PROCEDURE, TRUSTED, PROCEDURAL, LANGUAGE, TRANSFORM and RULE go to other chunks. OptTemp keywords, RECURSIVE and VIEW go to ViewStmt. Anything else is a syntax error at cur. Without OR: TRIGGER, CONSTRAINT, AGGREGATE, OPERATOR, TYPE_P, TEXT_P, COLLATION, EVENT, ASSERTION, POLICY, SERVER, FOREIGN, USER and ACCESS dispatch directly.
- **Examples:**
  - CREATE OR REPLACE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f()
  - CREATE OR REPLACE AGGREGATE a (sfunc = f, stype = int)
  - CREATE OR REPLACE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH ROW EXECUTE FUNCTION f()  -- parses, then 0A000 at position 1

### DP-05-12 · TriggerEvents · gram.y 6178

- **Problem:** Left-recursive OR list with a semantic duplicate check. The error token depends on whether Bison had already read a lookahead: states 4018-4020 (INSERT/DELETE/TRUNCATE) are consistent, while 4021/5237 (UPDATE [OF cols]) read one.
- **Lookahead:** 1
- **Procedure:** Parse a TriggerOneEvent and set mask = bit(event). While cur is OR: consume OR and parse TriggerOneEvent e. If mask & bit(e), report 'duplicate trigger events specified'. When e is INSERT, DELETE or TRUNCATE, report it at e's own keyword without peeking. When e is UPDATE or UPDATE OF list, report it at the current token after the event, or 'at end of input'. Then mask |= bit(e). Finally expect ON.
- **Examples:**
  - CREATE TRIGGER t BEFORE INSERT OR INSERT ON x EXECUTE FUNCTION f()  -- ... at or near "INSERT"
  - CREATE TRIGGER t BEFORE UPDATE OR UPDATE OR INSERT ON x EXECUTE FUNCTION f()  -- ... at or near "OR"
  - CREATE TRIGGER t BEFORE UPDATE OF a OR DELETE OR UPDATE  -- ... at end of input

### DP-05-13 · TriggerOneEvent · gram.y 6202

- **Problem:** UPDATE takes an optional OF columnList. OF is unreserved but only valid here.
- **Lookahead:** 1
- **Procedure:** If cur is UPDATE, consume it; if cur is then OF, consume it and parse columnList (ColId {',' ColId}). INSERT, DELETE_P and TRUNCATE are single tokens; the caller checks for OR or ON afterwards.
- **Examples:**
  - CREATE TRIGGER t INSTEAD OF UPDATE OF a ON v FOR EACH ROW EXECUTE FUNCTION f()
  - CREATE TRIGGER t BEFORE INSERT OR insert OF a ON x EXECUTE FUNCTION f()  -- duplicate error at "insert" before OF is examined

### DP-05-14 · TriggerTransitions / TriggerTransition / TransitionRelName · gram.y 6220

*Corrected by review item R-05-REF-1.*

- **Problem:** The transition list continues on NEW/OLD, but NEW and OLD (unreserved) are also valid TransitionRelName values (ColId), and AS is optional. TriggerReferencing is REFERENCING TriggerTransitions, and TriggerTransitions needs at least one TriggerTransition.
- **Lookahead:** 1
- **Procedure:** After REFERENCING: if cur is not NEW or OLD, report a syntax error at cur, or at end of input. Otherwise use a do-while loop: consume NEW or OLD; require TABLE or ROW; consume AS if present; consume exactly one ColId as the name (NEW and OLD are allowed). Repeat while cur is NEW or OLD.
- **Examples:**
  - ... REFERENCING OLD TABLE AS new NEW TABLE old FOR STATEMENT ...  -- accepted
  - CREATE TRIGGER t AFTER INSERT ON x REFERENCING OLD TABLE NEW TABLE n EXECUTE FUNCTION f()  -- NEW is the name; syntax error at or near "TABLE"
  - `CREATE TRIGGER t AFTER INSERT ON x REFERENCING EXECUTE FUNCTION f()`  -- syntax error at or near "EXECUTE" (48); likewise `REFERENCING FOR EACH ROW ...`, and a trailing REFERENCING gives syntax error at end of input

### DP-05-15 · CreateTrigStmt (optional tail) · gram.y 6096

- **Problem:** A plain trigger has optional REFERENCING, FOR and WHEN before the mandatory EXECUTE. A constraint trigger has optional FROM, an attribute list, a mandatory FOR EACH ROW, an optional WHEN, then EXECUTE.
- **Lookahead:** 1
- **Procedure:** Plain trigger: [REFERENCING ...] [FOR [EACH] ROW|STATEMENT] [WHEN '(' a_expr ')'] EXECUTE FUNCTION|PROCEDURE func_name '(' TriggerFuncArgs ')'. Constraint trigger: AFTER only, [FROM qualified_name], ConstraintAttributeSpec, FOR EACH ROW (EACH and ROW both mandatory), [WHEN ...], EXECUTE ... . The clauses have disjoint FIRST tokens, so a misplaced clause is a syntax error at its keyword.
- **Examples:**
  - CREATE TRIGGER t AFTER INSERT ON x FOR EACH ROW REFERENCING NEW TABLE AS n EXECUTE FUNCTION f()  -- syntax error at or near "REFERENCING"
  - CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH STATEMENT EXECUTE FUNCTION f()  -- syntax error at or near "STATEMENT"

### DP-05-16 · TriggerFuncArgs · gram.y 6294

- **Problem:** An empty alternative plus left recursion over it: the list may be empty and may start with a comma. Numbers cannot be signed. State 6471 default-reduces the empty list; state 6506 then shifts ','.
- **Lookahead:** 1
- **Procedure:** After '(': if cur is ICONST, FCONST, SCONST, IDENT or any keyword, parse one argument. Then, while cur is ',', consume it and require one argument (error at cur otherwise). Expect ')'. The accepted language is [arg] {',' arg}.
- **Examples:**
  - ... EXECUTE PROCEDURE f(, 1, 2.5, 'x', select, NULL)  -- accepted
  - CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(-1)  -- syntax error at or near "-"
  - ... EXECUTE FUNCTION f(,)  -- syntax error at or near ")"

### DP-05-17 · ConstraintAttributeSpec · gram.y 6315

*Corrected by review item R-05-OC-2.*

- **Problem:** Optional list whose per-element checks run before the next token is examined. Only states 4951 (DEFERRABLE .), 4952 (ENFORCED .) and 4956 (ConstraintAttributeSpec ConstraintAttributeElem .) are consistent; 4953 (INITIALLY .), 4954 (NO .) and 4955 (NOT .) are shift states that read the element's second token. Checks still fire before the token after an element is read, as verified for NOT DEFERRABLE, INITIALLY ... and ENFORCED followed by an unterminated literal. The lookahead filter turns NOT into NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR.
- **Lookahead:** 1
- **Procedure:** Loop while cur is NOT (token kind NOT only), DEFERRABLE, INITIALLY, NO or ENFORCED. After NOT require DEFERRABLE, VALID or ENFORCED; after INITIALLY require IMMEDIATE or DEFERRED; after NO require INHERIT (errors land on the second token). OR the element's bit into the mask and immediately apply the 6329 and 6337 checks, positioned at the element's first token. NOT_LA, or any other token, ends the list without an error.
- **Examples:**
  - CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x NOT DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f()  -- 42601 at INITIALLY
  - CREATE ASSERTION a CHECK (true) DEFERRABLE NOT DEFERRABLE  -- conflicting constraint properties at NOT
  - CREATE ASSERTION a CHECK (true) NOT IN  -- NOT_LA ends the list; 0A000

### DP-05-18 · CreateAssertionStmt · gram.y 6435

- **Problem:** State 5130 default-reduces CreateAssertionStmt on every token that cannot start a ConstraintAttributeElem, so trailing junk never yields a syntax error first.
- **Lookahead:** 1
- **Procedure:** Parse CREATE ASSERTION any_name CHECK '(' a_expr ')' ConstraintAttributeSpec. When the attribute loop stops, whatever cur is (garbage or end of input), raise 0A000 'CREATE ASSERTION is not yet implemented' at the CREATE token. Do this before checking for ';' or EOF.
- **Examples:**
  - CREATE ASSERTION a CHECK (1 \< 2) DEFERRABLE garbage  -- 0A000 at position 1
  - CREATE ASSERTION a CHECK (true) NOT garbage  -- syntax error at or near "garbage" (inside the element)

### DP-05-19 · CreateEventTrigStmt · gram.y 6365

- **Problem:** The event name is a ColLabel, so it can be any keyword, including reserved WHEN and EXECUTE. It is followed by an optional WHEN list.
- **Lookahead:** 1
- **Procedure:** After ON, consume exactly one IDENT or keyword token as the event name. If cur is WHEN, parse ColId IN_P '(' SCONST {',' SCONST} ')' items joined by AND. Then expect EXECUTE, FUNCTION or PROCEDURE, func_name, '(' and ')' with no arguments.
- **Examples:**
  - CREATE EVENT TRIGGER e ON when WHEN tag IN ('CREATE TABLE', 'DROP TABLE') AND tag IN ('x') EXECUTE PROCEDURE f()
  - CREATE EVENT TRIGGER e ON ddl_command_start EXECUTE FUNCTION f('x')  -- syntax error at or near "'x'"
  - ... WHEN tag IN ('a') AND tag NOT IN ('b') ...  -- NOT_LA: syntax error at or near "NOT"

### DP-05-20 · AlterEventTrigStmt / enable_trigger · gram.y 6421

- **Problem:** ALTER EVENT TRIGGER name is shared with RenameStmt (9995) and AlterOwnerStmt (10722). ENABLE takes an optional REPLICA or ALWAYS.
- **Lookahead:** 1
- **Procedure:** After ALTER EVENT TRIGGER name: ENABLE_P is consumed, followed by an optional REPLICA or ALWAYS. DISABLE_P is consumed and nothing may follow. RENAME and OWNER go to other chunks.
- **Examples:**
  - ALTER EVENT TRIGGER e ENABLE ALWAYS
  - ALTER EVENT TRIGGER e DISABLE REPLICA  -- syntax error at or near "REPLICA"

### DP-05-21 · DefineStmt (AGGREGATE: aggr_args vs old_aggr_definition) · gram.y 6468

- **Problem:** Both alternatives continue with '('. Old style is recognized only by IDENT '=' (states 3996/5222), which is why old_aggr_elem uses IDENT rather than ColLabel.
- **Lookahead:** 2 (after '(')
- **Procedure:** After CREATE [OR REPLACE] AGGREGATE func_name, expect '('. If cur is IDENT and peek(1) is '=', parse the old style: IDENT '=' def_arg {',' IDENT '=' def_arg} ')'. Every name must be IDENT; a keyword name is a syntax error at that keyword. Otherwise parse aggr_args ('\*', or aggr_args_list [ORDER BY ...], or ORDER BY ...) and ')', followed by a mandatory definition.
- **Examples:**
  - CREATE AGGREGATE a (sfunc = f, stype = int, initcond = '0')
  - CREATE AGGREGATE a (sfunc = f, stype = int, parallel = safe)  -- syntax error at or near "parallel"
  - CREATE AGGREGATE a (parallel = safe)  -- aggr_args path; syntax error at or near "="

### DP-05-22 · DefineStmt (OPERATOR) vs CreateOpClassStmt / CreateOpFamilyStmt (6868) · gram.y 6481

*Corrected by review item R-05-OC-9.*

- **Problem:** CLASS and FAMILY are unreserved, so CREATE OPERATOR class.x or family.x is a schema-qualified operator. State 1116 (CLASS .) default-reduces CLASS to unreserved_keyword on every token it does not shift; it does not reduce only when the next token is '.'. The RD procedure still reports errors at the same token.
- **Lookahead:** 2
- **Procedure:** After CREATE OPERATOR: if cur is CLASS or FAMILY and peek(1) is not '.', parse CreateOpClassStmt or CreateOpFamilyStmt. Otherwise parse any_operator: while cur is a ColId and peek(1) is '.', consume both; then require an all_Op (Op, + - \* / % ^ \< > =, LESS_EQUALS, GREATER_EQUALS or NOT_EQUALS); then parse the definition.
- **Examples:**
  - CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4, function = int4pl)
  - CREATE OPERATOR class.\< (function = f)
  - CREATE OPERATOR => (function = f)  -- EQUALS_GREATER is not an operator token: syntax error at or near "=>"

### DP-05-23 · DefineStmt (TYPE) · gram.y 6492

- **Problem:** CREATE TYPE any_name has five continuations, and the shell form is complete with nothing after the name (default reduction, state 1134).
- **Lookahead:** 2
- **Procedure:** After CREATE TYPE any_name: '(' parses a definition (base type). AS then requires one of: '(' OptTableFuncElementList ')' (composite; run the name-length check right after ')'); ENUM_P '(' [Sconst {',' Sconst}] ')'; or RANGE definition. Any other token after AS is a syntax error at cur. Any other token after the name ends a complete shell type, and the statement terminator check reports what follows.
- **Examples:**
  - CREATE TYPE t
  - CREATE TYPE t AS ()
  - CREATE TYPE t garbage  -- syntax error at or near "garbage"

### DP-05-24 · def_elem · gram.y 6631

- **Problem:** Optional '=' def_arg after the ColLabel.
- **Lookahead:** 1
- **Procedure:** Consume one ColLabel (IDENT or any keyword). If cur is '=', consume it and parse def_arg. Otherwise the element has no value, and the caller requires ',' or ')'.
- **Examples:**
  - CREATE TYPE t (x)
  - CREATE TYPE t ()  -- syntax error at or near ")"

### DP-05-25 · def_arg · gram.y 6642

*Corrected by review item R-05-OC-8.*

- **Problem:** Six alternatives with overlapping starts. '+' and '-' are both MathOp and NumericOnly signs. OPERATOR is both a type name and the OPERATOR(...) prefix. Only some col_name keywords start a Typename.
- **Lookahead:** 2
- **Procedure:** Dispatch on cur. '+' or '-': if peek(1) is ICONST or FCONST, parse a signed number (2 tokens); otherwise the operator alone. ICONST/FCONST: number. SCONST: string. Op, '\*', '/', '%', '^', '\<', '>', '=', LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS: operator. OPERATOR: if peek(1) is '(', parse OPERATOR '(' any_operator ')' (precedence-resolved shift); otherwise a type name. NONE (a col_name keyword) and any reserved keyword: keyword value. SETOF, IDENT, unreserved, type_func_name, or col_name in {BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR}: func_type. Anything else is a syntax error at cur: other col_name keywords, BCONST, XCONST, PARAM, '('.
- **Examples:**
  - CREATE TYPE t (x = + 1, y = +, z = - foo)  -- syntax error at or near "foo"
  - CREATE TYPE t (x = operator(1))  -- syntax error at or near "1"
  - CREATE TYPE t (input = f, element = row)  -- syntax error at or near "row"

### DP-05-26 · def_arg -> func_type (8734) · gram.y 6642

*Corrected by review item R-05-REF-2.*

- **Problem:** type_function_name attrs '%' TYPE_P and GenericType (type_function_name attrs [typmods]) share a prefix that is decided at '%'. The %TYPE form needs at least one attrs element. DOUBLE_P begins the Numeric production DOUBLE_P PRECISION, but it is also an unreserved keyword, so it is a type_function_name: Bison shifts PRECISION after DOUBLE_P and on any other token reduces DOUBLE_P to unreserved_keyword.
- **Lookahead:** 2 (DOUBLE_P PRECISION); otherwise 1
- **Procedure:** Consume an optional SETOF. If cur is DOUBLE_P and peek(1) is PRECISION, parse Numeric DOUBLE PRECISION and then the array suffix. If cur is DOUBLE_P and peek(1) is anything else, treat DOUBLE as an unreserved type_function_name and continue as for an identifier: {'.' ColLabel}, then '%' TYPE_P if at least one attr was read, else GenericType with typmods and array bounds. Only the col_name starters (INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIME TIMESTAMP INTERVAL JSON) always go to the special Typename path. Otherwise consume type_function_name, then {'.' ColLabel}. If cur is '%' and at least one attrs element was read, consume it and expect TYPE_P (the %TYPE form). Else parse GenericType: optional '(' expr_list ')', then opt_array_bounds or ARRAY ['[' Iconst ']'].
- **Examples:**
  - CREATE TYPE t (x = s.int4%type, y = setof s.t%type)
  - CREATE TYPE t (input = f, x = a%type)  -- syntax error at or near "%"
  - CREATE TYPE t (x = int, y = double precision, z = timestamp with time zone)
  - `CREATE TYPE t (x = double, y = double.z%type, w = double precision)`  -- accepted: only `double precision` is Numeric; `x = double(1)` is a GenericType typmod

### DP-05-27 · AlterEnumStmt (vs AlterCompositeTypeStmt 3337, RenameStmt 10084/10094, AlterObjectSchemaStmt 10458, AlterTypeStmt 10517, AlterOwnerStmt 10659) · gram.y 6685

- **Problem:** ADD, DROP and RENAME after ALTER TYPE any_name are shared with the ATTRIBUTE and RENAME TO forms (states 1722/1724/1726).
- **Lookahead:** 2
- **Procedure:** After ALTER TYPE any_name: ADD_P + VALUE_P is enum add; ADD_P + ATTRIBUTE is composite; DROP + VALUE_P is enum drop (always an error); DROP + ATTRIBUTE is composite; RENAME + VALUE_P is enum rename; RENAME + TO or ATTRIBUTE is RenameStmt; ALTER, SET and OWNER go to other chunks. Enum add: [IF NOT EXISTS] Sconst, then optional BEFORE Sconst or AFTER Sconst.
- **Examples:**
  - ALTER TYPE t ADD VALUE IF NOT EXISTS 'x' BEFORE 'y'
  - ALTER TYPE t RENAME VALUE 'a' TO 'b'
  - ALTER TYPE t DROP VALUE x  -- syntax error at or near "x"

### DP-05-28 · ColLabel / reserved_keyword positions (generic_option_name 5648, TriggerFuncArg 6300, event name after ON 6366, def_elem 6631, def_arg reserved_keyword/NONE 6642, attrs in any_name/handler_name)

*Source: added from review item R-05-MDP-1.*

- **Problem:** The base_yylex filter produces NOT_LA, WITH_LA, WITHOUT_LA, NULLS_LA and FORMAT_LA. None of these is in ColLabel, reserved_keyword, unreserved_keyword or type_function_name. So a keyword that would be a valid ColLabel becomes a syntax error at that token when the next token triggers the rewrite. If an RD parser classifies tokens by keyword text, or maps \*_LA back to the keyword, it consumes the token and reports the error one token later.
- **Procedure:** In every ColLabel, keyword-value or type-name check in this chunk, test the filtered token kind. NOT_LA, WITH_LA, WITHOUT_LA, NULLS_LA and FORMAT_LA are not members. Report 'syntax error at or near "\<keyword as written>"' at that token, not at the following BETWEEN/IN/LIKE/ILIKE/SIMILAR/TIME/ORDINALITY/FIRST/LAST/JSON. (In valid input these tokens can never be ColLabels here, because a ColLabel in this chunk is always followed by '=', ',', ')', SCONST, WHEN, EXECUTE, AS, '.', etc.)

## Precedence

### PREC-05-01 · gram.y 6642

*Corrected by review item R-05-OC-3.*

- **Rule:** def_arg: func_type (via Typename/GenericType/type_function_name/unreserved_keyword: OPERATOR) vs def_arg: qual_all_Op -> OPERATOR '(' any_operator ')' (16962)
- **Precedence:** OPERATOR (%left, line 893) \< '(' (%left, line 902)
- **Effect:** Shift/reduce conflict in bison state 4583 (reached from def_elem 6631, old_aggr_elem 6662, reloption_elem 3152-3166, operator_def_elem 10493) is resolved as shift. 'operator(' as the first token of the value therefore always starts OPERATOR(any_operator). The shift-wins rule only governs OPERATOR as the first token of the value: a type named operator with typmods is still reachable after SETOF (`CREATE TYPE t (x = setof operator(1))` is accepted), and the same holds for reloption and operator_def_arg values. A bare 'operator' before ',', ')', '.', '[' or ARRAY is a type name. (x = operator(1)) gives syntax error at or near "1".

### PREC-05-02 · gram.y 5641

- **Rule:** all rules in 5641-6794
- **Precedence:** none
- **Effect:** This chunk has no %prec annotations. bison --report=solved shows no other precedence-resolved conflict in states containing this chunk's rules. '+'/'-' in def_arg (MathOp vs NumericOnly) is plain LALR(1): shift on ICONST/FCONST, default reduce to MathOp otherwise. IDENT, SET, VALUE_P, WITH, PARTITION and RANGE have precedence but resolve nothing here.

## Action checks

### CHK-05-01 · RowSecurityDefaultPermissive · gram.y 6043

*Corrected by review item R-05-OC-5, R-05-OC-6.*

- **Message:** `unrecognized row security option "%s" (%s = IDENT value: downcased and truncated if unquoted; not downcased if quoted or U&, but still truncated to 63 bytes with NOTICE 42622)`
- **SQLSTATE:** `42601`
- **Position:** @2 = start of the IDENT token
- **Hint:** Only PERMISSIVE or RESTRICTIVE policies are supported currently.
- **Condition:** The IDENT value is neither "permissive" nor "restrictive" (case-sensitive strcmp). Fires immediately after the IDENT: state 4629 is consistent, so Bison never reads the next token. Exception: when the IDENT is a U& identifier, base_yylex has already called core_yylex for the following token to look for UESCAPE, so a lexer error there comes first (T-05-035). With UESCAPE, the token after the escape string is not lexed (chunk 04, R-04-OC-2).

### CHK-05-02 · CreateTrigStmt (CONSTRAINT TRIGGER alternative) · gram.y 6129

- **Message:** `constraint triggers cannot be marked NOT VALID`
- **SQLSTATE:** `0A000`
- **Position:** @11 = first token of the first ConstraintAttributeElem, not the offending one (YYLLOC_DEFAULT skips the empty base)
- **Condition:** The attributes contain NOT VALID. Raised when the statement reduces right after its closing ')' (state 6571 is consistent), so trailing tokens are never read. This is the first of four ordered checks.

### CHK-05-03 · CreateTrigStmt (CONSTRAINT TRIGGER alternative) · gram.y 6135

- **Message:** `constraint triggers cannot be marked NO INHERIT`
- **SQLSTATE:** `0A000`
- **Position:** @11 = first attribute keyword
- **Condition:** The attributes contain NO INHERIT and the NOT VALID check did not fire.

### CHK-05-04 · CreateTrigStmt (CONSTRAINT TRIGGER alternative) · gram.y 6141

- **Message:** `constraint triggers cannot be marked NOT ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @11 = first attribute keyword
- **Condition:** The attributes contain NOT ENFORCED and neither earlier check fired.

### CHK-05-05 · CreateTrigStmt (CONSTRAINT TRIGGER alternative) · gram.y 6149

- **Message:** `CREATE OR REPLACE CONSTRAINT TRIGGER is not supported`
- **SQLSTATE:** `0A000`
- **Position:** @1 = the CREATE token
- **Condition:** opt_or_replace is OR REPLACE and none of the three attribute checks fired. Same timing: right after ')'.

### CHK-05-06 · CreateTrigStmt (CONSTRAINT TRIGGER alternative) · gram.y 6164

- **Message:** `processCASbits(...,"TRIGGER",&deferrable,&initdeferred,&dummy,NULL,NULL): would be '%s constraints cannot be marked NOT VALID / NO INHERIT' with %s=TRIGGER`
- **SQLSTATE:** `0A000`
- **Position:** @11
- **Condition:** Unreachable. NOT VALID and NO INHERIT are rejected above, while DEFERRABLE, INITIALLY DEFERRED and [NOT] ENFORCED all have non-NULL targets. Net effect: ENFORCED is silently accepted (PG19).

### CHK-05-07 · TriggerEvents · gram.y 6189

*Corrected by review item R-05-OC-7.*

- **Message:** `parser_yyerror: 'duplicate trigger events specified at or near "<token text as written>"' or 'duplicate trigger events specified at end of input'`
- **SQLSTATE:** `42601`
- **Position:** The last token read by Bison. For an INSERT, DELETE or TRUNCATE duplicate this is the duplicate's own keyword (consistent states 4018-4020, no lookahead). For UPDATE or UPDATE OF cols it is the token after the event, or end of input (states 4021/5237 read a lookahead). For a UIDENT or USCONST followed by UESCAPE 'c', the reported text is the whole span `U&"x" UESCAPE '!'` and the position is at U& (T-05-040).
- **Condition:** The new event's bit is already set in the accumulated left-recursive mask.

### CHK-05-08 · ConstraintAttributeSpec · gram.y 6329

- **Message:** `constraint declared INITIALLY DEFERRED must be DEFERRABLE`
- **SQLSTATE:** `42601`
- **Position:** @2 = first token of the element just added
- **Condition:** The accumulated bits contain both NOT DEFERRABLE and INITIALLY DEFERRED. Checked right after each element (consistent state 4956), before the next token, and before the generic conflict check. This rule also applies in table constraints (4283-4471) and ALTER CONSTRAINT (2727).

### CHK-05-09 · ConstraintAttributeSpec · gram.y 6337

- **Message:** `conflicting constraint properties`
- **SQLSTATE:** `42601`
- **Position:** @2 = first token of the element just added
- **Condition:** The accumulated bits contain DEFERRABLE and NOT DEFERRABLE, or INITIALLY IMMEDIATE and INITIALLY DEFERRED, or ENFORCED and NOT ENFORCED. Repeating the same element is allowed.

### CHK-05-10 · CreateAssertionStmt · gram.y 6438

- **Message:** `CREATE ASSERTION is not yet implemented`
- **SQLSTATE:** `0A000`
- **Position:** @1 = the CREATE token
- **Condition:** Always, when the statement reduces: after CHECK ( a_expr ) and the attribute loop, on any lookahead other than NOT, DEFERRABLE, INITIALLY, NO or ENFORCED (default reduction in state 5130). Garbage, NOT_LA or end of input all lead here; there is no syntax error.

### CHK-05-11 · DefineStmt (CREATE TYPE any_name AS ( ... )) · gram.y 6520

- **Message:** `makeRangeVarFromAnyName: improper qualified name (too many dotted names): %s (NameListToString: raw names joined by '.', unquoted)`
- **SQLSTATE:** `42601`
- **Position:** @3 = first token of any_name
- **Condition:** any_name has more than 3 components. Fires right after the closing ')' (state 4647 is consistent). The base, shell, enum and range forms do not check.

### CHK-05-12 · AlterEnumStmt (DROP VALUE alternative) · gram.y 6756

*Corrected by review item R-05-OC-5.*

- **Message:** `dropping an enum value is not implemented`
- **SQLSTATE:** `0A000`
- **Position:** @4 = the DROP token
- **Condition:** Always for ALTER TYPE any_name DROP VALUE Sconst. Fires right after the Sconst (state 3850 is consistent), before Bison reads any following token. Exception: when the Sconst is a U& literal, base_yylex has already called core_yylex for the following token to look for UESCAPE, so a lexer error there comes first: `ALTER TYPE t DROP VALUE U&'x' 'y` gives 'unterminated quoted string' at position 31; with `'x'` it gives 0A000. The RD lexer must reproduce this extra read.

### CHK-05-13 · def_arg -> func_type -> Typename -> Numeric: FLOAT_P opt_float (other chunk, opt_float at 14902). Also reached via composite-type attributes (TableFuncElement), CREATE FOREIGN TABLE column types and CREATE OPERATOR CLASS ... FOR TYPE Typename · gram.y 14909

*Source: added from review item R-05-MCHK-1.*

*Corrected by review item R-05-MCHK-1.*

- **Message:** `precision for type float must be at least 1 bit / precision for type float must be less than 54 bits`
- **SQLSTATE:** `22023`
- **Position:** @2 of opt_float = the Iconst inside FLOAT(n)
- **Condition:** FLOAT(n) with n \< 1 or n > 53. Raised when opt_float reduces after ')'. This is not in the chunk's own action list, and the spec's list of reachable cross-chunk checks (N-05-12, now corrected) left it out. Example: CREATE TYPE t (x = float(0)) gives 22023 at position 26.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

The spec's notices entry is restored, and completed by review item R-05-OC-4, as note N-05-16.

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-05-001** · accept · `CREATE SERVER if FOREIGN DATA WRAPPER w`  
  IF_P not followed by NOT is the server name (ColId).
- **T-05-002** · reject · `CREATE SERVER s FOREIGN DATA WRAPPER w OPTIONS (port 5432)`  
  generic_option_arg accepts only Sconst: syntax error at or near "5432", position 54.
- **T-05-003** · accept · `ALTER SERVER s OPTIONS (SET 'v', DROP 'w', ADD x 'y', DROP z, SET set 'q')`  
  SET or DROP followed by SCONST is an option name; otherwise the keyword is an action prefix.
- **T-05-004** · accept · `IMPORT FOREIGN SCHEMA rs LIMIT TO (ONLY a, b *, ONLY (c)) FROM SERVER s INTO public OPTIONS (import_default 'true')`  
  relation_expr in LIMIT TO accepts the ONLY and '\*' forms; OPTIONS may follow INTO.
- **T-05-005** · reject · `CREATE USER MAPPING FOR none SERVER s`  
  RoleSpec action (17817): ERROR 42939 role name "none" is reserved, position 25. It fires before SERVER is read.
- **T-05-006** · accept · `CREATE POLICY p ON t AS restrictive FOR DELETE TO CURRENT_USER, public USING (a > 0) WITH CHECK (true)`  
  All optional clauses appear in the required order, and restrictive is an IDENT.
- **T-05-007** · reject · `CREATE POLICY p ON t AS "PERMISSIVE" garbage`  
  42601 unrecognized row security option "PERMISSIVE" at position 25 (quoted, case-sensitive), with HINT. It fires before 'garbage' is examined.
- **T-05-008** · reject · `CREATE POLICY p ON t FOR SELECT AS PERMISSIVE`  
  Clause order is fixed: syntax error at or near "AS", position 33.
- **T-05-009** · accept · `ALTER POLICY p ON t`  
  All three ALTER POLICY clauses are optional.
- **T-05-010** · accept · `CREATE TRIGGER before BEFORE INSERT OR UPDATE OF a, b OR DELETE OR TRUNCATE ON s.t REFERENCING OLD TABLE AS new NEW TABLE old FOR STATEMENT WHEN (true) EXECUTE PROCEDURE f(, 1, 2.5, 'x', select, NULL)`  
  Covers a trigger named before, an UPDATE OF list, NEW/OLD as transition names, FOR without EACH, EXECUTE PROCEDURE, a leading comma and keyword arguments.
- **T-05-011** · reject · `CREATE TRIGGER t BEFORE INSERT OR INSERT ON x EXECUTE FUNCTION f()`  
  parser_yyerror without a lookahead: 42601 duplicate trigger events specified at or near "INSERT" (the second INSERT), position 35.
- **T-05-012** · reject · `CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON x EXECUTE FUNCTION f()`  
  UPDATE needs a lookahead (OF?), so the message names the next token: duplicate trigger events specified at or near "ON", position 42.
- **T-05-013** · reject · `CREATE TRIGGER t BEFORE UPDATE OF a OR DELETE OR UPDATE`  
  duplicate trigger events specified at end of input, position 56.
- **T-05-014** · reject · `CREATE TRIGGER t AFTER INSERT ON x REFERENCING OLD TABLE NEW TABLE n EXECUTE FUNCTION f()`  
  NEW is taken as the name for OLD TABLE: syntax error at or near "TABLE", position 62.
- **T-05-015** · reject · `CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(-1)`  
  TriggerFuncArg has no signed numbers: syntax error at or near "-", position 55.
- **T-05-016** · accept · `CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x FROM y DEFERRABLE INITIALLY DEFERRED ENFORCED FOR EACH ROW EXECUTE FUNCTION f()`  
  PG19 only: ENFORCED passes processCASbits via &dummy. PG18 rejected it.
- **T-05-017** · reject · `CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x DEFERRABLE NOT VALID FOR EACH ROW EXECUTE FUNCTION f()`  
  0A000 constraint triggers cannot be marked NOT VALID, at @11 = DEFERRABLE (position 47), not at NOT.
- **T-05-018** · reject · `CREATE OR REPLACE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH ROW EXECUTE FUNCTION f() garbage`  
  0A000 CREATE OR REPLACE CONSTRAINT TRIGGER is not supported, position 1. It is raised when ')' is reduced, before 'garbage' is read.
- **T-05-019** · reject · `CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x NOT DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f()`  
  42601 constraint declared INITIALLY DEFERRED must be DEFERRABLE, at INITIALLY (position 62).
- **T-05-020** · accept · `CREATE EVENT TRIGGER e ON when WHEN tag IN ('CREATE TABLE', 'DROP TABLE') AND tag IN ('x') EXECUTE PROCEDURE f()`  
  The event name after ON may be any ColLabel, including reserved WHEN. Filters are AND-separated; legacy PROCEDURE is allowed.
- **T-05-021** · reject · `CREATE ASSERTION a CHECK (1 < 2) DEFERRABLE garbage`  
  Default reduction: 0A000 CREATE ASSERTION is not yet implemented, position 1. There is no syntax error at garbage.
- **T-05-022** · reject · `CREATE ASSERTION a CHECK (true) DEFERRABLE NOT DEFERRABLE`  
  42601 conflicting constraint properties at the second element's NOT (position 44). It fires before the assertion error.
- **T-05-023** · reject · `CREATE ASSERTION a CHECK (true) NOT IN`  
  NOT before IN becomes NOT_LA, which cannot start an attribute: 0A000 CREATE ASSERTION is not yet implemented, position 1.
- **T-05-024** · reject · `CREATE AGGREGATE a (sfunc = f, stype = int, parallel = safe)`  
  Old-style items require IDENT names: syntax error at or near "parallel", position 45.
- **T-05-025** · accept · `CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4, function = int4pl, commutator = operator(family.+))`  
  FAMILY followed by '.' is the operator's schema name, not CREATE OPERATOR FAMILY. operator(family.+) is a qual_all_Op.
- **T-05-026** · accept · `CREATE TYPE t (input = f, x = a.b%type, y = setof int[], z = operator, w = none, v = <<, u = - 1.5, s = default, r = left)`  
  Exercises the def_arg variants: %TYPE, a SETOF array type, a bare operator type name, NONE, Op, signed FCONST, a reserved keyword and a type_func_name keyword.
- **T-05-027** · reject · `CREATE TYPE t (input = f, element = row)`  
  ROW is a col_name keyword outside def_arg's FIRST set: syntax error at or near "row", position 37.
- **T-05-028** · reject · `CREATE TYPE t (x = operator(1))`  
  OPERATOR before '(' always shifts (OPERATOR \< '('), and any_operator cannot start with ICONST: syntax error at or near "1", position 29.
- **T-05-029** · reject · `CREATE TYPE a.b.c.d AS (x int) garbage`  
  makeRangeVarFromAnyName: 42601 improper qualified name (too many dotted names): a.b.c.d, position 13. It fires before 'garbage' is read.
- **T-05-030** · reject · `ALTER TYPE t DROP VALUE 'x' CASCADE`  
  0A000 dropping an enum value is not implemented, at DROP (position 14). It fires right after the string, before CASCADE.
- **T-05-031** · reject · `CREATE TRIGGER t AFTER INSERT ON x REFERENCING EXECUTE FUNCTION f()` · *review R-05-XT-1*  
  TriggerTransitions needs at least one transition: 42601 syntax error at or near "EXECUTE", position 48. This catches the zero-iteration REFERENCING loop.
- **T-05-032** · accept · `CREATE TYPE t (x = double, y = double.z%type, w = double precision)` · *review R-05-XT-2*  
  DOUBLE_P is unreserved. It starts Numeric only before PRECISION; otherwise it is a GenericType or %TYPE name.
- **T-05-033** · accept · `CREATE TYPE t (x = setof operator(1))` · *review R-05-XT-3*  
  After SETOF the qual_all_Op item is absent, so '(' is a typmod. The OPERATOR \< '(' shift applies only when OPERATOR is the first token of def_arg.
- **T-05-034** · reject · `CREATE TRIGGER t BEFORE UPDATE OR UPDATE garbage` · *review R-05-XT-4*  
  State 4021 default-reduces on 'garbage', so the duplicate check runs before any syntax error: 42601 duplicate trigger events specified at or near "garbage", position 42.
- **T-05-035** · reject · `CREATE POLICY p ON t AS U&"foo" 'unterminated` · *review R-05-XT-5*  
  base_yylex lexes the token after a UIDENT to look for UESCAPE, so the lexer error wins: 42601 unterminated quoted string at or near "'unterminated", position 33. With AS "foo" the result is instead 42601 unrecognized row security option "foo" at position 25.
- **T-05-036** · reject · `CREATE ASSERTION a CHECK (true) 'unterminated` · *review R-05-XT-6*  
  State 5130 reads the lookahead before default-reducing, so the lexer error comes before the 0A000 error: unterminated quoted string at or near "'unterminated", position 33.
- **T-05-037** · reject · `CREATE POLICY p ON a.b.c.d garbage` · *review R-05-XT-7*  
  qualified_name default-reduces on 'garbage', and makeRangeVarFromQualifiedName fires first: 42601 improper qualified name (too many dotted names): a.b.c.d, position 20. There is no syntax error at 'garbage'.
- **T-05-038** · reject · `CREATE TYPE t (x = float(0))` · *review R-05-XT-8*  
  Cross-chunk Typename check reached through def_arg: 22023 precision for type float must be at least 1 bit, position 26.
- **T-05-039** · reject · `CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(not between)` · *review R-05-XT-9*  
  NOT before BETWEEN becomes NOT_LA, which is not a ColLabel: 42601 syntax error at or near "not", position 55, not at 'between'.
- **T-05-040** · reject · `CREATE TRIGGER t BEFORE UPDATE OR UPDATE U&"x" UESCAPE '!' ON x EXECUTE FUNCTION f()` · *review R-05-XT-10*  
  42601 duplicate trigger events specified at or near "U&"x" UESCAPE '!'", position 42. base_yylex un-truncates the UIDENT before lexing the third token, so the text reported for this one filtered IDENT covers all three source tokens. This was derived from parser.c and scan.l (yyless(0) in xqs); it was not simulated.

## Notes

- **N-05-01:** How this was checked: bison 3.8.2 was run (in WSL, output to stdout only) on REL_19 gram.y with lookahead and solved-conflict reports. The LALR tables were then simulated with default reductions, the base_yylex filter and this chunk's action checks. All 30 tests and the error positions match that model. Positions are 1-based character offsets; at end of input the position is length+1.
- **N-05-02:** Action-check timing is the most important porting rule. Bison reads no lookahead in consistent states, so these checks fire before the next token is lexed or validated: 6043, 6129-6152, 6329-6340, 6520, 6756, and the INSERT/DELETE/TRUNCATE case of 6189. Trailing garbage cannot preempt them, and neither can a lexically invalid next token such as an unterminated quote, unless the construct's last token is a U& literal: then base_yylex has already called core_yylex for the following token to look for UESCAPE, so a lexer error there comes first (`ALTER TYPE t DROP VALUE U&'x' 'y` gives 'unterminated quoted string' at position 31; with `'x'` it gives 0A000), and the RD lexer must reproduce this extra read. CREATE ASSERTION (6438) and the UPDATE case of 6189 do read the next token, so a lexer error in that token wins. In the RD parser, run these checks right after consuming the construct's last token. Surface lexer errors lazily, only when the token is first peeked; this includes base_yylex's own lookahead after NOT, WITH, WITHOUT, NULLS, FORMAT, UIDENT and USCONST. *(corrected by R-05-OC-5)*
- **N-05-03:** parser_yyerror (scan.l 1197) prints the last token returned by base_yylex, taken verbatim from the source (original case, quotes included), or 'at end of input'. That token is not always the one after the construct. For a UIDENT or USCONST followed by UESCAPE 'c', the reported text is the whole span `U&"x" UESCAPE '!'`, and the position is at U&; this applies to syntax errors and to the 6189 parser_yyerror. *(corrected by R-05-OC-7)*
- **N-05-04:** Locations: YYLLOC_DEFAULT (lines 72-83) takes the first RHS symbol whose location is >= 0. So @11 in the constraint trigger is the first attribute's first token, not the offending attribute. Empty nonterminals have location -1.
- **N-05-05:** Lookahead filter interactions: ConstraintAttributeSpec continues only on raw NOT. NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR becomes NOT_LA and silently ends the list (CREATE ASSERTION ... NOT IN gives 0A000; a constraint trigger ... NOT IN gives a syntax error at NOT). WITH stays WITH before CHECK. U&"..." and quoted identifiers are IDENT, so AS U&"permissive" is accepted.
- **N-05-06:** PG19-specific: the explicit constraint-trigger checks (6129-6145) and the &dummy argument for is_enforced are new in 19, so ENFORCED is now silently accepted. PG18 instead reported 'TRIGGER constraints cannot be marked ...' from processCASbits.
- **N-05-07:** Order of first diagnostics for CREATE [OR REPLACE] CONSTRAINT TRIGGER: syntax errors and per-element attribute conflicts (6329/6337) come first, during parsing. Then NOT VALID, NO INHERIT and NOT ENFORCED (all at @11), then OR REPLACE (at @1). processCASbits (6164) never raises here.
- **N-05-08:** Surprising acceptances: trigger args with a leading comma, f(, 'a'), or keyword args such as f(select, null); a trigger named before/after; NEW/OLD as transition names; NEW/OLD ROW transitions; FOR ROW/STATEMENT without EACH; EXECUTE PROCEDURE; any keyword as event name (ON when, ON execute); LIMIT TO (ONLY a, b \*); CREATE FOREIGN TABLE t (); ALTER POLICY p ON t with no clauses; CREATE TYPE t AS () and AS ENUM (); CREATE TYPE a.b.c.d AS ENUM (), since only the composite form checks name length; CREATE OPERATOR != (stored as \<>), family.+, class.\<, public.public.+; old-style CREATE OR REPLACE AGGREGATE; CREATE USER MAPPING FOR SERVER SERVER s; options named user, set or drop.
- **N-05-09:** Surprising rejections: OPTIONS values must be string literals. CREATE POLICY AS takes only an IDENT (AS all and AS restrict are syntax errors). Old-style aggregate item names must be IDENT. def_arg rejects col_name keywords that cannot start a type (ROW, VALUES, EXISTS, BETWEEN, POSITION, ...), BCONST/XCONST, PARAM and unqualified %TYPE. CREATE OPERATOR => is rejected. DROP USER MAPPING has no CASCADE and ALTER USER MAPPING has no IF EXISTS. CREATE CONSTRAINT TRIGGER requires AFTER and FOR EACH ROW. An event trigger's EXECUTE needs an empty (). CREATE FOREIGN TABLE has no WITH, PARTITION BY, TABLESPACE or TEMP. Trigger args cannot be negative numbers or dotted names.
- **N-05-10:** Fixed clause orders: CREATE SERVER is TYPE, VERSION, FOREIGN DATA WRAPPER, OPTIONS. CREATE POLICY is AS, FOR, TO, USING, WITH CHECK. ALTER POLICY is TO, USING, WITH CHECK. CREATE TRIGGER is REFERENCING, FOR, WHEN, EXECUTE. A constraint trigger is FROM, attributes, FOR EACH ROW, WHEN, EXECUTE. An out-of-order clause is reported at its first token, after the earlier optional parts have default-reduced.
- **N-05-11:** CST tokens vs semantic values: keep tokens exactly as written; the actions normalize values. Iconst trigger args are re-printed with %d (0x10 becomes '16'). MathOp NOT_EQUALS ('!=' or '\<>') becomes '\<>'. auth_ident USER means CURRENT_USER. An absent TO list in CREATE POLICY means PUBLIC, and an absent FOR means 'all'. Keyword ColLabels and def_args become lower-case keyword text. IDENT is downcased and truncated unless quoted. Quoted identifiers (scan.l xdstop) and U& identifiers (base_yylex truncate_identifier) are not downcased but are also truncated to 63 bytes, with NOTICE 42622; so a quoted 64+ byte AS value appears truncated in 'unrecognized row security option'. *(corrected by R-05-OC-6)*
- **N-05-12:** Checks from other chunks that this chunk reaches: RoleSpec 'role name "none" is reserved' (42939, line 17817) via auth_ident and role_list, firing immediately (subject to the U& exception of N-05-02). qualified_name calls makeRangeVarFromQualifiedName (17614), which gives parser_yyerror('syntax error') at the token after the name for subscripts or .\*, or 'improper qualified name (too many dotted names)' at the name start. func_name calls check_func_name (17643), giving a syntax error at '('. Also aggr_args via makeOrderedSetArgs, the PartitionBoundSpec hash-bound checks (3216ff) and the columnDef/TableConstraint helpers, and opt_float's 22023 precision checks (14902) through def_arg func_type and every Typename (CHK-05-13). *(corrected by R-05-OC-5, R-05-MCHK-1)*
- **N-05-13:** Reuse elsewhere: def_arg is also used by reloption_elem (3152-3166); qual_all_Op and func_type by operator_def_arg (10500) and sortby (13505). definition is used by opt_definition (9024), ALTER PUBLICATION/SUBSCRIPTION SET/SKIP (10972/11064/11168) and ALTER TEXT SEARCH DICTIONARY (11957). ConstraintAttributeSpec is used by ConstraintElem (4283-4471) and ALTER CONSTRAINT (2727), so its conflict checks apply there too. generic_option_elem and generic_option_name are used by create_generic_options and alter_generic_options (5588-5636).
- **N-05-14:** The 'improper qualified name' message uses NameListToString, which joins the raw name strings with '.' and no quoting: CREATE TYPE "a.b".c.d.e AS () gives 'a.b.c.d.e'.
- **N-05-15:** CREATE OR REPLACE: after OR REPLACE, TRIGGER, CONSTRAINT and AGGREGATE belong to this chunk. ViewStmt (11526) spells OR REPLACE explicitly (11540, 11573), so the RD parser should parse OR REPLACE once and then dispatch on the next token. *(corrected by R-05-OC-1)*
- **N-05-16:** Notices and warnings (the spec's notices list, completed by the review). Lines 5641-6794 contain no WARNING or NOTICE ereports. Reachable from this chunk are the lexer's NOTICE 42622 `identifier "%s" will be truncated to "%.*s"` (scansup.c truncate_identifier), raised for identifiers of 64 or more bytes, and ereport(WARNING, 'GLOBAL is deprecated in temporary table creation') at 13432/13440 (OptTempTableName, SQLSTATE 01000, position at GLOBAL), which is raised during raw parsing. The WARNING is reached by `SELECT ... INTO GLOBAL TEMP[ORARY] x` inside any sublink in policy USING/WITH CHECK, trigger WHEN, CREATE ASSERTION CHECK, or foreign-table column DEFAULT/CHECK. Example: `CREATE POLICY p ON t USING (EXISTS (SELECT 1 INTO GLOBAL TEMP x))` emits the WARNING and is then accepted. *(source: review item R-05-OC-4)*

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- ColLabel (17953)
- ColId (17930)
- name (17625)
- Sconst (17751)
- Iconst (17750)
- create_generic_options (5588)
- alter_generic_options (5605)
- qualified_name (17607)
- OptTableElementList (3851)
- OptInherit (4682)
- OptTypedTableElementList (3856)
- PartitionBoundSpec (3216)
- relation_expr_list (14231)
- RoleSpec (17800)
- role_list (17842)
- a_expr (15215)
- handler_name (5221)
- opt_or_replace (8559)
- func_name (17639)
- columnList (4501)
- opt_as (11945)
- any_name (7206)
- aggr_args (8810)
- any_operator (9251)
- OptTableFuncElementList (14365)
- func_type (8734)
- Typename (14729)
- reserved_keyword (18439)
- qual_all_Op (16962)
- NumericOnly (5155)
- opt_default (6853)
- opt_opfamily (6857)
- opclass_item_list (6795)

## Review items

Every item of the adversarial review ([verify 5](../planning/workflows/gram19-rd-spec/agents/20-verify-5-generic-option-elem.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is very reliable. All 30 tests and positions, every nonterminal and cross-reference line, and every cited Bison state except 4953-4955 match an independent simulation built from the REL_19 Bison 3.8.2 tables, the base_yylex filter and the chunk's action checks. Two procedures need fixing: REFERENCING must require at least one transition, and DOUBLE_P counts as Numeric only before PRECISION. The rest are factual corrections: the ViewStmt line, setof operator(n) being reachable, the GLOBAL TEMP warning, U& lookahead timing, identifier truncation, the UESCAPE error text and the missing opt_float check.

### Refuted decision procedures

#### R-05-REF-1 · TriggerTransitions / TriggerTransition / TransitionRelName (6220)

- **Why:** The procedure says 'After REFERENCING, loop while cur is NEW or OLD ... Stop when cur is neither'. Here the loop runs zero times, and the RD parser then accepts FOR/WHEN/EXECUTE. In the grammar, TriggerReferencing is REFERENCING TriggerTransitions, and TriggerTransitions needs at least one TriggerTransition. Bison (REL_19 tables, simulated) reports 42601 syntax error at or near "EXECUTE", position 48. The same applies to 'REFERENCING FOR EACH ROW ...' and to a trailing 'REFERENCING' (syntax error at end of input).
- **Counterexample:** CREATE TRIGGER t AFTER INSERT ON x REFERENCING EXECUTE FUNCTION f()
- **Fixed procedure:** After REFERENCING: if cur is not NEW or OLD, report a syntax error at cur, or at end of input. Otherwise use a do-while loop: consume NEW or OLD; require TABLE or ROW; consume AS if present; consume exactly one ColId as the name (NEW and OLD are allowed). Repeat while cur is NEW or OLD.
- **Applied:** DP-05-14. The zero-iteration loop is replaced by the fixed do-while procedure, the Problem states that at least one transition is required, and the counterexample is added as an example.

#### R-05-REF-2 · def_arg -> func_type (8734)

- **Why:** The procedure says 'If cur starts a special SimpleTypename (Numeric, ...), parse Typename'. DOUBLE_P begins the Numeric production DOUBLE_P PRECISION, but it is also an unreserved keyword, so it is a type_function_name. Bison shifts PRECISION after DOUBLE_P; on any other token it reduces DOUBLE_P to unreserved_keyword, which leads to GenericType or the %TYPE path. Bison accepts the whole statement. Read literally, the RD parser expects PRECISION and reports a syntax error at ',' (x = double) or at '.' (double.z%type). It would also reject x = double(1), which Bison accepts as a typmod.
- **Counterexample:** CREATE TYPE t (x = double, y = double.z%type, w = double precision)
- **Fixed procedure:** Consume an optional SETOF. If cur is DOUBLE_P and peek(1) is PRECISION, parse Numeric DOUBLE PRECISION and then the array suffix. If cur is DOUBLE_P and peek(1) is anything else, treat DOUBLE as an unreserved type_function_name and continue as for an identifier: {'.' ColLabel}, then '%' TYPE_P if at least one attr was read, else GenericType with typmods and array bounds. Only the col_name starters (INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIME TIMESTAMP INTERVAL JSON) always go to the special Typename path.
- **Applied:** DP-05-26. The 'special SimpleTypename' rule is replaced by the fixed procedure (DOUBLE_P is Numeric only before PRECISION, otherwise an unreserved type_function_name), and the counterexample is added as an example.

### Missing decision procedures

- **R-05-MDP-1:** added verbatim as DP-05-28.

### Missing action checks

- **R-05-MCHK-1:** added verbatim as CHK-05-13. Also applied to N-05-12, which now lists the check; CHK-05-13's remark about that note is put in the past tense.

### Extra tests

R-05-XT-1 … R-05-XT-10 are added verbatim as T-05-031 … T-05-040.

### Other corrections

#### R-05-OC-1

> DP 'CREATE [OR REPLACE] dispatch' and the last note say 'ViewStmt spells OR REPLACE explicitly (1519)'. Line 1519 is a comment before CreateGroupStmt. ViewStmt is at 11526, and its OR REPLACE alternatives are at 11540 and 11573.

- **Applied:** DP-05-11, N-05-15. Both now cite ViewStmt at 11526 with its OR REPLACE alternatives at 11540 and 11573 instead of line 1519.

#### R-05-OC-2

> DP ConstraintAttributeSpec says 'states 4951-4956 are consistent'. Only 4951 (DEFERRABLE .), 4952 (ENFORCED .) and 4956 (ConstraintAttributeSpec ConstraintAttributeElem .) are consistent. 4953 (INITIALLY .), 4954 (NO .) and 4955 (NOT .) are shift states that read the element's second token. The behaviour described is still right: checks fire before the token after an element is read, as verified for NOT DEFERRABLE, INITIALLY ... and ENFORCED followed by an unterminated literal.

- **Applied:** DP-05-17. The Problem names only 4951, 4952 and 4956 as consistent and describes 4953-4955 as shift states for the element's second token.

#### R-05-OC-3

> precedenceUses[0]: 'a type named operator with typmods is unreachable' is too strong. CREATE TYPE t (x = setof operator(1)) is accepted, and the same holds for reloption and operator_def_arg values. The shift-wins rule only governs OPERATOR as the first token of the value.

- **Applied:** PREC-05-01. The 'unreachable' claim is replaced: the shift applies only to OPERATOR as the value's first token, and setof operator(1) is accepted, also in reloption and operator_def_arg values.

#### R-05-OC-4

> notices is incomplete. ereport(WARNING, 'GLOBAL is deprecated in temporary table creation') at 13432/13440 (OptTempTableName, SQLSTATE 01000, position at GLOBAL) is raised during raw parsing. It is reached by SELECT ... INTO GLOBAL TEMP[ORARY] x inside any sublink in policy USING/WITH CHECK, trigger WHEN, CREATE ASSERTION CHECK, or foreign-table column DEFAULT/CHECK. Example: CREATE POLICY p ON t USING (EXISTS (SELECT 1 INTO GLOBAL TEMP x)) emits the WARNING and is then accepted.

- **Applied:** N-05-16 (added). The baseline render did not carry over the spec's notices list, so the new note holds it (the lexer NOTICE 42622) together with the review's GLOBAL WARNING.

#### R-05-OC-5

> The 'next token is never read' timing claims (actionChecks 6043 and 6756, and the timing note) fail when the construct's last token is a U& literal. base_yylex has already called core_yylex for the following token to look for UESCAPE, so a lexer error there comes first. ALTER TYPE t DROP VALUE U&'x' 'y gives 'unterminated quoted string' at position 31; with 'x' it gives 0A000. The RD lexer must reproduce this extra read.

- **Applied:** CHK-05-01, CHK-05-12, N-05-02, DP-05-10, N-05-12. Each 'next token is never read' claim now states the U& extra read by base_yylex, with the review's example.

#### R-05-OC-6

> actionChecks[6043] says the value is 'verbatim if quoted or U&', and the CST note says a quoted IDENT is 'verbatim'. Quoted identifiers (scan.l xdstop) and U& identifiers (base_yylex truncate_identifier) are also truncated to 63 bytes, with NOTICE 42622. So a quoted 64+ byte AS value appears truncated in 'unrecognized row security option'.

- **Applied:** CHK-05-01, N-05-11. Quoted and U& identifiers are no longer called verbatim: they are not downcased but are truncated to 63 bytes with NOTICE 42622.

#### R-05-OC-7

> The parser_yyerror note says the 'at or near' text is the last token 'taken verbatim from the source'. For a UIDENT or USCONST followed by UESCAPE 'c', the reported text is the whole span U&"x" UESCAPE '!', and the position is at U&. This applies to syntax errors and to the 6189 parser_yyerror.

- **Applied:** N-05-03, CHK-05-07. Both state that after UESCAPE the reported text is the whole U& ... UESCAPE '!' span, positioned at U&.

#### R-05-OC-8

> Keyword-category slips: the generic_option_name summary lists set and drop among 'reserved ones', but SET and DROP are unreserved. The def_arg DP says 'NONE and any other reserved keyword', but NONE is a col_name keyword. Behaviour is right, but the wording could seed wrong keyword-category tables.

- **Applied:** nonterminal generic_option_name, DP-05-25. SET and DROP are now listed as unreserved, and NONE is called a col_name keyword.

#### R-05-OC-9

> Rationale wording in DP generic_option_name and DP OPERATOR vs CLASS/FAMILY: states 3710 (DROP .), 3711 (SET .) and 1116 (CLASS .) default-reduce to unreserved_keyword on every token they do not shift. They do not reduce 'only when the next token is SCONST' or 'only when it is .'. The RD procedures still report errors at the same token.

- **Applied:** DP-05-01, DP-05-22, and the same claims in DP-04-24 (chunk 04, state 3711) and DP-06-01 (chunk 06, the FAMILY/CLASS state). The 'reduces only when …' rationale is replaced by default reductions on every token the state does not shift.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
