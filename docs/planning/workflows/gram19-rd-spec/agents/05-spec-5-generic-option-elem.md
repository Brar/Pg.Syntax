# gram19-rd-spec / spec 5: generic_option_elem…

> Verbatim rendering of agent `abf10d42f5bd3c098` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`05-spec-5-generic-option-elem.json`](05-spec-5-generic-option-elem.json). Review fixes from later agents are NOT applied here.

### nonterminals (67)

#### nonterminals [1]

**name**: generic_option_elem

**line**: 5641

**role**: option

**summary**:

One FDW generic option: ColLabel name followed by a string literal. Element of OPTIONS (...) lists; also reused by alter_generic_option_elem (5620).

**proposedSyntax**: GenericOptionSyntax(Name: ColLabel token, Value: SCONST token)

**first**: IDENT | any keyword (ColLabel)

#### nonterminals [2]

**name**: generic_option_name

**line**: 5648

**role**: name

**summary**: Option name = ColLabel: an identifier or ANY keyword, including reserved ones (user, from, set, drop).

**proposedSyntax**: token (inline in GenericOptionSyntax / AlterGenericOptionSyntax)

**first**: IDENT | any keyword

#### nonterminals [3]

**name**: generic_option_arg

**line**: 5653

**role**: other

**summary**: Option value. Only Sconst is allowed; numbers and identifiers are syntax errors.

**proposedSyntax**: token (SCONST), inline in GenericOptionSyntax

**first**: SCONST

#### nonterminals [4]

**name**: CreateForeignServerStmt

**line**: 5664

**role**: statement

**summary**:

CREATE SERVER [IF NOT EXISTS] name [TYPE 's'] [VERSION 's'|NULL] FOREIGN DATA WRAPPER name [OPTIONS (...)], in fixed order.

**proposedSyntax**: CreateServerStatementSyntax

**first**: CREATE (then SERVER)

#### nonterminals [5]

**name**: opt_type

**line**: 5692

**role**: clause

**summary**: Optional TYPE Sconst clause of CREATE SERVER.

**proposedSyntax**: ServerTypeClauseSyntax? (TypeKeyword, SCONST)

**first**: TYPE_P | ε (follow: VERSION_P, FOREIGN)

#### nonterminals [6]

**name**: foreign_server_version

**line**: 5698

**role**: clause

**summary**: VERSION followed by a string constant or NULL.

**proposedSyntax**: ServerVersionClauseSyntax(VersionKeyword, Value: SCONST | NULL_P token)

**first**: VERSION_P

#### nonterminals [7]

**name**: opt_foreign_server_version

**line**: 5703

**role**: clause

**summary**: Optional foreign_server_version in CREATE SERVER.

**proposedSyntax**: inline in CreateServerStatementSyntax (ServerVersionClauseSyntax?)

**first**: VERSION_P | ε (follow: FOREIGN)

#### nonterminals [8]

**name**: AlterForeignServerStmt

**line**: 5715

**role**: statement

**summary**: ALTER SERVER name VERSION ... [OPTIONS (...)] or ALTER SERVER name OPTIONS (...). At least one clause is required.

**proposedSyntax**: AlterServerStatementSyntax(Version?: ServerVersionClauseSyntax, Options?: AlterGenericOptionsClauseSyntax)

**first**: ALTER (then SERVER name VERSION_P | OPTIONS)

#### nonterminals [9]

**name**: CreateForeignTableStmt

**line**: 5751

**role**: statement

**summary**:

CREATE FOREIGN TABLE [IF NOT EXISTS] qname, then either ([elems]) [INHERITS (...)] or PARTITION OF qname [(...)] bound, then SERVER name [OPTIONS].

**proposedSyntax**: CreateForeignTableStatementSyntax (body: TableElementListSyntax + InheritsClauseSyntax? | PartitionOfClauseSyntax)

**first**: CREATE (then FOREIGN TABLE)

#### nonterminals [10]

**name**: ImportForeignSchemaStmt

**line**: 5849

**role**: statement

**summary**: IMPORT FOREIGN SCHEMA name [LIMIT TO|EXCEPT (rels)] FROM SERVER name INTO name [OPTIONS (...)].

**proposedSyntax**: ImportForeignSchemaStatementSyntax

**first**: IMPORT_P

#### nonterminals [11]

**name**: import_qualification_type

**line**: 5865

**role**: option

**summary**: LIMIT TO (two tokens) or EXCEPT.

**proposedSyntax**: inline in ImportQualificationSyntax (KindKeyword, ToKeyword?)

**first**: LIMIT | EXCEPT

#### nonterminals [12]

**name**: import_qualification

**line**: 5870

**role**: clause

**summary**: Optional table filter: kind '(' relation_expr_list ')'. relation_expr accepts ONLY x, ONLY (x) and x *.

**proposedSyntax**: ImportQualificationSyntax? (kind tokens, '(' SeparatedSyntaxList<RelationExpressionSyntax> ')')

**first**: LIMIT | EXCEPT | ε (follow: FROM)

#### nonterminals [13]

**name**: CreateUserMappingStmt

**line**: 5895

**role**: statement

**summary**: CREATE USER MAPPING [IF NOT EXISTS] FOR auth_ident SERVER name [OPTIONS (...)].

**proposedSyntax**: CreateUserMappingStatementSyntax

**first**: CREATE USER MAPPING (then FOR | IF_P)

#### nonterminals [14]

**name**: auth_ident

**line**: 5918

**role**: name

**summary**: RoleSpec (name/public, CURRENT_ROLE, CURRENT_USER, SESSION_USER) or reserved USER, which means CURRENT_USER.

**proposedSyntax**: RoleSpecificationSyntax (single token; USER allowed only in this context)

**first**: IDENT | unreserved | col_name | type_func_name | CURRENT_ROLE | CURRENT_USER | SESSION_USER | USER

#### nonterminals [15]

**name**: DropUserMappingStmt

**line**: 5931

**role**: statement

**summary**: DROP USER MAPPING [IF EXISTS] FOR auth_ident SERVER name. There is no CASCADE/RESTRICT.

**proposedSyntax**: DropUserMappingStatementSyntax

**first**: DROP USER MAPPING (then FOR | IF_P)

#### nonterminals [16]

**name**: AlterUserMappingStmt

**line**: 5958

**role**: statement

**summary**: ALTER USER MAPPING FOR auth_ident SERVER name OPTIONS (...). OPTIONS is mandatory and there is no IF EXISTS form.

**proposedSyntax**: AlterUserMappingStatementSyntax

**first**: ALTER USER MAPPING FOR

#### nonterminals [17]

**name**: CreatePolicyStmt

**line**: 5982

**role**: statement

**summary**: CREATE POLICY name ON qualified_name [AS ident] [FOR cmd] [TO roles] [USING (e)] [WITH CHECK (e)], in strict order.

**proposedSyntax**: CreatePolicyStatementSyntax

**first**: CREATE (then POLICY)

#### nonterminals [18]

**name**: AlterPolicyStmt

**line**: 6000

**role**: statement

**summary**:

ALTER POLICY name ON qualified_name [TO roles] [USING (e)] [WITH CHECK (e)]. All clauses are optional, so the bare form is accepted.

**proposedSyntax**: AlterPolicyStatementSyntax

**first**: ALTER (then POLICY)

#### nonterminals [19]

**name**: RowSecurityOptionalExpr

**line**: 6015

**role**: clause

**summary**: Optional USING ( a_expr ).

**proposedSyntax**: PolicyUsingClauseSyntax?

**first**: USING | ε

#### nonterminals [20]

**name**: RowSecurityOptionalWithCheck

**line**: 6020

**role**: clause

**summary**: Optional WITH CHECK ( a_expr ). WITH stays plain WITH (not WITH_LA) before CHECK.

**proposedSyntax**: PolicyWithCheckClauseSyntax?

**first**: WITH | ε

#### nonterminals [21]

**name**: RowSecurityDefaultToRole

**line**: 6025

**role**: clause

**summary**: Optional TO role_list in CREATE POLICY. Absent means PUBLIC, but only as a semantic default.

**proposedSyntax**: PolicyRolesClauseSyntax? (ToKeyword, SeparatedSyntaxList<RoleSpecificationSyntax>)

**first**: TO | ε

#### nonterminals [22]

**name**: RowSecurityOptionalToRole

**line**: 6030

**role**: clause

**summary**: Optional TO role_list in ALTER POLICY. Absent means unchanged.

**proposedSyntax**: PolicyRolesClauseSyntax? (shared with CREATE POLICY)

**first**: TO | ε

#### nonterminals [23]

**name**: RowSecurityDefaultPermissive

**line**: 6035

**role**: clause

**summary**: Optional AS IDENT. The IDENT must be permissive or restrictive and is checked at once; keywords are syntax errors.

**proposedSyntax**: PolicyKindClauseSyntax? (AsKeyword, Identifier token)

**first**: AS | ε

#### nonterminals [24]

**name**: RowSecurityDefaultForCmd

**line**: 6053

**role**: clause

**summary**: Optional FOR row_security_cmd. Semantic default is 'all'.

**proposedSyntax**: PolicyCommandClauseSyntax? (ForKeyword, CommandKeyword)

