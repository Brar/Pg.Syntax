# Grammar spec, chunk 09: `AlterOperatorStmt` … `CreatedbStmt`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 9](../planning/workflows/gram19-rd-spec/agents/09-spec-9-alteroperatorstmt.md) and its adversarial review [verify 9](../planning/workflows/gram19-rd-spec/agents/24-verify-9-alteroperatorstmt.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-09-nn`, `PREC-09-nn`, `CHK-09-nn`, `T-09-nnn`, `N-09-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **40 nonterminals** (gram.y lines 10476–11624), 26 decision procedures, 3 precedence entries, 16 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `AlterOperatorStmt`

gram.y 10476 · role: statement

- **Summary:** ALTER OPERATOR op(argtypes) SET ( operator_def_list ): changes operator properties such as restrict, join and commutator.
- **Node mapping:** AlterOperatorStatementSyntax
- **FIRST:** ALTER (then OPERATOR, then all_Op or ColId '.')

### `operator_def_list`

gram.y 10487 · role: list

- **Summary:** One or more operator_def_elem separated by ','.
- **Node mapping:** SeparatedSyntaxList\<DefinitionElementSyntax>
- **FIRST:** ColLabel: IDENT or any keyword token (never the filtered NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA)

### `operator_def_elem`

gram.y 10491 · role: option

- **Summary:** ColLabel | ColLabel = NONE | ColLabel = operator_def_arg. NONE and a bare label both mean a NULL argument.
- **Node mapping:** DefinitionElementSyntax (shared with def_elem: Name token, optional '=' token, optional DefinitionArgumentSyntax; NONE stored as KeywordDefinitionArgumentSyntax)
- **FIRST:** ColLabel tokens

### `operator_def_arg`

gram.y 10500 · role: other

- **Summary:** Value: func_type | reserved_keyword | qual_all_Op | NumericOnly | Sconst. Same as def_arg minus NONE, which operator_def_elem handles.
- **Node mapping:** DefinitionArgumentSyntax (closed, shared with def_arg: TypeDefinitionArgumentSyntax, KeywordDefinitionArgumentSyntax, OperatorDefinitionArgumentSyntax, NumericDefinitionArgumentSyntax, StringDefinitionArgumentSyntax)
- **FIRST:** SCONST; ICONST, FCONST; '+', '-'; Op '\*' '/' '%' '^' '\<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS; OPERATOR; reserved keywords; IDENT, unreserved kw, type_func_name kw, SETOF, type col_name kw (BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR)

### `AlterTypeStmt`

gram.y 10516 · role: statement

- **Summary:** ALTER TYPE any_name SET ( operator_def_list ): changes base-type properties, reusing ALTER OPERATOR's definition list.
- **Node mapping:** AlterTypeSetOptionsStatementSyntax
- **FIRST:** ALTER (then TYPE_P)

### `AlterOwnerStmt`

gram.y 10533 · role: statement

*Corrected by review item R-09-OC-7.*

- **Summary:** ALTER \<kind> \<object> OWNER TO RoleSpec for 24 object kinds (aggregate ... subscription).
- **Node mapping:** AlterOwnerStatementSyntax (Alter token, object-kind keyword tokens, ObjectReferenceSyntax designator [closed: ObjectWithArgs, AnyName, Name, NumericLiteral, OperatorClassReference(any_name USING name)], OWNER, TO, RoleSpecSyntax). The LARGE OBJECT designator is NumericOnly, which can be signed ('+' or '-' followed by FCONST or ICONST), so NumericLiteral has an optional sign token.
- **FIRST:** ALTER

### `CreatePublicationStmt`

gram.y 10772 · role: statement

- **Summary:** CREATE PUBLICATION name [FOR ALL-spec list | FOR object list] [WITH definition]. The action runs preprocess_pub_all_objtype_list or preprocess_pubobj_list.
- **Node mapping:** CreatePublicationStatementSyntax (optional ForClause holding either SeparatedSyntaxList\<PublicationAllObjectsSyntax> or SeparatedSyntaxList\<PublicationObjectSyntax>; optional WithDefinitionClause)
- **FIRST:** CREATE (then PUBLICATION)

### `PublicationObjSpec`

gram.y 10818 · role: clause

- **Summary:** TABLE rel [cols] [WHERE (expr)] | TABLES IN SCHEMA ColId|CURRENT_SCHEMA | continuation: ColId[indirection] / ONLY rel / rel \* / CURRENT_SCHEMA, each with optional [cols] [WHERE].
- **Node mapping:** PublicationObjectSyntax (closed: PublicationTableObjectSyntax, PublicationTablesInSchemaObjectSyntax, PublicationContinuationObjectSyntax{Target: Name|QualifiedName(ColId+indirection)|RelationExpression|CurrentSchema token; ColumnList?; WhereClause?})
- **FIRST:** TABLE, TABLES, CURRENT_SCHEMA, ONLY, IDENT, unreserved kw, col_name kw

### `pub_obj_list`

gram.y 10896 · role: list

- **Summary:** Comma-separated PublicationObjSpec; continuation items inherit the previous item's type in preprocess_pubobj_list.
- **Node mapping:** SeparatedSyntaxList\<PublicationObjectSyntax>
- **FIRST:** same as PublicationObjSpec

### `opt_pub_except_clause`

gram.y 10902 · role: clause

- **Summary:** EXCEPT ( TABLE pub_except_obj_list ) after ALL TABLES, or empty.
- **Node mapping:** PublicationExceptClauseSyntax (optional; EXCEPT, '(', SeparatedSyntaxList\<PublicationExceptTableSyntax>, ')')
- **FIRST:** EXCEPT | empty (follow: ',', WITH, ';', EOF)

### `PublicationAllObjSpec`

gram.y 10907 · role: clause

- **Summary:** ALL TABLES [EXCEPT (...)] | ALL SEQUENCES. location = @1, the ALL token.
- **Node mapping:** PublicationAllObjectsSyntax (ALL, TABLES|SEQUENCES token, optional PublicationExceptClauseSyntax)
- **FIRST:** ALL

### `pub_all_obj_type_list`

gram.y 10923 · role: list

- **Summary:** Comma-separated PublicationAllObjSpec; every item must start with ALL.
- **Node mapping:** SeparatedSyntaxList\<PublicationAllObjectsSyntax>
- **FIRST:** ALL

### `PublicationExceptObjSpec`

gram.y 10929 · role: clause

- **Summary:** relation_expr inside the EXCEPT list (ONLY and '\*' allowed; no column list or WHERE).
- **Node mapping:** PublicationExceptTableSyntax (optional TABLE token + RelationExpressionSyntax)
- **FIRST:** ONLY, IDENT, unreserved kw, col_name kw

### `pub_except_obj_list`

gram.y 10941 · role: list

- **Summary:** First item bare (its TABLE belongs to the EXCEPT clause rule); later items are ', [TABLE] relation_expr'.
- **Node mapping:** SeparatedSyntaxList\<PublicationExceptTableSyntax> (TABLE token is required on the first element and optional after that)
- **FIRST:** ONLY, ColId tokens (TABLE allowed after ',')

### `AlterPublicationStmt`

gram.y 10971 · role: statement

- **Summary:** ALTER PUBLICATION name SET (options) | ADD/SET/DROP pub_obj_list | SET pub_all_obj_type_list; runs the preprocess_\* checks.
- **Node mapping:** AlterPublicationStatementSyntax (closed action: SetPublicationOptionsAction, Add/Set/DropPublicationObjectsAction, SetAllPublicationObjectsAction)
- **FIRST:** ALTER (then PUBLICATION)

### `CreateSubscriptionStmt`

gram.y 11034 · role: statement

- **Summary:** CREATE SUBSCRIPTION name {CONNECTION Sconst | SERVER name} PUBLICATION name_list [WITH definition].
- **Node mapping:** CreateSubscriptionStatementSyntax
- **FIRST:** CREATE (then SUBSCRIPTION)

### `AlterSubscriptionStmt`

gram.y 11063 · role: statement

- **Summary:** ALTER SUBSCRIPTION name SET(opts) | CONNECTION s | SERVER n | REFRESH PUBLICATION/SEQUENCES | ADD/DROP/SET PUBLICATION list | ENABLE | DISABLE | SKIP(opts).
- **Node mapping:** AlterSubscriptionStatementSyntax (closed AlterSubscriptionActionSyntax variants)
- **FIRST:** ALTER (then SUBSCRIPTION)

### `DropSubscriptionStmt`

gram.y 11186 · role: statement

- **Summary:** DROP SUBSCRIPTION [IF EXISTS] name [CASCADE|RESTRICT]. Takes a single name, not a list.
- **Node mapping:** DropSubscriptionStatementSyntax
- **FIRST:** DROP (then SUBSCRIPTION)

### `RuleStmt`

gram.y 11212 · role: statement

- **Summary:** CREATE [OR REPLACE] RULE name AS ON event TO qualified_name [WHERE a_expr] DO [INSTEAD|ALSO] RuleActionList.
- **Node mapping:** CreateRuleStatementSyntax
- **FIRST:** CREATE (then OR REPLACE or RULE)

### `RuleActionList`

gram.y 11229 · role: clause

- **Summary:** NOTHING | single RuleActionStmt | ( RuleActionMulti ). A '(' SELECT ')' resolves to a parenthesized SELECT, not a multi-list.
- **Node mapping:** RuleActionsSyntax (closed: NothingRuleActionsSyntax, SingleRuleActionSyntax(StatementSyntax), MultiRuleActionsSyntax('(' list ')'))
- **FIRST:** NOTHING, '(', SELECT, VALUES, TABLE, WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY

### `RuleActionMulti`

gram.y 11236 · role: list

- **Summary:** ';'-separated rule actions inside parentheses. Items may be empty; empty items are dropped from the AST.
- **Node mapping:** SeparatedSyntaxList\<RuleActionItemSyntax> with ';' separators (empty slot = zero-width EmptyRuleActionSyntax)
- **FIRST:** FIRST(RuleActionStmt) or empty (then ';' or ')')

### `RuleActionStmt`

gram.y 11251 · role: statement

- **Summary:** SelectStmt | InsertStmt | UpdateStmt | DeleteStmt | NotifyStmt. No MERGE or other utility statements.
- **Node mapping:** StatementSyntax restricted to Select/Insert/Update/Delete/Notify statement nodes
- **FIRST:** SELECT, VALUES, TABLE, '(', WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY

### `RuleActionStmtOrEmpty`

gram.y 11259 · role: other

- **Summary:** RuleActionStmt or empty (NULL, dropped from the AST).
- **Node mapping:** RuleActionItemSyntax (StatementSyntax or EmptyRuleActionSyntax)
- **FIRST:** FIRST(RuleActionStmt) or empty

### `event`

gram.y 11264 · role: keyword-category