**first**: FOR | ε

#### nonterminals [25]

**name**: row_security_cmd

**line**: 6058

**role**: option

**summary**: ALL | SELECT | INSERT | UPDATE | DELETE.

**proposedSyntax**: token

**first**: ALL, SELECT, INSERT, UPDATE, DELETE_P

#### nonterminals [26]

**name**: CreateAmStmt

**line**: 6073

**role**: statement

**summary**:

CREATE ACCESS METHOD name TYPE {INDEX|TABLE} HANDLER handler_name. The handler is name plus any number of .ColLabel parts.

**proposedSyntax**: CreateAccessMethodStatementSyntax

**first**: CREATE (then ACCESS METHOD)

#### nonterminals [27]

**name**: am_type

**line**: 6084

**role**: option

**summary**: INDEX or TABLE.

**proposedSyntax**: token

**first**: INDEX, TABLE

#### nonterminals [28]

**name**: CreateTrigStmt

**line**: 6096

**role**: statement

**summary**:

CREATE [OR REPLACE] TRIGGER ... EXECUTE f(args), or CREATE [OR REPLACE] CONSTRAINT TRIGGER name AFTER ... FOR EACH ROW ..., which has action checks.

**proposedSyntax**:

CreateTriggerStatementSyntax | CreateConstraintTriggerStatementSyntax (both share TriggerEventSyntax list, TriggerWhenClauseSyntax, TriggerExecuteClauseSyntax)

**first**: CREATE (then [OR REPLACE] TRIGGER | CONSTRAINT)

#### nonterminals [29]

**name**: TriggerActionTime

**line**: 6172

**role**: option

**summary**: BEFORE | AFTER | INSTEAD OF.

**proposedSyntax**: TriggerTimingSyntax(Keyword, OfKeyword?)

**first**: BEFORE, AFTER, INSTEAD

#### nonterminals [30]

**name**: TriggerEvents

**line**: 6178

**role**: list

**summary**: OR-separated TriggerOneEvent list. A repeated event kind raises parser_yyerror("duplicate trigger events specified").

**proposedSyntax**: SeparatedSyntaxList<TriggerEventSyntax> (separator OR)

**first**: INSERT, DELETE_P, UPDATE, TRUNCATE

#### nonterminals [31]

**name**: TriggerOneEvent

**line**: 6202

**role**: clause

**summary**: INSERT | DELETE | UPDATE [OF columnList] | TRUNCATE.

**proposedSyntax**: TriggerEventSyntax(EventKeyword, OfKeyword?, SeparatedSyntaxList<ColumnNameSyntax>)

**first**: INSERT, DELETE_P, UPDATE, TRUNCATE

#### nonterminals [32]

**name**: TriggerReferencing

**line**: 6215

**role**: clause

**summary**: Optional REFERENCING followed by one or more transition-relation declarations.

**proposedSyntax**: TriggerReferencingClauseSyntax?

**first**: REFERENCING | ε (follow: FOR, WHEN, EXECUTE)

#### nonterminals [33]

**name**: TriggerTransitions

**line**: 6220

**role**: list

**summary**: One or more TriggerTransition, with no separator.

**proposedSyntax**: SyntaxList<TriggerTransitionSyntax>

**first**: NEW, OLD

#### nonterminals [34]

**name**: TriggerTransition

**line**: 6225

**role**: clause

**summary**: {NEW|OLD} {TABLE|ROW} [AS] ColId.

**proposedSyntax**: TriggerTransitionSyntax(OldOrNew, TableOrRow, AsKeyword?, Name)

**first**: NEW, OLD

#### nonterminals [35]

**name**: TransitionOldOrNew

**line**: 6237

**role**: option

**summary**: NEW or OLD.

**proposedSyntax**: token

**first**: NEW, OLD

#### nonterminals [36]

**name**: TransitionRowOrTable

**line**: 6242

**role**: option

**summary**: TABLE or ROW. ROW parses and is rejected later; leaving it out is a syntax error.

**proposedSyntax**: token

**first**: TABLE, ROW

#### nonterminals [37]

**name**: TransitionRelName

**line**: 6255

**role**: name

**summary**: Transition relation name. It is a ColId, so NEW and OLD are themselves valid names.

**proposedSyntax**: token (ColId)

**first**: IDENT | unreserved | col_name

#### nonterminals [38]

**name**: TriggerForSpec

**line**: 6259

**role**: clause

**summary**: Optional FOR [EACH] {ROW|STATEMENT}. Absent means statement level.

**proposedSyntax**: TriggerForEachClauseSyntax? (ForKeyword, EachKeyword?, RowOrStatementKeyword)

**first**: FOR | ε (follow: WHEN, EXECUTE)

#### nonterminals [39]

**name**: TriggerForOptEach

**line**: 6274

**role**: option

**summary**: Optional noise word EACH.

**proposedSyntax**: token? (inline in TriggerForEachClauseSyntax)

**first**: EACH | ε

#### nonterminals [40]

**name**: TriggerForType

**line**: 6279

**role**: option

**summary**: ROW or STATEMENT.

**proposedSyntax**: token

**first**: ROW, STATEMENT

#### nonterminals [41]

**name**: TriggerWhen

**line**: 6284

**role**: clause

**summary**: Optional WHEN ( a_expr ).

**proposedSyntax**: TriggerWhenClauseSyntax?

**first**: WHEN | ε (follow: EXECUTE)

#### nonterminals [42]

**name**: FUNCTION_or_PROCEDURE

**line**: 6289

**role**: option

**summary**: FUNCTION, or legacy PROCEDURE, after EXECUTE in triggers and event triggers.

**proposedSyntax**: token

**first**: FUNCTION, PROCEDURE

#### nonterminals [43]

**name**: TriggerFuncArgs

**line**: 6294

**role**: list

**summary**:

Possibly empty comma list of TriggerFuncArg. Because the left recursion sits on an empty base, a leading comma is legal: f(, 'a').

**proposedSyntax**: SeparatedSyntaxList<TriggerArgumentSyntax> plus an optional LeadingComma token in TriggerExecuteClauseSyntax

**first**: ICONST, FCONST, SCONST, IDENT, any keyword, ',' | ε (follow: ')')

#### nonterminals [44]

**name**: TriggerFuncArg

**line**: 6300

**role**: other

**summary**: Unsigned ICONST (re-printed with %d), FCONST, Sconst, or any ColLabel. All are stored as strings.

**proposedSyntax**: TriggerArgumentSyntax(Token)

**first**: ICONST, FCONST, SCONST, IDENT, any keyword

#### nonterminals [45]

**name**: OptConstrFromTable

**line**: 6310

**role**: clause

**summary**: Optional FROM qualified_name (the referenced table) of a constraint trigger.

**proposedSyntax**: ConstraintTriggerFromClauseSyntax?

**first**: FROM | ε

#### nonterminals [46]

**name**: ConstraintAttributeSpec

**line**: 6315

**role**: list

**summary**: Zero or more ConstraintAttributeElem. The bitmask is checked for conflicts after each element (6320-6342).

**proposedSyntax**: SyntaxList<ConstraintAttributeSyntax>

**first**: NOT, DEFERRABLE, INITIALLY, NO, ENFORCED | ε

#### nonterminals [47]

**name**: ConstraintAttributeElem

**line**: 6345

**role**: option

**summary**:

NOT DEFERRABLE | DEFERRABLE | INITIALLY IMMEDIATE | INITIALLY DEFERRED | NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED.

**proposedSyntax**: ConstraintAttributeSyntax(FirstKeyword, SecondKeyword?)

**first**: NOT (raw NOT only, never NOT_LA), DEFERRABLE, INITIALLY, NO, ENFORCED

#### nonterminals [48]

**name**: CreateEventTrigStmt

**line**: 6365

**role**: statement

**summary**:

CREATE EVENT TRIGGER name ON ColLabel [WHEN filters] EXECUTE {FUNCTION|PROCEDURE} func_name '(' ')'. No arguments are allowed.

**proposedSyntax**: CreateEventTriggerStatementSyntax

**first**: CREATE (then EVENT TRIGGER)

#### nonterminals [49]

**name**: event_trigger_when_list

**line**: 6391

**role**: list

**summary**: AND-separated filter items.

**proposedSyntax**: SeparatedSyntaxList<EventTriggerFilterSyntax> (separator AND)

**first**: ColId (IDENT | unreserved | col_name)

#### nonterminals [50]

**name**: event_trigger_when_item

**line**: 6398

**role**: clause

**summary**: ColId IN ( SCONST, ... ).

**proposedSyntax**: EventTriggerFilterSyntax(Variable, InKeyword, '(' values ')')

**first**: IDENT | unreserved | col_name

#### nonterminals [51]

**name**: event_trigger_value_list

**line**: 6403

**role**: list

**summary**: Non-empty comma list of SCONST.

**proposedSyntax**: SeparatedSyntaxList<StringLiteralSyntax>

**first**: SCONST

#### nonterminals [52]

**name**: AlterEventTrigStmt

**line**: 6410

**role**: statement

**summary**: ALTER EVENT TRIGGER name {ENABLE [REPLICA|ALWAYS] | DISABLE}.