- **Summary:** Rule event: SELECT | UPDATE | DELETE | INSERT.
- **Node mapping:** token
- **FIRST:** SELECT, UPDATE, DELETE_P, INSERT

### `opt_instead`

gram.y 11270 · role: option

- **Summary:** INSTEAD | ALSO | empty (empty means ALSO).
- **Node mapping:** token (optional)
- **FIRST:** INSTEAD, ALSO, empty

### `NotifyStmt`

gram.y 11285 · role: statement

- **Summary:** NOTIFY ColId [, Sconst]; also usable as a rule action.
- **Node mapping:** NotifyStatementSyntax
- **FIRST:** NOTIFY

### `notify_payload`

gram.y 11295 · role: option

- **Summary:** ',' Sconst or empty.
- **Node mapping:** inline in NotifyStatementSyntax (optional CommaToken + string literal token)
- **FIRST:** ',' | empty

### `ListenStmt`

gram.y 11300 · role: statement

- **Summary:** LISTEN ColId.
- **Node mapping:** ListenStatementSyntax
- **FIRST:** LISTEN

### `UnlistenStmt`

gram.y 11309 · role: statement

- **Summary:** UNLISTEN ColId | UNLISTEN \*.
- **Node mapping:** UnlistenStatementSyntax (ColId token or '\*' token)
- **FIRST:** UNLISTEN

### `TransactionStmt`

gram.y 11336 · role: statement

*Corrected by review item R-09-OC-1.*

- **Summary:** ABORT/COMMIT/ROLLBACK [WORK|TRANSACTION] [chain], START TRANSACTION modes, SAVEPOINT, RELEASE, ROLLBACK TO, PREPARE TRANSACTION, COMMIT/ROLLBACK PREPARED.
- **Node mapping:** abstract TransactionStatementSyntax: StartTransactionStatementSyntax, CommitStatementSyntax, RollbackStatementSyntax, SavepointStatementSyntax, ReleaseSavepointStatementSyntax, RollbackToSavepointStatementSyntax, PrepareTransactionStatementSyntax, CommitPreparedStatementSyntax, RollbackPreparedStatementSyntax. ABORT is the ABORT keyword variant of RollbackStatementSyntax, as END is of CommitStatementSyntax (TransactionStmtLegacy); there are no Abort or End classes (see N-09-13).
- **FIRST:** ABORT_P, START, COMMIT, ROLLBACK, SAVEPOINT, RELEASE, PREPARE

### `TransactionStmtLegacy`

gram.y 11450 · role: statement

- **Summary:** BEGIN [WORK|TRANSACTION] modes | END [WORK|TRANSACTION] [chain]. Only reachable through toplevel_stmt.
- **Node mapping:** BeginStatementSyntax / CommitStatementSyntax (END keyword variant)
- **FIRST:** BEGIN_P, END_P

### `opt_transaction`

gram.y 11472 · role: option

- **Summary:** Noise word WORK | TRANSACTION | empty.
- **Node mapping:** token (optional)
- **FIRST:** WORK, TRANSACTION, empty

### `transaction_mode_item`

gram.y 11477 · role: option

- **Summary:** ISOLATION LEVEL iso_level | READ ONLY | READ WRITE | DEFERRABLE | NOT DEFERRABLE.
- **Node mapping:** TransactionModeSyntax (closed: IsolationLevelModeSyntax, ReadAccessModeSyntax, DeferrableModeSyntax{NOT?})
- **FIRST:** ISOLATION, READ, DEFERRABLE, NOT

### `transaction_mode_list`

gram.y 11496 · role: list

- **Summary:** One or more modes, separated by ',' or simply juxtaposed (historical syntax).
- **Node mapping:** SyntaxList\<TransactionModeSyntax> (each item carries an optional leading ',' token)
- **FIRST:** ISOLATION, READ, DEFERRABLE, NOT

### `transaction_mode_list_or_empty`

gram.y 11505 · role: list

- **Summary:** transaction_mode_list or empty.
- **Node mapping:** inline (possibly empty SyntaxList\<TransactionModeSyntax>)
- **FIRST:** ISOLATION, READ, DEFERRABLE, NOT, empty

### `opt_transaction_chain`

gram.y 11511 · role: option

- **Summary:** AND CHAIN | AND NO CHAIN | empty.
- **Node mapping:** TransactionChainClauseSyntax (optional; AND, NO?, CHAIN)
- **FIRST:** AND, empty

### `ViewStmt`

gram.y 11526 · role: statement

- **Summary:** CREATE [OR REPLACE] OptTemp [RECURSIVE] VIEW qname [(cols)] [WITH (relopts)] AS SelectStmt [check option]. RECURSIVE requires cols and rejects a check option.
- **Node mapping:** CreateViewStatementSyntax (OrReplace?, persistence tokens, RECURSIVE?, VIEW, QualifiedName, ColumnList?, RelOptionsClause?, AS, SelectStatementSyntax, ViewCheckOptionClauseSyntax?)
- **FIRST:** CREATE

### `opt_check_option`

gram.y 11594 · role: clause

- **Summary:** WITH [CASCADED|LOCAL] CHECK OPTION, or empty.
- **Node mapping:** ViewCheckOptionClauseSyntax (optional)
- **FIRST:** WITH, empty (follow: ';', EOF, CREATE, GRANT)

### `LoadStmt`

gram.y 11608 · role: statement

- **Summary:** LOAD Sconst (file_name).
- **Node mapping:** LoadStatementSyntax
- **FIRST:** LOAD

### `CreatedbStmt`

gram.y 11624 · role: statement

- **Summary:** CREATE DATABASE name [WITH] createdb_opt_list, which can be empty even after WITH.
- **Node mapping:** CreateDatabaseStatementSyntax (optional WITH token, SyntaxList\<CreateDatabaseOptionSyntax>)
- **FIRST:** CREATE (then DATABASE)

## Decision procedures

### DP-09-01 · AlterOwnerStmt · gram.y 10533

- **Problem:** All 24 OWNER TO forms share an 'ALTER \<kind> \<designator>' prefix with RenameStmt (9521ff), AlterObjectSchemaStmt (10198ff), AlterObjectDependsStmt (10124ff), AlterOperatorStmt, AlterTypeStmt and kind-specific ALTER statements. Bison only commits at the token after the designator.
- **Lookahead:** 1 token after the designator (DATABASE needs 2, see the DATABASE entry)
- **Procedure:** Left-factor the ALTER statements. Switch on the kind keyword(s): AGGREGATE, COLLATION, CONVERSION_P, DATABASE, DOMAIN_P, FUNCTION, [PROCEDURAL] LANGUAGE, LARGE_P OBJECT_P, OPERATOR [CLASS|FAMILY], PROCEDURE, ROUTINE, SCHEMA, TYPE_P, TABLESPACE, STATISTICS, TEXT_P SEARCH {DICTIONARY|CONFIGURATION|PARSER|TEMPLATE}, FOREIGN {DATA_P WRAPPER|TABLE}, SERVER, EVENT TRIGGER, PUBLICATION, SUBSCRIPTION. Parse the designator once with that kind's production (aggregate_with_argtypes | any_name | name | function_with_argtypes | NumericOnly | operator_with_argtypes | any_name USING name). If tok==OWNER, require TO and parse RoleSpec. Other tokens go to the sibling statements. If no sibling accepts the token, it is the error token: TEXT SEARCH PARSER/TEMPLATE and LARGE OBJECT have no OWNER/RENAME respectively.
- **Examples:**
  - ALTER AGGREGATE agg(\*) OWNER TO bob
  - ALTER PROCEDURAL LANGUAGE plpgsql OWNER TO CURRENT_ROLE
  - ALTER TEXT SEARCH PARSER p OWNER TO bob  -- error at OWNER

### DP-09-02 · AlterOwnerStmt · gram.y 10614

*Corrected by review item R-08-OC-4.*

- **Problem:** After ALTER OPERATOR, CLASS and FAMILY (unreserved) can start the opclass/opfamily form or be the schema ColId of a qualified operator (any_operator: ColId '.' any_operator). Bison shifts CLASS; state 998 default-reduces it to unreserved_keyword (rule 2553), which then becomes ColId, the operator's schema before '.'.
- **Lookahead:** 2 tokens
- **Procedure:** If tok in {CLASS, FAMILY} and peek(1) != '.': take the class/family form: any_name USING name, then OWNER TO RoleSpec | RENAME TO name | SET SCHEMA name (FAMILY also ADD/DROP via AlterOpFamilyStmt). Otherwise parse operator_with_argtypes: while tok is a ColId token, require peek(1)=='.' (else consume the ColId and report the error at the following token), then consume ColId '.'. Next require an all_Op token (Op or MathOp), then oper_argtypes. Error tokens match Bison, e.g. 'ALTER OPERATOR CLASS (' fails at '('.
- **Examples:**
  - ALTER OPERATOR class.+ (int4, int4) OWNER TO bob
  - ALTER OPERATOR CLASS int4_ops USING btree OWNER TO bob
  - ALTER OPERATOR family.@@ (NONE, int4) SET (restrict = eqsel)

### DP-09-03 · AlterOwnerStmt · gram.y 10560

- **Problem:** ALTER DATABASE name OWNER may be AlterOwnerStmt (OWNER TO) or AlterDatabaseStmt (11705), whose createdb_opt_name includes OWNER (OWNER [=] value). Bison state 1536 shifts TO and otherwise reduces createdb_opt_name.
- **Lookahead:** 2 tokens
- **Procedure:** If tok==OWNER and peek(1)==TO: AlterOwnerStmt. Otherwise parse createdb_opt_items starting with OWNER: optional '=', then a mandatory value (NumericOnly | opt_boolean_or_string | DEFAULT).
- **Examples:**
  - ALTER DATABASE d OWNER TO bob
  - ALTER DATABASE d OWNER bob  -- AlterDatabaseStmt option, accepted by the grammar
  - ALTER DATABASE d OWNER  -- error at end of input

### DP-09-04 · AlterOwnerStmt · gram.y 10677

- **Problem:** ALTER STATISTICS any_name OWNER TO: any_name can start with IF_P (unreserved), which collides with AlterStatsStmt 'ALTER STATISTICS IF_P EXISTS any_name SET STATISTICS' (4865).
- **Lookahead:** 2 tokens
- **Procedure:** If tok==IF_P and peek(1)==EXISTS: take the IF EXISTS form (AlterStatsStmt). Otherwise parse any_name, which may be the identifier 'if'.
- **Examples:**
  - ALTER STATISTICS if OWNER TO bob
  - ALTER STATISTICS IF EXISTS s SET STATISTICS 10

### DP-09-05 · AlterOperatorStmt · gram.y 10477

- **Problem:** After operator_with_argtypes (or TYPE any_name, AlterTypeStmt 10517), SET starts both SET ( operator_def_list ) (this chunk) and SET SCHEMA name (AlterObjectSchemaStmt 10258/10458). OWNER starts AlterOwnerStmt. For TYPE, RENAME/ADD_P/DROP/ALTER lead to RenameStmt, AlterEnumStmt or AlterCompositeTypeStmt.
- **Lookahead:** 2 tokens
- **Procedure:** Parse the designator once. OWNER: require TO, then RoleSpec. SET: if peek(1)=='(' parse SET '(' operator_def_list ')'; if peek(1)==SCHEMA take AlterObjectSchemaStmt; otherwise consume SET and report the error at the next token (Bison states 1633/1727 shift only '(' and SCHEMA).
- **Examples:**
  - ALTER OPERATOR = (int4, int4) SET (restrict = eqsel)
  - ALTER TYPE t SET SCHEMA s
  - ALTER TYPE t SET (storage = plain)

### DP-09-06 · operator_def_arg · gram.y 10500

- **Problem:** Value alternatives overlap. '+' and '-' start both NumericOnly and MathOp. OPERATOR (unreserved) starts both qual_all_Op and func_type (type named 'operator'). NONE (operator_def_elem 10491) must be told apart from func_type.
- **Lookahead:** 2 tokens
- **Procedure:** After ColLabel: if tok=='=', parse a value; otherwise the item ends (',' or ')' expected). Value: NONE gives the NONE alternative (NONE is a col_name keyword and cannot start func_type). SCONST gives Sconst. ICONST/FCONST give NumericOnly. '+' or '-': if peek(1) is ICONST/FCONST, parse a signed NumericOnly, else MathOp (Bison state 4584 reduces MathOp by default). Other Op/MathOp tokens give qual_all_Op. OPERATOR: if peek(1)=='(', parse qual_all_Op OPERATOR '(' any_operator ')' (precedence shift); otherwise it is the type name 'operator' (func_type, may continue with '.', '[' or ARRAY). A reserved_keyword token gives a keyword string. Anything else is func_type (Typename, type_function_name attrs '%' TYPE_P, or SETOF ...). Other col_name keywords such as VALUES and EXISTS are syntax errors.
- **Examples:**
  - ALTER OPERATOR === (int4, int4) SET (commutator = OPERATOR(public.===), negator = operator)
  - ALTER TYPE t SET (typmod_in = -1, x = +)
  - ALTER TYPE t SET (x = operator(10))  -- error at 10

### DP-09-07 · CreatePublicationStmt · gram.y 10772

*Corrected by review item R-09-OC-3, R-09-OC-8.*

- **Problem:** After name, choose between no FOR clause, an ALL-spec list and an object list; the lists cannot be mixed.
- **Lookahead:** 1 token
- **Procedure:** After name: FOR, then if tok==ALL parse pub_all_obj_type_list, else parse pub_obj_list. Then WITH gives definition; otherwise the statement ends. opt_definition takes only a plain WITH: WITH_LA (WITH before TIME or ORDINALITY) ends the statement instead, so the preprocess checks run, then the error lands on WITH. In an ALL list, ',' must be followed by ALL (error at e.g. TABLE). In an object list, ALL (reserved) is an error. Run preprocess_\* as soon as the statement is complete, before the caller checks for ';' or EOF (Bison default reductions; states 3110/3111). When the statement ends with WITH (...), states 3914 (definition), 3112 (opt_definition) and 3948/3949 (CreatePublicationStmt) are all consistent, so preprocess_pubobj_list / preprocess_pub_all_objtype_list run before the next token is lexed, and even a trailing lexer error loses. Without the WITH clause, state 2942/3110 fetches the lookahead first, so a lexer error in that token wins.
- **Examples:**
  - CREATE PUBLICATION p
  - CREATE PUBLICATION p FOR ALL TABLES, ALL SEQUENCES WITH (publish = 'insert')
  - CREATE PUBLICATION p FOR ALL TABLES, TABLE t  -- error at TABLE
  - CREATE PUBLICATION p FOR TABLE t WITH ordinality  -- WITH_LA: the checks pass, then error at WITH

### DP-09-08 · PublicationObjSpec · gram.y 10818

- **Problem:** The first token must select among TABLE, TABLES IN SCHEMA, CURRENT_SCHEMA, ONLY and the ColId continuation forms. TABLES (unreserved) is also a ColId.
- **Lookahead:** 2 tokens (TABLES IN)
- **Procedure:** TABLE: TABLE relation_expr opt_column_list OptWhereClause. TABLES with peek(1)==IN_P: TABLES IN SCHEMA, then CURRENT_SCHEMA or ColId (nothing may follow). CURRENT_SCHEMA (a type_func_name keyword, not a ColId): continuation CURRENT_SCHEMA, with nothing after it. ONLY: extended_relation_expr (ONLY qualified_name | ONLY '(' qualified_name ')') plus optional cols and WHERE. Any other ColId token, including TABLES not followed by IN: see the next entry. Anything else: syntax error at tok.
- **Examples:**
  - CREATE PUBLICATION p FOR TABLE t, tables  -- 'tables' is a table name
  - CREATE PUBLICATION p FOR TABLES IN SCHEMA s, CURRENT_SCHEMA
  - CREATE PUBLICATION p FOR TABLES IN SCHEMA s (a)  -- error at '('

### DP-09-09 · PublicationObjSpec · gram.y 10841

*Corrected by review item R-09-OC-5.*

- **Problem:** After a ColId, the input can continue as a plain continuation (10841), ColId indirection (10868), or extended_relation_expr 'qualified_name \*' (10879). Bison's default reduction in states 2942/3764 is an empty opt_column_list.
- **Lookahead:** 1 token (after indirection)
- **Procedure:** After the ColId: if tok is '.' or '[', parse indirection. Then if tok=='\*', validate it as qualified_name immediately (check_qualified_name and the too-many-dots check; parser_yyerror reports at '\*'), consume '\*', then parse opt_column_list and OptWhereClause, and build an extended object with location left at 0: extended_relation_expr opt_column_list OptWhereClause (10879) still allows a column list and a WHERE clause there. Otherwise build the 'ColId indirection' continuation: parse opt_column_list and OptWhereClause, then validate. A parser_yyerror here reports at the WHERE clause's ')' if a WHERE was parsed, else at the current token; too-many-dots reports at @1. If tok=='\*' directly after the ColId, take the extended form, again with optional cols and WHERE. Otherwise it is a 'ColId' continuation with optional cols and WHERE. Any unexpected token just ends the object; it is not an error here.
- **Examples:**
  - CREATE PUBLICATION p FOR TABLE x, s.t (a) WHERE (a > 0)
  - CREATE PUBLICATION p FOR TABLE x, t \*
  - CREATE PUBLICATION p FOR TABLE x, a[1] WHERE (true)  -- syntax error at the final ')'
  - CREATE PUBLICATION p FOR TABLE x, s.t \* (a) WHERE (a > 0)  -- the extended form takes a column list and a WHERE clause

### DP-09-10 · PublicationAllObjSpec · gram.y 10907

- **Problem:** ALL TABLES may be followed by an EXCEPT list; in that list TABLE is optional after the first item (opt_table, 10943).
- **Lookahead:** 1 token
- **Procedure:** ALL, then TABLES or SEQUENCES (anything else is an error). After ALL TABLES: EXCEPT, then '(' TABLE relation_expr { ',' [TABLE] relation_expr } ')'. TABLE is consumed if tok==TABLE, since relation_expr never starts with TABLE. ALL SEQUENCES takes no EXCEPT; an EXCEPT there is reported as a syntax error only after the statement's duplicate checks.
- **Examples:**
  - CREATE PUBLICATION p FOR ALL TABLES EXCEPT (TABLE a, ONLY b, TABLE c \*)
  - CREATE PUBLICATION p FOR ALL TABLES EXCEPT (a)  -- error at a
  - CREATE PUBLICATION p FOR ALL SEQUENCES EXCEPT (TABLE a)  -- error at EXCEPT

### DP-09-11 · AlterPublicationStmt · gram.y 10971

- **Problem:** After name, SET starts three alternatives: definition, pub_obj_list and pub_all_obj_type_list. It also shares a prefix with OWNER TO (10731) and RENAME TO (9673).
- **Lookahead:** 2 tokens (SET + next)
- **Procedure:** OWNER: TO RoleSpec. RENAME: TO name. ADD_P or DROP: pub_obj_list (ALL is a syntax error). SET: if tok=='(' parse definition; if tok==ALL parse pub_all_obj_type_list; otherwise parse pub_obj_list (no PublicationObjSpec starts with '('). Run the preprocess_\* check when the statement completes.
- **Examples:**
  - ALTER PUBLICATION p SET (publish = 'insert')
  - ALTER PUBLICATION p SET ALL TABLES EXCEPT (TABLE t)
  - ALTER PUBLICATION p ADD ALL TABLES  -- error at ALL

### DP-09-12 · AlterSubscriptionStmt · gram.y 11063

*Corrected by review item R-09-OC-8.*

- **Problem:** Alternatives share the prefixes SET (definition | PUBLICATION ...) and REFRESH (PUBLICATION | SEQUENCES), plus siblings OWNER TO and RENAME TO.
- **Lookahead:** 2 tokens
- **Procedure:** Left-factor. SET: '(' gives definition, PUBLICATION gives name_list opt_definition. REFRESH: PUBLICATION gives opt_definition; SEQUENCES. ADD_P or DROP: PUBLICATION name_list opt_definition. CONNECTION Sconst; SERVER name; ENABLE_P; DISABLE_P; SKIP definition; OWNER TO RoleSpec; RENAME TO name. Any other token is the error token. opt_definition takes only a plain WITH: WITH_LA (WITH before TIME or ORDINALITY) ends the statement instead, and the error lands on WITH.
- **Examples:**
  - ALTER SUBSCRIPTION s REFRESH SEQUENCES
  - ALTER SUBSCRIPTION s SET PUBLICATION p WITH (refresh = false)
  - ALTER SUBSCRIPTION s SERVER srv

### DP-09-13 · DropSubscriptionStmt · gram.y 11195

- **Problem:** IF_P (unreserved) starts IF EXISTS or is the subscription name itself. Bison state 1194 reduces IF to a name before CASCADE, RESTRICT, ';' or EOF, and shifts EXISTS.
- **Lookahead:** 2 tokens
- **Procedure:** If tok==IF_P and peek(1)==EXISTS: consume IF EXISTS, then name. Otherwise parse name (may be 'if'). Then opt_drop_behavior. Errors land on the same token as Bison.
- **Examples:**
  - DROP SUBSCRIPTION if CASCADE  -- drops subscription "if"
  - DROP SUBSCRIPTION IF EXISTS s RESTRICT
  - DROP SUBSCRIPTION if exists  -- error at end of input

### DP-09-14 · ViewStmt · gram.y 11526

*Corrected by review item R-09-REF-1, R-09-OC-6.*