**proposedSyntax**: AlterEventTriggerStatementSyntax

**first**: ALTER (then EVENT TRIGGER name ENABLE_P | DISABLE_P)

#### nonterminals [53]

**name**: enable_trigger

**line**: 6421

**role**: option

**summary**: ENABLE | ENABLE REPLICA | ENABLE ALWAYS | DISABLE.

**proposedSyntax**: inline in AlterEventTriggerStatementSyntax (StateKeyword, ModeKeyword?)

**first**: ENABLE_P, DISABLE_P

#### nonterminals [54]

**name**: CreateAssertionStmt

**line**: 6435

**role**: statement

**summary**: CREATE ASSERTION any_name CHECK ( a_expr ) ConstraintAttributeSpec. Reducing it always raises 'not yet implemented'.

**proposedSyntax**: CreateAssertionStatementSyntax

**first**: CREATE (then ASSERTION)

#### nonterminals [55]

**name**: DefineStmt

**line**: 6455

**role**: statement

**summary**:

CREATE [OR REPLACE] AGGREGATE (new or old style), CREATE OPERATOR, CREATE TYPE (base/shell/composite/enum/range), CREATE TEXT SEARCH x, CREATE COLLATION.

**proposedSyntax**:

CreateAggregateStatementSyntax | CreateOperatorStatementSyntax | CreateTypeStatementSyntax (Body?: BaseTypeBody | CompositeTypeBody | EnumTypeBody | RangeTypeBody) | CreateTextSearchObjectStatementSyntax | CreateCollationStatementSyntax

**first**: CREATE (then OR REPLACE AGGREGATE | AGGREGATE | OPERATOR | TYPE_P | TEXT_P SEARCH | COLLATION)

#### nonterminals [56]

**name**: definition

**line**: 6624

**role**: clause

**summary**: '(' def_list ')' with at least one element.

**proposedSyntax**: DefinitionListSyntax(OpenParen, SeparatedSyntaxList<DefinitionElementSyntax>, CloseParen)

**first**: '('

#### nonterminals [57]

**name**: def_list

**line**: 6627

**role**: list

**summary**: Comma list of def_elem.

**proposedSyntax**: SeparatedSyntaxList<DefinitionElementSyntax>

**first**: IDENT | any keyword

#### nonterminals [58]

**name**: def_elem

**line**: 6631

**role**: option

**summary**: ColLabel [ '=' def_arg ].

**proposedSyntax**: DefinitionElementSyntax(Name, EqualsToken?, Value?: DefinitionArgumentSyntax)

**first**: IDENT | any keyword

#### nonterminals [59]

**name**: def_arg

**line**: 6642

**role**: expression

**summary**:

Option value: func_type (including %TYPE and SETOF), a reserved keyword, an operator or OPERATOR(op), a signed number, a string, or NONE.

**proposedSyntax**:

DefinitionArgumentSyntax (closed: TypeNameDefinitionArgument | KeywordDefinitionArgument | OperatorDefinitionArgument | NumericDefinitionArgument | StringDefinitionArgument)

**first**:

IDENT, unreserved (incl. OPERATOR, DOUBLE_P), type_func_name, all reserved keywords, NONE, SETOF, BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR, Op, + - * / % ^ < > =, LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS, ICONST, FCONST, SCONST

#### nonterminals [60]

**name**: old_aggr_definition

**line**: 6650

**role**: clause

**summary**: Pre-8.2 aggregate body: '(' old_aggr_list ')'.

**proposedSyntax**: DefinitionListSyntax (in CreateAggregateStatementSyntax with Arguments absent)

**first**: '('

#### nonterminals [61]

**name**: old_aggr_list

**line**: 6653

**role**: list

**summary**: Comma list of old_aggr_elem.

**proposedSyntax**: SeparatedSyntaxList<DefinitionElementSyntax>

**first**: IDENT

#### nonterminals [62]

**name**: old_aggr_elem

**line**: 6662

**role**: option

**summary**: IDENT '=' def_arg. The name must be a plain or quoted identifier, never a keyword.

**proposedSyntax**: DefinitionElementSyntax (Name is IDENT; '=' and Value required)

**first**: IDENT

#### nonterminals [63]

**name**: opt_enum_val_list

**line**: 6668

**role**: list

**summary**: Possibly empty list of enum labels.

**proposedSyntax**: inline in EnumTypeBodySyntax (possibly empty SeparatedSyntaxList<StringLiteralSyntax>)

**first**: SCONST | ε (follow: ')')

#### nonterminals [64]

**name**: enum_val_list

**line**: 6673

**role**: list

**summary**: Comma list of Sconst labels.

**proposedSyntax**: SeparatedSyntaxList<StringLiteralSyntax>

**first**: SCONST

#### nonterminals [65]

**name**: AlterEnumStmt

**line**: 6685

**role**: statement

**summary**:

ALTER TYPE any_name: ADD VALUE [IF NOT EXISTS] 's' [BEFORE|AFTER 's'], or RENAME VALUE 's' TO 's', or DROP VALUE 's' (always an error).

**proposedSyntax**: AlterEnumStatementSyntax(Action: AddEnumValueSyntax | RenameEnumValueSyntax | DropEnumValueSyntax)

**first**: ALTER (then TYPE_P any_name {ADD_P|RENAME|DROP} VALUE_P)

#### nonterminals [66]

**name**: opt_if_not_exists

**line**: 6763

**role**: clause

**summary**: Optional IF NOT EXISTS. Only ALTER TYPE ... ADD VALUE uses it.

**proposedSyntax**: IfNotExistsClauseSyntax?

**first**: IF_P | ε (follow: SCONST)

#### nonterminals [67]

**name**: CreateOpClassStmt

**line**: 6779

**role**: statement

**summary**: CREATE OPERATOR CLASS any_name [DEFAULT] FOR TYPE Typename USING name [FAMILY any_name] AS opclass_item_list.

**proposedSyntax**: CreateOperatorClassStatementSyntax

**first**: CREATE OPERATOR CLASS (next token not '.')


### decisionPoints (27)

#### decisionPoints [1]

**nonterminal**: generic_option_name / generic_option_elem (consumed by alter_generic_option_elem 5620)

**line**: 5648

**problem**:

SET, ADD_P and DROP are unreserved keywords, so they are valid option names (ColLabel) and also action prefixes in ALTER ... OPTIONS. Bison states 3710/3711 reduce the keyword to ColLabel only when the next token is SCONST.

**procedure**:

For an alter option element: if cur is SET or ADD_P and peek(1) is SCONST, parse GenericOption(name=cur, value). If cur is SET or ADD_P otherwise, consume cur as the action keyword and parse ColLabel SCONST. If cur is DROP and peek(1) is SCONST, parse GenericOption(name=drop, value); otherwise consume DROP and require a ColLabel only. Any other cur starts a plain GenericOption. When peek(1) is invalid, both branches report it at peek(1), as Bison does.

**lookahead**: 2

##### examples (3)

- ALTER SERVER s OPTIONS (SET 'v')  -- option named set
- ALTER SERVER s OPTIONS (SET set 'q', DROP drop)
- ALTER SERVER s OPTIONS (DROP a 'b')  -- syntax error at or near "'b'"

#### decisionPoints [2]

**nonterminal**: CreateForeignServerStmt / CreateForeignTableStmt / DefineStmt(COLLATION)

**line**: 5677

**problem**:

IF_P is unreserved, so it either starts IF NOT EXISTS or is the object name (ColId). Bison states 1126/1891/1101 shift NOT after IF; otherwise they reduce IF to ColId.

**procedure**:

After CREATE SERVER, CREATE FOREIGN TABLE or CREATE COLLATION: if cur is IF_P and peek(1) is NOT (raw NOT; NOT_LA does not count), consume IF and NOT, expect EXISTS, then parse the name. Otherwise parse name / qualified_name / any_name with IF as an ordinary ColId.

**lookahead**: 2

##### examples (3)

- CREATE SERVER if FOREIGN DATA WRAPPER w  -- server named if
- CREATE COLLATION if FROM "C"
- CREATE SERVER IF NOT s FOREIGN DATA WRAPPER w  -- syntax error at or near "s"

#### decisionPoints [3]

**nonterminal**: CreateForeignTableStmt

**line**: 5751

**problem**:

Two bodies share the prefix CREATE FOREIGN TABLE [IF NOT EXISTS] qualified_name, and CREATE FOREIGN also starts CreateFdwStmt (5530).

**procedure**:

After CREATE FOREIGN: TABLE selects this rule; DATA_P selects CreateFdwStmt. After qualified_name: '(' parses OptTableElementList ')' then an optional INHERITS '(' qualified_name_list ')'. PARTITION parses OF qualified_name, an optional '(' TypedTableElementList ')', then PartitionBoundSpec. Any other token is a syntax error at cur. Then require SERVER name and an optional OPTIONS (...). No other CREATE TABLE clauses exist here.

**lookahead**: 1

##### examples (3)