- **Problem:** CREATE dispatch. OR REPLACE is shared by ViewStmt (explicit OR REPLACE) and opt_or_replace users (RuleStmt 11212, functions, triggers, ...). OptTemp is shared with CreateStmt, CreateAsStmt, CreateSeqStmt and ExecuteStmt's 'CREATE OptTemp TABLE create_as_target AS EXECUTE' (12397/12415; state 714 contains rules 1633/1634), so TABLE after OptTemp can lead to CreateStmt, CreateAsStmt or ExecuteStmt. UNLOGGED is also OptNoLog of CreateMatViewStmt (4948, OptNoLog 4993). State 13 (after CREATE) has 'MATERIALIZED reduce using rule 647 (OptNoLog)'. State 712 (after CREATE UNLOGGED) has items 'OptTemp: UNLOGGED • [RECURSIVE, SEQUENCE, TABLE, VIEW]' and 'OptNoLog: UNLOGGED • [MATERIALIZED]', with 'MATERIALIZED reduce using rule 646 (OptNoLog)' and $default OptTemp. Bison state 1119 reduces OptTemp to empty before VIEW/RECURSIVE, otherwise opt_or_replace.
- **Lookahead:** up to 3 tokens (CREATE OR REPLACE x, CREATE LOCAL TEMP x)
- **Procedure:** After CREATE:
  - OR requires REPLACE. Then tok in {TEMPORARY, TEMP, LOCAL, GLOBAL, UNLOGGED, VIEW, RECURSIVE} gives ViewStmt (OR REPLACE forms); RULE gives RuleStmt; FUNCTION/PROCEDURE/AGGREGATE/TRIGGER/CONSTRAINT/TRUSTED/PROCEDURAL/LANGUAGE/TRANSFORM go to the other statements; anything else is an error at tok. This OR REPLACE branch is correct as written (state 1119).
  - Top level, after CREATE without OR. (1) If tok==UNLOGGED and peek(1)==MATERIALIZED: CreateMatViewStmt with OptNoLog=UNLOGGED. (2) Else if tok is TEMPORARY, TEMP, LOCAL, GLOBAL or UNLOGGED: parse OptTemp. LOCAL and GLOBAL need TEMP|TEMPORARY next. GLOBAL TEMP[ORARY] emits its WARNING as soon as OptTemp is complete (state 1110 is consistent). Then require TABLE (CreateStmt, CreateAsStmt, or ExecuteStmt's CREATE TABLE ... AS EXECUTE: state 714 holds rules 1633/1634), SEQUENCE, VIEW or RECURSIVE VIEW; anything else is the error token. (3) Otherwise OptTemp is empty: dispatch on tok. VIEW or RECURSIVE gives ViewStmt; MATERIALIZED gives CreateMatViewStmt with empty OptNoLog; RULE, PUBLICATION, SUBSCRIPTION, DATABASE etc. go to their own statements.
  - In a CREATE SCHEMA element (state 3116), UNLOGGED is always OptTemp (state 1897 is consistent), so MATERIALIZED is the error token there; see DP-09-25.
- **Examples:**
  - CREATE OR REPLACE TEMP RECURSIVE VIEW v (n) AS SELECT 1
  - CREATE OR REPLACE RULE r AS ON INSERT TO t DO NOTHING
  - CREATE OR REPLACE TEMP TABLE t (a int)  -- error at TABLE
  - CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1  -- accepted: UNLOGGED is OptNoLog before MATERIALIZED

### DP-09-15 · RuleActionList · gram.y 11232

- **Problem:** '(' after DO [INSTEAD|ALSO] can start '( RuleActionMulti )' or select_with_parens via RuleActionStmt -> SelectStmt. Bison resolves the ')' shift/reduce conflict in favor of shifting (SelectStmt %prec UMINUS \< ')', states 6425/6426), so '(' select ')' becomes a select_with_parens.
- **Lookahead:** 1 token, with the decision deferred until the first inner item is parsed (no backtracking)
- **Procedure:** NOTHING gives Nothing. tok in {SELECT, VALUES, TABLE, WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY} gives a single RuleActionStmt. '(': consume it, then branch on tok. (a) ')' or ';': multi-list, first item empty. (b) INSERT, UPDATE, DELETE_P or NOTIFY: multi-list. (c) WITH or WITH_LA: parse with_clause; if tok is then INSERT, UPDATE or DELETE_P, the DML statement starts a multi-list; otherwise continue it as a select, S. (d) SELECT, VALUES, TABLE or '(': parse a full SelectStmt S (greedy). (e) Anything else: syntax error at tok. With a select S: if tok==')', consume it, wrap P = select_with_parens('(' S ')'), and continue parsing a SelectStmt whose leading select_clause is P (UNION/INTERSECT/EXCEPT, ORDER BY, LIMIT/OFFSET/FETCH, FOR locking); the result is a single action. If tok==';', it is a multi-list with S first. Otherwise syntax error at tok.
- **Examples:**
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2  -- accepted
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3  -- error at UNION
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD ((SELECT 1) ORDER BY 1)

### DP-09-16 · RuleActionStmt · gram.y 11251

- **Problem:** WITH and WITH_LA start SelectStmt (with_clause select_clause) as well as Insert, Update and Delete (opt_with_clause). The choice is only known after the full with_clause.
- **Lookahead:** unbounded prefix (with_clause), then 1 token
- **Procedure:** Parse with_clause (WITH_LA is used when the first CTE is named time or ordinality). Then INSERT gives InsertStmt, UPDATE gives UpdateStmt, DELETE_P gives DeleteStmt, and SELECT/VALUES/TABLE/'(' give a select. Anything else is a syntax error at tok; MERGE is not allowed in rule actions.
- **Examples:**
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) INSERT INTO u SELECT \* FROM q
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) SELECT \* FROM q
  - CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) MERGE INTO u USING q ON true WHEN MATCHED THEN DO NOTHING  -- error at MERGE

### DP-09-17 · RuleActionMulti · gram.y 11236

- **Problem:** An empty alternative inside a ';'-separated list. Items may be empty, and the terminator ')' cannot start an item.
- **Lookahead:** 1 token
- **Procedure:** Inside the parentheses: if tok is ';' or ')', the item is empty; otherwise parse RuleActionStmt. While tok==';', consume it and parse the next item, which may be empty. Then require ')' (error at tok otherwise). Keep empty items as zero-width nodes in the CST; drop them in the AST. '()' and '(;;)' are valid.
- **Examples:**
  - CREATE RULE r AS ON DELETE TO t DO ()
  - CREATE RULE r AS ON DELETE TO t DO ALSO (; NOTIFY ch; )
  - CREATE RULE r AS ON DELETE TO t DO (NOTIFY a NOTIFY b)  -- error at second NOTIFY

### DP-09-18 · TransactionStmt · gram.y 11403

- **Problem:** SAVEPOINT (unreserved) can be the optional keyword or the savepoint name itself, in 'ROLLBACK opt_transaction TO [SAVEPOINT] ColId' (11403/11412) and 'RELEASE [SAVEPOINT] ColId' (11385/11394). Bison states 2067/830 reduce SAVEPOINT to a name only before ';' or EOF.
- **Lookahead:** 2 tokens
- **Procedure:** ROLLBACK: PREPARED gives PREPARED Sconst; otherwise optional WORK|TRANSACTION, then TO gives the savepoint form, AND gives the chain, else the statement ends. After TO, and after RELEASE: if tok==SAVEPOINT and peek(1) is a ColId token (IDENT, unreserved or col_name kind; filtered \*_LA kinds do not count), consume SAVEPOINT and then ColId; otherwise parse ColId, so SAVEPOINT itself is the name. The TO forms take no AND CHAIN.
- **Examples:**
  - ROLLBACK TO SAVEPOINT  -- savepoint named "savepoint"
  - RELEASE SAVEPOINT savepoint
  - ROLLBACK TO SAVEPOINT nulls first  -- NULLS_LA is not a ColId: error at nulls

### DP-09-19 · TransactionStmt · gram.y 11421

- **Problem:** PREPARE TRANSACTION Sconst (two-phase commit) conflicts with PrepareStmt 'PREPARE name ...', where name may be the unreserved word TRANSACTION. Bison state 825 shifts SCONST and otherwise reduces TRANSACTION to a name.
- **Lookahead:** 3 tokens from statement start
- **Procedure:** At a statement-initial PREPARE: if peek(1)==TRANSACTION and peek(2)==SCONST (USCONST is already folded to SCONST), parse PrepareTransactionStatement. Otherwise parse PrepareStmt with name = ColId.
- **Examples:**
  - PREPARE TRANSACTION 'gid1'
  - PREPARE transaction AS SELECT 1
  - PREPARE transaction (int) AS SELECT $1

### DP-09-20 · transaction_mode_list · gram.y 11496

- **Problem:** Separators are optional (11499 vs 11501), so the list cannot be a plain separated list.
- **Lookahead:** 1 token
- **Procedure:** After each item: if tok==',', consume it and require another item; else if tok in {ISOLATION, READ, DEFERRABLE, NOT}, parse the next item without a comma; else stop. Items: ISOLATION LEVEL iso_level (READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE); READ ONLY|WRITE; DEFERRABLE; NOT DEFERRABLE. NOT here is plain NOT: the filter only makes NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR.
- **Examples:**
  - BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY, NOT DEFERRABLE
  - START TRANSACTION READ WRITE,
  - START TRANSACTION READ COMMITTED  -- error at COMMITTED

### DP-09-21 · TransactionStmtLegacy · gram.y 11450

- **Problem:** BEGIN/END statements exist only in toplevel_stmt (line 995). stmt, and therefore routine_body_stmt and RuleActionStmt, excludes them, so their meaning depends on context.
- **Lookahead:** 1 token plus context
- **Procedure:** Give the RD statement parser a context flag. At top level, BEGIN_P/END_P start TransactionStmtLegacy. Inside BEGIN ATOMIC bodies, END_P ends the body and BEGIN_P is a syntax error. TransactionStmt itself is part of stmt, so it is accepted inside routine bodies.
- **Examples:**
  - BEGIN WORK
  - END TRANSACTION AND NO CHAIN
  - CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC BEGIN; END  -- error at second BEGIN

### DP-09-22 · ViewStmt · gram.y 11554

- **Problem:** Optional clauses in a fixed order, each with a distinct first token. RECURSIVE makes the column list mandatory.
- **Lookahead:** 1 token
- **Procedure:** After qualified_name: '(' parses columnList ')' (required for RECURSIVE; otherwise the current token, e.g. AS, is the error). Then WITH parses reloptions, and '(' must follow. Then AS SelectStmt, then opt_check_option. No other order is accepted.
- **Examples:**
  - CREATE VIEW v (a) WITH (security_barrier) AS SELECT 1
  - CREATE RECURSIVE VIEW v AS SELECT 1  -- error at AS
  - CREATE VIEW v WITH CHECK OPTION AS SELECT 1  -- error at CHECK

### DP-09-23 · opt_check_option · gram.y 11594

*Corrected by review item R-09-OC-4.*

- **Problem:** An optional clause after a greedy SelectStmt. Its follow set also includes CREATE and GRANT, because ViewStmt is a CREATE SCHEMA element (schema_stmt, 1643). The a_expr rule 'IS [NOT] JSON ...' takes WITH by precedence, and FETCH FIRST|NEXT [n] ROW|ROWS WITH TIES (limit_clause, 13562) also consumes a plain WITH, because only ONLY or WITH can follow ROW/ROWS.
- **Lookahead:** 1 token
- **Procedure:** After the view query: WITH gives CHECK OPTION | CASCADED CHECK OPTION | LOCAL CHECK OPTION (error at the token after WITH otherwise); else the clause is empty. The select parser consumes a plain WITH in two places: after IS [NOT] JSON [VALUE|ARRAY|OBJECT|SCALAR], where WITH (and WITHOUT) are always taken as the start of WITH UNIQUE [KEYS], and after FETCH FIRST|NEXT [n] ROW|ROWS, where WITH starts WITH TIES (limit_clause, 13562). Consequently '... IS JSON WITH CHECK OPTION' and '... FETCH FIRST 1 ROW WITH CHECK OPTION' fail at CHECK.
- **Examples:**
  - CREATE VIEW v AS SELECT 1 WITH LOCAL CHECK OPTION
  - CREATE VIEW v AS SELECT 1 IS JSON WITH UNIQUE WITH CHECK OPTION
  - CREATE SCHEMA s CREATE VIEW v AS SELECT 1 GRANT SELECT ON v TO PUBLIC
  - CREATE VIEW v AS SELECT 1 FETCH FIRST 1 ROW WITH CHECK OPTION  -- error at CHECK

### DP-09-24 · CreatedbStmt · gram.y 11624

- **Problem:** opt_with accepts WITH, WITH_LA or empty, and createdb_opt_list may be empty.
- **Lookahead:** 1 token
- **Procedure:** After name: if tok is WITH or WITH_LA, consume it. Then parse createdb_opt_item while tok is one of IDENT, CONNECTION, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE. Zero items is valid, even after WITH. After WITH_LA (WITH before TIME/ORDINALITY), the following TIME or ORDINALITY word is the error token.
- **Examples:**
  - CREATE DATABASE d WITH
  - CREATE DATABASE d OWNER = bob TEMPLATE template0 CONNECTION LIMIT -1
  - CREATE DATABASE d WITH ordinality 1  -- error at ordinality

### DP-09-25 · ViewStmt · gram.y 11526

*Source: added from review item R-09-MDP-1.*

- **Problem:** ViewStmt is also a schema_stmt (1637-1643). Inside CREATE SCHEMA, the CREATE dispatch is a different LALR state (3116). It holds only CreateStmt, IndexStmt, CreateSeqStmt, CreateTrigStmt and ViewStmt items, with $default = reduce OptTemp. UNLOGGED there is always OptTemp (state 1897, consistent). State 3953 (after OptTemp) has no CreateAsStmt or ExecuteStmt items, so TABLE leads only to CreateStmt. After CREATE OR REPLACE (shared state 1119), opt_or_replace leads to state 3954, which accepts only TRIGGER or CONSTRAINT. The spec gives only the top-level dispatch; its notes merely say that all four ViewStmt forms are accepted inside CREATE SCHEMA.
- **Procedure:** In schema-element context, after CREATE: UNIQUE or INDEX gives IndexStmt; TRIGGER or CONSTRAINT gives CreateTrigStmt. OR requires REPLACE; then TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED, VIEW or RECURSIVE gives ViewStmt, TRIGGER or CONSTRAINT gives CreateTrigStmt, and anything else (RULE, FUNCTION, AGGREGATE, ...) is the error token. Otherwise parse OptTemp (may be empty; the GLOBAL warning fires as usual). Then TABLE gives CreateStmt only (so 'CREATE TABLE t AS ...' fails at AS), SEQUENCE gives CreateSeqStmt, and VIEW or RECURSIVE gives ViewStmt. Any other token (MATERIALIZED, RULE, PUBLICATION, DATABASE, ...) is a syntax error at that token. Examples: 'CREATE SCHEMA s CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1' fails at MATERIALIZED; 'CREATE SCHEMA s CREATE OR REPLACE RULE r AS ON INSERT TO t DO NOTHING' fails at RULE.

### DP-09-26 · CreateSubscriptionStmt · gram.y 11034

*Source: review item R-09-OC-8.*

- **Problem:** CreatePublicationStmt, CreateSubscriptionStmt and AlterSubscriptionStmt use opt_definition, which takes only a plain WITH. WITH_LA (WITH before TIME or ORDINALITY) ends the statement instead. CreatedbStmt's opt_with does accept WITH_LA (DP-09-24).
- **Lookahead:** 1 token (filtered kind)
- **Procedure:** After CREATE SUBSCRIPTION name, CONNECTION Sconst or SERVER name, then PUBLICATION name_list: if tok is WITH (raw kind), parse definition; otherwise the statement ends. WITH_LA ends the statement too, so the error lands on WITH. DP-09-07 (CreatePublicationStmt) and DP-09-12 (AlterSubscriptionStmt) state the same rule.

## Precedence

### PREC-09-01 · gram.y 11232

- **Rule:** RuleActionList: '(' RuleActionMulti ')' against select_with_parens: '(' select_no_parens ')' and '(' select_with_parens ')'. The conflicting reductions are SelectStmt: select_no_parens %prec UMINUS and select_with_parens %prec UMINUS (13088-13089).
- **Precedence:** UMINUS (line 900) \< ')' (line 902), so shift (bison states 6426 and 6425: 'resolved as shift (UMINUS \< ')')')
- **Effect:** If the first item after the action-list '(' is a SELECT directly followed by ')', the parentheses form a select_with_parens. The action list is then one SelectStmt that may continue with UNION/INTERSECT/EXCEPT, ORDER BY, LIMIT/OFFSET/FETCH or FOR locking. The multi-action form applies only when the first item is empty, non-SELECT, or followed by ';'.

### PREC-09-02 · gram.y 10503

*Corrected by review item R-05-OC-3 (chunk 05).*