- CREATE FOREIGN TABLE t () SERVER s
- CREATE FOREIGN TABLE ft PARTITION OF p DEFAULT SERVER s
- CREATE FOREIGN TABLE t (a int) INHERITS (p) PARTITION BY RANGE (a) SERVER s  -- syntax error at or near "PARTITION"

#### decisionPoints [4]

**nonterminal**: CreateUserMappingStmt (vs CreateUserStmt 1373)

**line**: 5895

**problem**:

MAPPING is unreserved, so CREATE USER MAPPING ... can create a role named mapping. Bison state 1135 shifts FOR/IF_P after MAPPING and otherwise reduces MAPPING to RoleId.

**procedure**:

After CREATE USER: if cur is MAPPING and peek(1) is FOR or IF_P, parse CreateUserMappingStmt (IF must be followed by NOT EXISTS). Otherwise parse CreateUserStmt with the role name token MAPPING.

**lookahead**: 2

##### examples (3)

- CREATE USER mapping
- CREATE USER mapping WITH superuser
- CREATE USER MAPPING IF NOT EXISTS FOR USER SERVER s

#### decisionPoints [5]

**nonterminal**: DropUserMappingStmt (vs DropRoleStmt 1483/1491)

**line**: 5931

**problem**:

DROP USER MAPPING can also start a role list. Bison state 1203 shifts FOR/IF_P after MAPPING and otherwise reduces it to RoleSpec.

**procedure**:

After DROP USER: if cur is MAPPING and peek(1) is FOR or IF_P, parse DropUserMappingStmt; otherwise parse DropRoleStmt. DROP USER IF EXISTS mapping is DropRoleStmt because IF_P comes before MAPPING. DropUserMappingStmt ends after SERVER name.

**lookahead**: 2

##### examples (3)

- DROP USER mapping, x
- DROP USER MAPPING IF EXISTS FOR public SERVER s
- DROP USER MAPPING FOR u SERVER s CASCADE  -- syntax error at or near "CASCADE"

#### decisionPoints [6]

**nonterminal**: AlterUserMappingStmt (vs AlterRoleStmt 1401, AlterRoleSetStmt 1436, RenameStmt)

**line**: 5958

**problem**:

ALTER USER MAPPING can name a role called mapping. Only FOR selects the user mapping (state 1040); there is no IF EXISTS form.

**procedure**:

After ALTER USER: if cur is MAPPING and peek(1) is FOR, parse AlterUserMappingStmt. Otherwise parse the role statements with MAPPING as the RoleSpec.

**lookahead**: 2

##### examples (3)

- ALTER USER mapping RENAME TO m2
- ALTER USER MAPPING FOR CURRENT_USER SERVER s OPTIONS (DROP password)
- ALTER USER MAPPING IF EXISTS FOR u SERVER s OPTIONS (x 'y')  -- syntax error at or near "IF"

#### decisionPoints [7]

**nonterminal**: AlterForeignServerStmt

**line**: 5715

**problem**:

ALTER SERVER name is shared with AlterOwnerStmt (10713) and RenameStmt (9703). VERSION and OPTIONS are each optional, but at least one is required.

**procedure**:

After ALTER SERVER name: VERSION_P parses foreign_server_version and then an optional OPTIONS. OPTIONS parses alter_generic_options. OWNER and RENAME go to other chunks. Anything else, including end of input, is a syntax error at cur.

**lookahead**: 1

##### examples (3)

- ALTER SERVER s VERSION '2'
- ALTER SERVER s VERSION '1' OPTIONS (ADD a 'b')
- ALTER SERVER s  -- syntax error at end of input

#### decisionPoints [8]

**nonterminal**: import_qualification

**line**: 5870

**problem**: Optional element whose FIRST set is {LIMIT, EXCEPT} and whose follower is FROM. LIMIT must be followed by TO.

**procedure**:

If cur is LIMIT, consume it and expect TO. If cur is EXCEPT, consume it. Then parse '(' relation_expr_list ')'; relation_expr allows qualified_name, qualified_name '*', ONLY qualified_name and ONLY '(' qualified_name ')'. Any other cur means the clause is empty.

**lookahead**: 1

##### examples (3)

- IMPORT FOREIGN SCHEMA rs EXCEPT (a) FROM SERVER s INTO public
- IMPORT FOREIGN SCHEMA rs LIMIT TO (ONLY a, b *, ONLY (c)) FROM SERVER s INTO public
- IMPORT FOREIGN SCHEMA rs LIMIT (a) FROM SERVER s INTO public  -- syntax error at or near "("

#### decisionPoints [9]

**nonterminal**: AlterPolicyStmt (vs RenameStmt 9641/9652)

**line**: 6000

**problem**:

ALTER POLICY IF EXISTS ... RENAME is a RenameStmt, but IF_P is also a valid policy name. After ON qualified_name, RENAME selects RenameStmt, and every AlterPolicy clause is optional.

**procedure**:

After ALTER POLICY: if cur is IF_P and peek(1) is EXISTS, parse the RenameStmt IF EXISTS form (state 1014); otherwise parse a name. After ON qualified_name: RENAME selects RenameStmt (RENAME TO name). Otherwise parse AlterPolicyStmt: optional TO role_list, optional USING '(' a_expr ')', optional WITH CHECK '(' a_expr ')', in that order; all may be absent.

**lookahead**: 2

##### examples (3)

- ALTER POLICY p ON t
- ALTER POLICY if ON t RENAME TO q
- ALTER POLICY IF EXISTS p ON t RENAME TO q

#### decisionPoints [10]

**nonterminal**: CreatePolicyStmt / RowSecurityDefaultPermissive

**line**: 5982

**problem**:

Five optional clauses in fixed order, with disjoint FIRST tokens. AS accepts only an IDENT token (not a ColId), and the action validates its value.

**procedure**:

After ON qualified_name: if cur is AS, consume it and require token kind IDENT (any keyword, even unreserved, is a syntax error at that keyword). Immediately, before peeking further, check that the value is permissive or restrictive; otherwise raise the 6043 error. Then, if cur is FOR, require ALL, SELECT, INSERT, UPDATE or DELETE_P. If TO, parse role_list. If USING, parse '(' a_expr ')'. If WITH, expect CHECK '(' a_expr ')'. Then return; an out-of-order clause is reported at its keyword by the statement-terminator check.

**lookahead**: 1

##### examples (3)

- CREATE POLICY p ON t AS restrictive FOR DELETE TO CURRENT_USER, public USING (a > 0) WITH CHECK (true)
- CREATE POLICY p ON t AS ALL  -- syntax error at or near "ALL"
- CREATE POLICY p ON t FOR SELECT AS PERMISSIVE  -- syntax error at or near "AS"

#### decisionPoints [11]

**nonterminal**: CreateTrigStmt / DefineStmt (CREATE [OR REPLACE] dispatch)

**line**: 6097

**problem**:

opt_or_replace (8559) is shared with FUNCTION, PROCEDURE, LANGUAGE, TRANSFORM and RULE. ViewStmt spells OR REPLACE explicitly (1519). CONSTRAINT TRIGGER competes with TRIGGER.

**procedure**:

After CREATE: if cur is OR, expect REPLACE, then dispatch on cur. TRIGGER selects the plain trigger. CONSTRAINT expects TRIGGER and selects the constraint trigger. AGGREGATE selects DefineStmt. FUNCTION, PROCEDURE, TRUSTED, PROCEDURAL, LANGUAGE, TRANSFORM and RULE go to other chunks. OptTemp keywords, RECURSIVE and VIEW go to ViewStmt. Anything else is a syntax error at cur. Without OR: TRIGGER, CONSTRAINT, AGGREGATE, OPERATOR, TYPE_P, TEXT_P, COLLATION, EVENT, ASSERTION, POLICY, SERVER, FOREIGN, USER and ACCESS dispatch directly.

**lookahead**: 1 (after OR REPLACE)

##### examples (3)

- CREATE OR REPLACE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f()
- CREATE OR REPLACE AGGREGATE a (sfunc = f, stype = int)
- CREATE OR REPLACE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH ROW EXECUTE FUNCTION f()  -- parses, then 0A000 at position 1

#### decisionPoints [12]

**nonterminal**: TriggerEvents

**line**: 6178

**problem**:

Left-recursive OR list with a semantic duplicate check. The error token depends on whether Bison had already read a lookahead: states 4018-4020 (INSERT/DELETE/TRUNCATE) are consistent, while 4021/5237 (UPDATE [OF cols]) read one.

**procedure**:

Parse a TriggerOneEvent and set mask = bit(event). While cur is OR: consume OR and parse TriggerOneEvent e. If mask & bit(e), report 'duplicate trigger events specified'. When e is INSERT, DELETE or TRUNCATE, report it at e's own keyword without peeking. When e is UPDATE or UPDATE OF list, report it at the current token after the event, or 'at end of input'. Then mask |= bit(e). Finally expect ON.

**lookahead**: 1

##### examples (3)

- CREATE TRIGGER t BEFORE INSERT OR INSERT ON x EXECUTE FUNCTION f()  -- ... at or near "INSERT"
- CREATE TRIGGER t BEFORE UPDATE OR UPDATE OR INSERT ON x EXECUTE FUNCTION f()  -- ... at or near "OR"
- CREATE TRIGGER t BEFORE UPDATE OF a OR DELETE OR UPDATE  -- ... at end of input