- **Rule:** operator_def_arg: qual_all_Op, where qual_all_Op: OPERATOR '(' any_operator ')' (16962), against func_type via the reduction unreserved_keyword: OPERATOR.
- **Precedence:** OPERATOR (line 893) \< '(' (line 902), so shift (bison state 4583: 'resolved as shift (OPERATOR \< '(')')
- **Effect:** 'name = OPERATOR(' with OPERATOR as the first token of the value always starts a qualified operator. After SETOF, a type 'operator' with typmods is still reachable: `setof operator(1)` is accepted here, as in def_arg and reloption values (`CREATE TYPE t (x = setof operator(1))`). OPERATOR followed by ',', ')', '.', '[' or ARRAY is the type name 'operator'. def_arg (6642) behaves the same way.

### PREC-09-03 · gram.y 11594

*Corrected: line citation (M0 step 2, checked against gram.y).*

- **Rule:** opt_check_option 'WITH ...' after the view's SelectStmt, against json_key_uniqueness_constraint_opt: /\*EMPTY\*/ %prec UNBOUNDED (17450) after a_expr IS [NOT] json_predicate_type_constraint (15664/15675).
- **Precedence:** UNBOUNDED (line 890) \< WITH and WITHOUT (line 892, the continuation of the %nonassoc IDENT declaration that starts at 891), so shift (bison states 3420/4229)
- **Effect:** A view query ending in IS [NOT] JSON[ VALUE|ARRAY|OBJECT|SCALAR] steals the WITH of WITH CHECK OPTION, giving a syntax error at CHECK, CASCADED or LOCAL. Writing WITH UNIQUE [KEYS] first, or parenthesizing the predicate, avoids it.

## Action checks

### CHK-09-01 · CreatePublicationStmt · gram.y 10786

*Corrected by review item R-09-OC-3.*

- **Message:** `invalid publication object list`
- **SQLSTATE:** `42601`
- **Position:** obj->location = @1 (the ALL token) of the second ALL TABLES item
- **Hint:** DETAIL: ALL TABLES can be specified only once.
- **Condition:** pub_all_obj_type_list contains ALL TABLES twice (preprocess_pub_all_objtype_list, 19897-19901). Runs when the statement reduces, after WITH definition; trailing junk does not pre-empt it. When the statement ends with WITH (...), even a trailing lexer error loses (states 3914, 3112 and 3948/3949 are consistent); without the WITH clause, Bison fetches the lookahead first to decide opt_definition, so a lexer error in that token wins. See N-09-04.

### CHK-09-02 · CreatePublicationStmt · gram.y 10786

- **Message:** `invalid publication object list`
- **SQLSTATE:** `42601`
- **Position:** @1 (the ALL token) of the second ALL SEQUENCES item
- **Hint:** DETAIL: ALL SEQUENCES can be specified only once.
- **Condition:** ALL SEQUENCES appears twice (19909-19913). Items are checked in list order.

### CHK-09-03 · CreatePublicationStmt · gram.y 10800

- **Message:** `invalid publication object list`
- **SQLSTATE:** `42601`
- **Position:** First object's location: @1 of its ColId or CURRENT_SCHEMA. For the ONLY rel / rel \* forms the location is never set (makeNode zeroes it), so it is 0 and the cursor is at character 1 of the whole input string.
- **Hint:** DETAIL: One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.
- **Condition:** The first PublicationObjSpec is a continuation, i.e. has no TABLE or TABLES IN SCHEMA prefix (preprocess_pubobj_list, 19936-19940). Checked before the loop.

### CHK-09-04 · CreatePublicationStmt · gram.y 10800

- **Message:** `invalid table name`
- **SQLSTATE:** `42601`
- **Position:** @1 of the CURRENT_SCHEMA token
- **Condition:** A CURRENT_SCHEMA continuation whose inherited type is TABLE: it has neither a name nor pubtable (19953-19956).

### CHK-09-05 · CreatePublicationStmt · gram.y 10800

- **Message:** `WHERE clause not allowed for schema`
- **SQLSTATE:** `42601`
- **Position:** Continuation location: @1 of the ColId, or 0 (cursor 1) for the ONLY/'\*' forms
- **Condition:** A continuation after TABLES IN SCHEMA carries a WHERE clause (19974-19977). Checked before the column list.

### CHK-09-06 · CreatePublicationStmt · gram.y 10800

- **Message:** `column specification not allowed for schema`
- **SQLSTATE:** `42601`
- **Position:** Continuation location: @1 of the ColId, or 0 (cursor 1) for the ONLY/'\*' forms
- **Condition:** A continuation after TABLES IN SCHEMA has a column list and no WHERE clause (19981-19984).

### CHK-09-07 · CreatePublicationStmt · gram.y 10800

*Corrected by review item R-09-OC-2.*

- **Message:** `invalid schema name`
- **SQLSTATE:** `42601`
- **Position:** @1 of the first ColId for dotted names (ColId plus 1 or 2 plain attribute names); 0 (cursor 1) for ONLY rel / rel \*
- **Condition:** A continuation after TABLES IN SCHEMA is ColId indirection or extended_relation_expr, i.e. pubtable is set without WHERE or columns (19995-19998). Subscripted or '.\*' names never reach this check: a continuation with [..] or '.\*' already fails with 'syntax error' from check_qualified_name when rule 10868 reduces (CHK-09-08). 'invalid schema name' is reachable only from ColId plus 1 or 2 plain attribute names (3 or more fail earlier with 'improper qualified name', CHK-09-09) and from the ONLY / 'rel \*' forms (position 1).

### CHK-09-08 · PublicationObjSpec · gram.y 10873

- **Message:** `syntax error at or near "<token>" / syntax error at end of input (parser_yyerror("syntax error") via makeRangeVarFromQualifiedName -> check_qualified_name, 19204)`
- **SQLSTATE:** `42601`
- **Position:** The most recently lexed token when the rule reduces. That is the ')' closing OptWhereClause if a WHERE clause is present (Bison states 5737/5066 reduce without a lookahead). Otherwise it is the token after the object (the fetched lookahead).
- **Condition:** The indirection of 'ColId indirection opt_column_list OptWhereClause' contains a subscript or slice [..] or '.\*'.

### CHK-09-09 · PublicationObjSpec · gram.y 10873

- **Message:** `improper qualified name (too many dotted names): %s (all names joined with '.', e.g. a.b.c.d)`
- **SQLSTATE:** `42601`
- **Position:** @1 (first ColId)
- **Condition:** ColId followed by 3 or more further names (makeRangeVarFromQualifiedName default case, 19700-19706). Checked after the subscript check.

### CHK-09-10 · AlterPublicationStmt · gram.y 10987

- **Message:** `Same checks, messages and positions as preprocess_pubobj_list at line 10800 (invalid publication object list / invalid table name / WHERE clause not allowed for schema / column specification not allowed for schema / invalid schema name)`
- **SQLSTATE:** `42601`
- **Position:** As for line 10800
- **Condition:** ALTER PUBLICATION name ADD pub_obj_list. Runs at statement reduction (state 2939 default reduction), so it precedes a syntax error on the next token.

### CHK-09-11 · AlterPublicationStmt · gram.y 10998

- **Message:** `Same checks as line 10800 (preprocess_pubobj_list)`
- **SQLSTATE:** `42601`
- **Position:** As for line 10800
- **Condition:** ALTER PUBLICATION name SET pub_obj_list

### CHK-09-12 · AlterPublicationStmt · gram.y 11009

- **Message:** `invalid publication object list (DETAIL: ALL TABLES can be specified only once. / ALL SEQUENCES can be specified only once.)`
- **SQLSTATE:** `42601`
- **Position:** @1 (ALL) of the repeated item
- **Condition:** ALTER PUBLICATION name SET pub_all_obj_type_list with a duplicate kind (preprocess_pub_all_objtype_list)

### CHK-09-13 · AlterPublicationStmt · gram.y 11021

- **Message:** `Same checks as line 10800 (preprocess_pubobj_list)`
- **SQLSTATE:** `42601`
- **Position:** As for line 10800
- **Condition:** ALTER PUBLICATION name DROP pub_obj_list

### CHK-09-14 · ViewStmt · gram.y 11562

- **Message:** `none: makeRecursiveViewSelect cannot raise (it calls makeColumnRef with NIL indirection and makeRangeVar). The same applies at line 11581.`
- **SQLSTATE:** `-`
- **Position:** -
- **Condition:** CREATE [OR REPLACE] OptTemp RECURSIVE VIEW. It runs before the check-option test below.

### CHK-09-15 · ViewStmt · gram.y 11567

- **Message:** `WITH CHECK OPTION not supported on recursive views`
- **SQLSTATE:** `0A000`
- **Position:** @12 = the WITH token of opt_check_option
- **Condition:** CREATE OptTemp RECURSIVE VIEW ... with a non-empty opt_check_option. It fires right after OPTION is shifted (states 6052/6201 are consistent), before the next token is lexed, so trailing junk or even a lexer error cannot pre-empt it.

### CHK-09-16 · ViewStmt · gram.y 11586

- **Message:** `WITH CHECK OPTION not supported on recursive views`
- **SQLSTATE:** `0A000`
- **Position:** @14 = the WITH token of opt_check_option
- **Condition:** CREATE OR REPLACE OptTemp RECURSIVE VIEW ... with a non-empty opt_check_option (same timing as line 11567)

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

### NW-09-01 · WARNING · gram.y 3835

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

*Corrected: the spec cited gram.y 3836; the `ereport(WARNING)` is at 3835 (M0 step 2, checked against gram.y).*

- **Text:** GLOBAL is deprecated in temporary table creation

### NW-09-02 · INFO · gram.y -

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** Not in this chunk: the WARNING above comes from OptTemp (3833 GLOBAL TEMPORARY, 3840 GLOBAL TEMP; position @1 = GLOBAL) and is triggered here by CREATE [OR REPLACE] GLOBAL TEMP[ORARY] [RECURSIVE] VIEW. It is emitted as soon as OptTemp reduces (consistent state), so it appears even if the statement later fails.

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-09-001** · accept · `ALTER OPERATOR class.+ (int4, int4) OWNER TO bob`  
  CLASS followed by '.' is the schema ColId of a qualified operator, not ALTER OPERATOR CLASS.
- **T-09-002** · accept · `ALTER OPERATOR === (int4, int4) SET (restrict = eqsel, join = NONE, commutator = OPERATOR(public.===), negator = operator, hashes, x = -1, y = +)`  
  Covers operator_def_arg: func_type, the NONE alternative, OPERATOR '(' as qual_all_Op by precedence, OPERATOR before ',' as a type name, a bare label, signed NumericOnly, and '+' before ')' as MathOp.
- **T-09-003** · reject · `ALTER SCHEMA s OWNER TO none`  
  RoleSpec action (cross-chunk): role name "none" is reserved, SQLSTATE 42939, cursor at 'none' (position 25).
- **T-09-004** · accept · `ALTER DATABASE d OWNER bob`  
  OWNER is not followed by TO, so this is an AlterDatabaseStmt createdb option (OWNER [=] value). The raw parser accepts it.
- **T-09-005** · accept · `CREATE PUBLICATION p FOR TABLE t1 (a, b) WHERE (a > 0), t2, TABLES IN SCHEMA s1, s2, CURRENT_SCHEMA WITH (publish = 'insert')`  
  Continuations t2 (table), s2 (schema) and CURRENT_SCHEMA (current schema) inherit the previous type; preprocess_pubobj_list passes.
- **T-09-006** · reject · `CREATE PUBLICATION p FOR t1`  
  invalid publication object list, DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.', 42601, cursor at t1 (position 26).
- **T-09-007** · reject · `CREATE PUBLICATION p FOR ONLY t1`  
  Same message and DETAIL as the previous test, but the extended_relation_expr object has location 0, so the cursor is at position 1.
- **T-09-008** · reject · `CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, s2.t`  
  invalid schema name, 42601, cursor at s2 (position 47).
- **T-09-009** · reject · `CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, t (a)`  
  column specification not allowed for schema, 42601, cursor at t (position 47).
- **T-09-010** · reject · `CREATE PUBLICATION p FOR TABLES IN SCHEMA s1 (a)`  
  The TABLES IN SCHEMA item takes no column list. The statement checks pass, then: syntax error at or near "(" (position 46).
- **T-09-011** · reject · `CREATE PUBLICATION p FOR TABLE t, CURRENT_SCHEMA`  
  invalid table name, 42601, cursor at CURRENT_SCHEMA (position 35).
- **T-09-012** · reject · `CREATE PUBLICATION p FOR TABLE x, a[1] WHERE (true)`  
  check_qualified_name runs when the continuation rule reduces, with no lookahead fetched: syntax error at or near ")" at the final ')' (position 51).
- **T-09-013** · reject · `CREATE PUBLICATION p FOR TABLE a[1] WHERE (true)`  
  On the TABLE path the check runs at the qualified_name reduction, with lookahead WHERE: syntax error at or near "WHERE" (position 37).
- **T-09-014** · accept · `CREATE PUBLICATION p FOR ALL TABLES EXCEPT (TABLE t1, ONLY t2, TABLE s.t3 *), ALL SEQUENCES`  
  EXCEPT list with an optional TABLE after ',', ONLY and '\*' forms, and a second ALL spec of a different kind.
- **T-09-015** · reject · `CREATE PUBLICATION p FOR ALL SEQUENCES, ALL SEQUENCES`  
  invalid publication object list, DETAIL 'ALL SEQUENCES can be specified only once.', 42601, cursor at the second ALL (position 41).
- **T-09-016** · reject · `CREATE PUBLICATION p FOR ALL TABLES, TABLE t`  
  Lists cannot mix: syntax error at or near "TABLE" (position 38).
- **T-09-017** · reject · `CREATE PUBLICATION p FOR t junk`  
  Default reductions complete the statement before the junk token is rejected: invalid publication object list (with DETAIL) at t (position 26), not a syntax error at junk.
- **T-09-018** · reject · `ALTER PUBLICATION p SET tables`  
  TABLES not followed by IN is a ColId continuation: invalid publication object list (with DETAIL) at 'tables' (position 25).
- **T-09-019** · accept · `CREATE SUBSCRIPTION s SERVER srv PUBLICATION p1, p2 WITH (enabled = false)`  
  The REL_19 SERVER alternative of CreateSubscriptionStmt.
- **T-09-020** · reject · `DROP SUBSCRIPTION if exists`  
  IF followed by EXISTS is taken as IF EXISTS, which then needs a name: syntax error at end of input.
- **T-09-021** · accept · `CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2`  
  Precedence (UMINUS \< ')') makes '(SELECT 1)' a select_with_parens, so UNION can continue it.
- **T-09-022** · reject · `CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3`  
  With ';' inside, the parentheses are a RuleActionMulti, which nothing may follow: syntax error at or near "UNION".
- **T-09-023** · accept · `CREATE OR REPLACE RULE r AS ON UPDATE TO t WHERE old.a <> new.a DO ALSO (; NOTIFY ch, 'x'; ; WITH q AS (SELECT 1) INSERT INTO log SELECT * FROM q;)`  
  Empty items, NOTIFY with a payload, and a WITH-prefixed INSERT inside a multi-action list.
- **T-09-024** · accept · `ROLLBACK TO SAVEPOINT`  
  SAVEPOINT before EOF is reduced to a ColId: rolls back to the savepoint named "savepoint".
- **T-09-025** · accept · `PREPARE transaction AS SELECT 1`  
  TRANSACTION not followed by SCONST is a PrepareStmt name.
- **T-09-026** · accept · `BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY, NOT DEFERRABLE`  
  Transaction modes separated by juxtaposition and by commas; NOT DEFERRABLE uses plain NOT.
- **T-09-027** · reject · `ROLLBACK TO sp AND CHAIN`  
  The ROLLBACK TO forms take no opt_transaction_chain: syntax error at or near "AND".
- **T-09-028** · reject · `CREATE RECURSIVE VIEW v (n) AS SELECT 1 WITH CHECK OPTION junk`  
  The action fires right after OPTION, before junk is lexed: WITH CHECK OPTION not supported on recursive views, 0A000, cursor at WITH (position 41).
- **T-09-029** · reject · `CREATE VIEW v AS SELECT 1 IS JSON WITH CHECK OPTION`  
  After IS JSON, WITH is shifted as WITH UNIQUE (UNBOUNDED \< WITH): syntax error at or near "CHECK".
- **T-09-030** · accept · `CREATE DATABASE d WITH`  
  opt_with followed by an empty createdb_opt_list.
- **T-09-031** · accept · `CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1` · *review R-09-XT-1*  
  State 712 reduces UNLOGGED to OptNoLog before MATERIALIZED. The spec's original CREATE dispatch parsed OptTemp first and would have rejected at MATERIALIZED; DP-09-14 is corrected. *(corrected by R-09-REF-1)*
- **T-09-032** · reject · `CREATE SCHEMA s CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1` · *review R-09-XT-2*  
  In a schema element (state 3116, then 1897), UNLOGGED is always OptTemp, and CreateMatViewStmt is not a schema_stmt: syntax error at or near "MATERIALIZED", 42601, position 33.
- **T-09-033** · reject · `CREATE PUBLICATION p FOR t WITH (publish = 'insert') 'x` · *review R-09-XT-3*  
  States 3914 (definition), 3112 (opt_definition) and 3948 are consistent. The statement reduces and preprocess_pubobj_list fires before the unterminated literal is lexed: invalid publication object list, DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.', 42601, position 26.
- **T-09-034** · reject · `CREATE PUBLICATION p FOR t 'x` · *review R-09-XT-4*  
  Counterpart to the previous test. State 2942 must fetch a lookahead before any reduction, so the lexer error wins: unterminated quoted string at or near "'x", 42601, position 28. preprocess_pubobj_list never runs.
- **T-09-035** · reject · `CREATE PUBLICATION p FOR TABLE t WITH ordinality` · *review R-09-XT-5*  
  The token filter turns this WITH into WITH_LA, and opt_definition accepts only plain WITH (state 3110 shifts only WITH and ','). Default reductions complete the statement and the preprocess check passes, then: syntax error at or near "WITH", position 34.
- **T-09-036** · reject · `ALTER PUBLICATION p ADD TABLES IN SCHEMA s, ONLY t` · *review R-09-XT-6*  
  The ONLY continuation inherits TABLES_IN_SCHEMA and has pubtable set, so preprocess_pubobj_list raises 'invalid schema name', 42601. Its location is 0 because extended_relation_expr objects never set it, so the cursor is at position 1.
- **T-09-037** · reject · `CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, t (a) WHERE (a > 0)` · *review R-09-XT-7*  
  The WHERE check comes before the column-list check: WHERE clause not allowed for schema, 42601, position 47 (@1 of t).
- **T-09-038** · reject · `CREATE PUBLICATION p FOR TABLE x, s.* WHERE (true)` · *review R-09-XT-8*  
  '.\*' is an indirection_el (A_Star). check_qualified_name runs when rule 10868 reduces, and that happens without a lookahead after the WHERE clause's ')' (states 5737 and 5066): syntax error at or near ")", 42601, position 50.
- **T-09-039** · accept · `CREATE RULE r AS ON INSERT TO t DO INSTEAD ((SELECT 1); NOTIFY x)` · *review R-09-XT-9*  
  The first item is a select_with_parens followed by ';'. State 6425 reduces SelectStmt on ';', so this is a two-item RuleActionMulti, not a parenthesized select. It exercises branch (d) of the RuleActionList procedure with ';'.
- **T-09-040** · reject · `CREATE VIEW v AS SELECT 1 FETCH FIRST 1 ROW WITH CHECK OPTION` · *review R-09-XT-10*  
  After ROW, only ONLY or WITH TIES can follow (limit_clause), so the select parser consumes the plain WITH: syntax error at or near "CHECK", 42601, position 50. This contradicted the spec's original claim that only IS [NOT] JSON steals a plain WITH; DP-09-23 is corrected. *(corrected by R-09-OC-4)*

## Notes

- **N-09-01:** The LALR facts cited here (state numbers, default reductions, conflict resolutions) were checked with GNU Bison 3.8.2 in WSL: 'bison --report=all' on the REL_19 gram.y, with the report sent to stdout and no files written. None of the tests were run against a server, because this task is read-only; PostgreSQL was not built even though the build dependencies are now available.
- **N-09-02:** No %prec appears in lines 10476-11634. EXCEPT (834), AND (837), NOT (838), IN_P (841), SET/WITH (892) and OPERATOR (893) are used here, but the only precedence-resolved conflicts are the three listed under precedenceUses. *(line citation corrected in M0 step 2)*
- **N-09-03:** Default reductions decide which error is reported first. An LALR error is detected at the same token canonical LR would detect it, but enclosing rules may already have been reduced and their actions run. Here, preprocess_pubobj_list / preprocess_pub_all_objtype_list (statement level) and makeRangeVarFromQualifiedName (object level) run before a syntax error on a trailing token. RD equivalent: when a token cannot continue, complete the current production with empty optionals, run its checks, then return so the caller reports the error.
- **N-09-04:** Some checks fire without fetching a lookahead, because the reducing state is consistent: the recursive-view WITH CHECK OPTION error, RoleSpec 'none' (cross-chunk), oper_argtypes 'missing argument' (cross-chunk), the OptTemp GLOBAL warning, and preprocess_pubobj_list / preprocess_pub_all_objtype_list when CREATE PUBLICATION ends with WITH (...), where states 3914 (definition), 3112 (opt_definition) and 3948/3949 (CreatePublicationStmt) are all consistent. Later tokens are never lexed, so even a lexer error in later text (e.g. an unterminated quote after OPTION) loses. Without the WITH clause, state 2942/3110 fetches the lookahead first, so the lexer error wins (T-09-033, T-09-034). The RD lexer must therefore be lazy, or defer lexer diagnostics until Bison would have fetched that token. *(corrected by R-09-OC-3)*
- **N-09-05:** parser_yyerror reports the most recently lexed token, per scan.l scanner_yyerror. This is the fetched lookahead if Bison needed one to reduce, otherwise the last shifted token. For the 'ColId indirection' continuation with a WHERE clause it is that clause's closing ')'.
- **N-09-06:** The location quirk: PublicationObjSpec objects built from extended_relation_expr ('ONLY rel', 'ONLY (rel)', 'rel \*') never set location, which makeNode leaves at 0. Errors that use it report cursor position 1, the first character of the whole input string, even when the statement is not the first in the string.
- **N-09-07:** ViewStmt is also a CREATE SCHEMA element (schema_stmt 1643). Its follow set therefore includes CREATE and GRANT. Both are reserved and not bare labels, so they terminate the view query. All four ViewStmt forms, including OR REPLACE and RECURSIVE, are accepted by the grammar inside CREATE SCHEMA, and the recursive-view check applies there too.
- **N-09-08:** Accepted by raw_parser but rejected later or semantically odd: CREATE UNLOGGED [RECURSIVE] VIEW; ALTER LARGE OBJECT -1.5 OWNER TO r (any signed NumericOnly); ALTER DATABASE d OWNER r (an option, not an owner change); ALTER DATABASE d with no options; DROP of publication objects with WHERE or column lists; BEGIN READ ONLY, READ WRITE (conflicting modes); CREATE DATABASE d WITH; ROLLBACK TO SAVEPOINT / RELEASE SAVEPOINT (savepoint named "savepoint"); DROP SUBSCRIPTION if; PREPARE transaction AS ...; OWNER TO public (ROLESPEC_PUBLIC); TransactionStmt inside BEGIN ATOMIC bodies.
- **N-09-09:** Rejected by the grammar: ALTER PUBLICATION ... ADD/DROP ALL ...; mixing ALL specs with object specs; EXCEPT without TABLE before the first item; EXCEPT after ALL SEQUENCES; WHERE without parentheses in publication objects; column list or WHERE after TABLES IN SCHEMA x (allowed syntactically only on continuation items, which then fail semantically); DROP SUBSCRIPTION with a list; ROLLBACK TO ... AND CHAIN; MERGE or other utility statements as rule actions; RECURSIVE VIEW without a column list; LOAD with an identifier instead of a string.
- **N-09-10:** Interactions with the token filter: WITH_LA satisfies opt_with in CREATE DATABASE, after which TIME or ORDINALITY is the error token. NOT DEFERRABLE stays NOT. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA are never ColId, ColLabel or reserved_keyword, so for example 'ROLLBACK TO SAVEPOINT nulls first' makes SAVEPOINT the name and fails at 'nulls'. A CTE named time or ordinality makes a rule action start with WITH_LA. Sconst also covers USCONST (with optional UESCAPE), which the filter turns into SCONST; N'..' arrives as NCHAR + SCONST and B'..'/X'..' as BCONST/XCONST, none of which are Sconst.
- **N-09-11:** Keyword-as-identifier decisions here, all resolved with at most 2 tokens of lookahead (PREPARE TRANSACTION needs 3 from statement start): TABLES (IN_P), SAVEPOINT (ColId next), TRANSACTION (SCONST next), IF_P (EXISTS next), CLASS/FAMILY ('.' next), OWNER in ALTER DATABASE (TO next), OPERATOR in definitions ('(' next).
- **N-09-12:** Fixed clause order: view [(cols)] [WITH (relopts)] AS query [WITH ... CHECK OPTION]; publication [FOR ...] [WITH (...)]; subscription CONNECTION|SERVER, then PUBLICATION list, then [WITH (...)]; rule [WHERE expr] DO [INSTEAD|ALSO] actions; transactions opt_transaction before modes or chain.
- **N-09-13:** CST notes: DefinitionElementSyntax and DefinitionArgumentSyntax can be shared with def_elem and def_arg. Store WITH_LA as an ordinary WITH keyword token, since the kind only matters while parsing. Keep RuleActionMulti empty slots as zero-width nodes. transaction_mode_list items carry an optional leading comma. TransactionStmt and TransactionStmtLegacy build the same AST node and use one CST model, the node mappings': END is a keyword variant of CommitStatementSyntax and ABORT a keyword variant of RollbackStatementSyntax, with the keyword token keeping the source spelling, while BEGIN (BeginStatementSyntax) and START TRANSACTION (StartTransactionStatementSyntax) stay distinct classes. *(corrected by R-09-OC-1)*
- **N-09-14:** Order inside preprocess_pubobj_list: first the 'first item is a continuation' check, then one pass in list order. Within an item the order is: invalid table name (TABLE type); WHERE, then columns, then invalid schema name (schema type). The first failure wins. EXCEPT tables of ALL TABLES are never checked.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- operator_with_argtypes (9264)
- any_operator (9251)
- oper_argtypes (9234; raises 'missing argument' 42601 at @3 with HINT 'Use NONE to denote the missing argument of a unary operator.')
- ColLabel (17953)
- ColId (17930)
- NonReservedWord (17944)
- func_type (8734)
- Typename (14729)
- reserved_keyword (18439)
- qual_all_Op (16962)
- all_Op / MathOp (16938 / 16942)
- NumericOnly (5155)
- SignedIconst (17753)
- Sconst (17751)
- any_name (7206)
- attrs (7210)
- aggregate_with_argtypes (8834)
- aggr_args (8810)
- function_with_argtypes (8579)
- RoleSpec (17800; 'none' raises 'role name "none" is reserved' 42939 at @1 immediately)
- name (17625)
- name_list (17618)
- opt_procedural (5241)
- opt_definition (9023)
- definition (6624)
- def_list / def_elem / def_arg (6627 / 6631 / 6642)
- relation_expr (14192)
- extended_relation_expr (14206)
- qualified_name (17607; makeRangeVarFromQualifiedName checks at its reduction)
- indirection / indirection_el (17270 / 17236)
- opt_column_list (4496)
- columnList (4501)
- OptWhereClause (4565)
- opt_table (13463)
- opt_drop_behavior (1153)
- opt_or_replace (8559)
- where_clause (14344)
- a_expr (in where_clause / OptWhereClause)
- SelectStmt (13088)
- select_with_parens (13092)
- select_no_parens (13108)
- with_clause (13276)
- InsertStmt (12491)
- UpdateStmt (12762)
- DeleteStmt (12692)
- iso_level (1892)
- OptTemp (3829)
- opt_reloptions / reloptions (3143 / 3139)
- file_name (17629)
- opt_with (1228)
- createdb_opt_list (11635)
- json_key_uniqueness_constraint_opt (17445; precedence interplay with opt_check_option)
- PrepareStmt (sibling of PREPARE TRANSACTION)
- AlterDatabaseStmt (11697; sibling of ALTER DATABASE ... OWNER)
- AlterStatsStmt (4856; sibling IF EXISTS form)
- RenameStmt (9521)
- AlterObjectSchemaStmt (10198)
- AlterObjectDependsStmt (10124)
- stmt / toplevel_stmt (1000 / 995)
- schema_stmt (1637; contains ViewStmt)
- routine_body_stmt (9013)