#### decisionPoints [13]

**nonterminal**: TriggerOneEvent

**line**: 6202

**problem**: UPDATE takes an optional OF columnList. OF is unreserved but only valid here.

**procedure**:

If cur is UPDATE, consume it; if cur is then OF, consume it and parse columnList (ColId {',' ColId}). INSERT, DELETE_P and TRUNCATE are single tokens; the caller checks for OR or ON afterwards.

**lookahead**: 1

##### examples (2)

- CREATE TRIGGER t INSTEAD OF UPDATE OF a ON v FOR EACH ROW EXECUTE FUNCTION f()
- CREATE TRIGGER t BEFORE INSERT OR insert OF a ON x EXECUTE FUNCTION f()  -- duplicate error at "insert" before OF is examined

#### decisionPoints [14]

**nonterminal**: TriggerTransitions / TriggerTransition / TransitionRelName

**line**: 6220

**problem**:

The transition list continues on NEW/OLD, but NEW and OLD (unreserved) are also valid TransitionRelName values (ColId), and AS is optional.

**procedure**:

After REFERENCING, loop while cur is NEW or OLD: consume it, require TABLE or ROW, consume AS if present, then consume exactly one ColId as the name, even if it is NEW or OLD. Stop when cur is neither NEW nor OLD.

**lookahead**: 1

##### examples (2)

- ... REFERENCING OLD TABLE AS new NEW TABLE old FOR STATEMENT ...  -- accepted
- CREATE TRIGGER t AFTER INSERT ON x REFERENCING OLD TABLE NEW TABLE n EXECUTE FUNCTION f()  -- NEW is the name; syntax error at or near "TABLE"

#### decisionPoints [15]

**nonterminal**: CreateTrigStmt (optional tail)

**line**: 6096

**problem**:

A plain trigger has optional REFERENCING, FOR and WHEN before the mandatory EXECUTE. A constraint trigger has optional FROM, an attribute list, a mandatory FOR EACH ROW, an optional WHEN, then EXECUTE.

**procedure**:

Plain trigger: [REFERENCING ...] [FOR [EACH] ROW|STATEMENT] [WHEN '(' a_expr ')'] EXECUTE FUNCTION|PROCEDURE func_name '(' TriggerFuncArgs ')'. Constraint trigger: AFTER only, [FROM qualified_name], ConstraintAttributeSpec, FOR EACH ROW (EACH and ROW both mandatory), [WHEN ...], EXECUTE ... . The clauses have disjoint FIRST tokens, so a misplaced clause is a syntax error at its keyword.

**lookahead**: 1

##### examples (2)

- CREATE TRIGGER t AFTER INSERT ON x FOR EACH ROW REFERENCING NEW TABLE AS n EXECUTE FUNCTION f()  -- syntax error at or near "REFERENCING"
- CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH STATEMENT EXECUTE FUNCTION f()  -- syntax error at or near "STATEMENT"

#### decisionPoints [16]

**nonterminal**: TriggerFuncArgs

**line**: 6294

**problem**:

An empty alternative plus left recursion over it: the list may be empty and may start with a comma. Numbers cannot be signed. State 6471 default-reduces the empty list; state 6506 then shifts ','.

**procedure**:

After '(': if cur is ICONST, FCONST, SCONST, IDENT or any keyword, parse one argument. Then, while cur is ',', consume it and require one argument (error at cur otherwise). Expect ')'. The accepted language is [arg] {',' arg}.

**lookahead**: 1

##### examples (3)

- ... EXECUTE PROCEDURE f(, 1, 2.5, 'x', select, NULL)  -- accepted
- CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(-1)  -- syntax error at or near "-"
- ... EXECUTE FUNCTION f(,)  -- syntax error at or near ")"

#### decisionPoints [17]

**nonterminal**: ConstraintAttributeSpec

**line**: 6315

**problem**:

Optional list whose per-element checks run before the next token is examined (states 4951-4956 are consistent). The lookahead filter turns NOT into NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR.

**procedure**:

Loop while cur is NOT (token kind NOT only), DEFERRABLE, INITIALLY, NO or ENFORCED. After NOT require DEFERRABLE, VALID or ENFORCED; after INITIALLY require IMMEDIATE or DEFERRED; after NO require INHERIT (errors land on the second token). OR the element's bit into the mask and immediately apply the 6329 and 6337 checks, positioned at the element's first token. NOT_LA, or any other token, ends the list without an error.

**lookahead**: 1

##### examples (3)

- CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x NOT DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f()  -- 42601 at INITIALLY
- CREATE ASSERTION a CHECK (true) DEFERRABLE NOT DEFERRABLE  -- conflicting constraint properties at NOT
- CREATE ASSERTION a CHECK (true) NOT IN  -- NOT_LA ends the list; 0A000

#### decisionPoints [18]

**nonterminal**: CreateAssertionStmt

**line**: 6435

**problem**:

State 5130 default-reduces CreateAssertionStmt on every token that cannot start a ConstraintAttributeElem, so trailing junk never yields a syntax error first.

**procedure**:

Parse CREATE ASSERTION any_name CHECK '(' a_expr ')' ConstraintAttributeSpec. When the attribute loop stops, whatever cur is (garbage or end of input), raise 0A000 'CREATE ASSERTION is not yet implemented' at the CREATE token. Do this before checking for ';' or EOF.

**lookahead**: 1

##### examples (2)

- CREATE ASSERTION a CHECK (1 < 2) DEFERRABLE garbage  -- 0A000 at position 1
- CREATE ASSERTION a CHECK (true) NOT garbage  -- syntax error at or near "garbage" (inside the element)

#### decisionPoints [19]

**nonterminal**: CreateEventTrigStmt

**line**: 6365

**problem**:

The event name is a ColLabel, so it can be any keyword, including reserved WHEN and EXECUTE. It is followed by an optional WHEN list.

**procedure**:

After ON, consume exactly one IDENT or keyword token as the event name. If cur is WHEN, parse ColId IN_P '(' SCONST {',' SCONST} ')' items joined by AND. Then expect EXECUTE, FUNCTION or PROCEDURE, func_name, '(' and ')' with no arguments.

**lookahead**: 1

##### examples (3)

- CREATE EVENT TRIGGER e ON when WHEN tag IN ('CREATE TABLE', 'DROP TABLE') AND tag IN ('x') EXECUTE PROCEDURE f()
- CREATE EVENT TRIGGER e ON ddl_command_start EXECUTE FUNCTION f('x')  -- syntax error at or near "'x'"
- ... WHEN tag IN ('a') AND tag NOT IN ('b') ...  -- NOT_LA: syntax error at or near "NOT"

#### decisionPoints [20]

**nonterminal**: AlterEventTrigStmt / enable_trigger

**line**: 6421

**problem**:

ALTER EVENT TRIGGER name is shared with RenameStmt (9995) and AlterOwnerStmt (10722). ENABLE takes an optional REPLICA or ALWAYS.

**procedure**:

After ALTER EVENT TRIGGER name: ENABLE_P is consumed, followed by an optional REPLICA or ALWAYS. DISABLE_P is consumed and nothing may follow. RENAME and OWNER go to other chunks.

**lookahead**: 1

##### examples (2)

- ALTER EVENT TRIGGER e ENABLE ALWAYS
- ALTER EVENT TRIGGER e DISABLE REPLICA  -- syntax error at or near "REPLICA"

#### decisionPoints [21]

**nonterminal**: DefineStmt (AGGREGATE: aggr_args vs old_aggr_definition)

**line**: 6468

**problem**:

Both alternatives continue with '('. Old style is recognized only by IDENT '=' (states 3996/5222), which is why old_aggr_elem uses IDENT rather than ColLabel.

**procedure**:

After CREATE [OR REPLACE] AGGREGATE func_name, expect '('. If cur is IDENT and peek(1) is '=', parse the old style: IDENT '=' def_arg {',' IDENT '=' def_arg} ')'. Every name must be IDENT; a keyword name is a syntax error at that keyword. Otherwise parse aggr_args ('*', or aggr_args_list [ORDER BY ...], or ORDER BY ...) and ')', followed by a mandatory definition.

**lookahead**: 2 (after '(')

##### examples (3)

- CREATE AGGREGATE a (sfunc = f, stype = int, initcond = '0')
- CREATE AGGREGATE a (sfunc = f, stype = int, parallel = safe)  -- syntax error at or near "parallel"
- CREATE AGGREGATE a (parallel = safe)  -- aggr_args path; syntax error at or near "="

#### decisionPoints [22]

**nonterminal**: DefineStmt (OPERATOR) vs CreateOpClassStmt / CreateOpFamilyStmt (6868)

**line**: 6481

**problem**:

CLASS and FAMILY are unreserved, so CREATE OPERATOR class.x or family.x is a schema-qualified operator. State 1116 reduces CLASS to ColId only when the next token is '.'.

**procedure**:

After CREATE OPERATOR: if cur is CLASS or FAMILY and peek(1) is not '.', parse CreateOpClassStmt or CreateOpFamilyStmt. Otherwise parse any_operator: while cur is a ColId and peek(1) is '.', consume both; then require an all_Op (Op, + - * / % ^ < > =, LESS_EQUALS, GREATER_EQUALS or NOT_EQUALS); then parse the definition.

**lookahead**: 2

##### examples (3)

- CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4, function = int4pl)
- CREATE OPERATOR class.< (function = f)
- CREATE OPERATOR => (function = f)  -- EQUALS_GREATER is not an operator token: syntax error at or near "=>"

#### decisionPoints [23]

**nonterminal**: DefineStmt (TYPE)

**line**: 6492

**problem**:

CREATE TYPE any_name has five continuations, and the shell form is complete with nothing after the name (default reduction, state 1134).

**procedure**:

After CREATE TYPE any_name: '(' parses a definition (base type). AS then requires one of: '(' OptTableFuncElementList ')' (composite; run the name-length check right after ')'); ENUM_P '(' [Sconst {',' Sconst}] ')'; or RANGE definition. Any other token after AS is a syntax error at cur. Any other token after the name ends a complete shell type, and the statement terminator check reports what follows.

**lookahead**: 2

##### examples (3)

- CREATE TYPE t
- CREATE TYPE t AS ()
- CREATE TYPE t garbage  -- syntax error at or near "garbage"

#### decisionPoints [24]

**nonterminal**: def_elem

**line**: 6631

**problem**: Optional '=' def_arg after the ColLabel.

**procedure**:

Consume one ColLabel (IDENT or any keyword). If cur is '=', consume it and parse def_arg. Otherwise the element has no value, and the caller requires ',' or ')'.

**lookahead**: 1

##### examples (2)

- CREATE TYPE t (x)
- CREATE TYPE t ()  -- syntax error at or near ")"

#### decisionPoints [25]

**nonterminal**: def_arg

**line**: 6642

**problem**:

Six alternatives with overlapping starts. '+' and '-' are both MathOp and NumericOnly signs. OPERATOR is both a type name and the OPERATOR(...) prefix. Only some col_name keywords start a Typename.

**procedure**:

Dispatch on cur. '+' or '-': if peek(1) is ICONST or FCONST, parse a signed number (2 tokens); otherwise the operator alone. ICONST/FCONST: number. SCONST: string. Op, '*', '/', '%', '^', '<', '>', '=', LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS: operator. OPERATOR: if peek(1) is '(', parse OPERATOR '(' any_operator ')' (precedence-resolved shift); otherwise a type name. NONE and any other reserved keyword: keyword value. SETOF, IDENT, unreserved, type_func_name, or col_name in {BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR}: func_type. Anything else is a syntax error at cur: other col_name keywords, BCONST, XCONST, PARAM, '('.

**lookahead**: 2

##### examples (3)

- CREATE TYPE t (x = + 1, y = +, z = - foo)  -- syntax error at or near "foo"
- CREATE TYPE t (x = operator(1))  -- syntax error at or near "1"
- CREATE TYPE t (input = f, element = row)  -- syntax error at or near "row"

#### decisionPoints [26]

**nonterminal**: def_arg -> func_type (8734)

**line**: 6642

**problem**:

type_function_name attrs '%' TYPE_P and GenericType (type_function_name attrs [typmods]) share a prefix that is decided at '%'. The %TYPE form needs at least one attrs element.

**procedure**:

Consume an optional SETOF. If cur starts a special SimpleTypename (Numeric, Bit, Character, Datetime, Interval or JSON keywords), parse Typename. Otherwise consume type_function_name, then {'.' ColLabel}. If cur is '%' and at least one attrs element was read, consume it and expect TYPE_P (the %TYPE form). Else parse GenericType: optional '(' expr_list ')', then opt_array_bounds or ARRAY ['[' Iconst ']'].

**lookahead**: 1

##### examples (3)

- CREATE TYPE t (x = s.int4%type, y = setof s.t%type)
- CREATE TYPE t (input = f, x = a%type)  -- syntax error at or near "%"
- CREATE TYPE t (x = int, y = double precision, z = timestamp with time zone)

#### decisionPoints [27]

**nonterminal**:

AlterEnumStmt (vs AlterCompositeTypeStmt 3337, RenameStmt 10084/10094, AlterObjectSchemaStmt 10458, AlterTypeStmt 10517, AlterOwnerStmt 10659)

**line**: 6685

**problem**:

ADD, DROP and RENAME after ALTER TYPE any_name are shared with the ATTRIBUTE and RENAME TO forms (states 1722/1724/1726).

**procedure**:

After ALTER TYPE any_name: ADD_P + VALUE_P is enum add; ADD_P + ATTRIBUTE is composite; DROP + VALUE_P is enum drop (always an error); DROP + ATTRIBUTE is composite; RENAME + VALUE_P is enum rename; RENAME + TO or ATTRIBUTE is RenameStmt; ALTER, SET and OWNER go to other chunks. Enum add: [IF NOT EXISTS] Sconst, then optional BEFORE Sconst or AFTER Sconst.

**lookahead**: 2

##### examples (3)

- ALTER TYPE t ADD VALUE IF NOT EXISTS 'x' BEFORE 'y'
- ALTER TYPE t RENAME VALUE 'a' TO 'b'
- ALTER TYPE t DROP VALUE x  -- syntax error at or near "x"


### precedenceUses (2)

#### precedenceUses [1]

**line**: 6642

**rule**:

def_arg: func_type (via Typename/GenericType/type_function_name/unreserved_keyword: OPERATOR) vs def_arg: qual_all_Op -> OPERATOR '(' any_operator ')' (16962)

**prec**: OPERATOR (%left, line 893) < '(' (%left, line 902)

**effect**:

Shift/reduce conflict in bison state 4583 (reached from def_elem 6631, old_aggr_elem 6662, reloption_elem 3152-3166, operator_def_elem 10493) is resolved as shift. 'operator(' therefore always starts OPERATOR(any_operator), and a type named operator with typmods is unreachable. A bare 'operator' before ',', ')', '.', '[' or ARRAY is a type name. (x = operator(1)) gives syntax error at or near "1".

#### precedenceUses [2]

**line**: 5641

**rule**: all rules in 5641-6794

**prec**: none

**effect**:

This chunk has no %prec annotations. bison --report=solved shows no other precedence-resolved conflict in states containing this chunk's rules. '+'/'-' in def_arg (MathOp vs NumericOnly) is plain LALR(1): shift on ICONST/FCONST, default reduce to MathOp otherwise. IDENT, SET, VALUE_P, WITH, PARTITION and RANGE have precedence but resolve nothing here.


### actionChecks (12)

#### actionChecks [1]

**line**: 6043

**nonterminal**: RowSecurityDefaultPermissive

**message**: unrecognized row security option "%s" (%s = IDENT value: downcased/truncated if unquoted, verbatim if quoted or U&)

**sqlstate**: 42601

**position**: @2 = start of the IDENT token

**condition**:

The IDENT value is neither "permissive" nor "restrictive" (case-sensitive strcmp). Fires immediately after the IDENT: state 4629 is consistent, so the next token is never read.

**hint**: Only PERMISSIVE or RESTRICTIVE policies are supported currently.

#### actionChecks [2]

**line**: 6129

**nonterminal**: CreateTrigStmt (CONSTRAINT TRIGGER alternative)

**message**: constraint triggers cannot be marked NOT VALID

**sqlstate**: 0A000

**position**: @11 = first token of the first ConstraintAttributeElem, not the offending one (YYLLOC_DEFAULT skips the empty base)

**condition**:

The attributes contain NOT VALID. Raised when the statement reduces right after its closing ')' (state 6571 is consistent), so trailing tokens are never read. This is the first of four ordered checks.

#### actionChecks [3]

**line**: 6135

**nonterminal**: CreateTrigStmt (CONSTRAINT TRIGGER alternative)

**message**: constraint triggers cannot be marked NO INHERIT

**sqlstate**: 0A000

**position**: @11 = first attribute keyword

**condition**: The attributes contain NO INHERIT and the NOT VALID check did not fire.

#### actionChecks [4]

**line**: 6141

**nonterminal**: CreateTrigStmt (CONSTRAINT TRIGGER alternative)

**message**: constraint triggers cannot be marked NOT ENFORCED

**sqlstate**: 0A000

**position**: @11 = first attribute keyword

**condition**: The attributes contain NOT ENFORCED and neither earlier check fired.

#### actionChecks [5]

**line**: 6149

**nonterminal**: CreateTrigStmt (CONSTRAINT TRIGGER alternative)

**message**: CREATE OR REPLACE CONSTRAINT TRIGGER is not supported

**sqlstate**: 0A000

**position**: @1 = the CREATE token

**condition**: opt_or_replace is OR REPLACE and none of the three attribute checks fired. Same timing: right after ')'.

#### actionChecks [6]

**line**: 6164

**nonterminal**: CreateTrigStmt (CONSTRAINT TRIGGER alternative)

**message**:

processCASbits(...,"TRIGGER",&deferrable,&initdeferred,&dummy,NULL,NULL): would be '%s constraints cannot be marked NOT VALID / NO INHERIT' with %s=TRIGGER

**sqlstate**: 0A000

**position**: @11