## Review items

Every item of the adversarial review ([verify 9](../planning/workflows/gram19-rd-spec/agents/24-verify-9-alteroperatorstmt.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** Highly reliable: I checked every cited LALR state number, default reduction, precedence resolution and line number, plus all 30 test expectations, against a bison 3.8.2 --report of REL_19 gram.y, and all hold (no server was built because this session ran in read-only plan mode); the one real defect is the CREATE dispatch, which wrongly rejects CREATE UNLOGGED MATERIALIZED VIEW, and the rest are minor omissions or inconsistencies.

### Refuted decision procedures

#### R-09-REF-1 · ViewStmt

- **Why:** Without OR, the procedure always parses OptTemp first and then accepts only VIEW, RECURSIVE VIEW, TABLE, SEQUENCE or the empty-OptTemp statements. But UNLOGGED is also OptNoLog of CreateMatViewStmt (4948, OptNoLog 4993). Bison handles this in two states. State 13 (after CREATE) has 'MATERIALIZED reduce using rule 647 (OptNoLog)'. State 712 (after CREATE UNLOGGED) has items 'OptTemp: UNLOGGED • [RECURSIVE, SEQUENCE, TABLE, VIEW]' and 'OptNoLog: UNLOGGED • [MATERIALIZED]', with 'MATERIALIZED reduce using rule 646 (OptNoLog)' and $default OptTemp. Bison therefore accepts the statement, while the procedure reports a syntax error at MATERIALIZED. The problem text mentions the UNLOGGED/CreateMatViewStmt overlap, but the procedure never resolves it.
- **Counterexample:** CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1
- **Fixed procedure:** Top level, after CREATE without OR. (1) If tok==UNLOGGED and peek(1)==MATERIALIZED: CreateMatViewStmt with OptNoLog=UNLOGGED. (2) Else if tok is TEMPORARY, TEMP, LOCAL, GLOBAL or UNLOGGED: parse OptTemp. LOCAL and GLOBAL need TEMP|TEMPORARY next. GLOBAL TEMP[ORARY] emits its WARNING as soon as OptTemp is complete (state 1110 is consistent). Then require TABLE (CreateStmt, CreateAsStmt, or ExecuteStmt's CREATE TABLE ... AS EXECUTE: state 714 holds rules 1633/1634), SEQUENCE, VIEW or RECURSIVE VIEW; anything else is the error token. (3) Otherwise OptTemp is empty: dispatch on tok. VIEW or RECURSIVE gives ViewStmt; MATERIALIZED gives CreateMatViewStmt with empty OptNoLog; RULE, PUBLICATION, SUBSCRIPTION, DATABASE etc. go to their own statements. The OR REPLACE branch is correct as written (state 1119). In a CREATE SCHEMA element (state 3116), UNLOGGED is always OptTemp (state 1897 is consistent), so MATERIALIZED is the error token there; see the missing decision point.
- **Applied:** DP-09-14, T-09-031. DP-09-14's procedure now uses the fixed top-level dispatch without OR (UNLOGGED MATERIALIZED as OptNoLog) and keeps the OR REPLACE branch, its problem cites states 13 and 712, the counterexample is added as an example, and T-09-031's reason no longer describes the old dispatch.

### Missing decision procedures

- **R-09-MDP-1:** added verbatim as DP-09-25.

### Missing action checks

None.


### Extra tests

R-09-XT-1 … R-09-XT-10 are added verbatim as T-09-031 … T-09-040.

### Other corrections

#### R-09-OC-1

> CST inconsistency. TransactionStmtLegacy's proposedSyntax maps END to 'CommitStatementSyntax (END keyword variant)', and TransactionStmt's class list has no Abort or End classes. The CST note, however, requires distinct classes for BEGIN vs START, END vs COMMIT and ABORT vs ROLLBACK. Pick one model.

- **Applied:** TransactionStmt, N-09-13. The keyword-variant model of the node mappings is kept (END in CommitStatementSyntax, ABORT in RollbackStatementSyntax, BEGIN and START distinct), TransactionStmt's mapping now says so, and N-09-13 no longer asks for distinct classes.

#### R-09-OC-2

> actionChecks 10800, 'invalid schema name': the position text mentions subscripted names, but such names never reach this check. A continuation with [..] or '.\*' already fails with 'syntax error' from check_qualified_name when rule 10868 reduces. 'invalid schema name' is reachable only from ColId plus 1 or 2 plain attribute names (3 or more fail earlier with 'improper qualified name') and from the ONLY / 'rel \*' forms (position 1).

- **Applied:** CHK-09-07. Its position no longer mentions subscripted names, and its condition states which continuations can reach the check.

#### R-09-OC-3

> The notes list the checks that 'fire without fetching a lookahead', but the list is incomplete. When CREATE PUBLICATION ends with WITH (...), states 3914 (definition), 3112 (opt_definition) and 3948/3949 (CreatePublicationStmt) are all consistent. preprocess_pubobj_list / preprocess_pub_all_objtype_list therefore run before the next token is lexed, so even a trailing lexer error loses. Without the WITH clause, state 2942/3110 fetches the lookahead first, so the lexer error wins.

- **Applied:** N-09-04, DP-09-07, CHK-09-01. The list of checks that fire without fetching a lookahead now includes the publication preprocess checks after WITH (...), with the lexer-error contrast for statements without the WITH clause.

#### R-09-OC-4

> opt_check_option decision: the claim that 'the select parser never consumes plain WITH, except after IS [NOT] JSON' is wrong. FETCH FIRST|NEXT [n] ROW|ROWS WITH TIES (limit_clause, 13562) also consumes a plain WITH, because only ONLY or WITH can follow ROW/ROWS.

- **Applied:** DP-09-23, T-09-040. DP-09-23 now names both places where the select parser consumes a plain WITH (IS [NOT] JSON and FETCH ... ROW|ROWS WITH TIES) and gives the FETCH example, and T-09-040's reason refers to the original claim in the past tense.

#### R-09-OC-5

> PublicationObjSpec 10841 procedure: the '\*' branch stops after consuming '\*'. But extended_relation_expr opt_column_list OptWhereClause (10879) still allows a column list and a WHERE clause there, e.g. 'FOR TABLE x, s.t \* (a) WHERE (a > 0)'.

- **Applied:** DP-09-09. The '\*' branch now goes on to parse opt_column_list and OptWhereClause, and the example is added.

#### R-09-OC-6

> ViewStmt dispatch problem text: OptTemp is also used by ExecuteStmt's 'CREATE OptTemp TABLE create_as_target AS EXECUTE' (12397/12415; state 714 contains rules 1633/1634). TABLE after OptTemp can therefore lead to CreateStmt, CreateAsStmt or ExecuteStmt.

- **Applied:** DP-09-14. Its problem text now lists ExecuteStmt's CREATE TABLE ... AS EXECUTE among the OptTemp users and says where TABLE can lead.

#### R-09-OC-7

> AlterOwnerStmt CST: the LARGE OBJECT designator is NumericOnly, which can be signed ('+' or '-' followed by FCONST or ICONST). The proposed NumericLiteral designator needs an optional sign token.

- **Applied:** AlterOwnerStmt. Its node mapping now gives the NumericLiteral designator an optional sign token.

#### R-09-OC-8

> CreatePublicationStmt, CreateSubscriptionStmt and AlterSubscriptionStmt use opt_definition, which takes only a plain WITH. WITH_LA (WITH before TIME or ORDINALITY) ends the statement instead: preprocess checks run, then the error lands on WITH. CreatedbStmt's opt_with does accept WITH_LA. The procedures should state this explicitly.

- **Applied:** DP-09-07, DP-09-12, DP-09-26 (added). The CreatePublicationStmt and AlterSubscriptionStmt procedures now say that opt_definition takes only a plain WITH, and DP-09-26 states it for CreateSubscriptionStmt, which had no procedure; DP-09-24 already covered CreatedbStmt.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