**condition**:

Unreachable. NOT VALID and NO INHERIT are rejected above, while DEFERRABLE, INITIALLY DEFERRED and [NOT] ENFORCED all have non-NULL targets. Net effect: ENFORCED is silently accepted (PG19).

#### actionChecks [7]

**line**: 6189

**nonterminal**: TriggerEvents

**message**:

parser_yyerror: 'duplicate trigger events specified at or near "<token text as written>"' or 'duplicate trigger events specified at end of input'

**sqlstate**: 42601

**position**:

The last token read by Bison. For an INSERT, DELETE or TRUNCATE duplicate this is the duplicate's own keyword (consistent states 4018-4020, no lookahead). For UPDATE or UPDATE OF cols it is the token after the event, or end of input (states 4021/5237 read a lookahead).

**condition**: The new event's bit is already set in the accumulated left-recursive mask.

#### actionChecks [8]

**line**: 6329

**nonterminal**: ConstraintAttributeSpec

**message**: constraint declared INITIALLY DEFERRED must be DEFERRABLE

**sqlstate**: 42601

**position**: @2 = first token of the element just added

**condition**:

The accumulated bits contain both NOT DEFERRABLE and INITIALLY DEFERRED. Checked right after each element (consistent state 4956), before the next token, and before the generic conflict check. This rule also applies in table constraints (4283-4471) and ALTER CONSTRAINT (2727).

#### actionChecks [9]

**line**: 6337

**nonterminal**: ConstraintAttributeSpec

**message**: conflicting constraint properties

**sqlstate**: 42601

**position**: @2 = first token of the element just added

**condition**:

The accumulated bits contain DEFERRABLE and NOT DEFERRABLE, or INITIALLY IMMEDIATE and INITIALLY DEFERRED, or ENFORCED and NOT ENFORCED. Repeating the same element is allowed.

#### actionChecks [10]

**line**: 6438

**nonterminal**: CreateAssertionStmt

**message**: CREATE ASSERTION is not yet implemented

**sqlstate**: 0A000

**position**: @1 = the CREATE token

**condition**:

Always, when the statement reduces: after CHECK ( a_expr ) and the attribute loop, on any lookahead other than NOT, DEFERRABLE, INITIALLY, NO or ENFORCED (default reduction in state 5130). Garbage, NOT_LA or end of input all lead here; there is no syntax error.

#### actionChecks [11]

**line**: 6520

**nonterminal**: DefineStmt (CREATE TYPE any_name AS ( ... ))

**message**:

makeRangeVarFromAnyName: improper qualified name (too many dotted names): %s (NameListToString: raw names joined by '.', unquoted)

**sqlstate**: 42601

**position**: @3 = first token of any_name

**condition**:

any_name has more than 3 components. Fires right after the closing ')' (state 4647 is consistent). The base, shell, enum and range forms do not check.

#### actionChecks [12]

**line**: 6756

**nonterminal**: AlterEnumStmt (DROP VALUE alternative)

**message**: dropping an enum value is not implemented

**sqlstate**: 0A000

**position**: @4 = the DROP token

**condition**:

Always for ALTER TYPE any_name DROP VALUE Sconst. Fires right after the Sconst (state 3850 is consistent), before any following token.


### notices (1)

#### notices [1]

**message**:

Lines 5641-6794 contain no WARNING or NOTICE ereports. The only notice reachable from names used here is the lexer's NOTICE 42622 'identifier "%s" will be truncated to "%.*s"' (scansup.c truncate_identifier), raised for identifiers of 64 or more bytes.

**level**: NOTICE (lexer, not in chunk)


### crossRefs (33)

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

### tests (30)

#### tests [1]

**sql**: CREATE SERVER if FOREIGN DATA WRAPPER w

**expect**: accept

**reason**: IF_P not followed by NOT is the server name (ColId).

#### tests [2]

**sql**: CREATE SERVER s FOREIGN DATA WRAPPER w OPTIONS (port 5432)

**expect**: reject

**reason**: generic_option_arg accepts only Sconst: syntax error at or near "5432", position 54.

#### tests [3]

**sql**: ALTER SERVER s OPTIONS (SET 'v', DROP 'w', ADD x 'y', DROP z, SET set 'q')

**expect**: accept

**reason**: SET or DROP followed by SCONST is an option name; otherwise the keyword is an action prefix.

#### tests [4]

**sql**: IMPORT FOREIGN SCHEMA rs LIMIT TO (ONLY a, b *, ONLY (c)) FROM SERVER s INTO public OPTIONS (import_default 'true')

**expect**: accept

**reason**: relation_expr in LIMIT TO accepts the ONLY and '*' forms; OPTIONS may follow INTO.

#### tests [5]

**sql**: CREATE USER MAPPING FOR none SERVER s

**expect**: reject

**reason**: RoleSpec action (17817): ERROR 42939 role name "none" is reserved, position 25. It fires before SERVER is read.

#### tests [6]

**sql**: CREATE POLICY p ON t AS restrictive FOR DELETE TO CURRENT_USER, public USING (a > 0) WITH CHECK (true)

**expect**: accept

**reason**: All optional clauses appear in the required order, and restrictive is an IDENT.

#### tests [7]

**sql**: CREATE POLICY p ON t AS "PERMISSIVE" garbage

**expect**: reject

**reason**:

42601 unrecognized row security option "PERMISSIVE" at position 25 (quoted, case-sensitive), with HINT. It fires before 'garbage' is examined.

#### tests [8]

**sql**: CREATE POLICY p ON t FOR SELECT AS PERMISSIVE

**expect**: reject

**reason**: Clause order is fixed: syntax error at or near "AS", position 33.

#### tests [9]

**sql**: ALTER POLICY p ON t

**expect**: accept

**reason**: All three ALTER POLICY clauses are optional.

#### tests [10]

**sql**:

CREATE TRIGGER before BEFORE INSERT OR UPDATE OF a, b OR DELETE OR TRUNCATE ON s.t REFERENCING OLD TABLE AS new NEW TABLE old FOR STATEMENT WHEN (true) EXECUTE PROCEDURE f(, 1, 2.5, 'x', select, NULL)

**expect**: accept

**reason**:

Covers a trigger named before, an UPDATE OF list, NEW/OLD as transition names, FOR without EACH, EXECUTE PROCEDURE, a leading comma and keyword arguments.

#### tests [11]

**sql**: CREATE TRIGGER t BEFORE INSERT OR INSERT ON x EXECUTE FUNCTION f()

**expect**: reject

**reason**:

parser_yyerror without a lookahead: 42601 duplicate trigger events specified at or near "INSERT" (the second INSERT), position 35.

#### tests [12]

**sql**: CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON x EXECUTE FUNCTION f()

**expect**: reject

**reason**:

UPDATE needs a lookahead (OF?), so the message names the next token: duplicate trigger events specified at or near "ON", position 42.

#### tests [13]

**sql**: CREATE TRIGGER t BEFORE UPDATE OF a OR DELETE OR UPDATE

**expect**: reject

**reason**: duplicate trigger events specified at end of input, position 56.

#### tests [14]

**sql**: CREATE TRIGGER t AFTER INSERT ON x REFERENCING OLD TABLE NEW TABLE n EXECUTE FUNCTION f()

**expect**: reject

**reason**: NEW is taken as the name for OLD TABLE: syntax error at or near "TABLE", position 62.

#### tests [15]

**sql**: CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(-1)

**expect**: reject

**reason**: TriggerFuncArg has no signed numbers: syntax error at or near "-", position 55.

#### tests [16]

**sql**:

CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x FROM y DEFERRABLE INITIALLY DEFERRED ENFORCED FOR EACH ROW EXECUTE FUNCTION f()

**expect**: accept

**reason**: PG19 only: ENFORCED passes processCASbits via &dummy. PG18 rejected it.

#### tests [17]

**sql**: CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x DEFERRABLE NOT VALID FOR EACH ROW EXECUTE FUNCTION f()

**expect**: reject

**reason**: 0A000 constraint triggers cannot be marked NOT VALID, at @11 = DEFERRABLE (position 47), not at NOT.

#### tests [18]

**sql**: CREATE OR REPLACE CONSTRAINT TRIGGER t AFTER INSERT ON x FOR EACH ROW EXECUTE FUNCTION f() garbage

**expect**: reject

**reason**:

0A000 CREATE OR REPLACE CONSTRAINT TRIGGER is not supported, position 1. It is raised when ')' is reduced, before 'garbage' is read.

#### tests [19]

**sql**: CREATE CONSTRAINT TRIGGER t AFTER INSERT ON x NOT DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f()

**expect**: reject

**reason**: 42601 constraint declared INITIALLY DEFERRED must be DEFERRABLE, at INITIALLY (position 62).

#### tests [20]

**sql**: CREATE EVENT TRIGGER e ON when WHEN tag IN ('CREATE TABLE', 'DROP TABLE') AND tag IN ('x') EXECUTE PROCEDURE f()

**expect**: accept

**reason**:

The event name after ON may be any ColLabel, including reserved WHEN. Filters are AND-separated; legacy PROCEDURE is allowed.

#### tests [21]

**sql**: CREATE ASSERTION a CHECK (1 < 2) DEFERRABLE garbage

**expect**: reject

**reason**: Default reduction: 0A000 CREATE ASSERTION is not yet implemented, position 1. There is no syntax error at garbage.

#### tests [22]

**sql**: CREATE ASSERTION a CHECK (true) DEFERRABLE NOT DEFERRABLE

**expect**: reject

**reason**: 42601 conflicting constraint properties at the second element's NOT (position 44). It fires before the assertion error.

#### tests [23]

**sql**: CREATE ASSERTION a CHECK (true) NOT IN

**expect**: reject

**reason**:

NOT before IN becomes NOT_LA, which cannot start an attribute: 0A000 CREATE ASSERTION is not yet implemented, position 1.

#### tests [24]

**sql**: CREATE AGGREGATE a (sfunc = f, stype = int, parallel = safe)

**expect**: reject

**reason**: Old-style items require IDENT names: syntax error at or near "parallel", position 45.

#### tests [25]

**sql**: CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4, function = int4pl, commutator = operator(family.+))

**expect**: accept

**reason**: FAMILY followed by '.' is the operator's schema name, not CREATE OPERATOR FAMILY. operator(family.+) is a qual_all_Op.

#### tests [26]

**sql**:

CREATE TYPE t (input = f, x = a.b%type, y = setof int[], z = operator, w = none, v = <<, u = - 1.5, s = default, r = left)

**expect**: accept

**reason**:

Exercises the def_arg variants: %TYPE, a SETOF array type, a bare operator type name, NONE, Op, signed FCONST, a reserved keyword and a type_func_name keyword.

#### tests [27]

**sql**: CREATE TYPE t (input = f, element = row)

**expect**: reject

**reason**: ROW is a col_name keyword outside def_arg's FIRST set: syntax error at or near "row", position 37.

#### tests [28]

**sql**: CREATE TYPE t (x = operator(1))

**expect**: reject

**reason**:

OPERATOR before '(' always shifts (OPERATOR < '('), and any_operator cannot start with ICONST: syntax error at or near "1", position 29.

#### tests [29]

**sql**: CREATE TYPE a.b.c.d AS (x int) garbage

**expect**: reject

**reason**:

makeRangeVarFromAnyName: 42601 improper qualified name (too many dotted names): a.b.c.d, position 13. It fires before 'garbage' is read.

#### tests [30]

**sql**: ALTER TYPE t DROP VALUE 'x' CASCADE

**expect**: reject

**reason**: 0A000 dropping an enum value is not implemented, at DROP (position 14). It fires right after the string, before CASCADE.


### notes (15)

- How this was checked: bison 3.8.2 was run (in WSL, output to stdout only) on REL_19 gram.y with lookahead and solved-conflict reports. The LALR tables were then simulated with default reductions, the base_yylex filter and this chunk's action checks. All 30 tests and the error positions match that model. Positions are 1-based character offsets; at end of input the position is length+1.
- Action-check timing is the most important porting rule. Bison reads no lookahead in consistent states, so these checks fire before the next token is lexed or validated: 6043, 6129-6152, 6329-6340, 6520, 6756, and the INSERT/DELETE/TRUNCATE case of 6189. Trailing garbage cannot preempt them, and neither can a lexically invalid next token such as an unterminated quote. CREATE ASSERTION (6438) and the UPDATE case of 6189 do read the next token, so a lexer error in that token wins. In the RD parser, run these checks right after consuming the construct's last token. Surface lexer errors lazily, only when the token is first peeked; this includes base_yylex's own lookahead after NOT, WITH, WITHOUT, NULLS, FORMAT, UIDENT and USCONST.
- parser_yyerror (scan.l 1197) prints the last token returned by base_yylex, taken verbatim from the source (original case, quotes included), or 'at end of input'. That token is not always the one after the construct.
- Locations: YYLLOC_DEFAULT (lines 72-83) takes the first RHS symbol whose location is >= 0. So @11 in the constraint trigger is the first attribute's first token, not the offending attribute. Empty nonterminals have location -1.
- Lookahead filter interactions: ConstraintAttributeSpec continues only on raw NOT. NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR becomes NOT_LA and silently ends the list (CREATE ASSERTION ... NOT IN gives 0A000; a constraint trigger ... NOT IN gives a syntax error at NOT). WITH stays WITH before CHECK. U&"..." and quoted identifiers are IDENT, so AS U&"permissive" is accepted.
- PG19-specific: the explicit constraint-trigger checks (6129-6145) and the &dummy argument for is_enforced are new in 19, so ENFORCED is now silently accepted. PG18 instead reported 'TRIGGER constraints cannot be marked ...' from processCASbits.
- Order of first diagnostics for CREATE [OR REPLACE] CONSTRAINT TRIGGER: syntax errors and per-element attribute conflicts (6329/6337) come first, during parsing. Then NOT VALID, NO INHERIT and NOT ENFORCED (all at @11), then OR REPLACE (at @1). processCASbits (6164) never raises here.
- Surprising acceptances: trigger args with a leading comma, f(, 'a'), or keyword args such as f(select, null); a trigger named before/after; NEW/OLD as transition names; NEW/OLD ROW transitions; FOR ROW/STATEMENT without EACH; EXECUTE PROCEDURE; any keyword as event name (ON when, ON execute); LIMIT TO (ONLY a, b *); CREATE FOREIGN TABLE t (); ALTER POLICY p ON t with no clauses; CREATE TYPE t AS () and AS ENUM (); CREATE TYPE a.b.c.d AS ENUM (), since only the composite form checks name length; CREATE OPERATOR != (stored as <>), family.+, class.<, public.public.+; old-style CREATE OR REPLACE AGGREGATE; CREATE USER MAPPING FOR SERVER SERVER s; options named user, set or drop.
- Surprising rejections: OPTIONS values must be string literals. CREATE POLICY AS takes only an IDENT (AS all and AS restrict are syntax errors). Old-style aggregate item names must be IDENT. def_arg rejects col_name keywords that cannot start a type (ROW, VALUES, EXISTS, BETWEEN, POSITION, ...), BCONST/XCONST, PARAM and unqualified %TYPE. CREATE OPERATOR => is rejected. DROP USER MAPPING has no CASCADE and ALTER USER MAPPING has no IF EXISTS. CREATE CONSTRAINT TRIGGER requires AFTER and FOR EACH ROW. An event trigger's EXECUTE needs an empty (). CREATE FOREIGN TABLE has no WITH, PARTITION BY, TABLESPACE or TEMP. Trigger args cannot be negative numbers or dotted names.
- Fixed clause orders: CREATE SERVER is TYPE, VERSION, FOREIGN DATA WRAPPER, OPTIONS. CREATE POLICY is AS, FOR, TO, USING, WITH CHECK. ALTER POLICY is TO, USING, WITH CHECK. CREATE TRIGGER is REFERENCING, FOR, WHEN, EXECUTE. A constraint trigger is FROM, attributes, FOR EACH ROW, WHEN, EXECUTE. An out-of-order clause is reported at its first token, after the earlier optional parts have default-reduced.
- CST tokens vs semantic values: keep tokens exactly as written; the actions normalize values. Iconst trigger args are re-printed with %d (0x10 becomes '16'). MathOp NOT_EQUALS ('!=' or '<>') becomes '<>'. auth_ident USER means CURRENT_USER. An absent TO list in CREATE POLICY means PUBLIC, and an absent FOR means 'all'. Keyword ColLabels and def_args become lower-case keyword text. IDENT is downcased and truncated unless quoted, in which case it is verbatim.
- Checks from other chunks that this chunk reaches: RoleSpec 'role name "none" is reserved' (42939, line 17817) via auth_ident and role_list, firing immediately. qualified_name calls makeRangeVarFromQualifiedName (17614), which gives parser_yyerror('syntax error') at the token after the name for subscripts or .*, or 'improper qualified name (too many dotted names)' at the name start. func_name calls check_func_name (17643), giving a syntax error at '('. Also aggr_args via makeOrderedSetArgs, the PartitionBoundSpec hash-bound checks (3216ff) and the columnDef/TableConstraint helpers.
- Reuse elsewhere: def_arg is also used by reloption_elem (3152-3166); qual_all_Op and func_type by operator_def_arg (10500) and sortby (13505). definition is used by opt_definition (9024), ALTER PUBLICATION/SUBSCRIPTION SET/SKIP (10972/11064/11168) and ALTER TEXT SEARCH DICTIONARY (11957). ConstraintAttributeSpec is used by ConstraintElem (4283-4471) and ALTER CONSTRAINT (2727), so its conflict checks apply there too. generic_option_elem and generic_option_name are used by create_generic_options and alter_generic_options (5588-5636).
- The 'improper qualified name' message uses NameListToString, which joins the raw name strings with '.' and no quoting: CREATE TYPE "a.b".c.d.e AS () gives 'a.b.c.d.e'.
- CREATE OR REPLACE: after OR REPLACE, TRIGGER, CONSTRAINT and AGGREGATE belong to this chunk. ViewStmt spells OR REPLACE explicitly (1519), so the RD parser should parse OR REPLACE once and then dispatch on the next token.
