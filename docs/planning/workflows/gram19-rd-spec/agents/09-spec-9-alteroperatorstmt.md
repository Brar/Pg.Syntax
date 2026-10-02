# gram19-rd-spec / spec 9: AlterOperatorStmt…

> Verbatim rendering of agent `a0f93b9e9649096a0` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`09-spec-9-alteroperatorstmt.json`](09-spec-9-alteroperatorstmt.json). Review fixes from later agents are NOT applied here.

### nonterminals (40)

#### nonterminals [1]

**name**: AlterOperatorStmt

**line**: 10476

**role**: statement

**summary**:

ALTER OPERATOR op(argtypes) SET ( operator_def_list ): changes operator properties such as restrict, join and commutator.

**proposedSyntax**: AlterOperatorStatementSyntax

**first**: ALTER (then OPERATOR, then all_Op or ColId '.')

#### nonterminals [2]

**name**: operator_def_list

**line**: 10487

**role**: list

**summary**: One or more operator_def_elem separated by ','.

**proposedSyntax**: SeparatedSyntaxList<DefinitionElementSyntax>

**first**: ColLabel: IDENT or any keyword token (never the filtered NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA)

#### nonterminals [3]

**name**: operator_def_elem

**line**: 10491

**role**: option

**summary**: ColLabel | ColLabel = NONE | ColLabel = operator_def_arg. NONE and a bare label both mean a NULL argument.

**proposedSyntax**:

DefinitionElementSyntax (shared with def_elem: Name token, optional '=' token, optional DefinitionArgumentSyntax; NONE stored as KeywordDefinitionArgumentSyntax)

**first**: ColLabel tokens

#### nonterminals [4]

**name**: operator_def_arg

**line**: 10500

**role**: other

**summary**:

Value: func_type | reserved_keyword | qual_all_Op | NumericOnly | Sconst. Same as def_arg minus NONE, which operator_def_elem handles.

**proposedSyntax**:

DefinitionArgumentSyntax (closed, shared with def_arg: TypeDefinitionArgumentSyntax, KeywordDefinitionArgumentSyntax, OperatorDefinitionArgumentSyntax, NumericDefinitionArgumentSyntax, StringDefinitionArgumentSyntax)

**first**:

SCONST; ICONST, FCONST; '+', '-'; Op '*' '/' '%' '^' '<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS; OPERATOR; reserved keywords; IDENT, unreserved kw, type_func_name kw, SETOF, type col_name kw (BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR)

#### nonterminals [5]

**name**: AlterTypeStmt

**line**: 10516

**role**: statement

**summary**: ALTER TYPE any_name SET ( operator_def_list ): changes base-type properties, reusing ALTER OPERATOR's definition list.

**proposedSyntax**: AlterTypeSetOptionsStatementSyntax

**first**: ALTER (then TYPE_P)

#### nonterminals [6]

**name**: AlterOwnerStmt

**line**: 10533

**role**: statement

**summary**: ALTER <kind> <object> OWNER TO RoleSpec for 24 object kinds (aggregate ... subscription).

**proposedSyntax**:

AlterOwnerStatementSyntax (Alter token, object-kind keyword tokens, ObjectReferenceSyntax designator [closed: ObjectWithArgs, AnyName, Name, NumericLiteral, OperatorClassReference(any_name USING name)], OWNER, TO, RoleSpecSyntax)

**first**: ALTER

#### nonterminals [7]

**name**: CreatePublicationStmt

**line**: 10772

**role**: statement

**summary**:

CREATE PUBLICATION name [FOR ALL-spec list | FOR object list] [WITH definition]. The action runs preprocess_pub_all_objtype_list or preprocess_pubobj_list.

**proposedSyntax**:

CreatePublicationStatementSyntax (optional ForClause holding either SeparatedSyntaxList<PublicationAllObjectsSyntax> or SeparatedSyntaxList<PublicationObjectSyntax>; optional WithDefinitionClause)

**first**: CREATE (then PUBLICATION)

#### nonterminals [8]

**name**: PublicationObjSpec

**line**: 10818

**role**: clause

**summary**:

TABLE rel [cols] [WHERE (expr)] | TABLES IN SCHEMA ColId|CURRENT_SCHEMA | continuation: ColId[indirection] / ONLY rel / rel * / CURRENT_SCHEMA, each with optional [cols] [WHERE].

**proposedSyntax**:

PublicationObjectSyntax (closed: PublicationTableObjectSyntax, PublicationTablesInSchemaObjectSyntax, PublicationContinuationObjectSyntax{Target: Name|QualifiedName(ColId+indirection)|RelationExpression|CurrentSchema token; ColumnList?; WhereClause?})

**first**: TABLE, TABLES, CURRENT_SCHEMA, ONLY, IDENT, unreserved kw, col_name kw

#### nonterminals [9]

**name**: pub_obj_list

**line**: 10896

**role**: list

**summary**: Comma-separated PublicationObjSpec; continuation items inherit the previous item's type in preprocess_pubobj_list.

**proposedSyntax**: SeparatedSyntaxList<PublicationObjectSyntax>

**first**: same as PublicationObjSpec

#### nonterminals [10]

**name**: opt_pub_except_clause

**line**: 10902

**role**: clause

**summary**: EXCEPT ( TABLE pub_except_obj_list ) after ALL TABLES, or empty.

**proposedSyntax**: PublicationExceptClauseSyntax (optional; EXCEPT, '(', SeparatedSyntaxList<PublicationExceptTableSyntax>, ')')

**first**: EXCEPT | empty (follow: ',', WITH, ';', EOF)

#### nonterminals [11]

**name**: PublicationAllObjSpec

**line**: 10907

**role**: clause

**summary**: ALL TABLES [EXCEPT (...)] | ALL SEQUENCES. location = @1, the ALL token.

**proposedSyntax**: PublicationAllObjectsSyntax (ALL, TABLES|SEQUENCES token, optional PublicationExceptClauseSyntax)

**first**: ALL

#### nonterminals [12]

**name**: pub_all_obj_type_list

**line**: 10923

**role**: list

**summary**: Comma-separated PublicationAllObjSpec; every item must start with ALL.

**proposedSyntax**: SeparatedSyntaxList<PublicationAllObjectsSyntax>

**first**: ALL

#### nonterminals [13]

**name**: PublicationExceptObjSpec

**line**: 10929

**role**: clause

**summary**: relation_expr inside the EXCEPT list (ONLY and '*' allowed; no column list or WHERE).

**proposedSyntax**: PublicationExceptTableSyntax (optional TABLE token + RelationExpressionSyntax)

**first**: ONLY, IDENT, unreserved kw, col_name kw

#### nonterminals [14]

**name**: pub_except_obj_list

**line**: 10941

**role**: list

**summary**: First item bare (its TABLE belongs to the EXCEPT clause rule); later items are ', [TABLE] relation_expr'.

**proposedSyntax**: SeparatedSyntaxList<PublicationExceptTableSyntax> (TABLE token is required on the first element and optional after that)

**first**: ONLY, ColId tokens (TABLE allowed after ',')

#### nonterminals [15]

**name**: AlterPublicationStmt

**line**: 10971

**role**: statement

**summary**:

ALTER PUBLICATION name SET (options) | ADD/SET/DROP pub_obj_list | SET pub_all_obj_type_list; runs the preprocess_* checks.

**proposedSyntax**:

AlterPublicationStatementSyntax (closed action: SetPublicationOptionsAction, Add/Set/DropPublicationObjectsAction, SetAllPublicationObjectsAction)

**first**: ALTER (then PUBLICATION)

#### nonterminals [16]

**name**: CreateSubscriptionStmt

**line**: 11034

**role**: statement

**summary**: CREATE SUBSCRIPTION name {CONNECTION Sconst | SERVER name} PUBLICATION name_list [WITH definition].

**proposedSyntax**: CreateSubscriptionStatementSyntax

**first**: CREATE (then SUBSCRIPTION)

#### nonterminals [17]

**name**: AlterSubscriptionStmt

**line**: 11063

**role**: statement

**summary**:

ALTER SUBSCRIPTION name SET(opts) | CONNECTION s | SERVER n | REFRESH PUBLICATION/SEQUENCES | ADD/DROP/SET PUBLICATION list | ENABLE | DISABLE | SKIP(opts).

**proposedSyntax**: AlterSubscriptionStatementSyntax (closed AlterSubscriptionActionSyntax variants)

**first**: ALTER (then SUBSCRIPTION)

#### nonterminals [18]

**name**: DropSubscriptionStmt

**line**: 11186

**role**: statement

**summary**: DROP SUBSCRIPTION [IF EXISTS] name [CASCADE|RESTRICT]. Takes a single name, not a list.

**proposedSyntax**: DropSubscriptionStatementSyntax

**first**: DROP (then SUBSCRIPTION)

#### nonterminals [19]

**name**: RuleStmt

**line**: 11212

**role**: statement

**summary**: CREATE [OR REPLACE] RULE name AS ON event TO qualified_name [WHERE a_expr] DO [INSTEAD|ALSO] RuleActionList.

**proposedSyntax**: CreateRuleStatementSyntax

**first**: CREATE (then OR REPLACE or RULE)

#### nonterminals [20]

**name**: RuleActionList

**line**: 11229

**role**: clause

**summary**:

NOTHING | single RuleActionStmt | ( RuleActionMulti ). A '(' SELECT ')' resolves to a parenthesized SELECT, not a multi-list.

**proposedSyntax**:

RuleActionsSyntax (closed: NothingRuleActionsSyntax, SingleRuleActionSyntax(StatementSyntax), MultiRuleActionsSyntax('(' list ')'))

**first**: NOTHING, '(', SELECT, VALUES, TABLE, WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY

#### nonterminals [21]

**name**: RuleActionMulti

**line**: 11236

**role**: list

**summary**: ';'-separated rule actions inside parentheses. Items may be empty; empty items are dropped from the AST.

**proposedSyntax**: SeparatedSyntaxList<RuleActionItemSyntax> with ';' separators (empty slot = zero-width EmptyRuleActionSyntax)

**first**: FIRST(RuleActionStmt) or empty (then ';' or ')')

#### nonterminals [22]

**name**: RuleActionStmt

**line**: 11251

**role**: statement

**summary**: SelectStmt | InsertStmt | UpdateStmt | DeleteStmt | NotifyStmt. No MERGE or other utility statements.

**proposedSyntax**: StatementSyntax restricted to Select/Insert/Update/Delete/Notify statement nodes

**first**: SELECT, VALUES, TABLE, '(', WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY

#### nonterminals [23]

**name**: RuleActionStmtOrEmpty

**line**: 11259

**role**: other

**summary**: RuleActionStmt or empty (NULL, dropped from the AST).

**proposedSyntax**: RuleActionItemSyntax (StatementSyntax or EmptyRuleActionSyntax)

**first**: FIRST(RuleActionStmt) or empty

#### nonterminals [24]

**name**: event

**line**: 11264

**role**: keyword-category

**summary**: Rule event: SELECT | UPDATE | DELETE | INSERT.

**proposedSyntax**: token

**first**: SELECT, UPDATE, DELETE_P, INSERT

#### nonterminals [25]

**name**: opt_instead

**line**: 11270

**role**: option

**summary**: INSTEAD | ALSO | empty (empty means ALSO).

**proposedSyntax**: token (optional)

**first**: INSTEAD, ALSO, empty

#### nonterminals [26]

**name**: NotifyStmt

**line**: 11285

**role**: statement

**summary**: NOTIFY ColId [, Sconst]; also usable as a rule action.

**proposedSyntax**: NotifyStatementSyntax

**first**: NOTIFY

#### nonterminals [27]

**name**: notify_payload

**line**: 11295

**role**: option

**summary**: ',' Sconst or empty.

**proposedSyntax**: inline in NotifyStatementSyntax (optional CommaToken + string literal token)

**first**: ',' | empty

#### nonterminals [28]

**name**: ListenStmt

**line**: 11300

**role**: statement

**summary**: LISTEN ColId.

**proposedSyntax**: ListenStatementSyntax

**first**: LISTEN

#### nonterminals [29]

**name**: UnlistenStmt

**line**: 11309

**role**: statement

**summary**: UNLISTEN ColId | UNLISTEN *.

**proposedSyntax**: UnlistenStatementSyntax (ColId token or '*' token)

**first**: UNLISTEN

#### nonterminals [30]

**name**: TransactionStmt

**line**: 11336

**role**: statement

**summary**:

ABORT/COMMIT/ROLLBACK [WORK|TRANSACTION] [chain], START TRANSACTION modes, SAVEPOINT, RELEASE, ROLLBACK TO, PREPARE TRANSACTION, COMMIT/ROLLBACK PREPARED.

**proposedSyntax**:

abstract TransactionStatementSyntax: StartTransactionStatementSyntax, CommitStatementSyntax, RollbackStatementSyntax, SavepointStatementSyntax, ReleaseSavepointStatementSyntax, RollbackToSavepointStatementSyntax, PrepareTransactionStatementSyntax, CommitPreparedStatementSyntax, RollbackPreparedStatementSyntax

**first**: ABORT_P, START, COMMIT, ROLLBACK, SAVEPOINT, RELEASE, PREPARE

#### nonterminals [31]

**name**: TransactionStmtLegacy

**line**: 11450

**role**: statement

**summary**: BEGIN [WORK|TRANSACTION] modes | END [WORK|TRANSACTION] [chain]. Only reachable through toplevel_stmt.

**proposedSyntax**: BeginStatementSyntax / CommitStatementSyntax (END keyword variant)

**first**: BEGIN_P, END_P

#### nonterminals [32]

**name**: opt_transaction

**line**: 11472

**role**: option

**summary**: Noise word WORK | TRANSACTION | empty.

**proposedSyntax**: token (optional)

**first**: WORK, TRANSACTION, empty

#### nonterminals [33]

**name**: transaction_mode_item

**line**: 11477

**role**: option

**summary**: ISOLATION LEVEL iso_level | READ ONLY | READ WRITE | DEFERRABLE | NOT DEFERRABLE.

**proposedSyntax**: TransactionModeSyntax (closed: IsolationLevelModeSyntax, ReadAccessModeSyntax, DeferrableModeSyntax{NOT?})

**first**: ISOLATION, READ, DEFERRABLE, NOT

#### nonterminals [34]

**name**: transaction_mode_list

**line**: 11496

**role**: list

**summary**: One or more modes, separated by ',' or simply juxtaposed (historical syntax).

**proposedSyntax**: SyntaxList<TransactionModeSyntax> (each item carries an optional leading ',' token)

**first**: ISOLATION, READ, DEFERRABLE, NOT

#### nonterminals [35]

**name**: transaction_mode_list_or_empty

**line**: 11505

**role**: list

**summary**: transaction_mode_list or empty.

**proposedSyntax**: inline (possibly empty SyntaxList<TransactionModeSyntax>)

**first**: ISOLATION, READ, DEFERRABLE, NOT, empty

#### nonterminals [36]

**name**: opt_transaction_chain

**line**: 11511

**role**: option

**summary**: AND CHAIN | AND NO CHAIN | empty.

**proposedSyntax**: TransactionChainClauseSyntax (optional; AND, NO?, CHAIN)

**first**: AND, empty

#### nonterminals [37]

**name**: ViewStmt

**line**: 11526

**role**: statement

**summary**:

CREATE [OR REPLACE] OptTemp [RECURSIVE] VIEW qname [(cols)] [WITH (relopts)] AS SelectStmt [check option]. RECURSIVE requires cols and rejects a check option.

**proposedSyntax**:

CreateViewStatementSyntax (OrReplace?, persistence tokens, RECURSIVE?, VIEW, QualifiedName, ColumnList?, RelOptionsClause?, AS, SelectStatementSyntax, ViewCheckOptionClauseSyntax?)

**first**: CREATE

#### nonterminals [38]

**name**: opt_check_option

**line**: 11594

**role**: clause

**summary**: WITH [CASCADED|LOCAL] CHECK OPTION, or empty.

**proposedSyntax**: ViewCheckOptionClauseSyntax (optional)

**first**: WITH, empty (follow: ';', EOF, CREATE, GRANT)

#### nonterminals [39]

**name**: LoadStmt

**line**: 11608

**role**: statement

**summary**: LOAD Sconst (file_name).

**proposedSyntax**: LoadStatementSyntax

**first**: LOAD

#### nonterminals [40]

**name**: CreatedbStmt

**line**: 11624

**role**: statement

**summary**: CREATE DATABASE name [WITH] createdb_opt_list, which can be empty even after WITH.

**proposedSyntax**: CreateDatabaseStatementSyntax (optional WITH token, SyntaxList<CreateDatabaseOptionSyntax>)

**first**: CREATE (then DATABASE)


### decisionPoints (24)

#### decisionPoints [1]

**nonterminal**: AlterOwnerStmt

**line**: 10533

**problem**:

All 24 OWNER TO forms share an 'ALTER <kind> <designator>' prefix with RenameStmt (9521ff), AlterObjectSchemaStmt (10198ff), AlterObjectDependsStmt (10124ff), AlterOperatorStmt, AlterTypeStmt and kind-specific ALTER statements. Bison only commits at the token after the designator.

**procedure**:

Left-factor the ALTER statements. Switch on the kind keyword(s): AGGREGATE, COLLATION, CONVERSION_P, DATABASE, DOMAIN_P, FUNCTION, [PROCEDURAL] LANGUAGE, LARGE_P OBJECT_P, OPERATOR [CLASS|FAMILY], PROCEDURE, ROUTINE, SCHEMA, TYPE_P, TABLESPACE, STATISTICS, TEXT_P SEARCH {DICTIONARY|CONFIGURATION|PARSER|TEMPLATE}, FOREIGN {DATA_P WRAPPER|TABLE}, SERVER, EVENT TRIGGER, PUBLICATION, SUBSCRIPTION. Parse the designator once with that kind's production (aggregate_with_argtypes | any_name | name | function_with_argtypes | NumericOnly | operator_with_argtypes | any_name USING name). If tok==OWNER, require TO and parse RoleSpec. Other tokens go to the sibling statements. If no sibling accepts the token, it is the error token: TEXT SEARCH PARSER/TEMPLATE and LARGE OBJECT have no OWNER/RENAME respectively.

**lookahead**: 1 token after the designator (DATABASE needs 2, see the DATABASE entry)

##### examples (3)

- ALTER AGGREGATE agg(*) OWNER TO bob
- ALTER PROCEDURAL LANGUAGE plpgsql OWNER TO CURRENT_ROLE
- ALTER TEXT SEARCH PARSER p OWNER TO bob  -- error at OWNER

#### decisionPoints [2]

**nonterminal**: AlterOwnerStmt

**line**: 10614

**problem**:

After ALTER OPERATOR, CLASS and FAMILY (unreserved) can start the opclass/opfamily form or be the schema ColId of a qualified operator (any_operator: ColId '.' any_operator). Bison shifts CLASS and reduces it to ColId only before '.' (state 998, default reduction).

**procedure**:

If tok in {CLASS, FAMILY} and peek(1) != '.': take the class/family form: any_name USING name, then OWNER TO RoleSpec | RENAME TO name | SET SCHEMA name (FAMILY also ADD/DROP via AlterOpFamilyStmt). Otherwise parse operator_with_argtypes: while tok is a ColId token, require peek(1)=='.' (else consume the ColId and report the error at the following token), then consume ColId '.'. Next require an all_Op token (Op or MathOp), then oper_argtypes. Error tokens match Bison, e.g. 'ALTER OPERATOR CLASS (' fails at '('.

**lookahead**: 2 tokens

##### examples (3)

- ALTER OPERATOR class.+ (int4, int4) OWNER TO bob
- ALTER OPERATOR CLASS int4_ops USING btree OWNER TO bob
- ALTER OPERATOR family.@@ (NONE, int4) SET (restrict = eqsel)

#### decisionPoints [3]

**nonterminal**: AlterOwnerStmt

**line**: 10560

**problem**:

ALTER DATABASE name OWNER may be AlterOwnerStmt (OWNER TO) or AlterDatabaseStmt (11705), whose createdb_opt_name includes OWNER (OWNER [=] value). Bison state 1536 shifts TO and otherwise reduces createdb_opt_name.

**procedure**:

If tok==OWNER and peek(1)==TO: AlterOwnerStmt. Otherwise parse createdb_opt_items starting with OWNER: optional '=', then a mandatory value (NumericOnly | opt_boolean_or_string | DEFAULT).

**lookahead**: 2 tokens

##### examples (3)

- ALTER DATABASE d OWNER TO bob
- ALTER DATABASE d OWNER bob  -- AlterDatabaseStmt option, accepted by the grammar
- ALTER DATABASE d OWNER  -- error at end of input

#### decisionPoints [4]

**nonterminal**: AlterOwnerStmt

**line**: 10677

**problem**:

ALTER STATISTICS any_name OWNER TO: any_name can start with IF_P (unreserved), which collides with AlterStatsStmt 'ALTER STATISTICS IF_P EXISTS any_name SET STATISTICS' (4865).

**procedure**:

If tok==IF_P and peek(1)==EXISTS: take the IF EXISTS form (AlterStatsStmt). Otherwise parse any_name, which may be the identifier 'if'.

**lookahead**: 2 tokens

##### examples (2)

- ALTER STATISTICS if OWNER TO bob
- ALTER STATISTICS IF EXISTS s SET STATISTICS 10

#### decisionPoints [5]

**nonterminal**: AlterOperatorStmt

**line**: 10477

**problem**:

After operator_with_argtypes (or TYPE any_name, AlterTypeStmt 10517), SET starts both SET ( operator_def_list ) (this chunk) and SET SCHEMA name (AlterObjectSchemaStmt 10258/10458). OWNER starts AlterOwnerStmt. For TYPE, RENAME/ADD_P/DROP/ALTER lead to RenameStmt, AlterEnumStmt or AlterCompositeTypeStmt.

**procedure**:

Parse the designator once. OWNER: require TO, then RoleSpec. SET: if peek(1)=='(' parse SET '(' operator_def_list ')'; if peek(1)==SCHEMA take AlterObjectSchemaStmt; otherwise consume SET and report the error at the next token (Bison states 1633/1727 shift only '(' and SCHEMA).

**lookahead**: 2 tokens

##### examples (3)

- ALTER OPERATOR = (int4, int4) SET (restrict = eqsel)
- ALTER TYPE t SET SCHEMA s
- ALTER TYPE t SET (storage = plain)

#### decisionPoints [6]

**nonterminal**: operator_def_arg

**line**: 10500

**problem**:

Value alternatives overlap. '+' and '-' start both NumericOnly and MathOp. OPERATOR (unreserved) starts both qual_all_Op and func_type (type named 'operator'). NONE (operator_def_elem 10491) must be told apart from func_type.

**procedure**:

After ColLabel: if tok=='=', parse a value; otherwise the item ends (',' or ')' expected). Value: NONE gives the NONE alternative (NONE is a col_name keyword and cannot start func_type). SCONST gives Sconst. ICONST/FCONST give NumericOnly. '+' or '-': if peek(1) is ICONST/FCONST, parse a signed NumericOnly, else MathOp (Bison state 4584 reduces MathOp by default). Other Op/MathOp tokens give qual_all_Op. OPERATOR: if peek(1)=='(', parse qual_all_Op OPERATOR '(' any_operator ')' (precedence shift); otherwise it is the type name 'operator' (func_type, may continue with '.', '[' or ARRAY). A reserved_keyword token gives a keyword string. Anything else is func_type (Typename, type_function_name attrs '%' TYPE_P, or SETOF ...). Other col_name keywords such as VALUES and EXISTS are syntax errors.

**lookahead**: 2 tokens

##### examples (3)

- ALTER OPERATOR === (int4, int4) SET (commutator = OPERATOR(public.===), negator = operator)
- ALTER TYPE t SET (typmod_in = -1, x = +)
- ALTER TYPE t SET (x = operator(10))  -- error at 10

#### decisionPoints [7]

**nonterminal**: CreatePublicationStmt

**line**: 10772

**problem**: After name, choose between no FOR clause, an ALL-spec list and an object list; the lists cannot be mixed.

**procedure**:

After name: FOR, then if tok==ALL parse pub_all_obj_type_list, else parse pub_obj_list. Then WITH gives definition; otherwise the statement ends. In an ALL list, ',' must be followed by ALL (error at e.g. TABLE). In an object list, ALL (reserved) is an error. Run preprocess_* as soon as the statement is complete, before the caller checks for ';' or EOF (Bison default reductions; states 3110/3111).

**lookahead**: 1 token

##### examples (3)

- CREATE PUBLICATION p
- CREATE PUBLICATION p FOR ALL TABLES, ALL SEQUENCES WITH (publish = 'insert')
- CREATE PUBLICATION p FOR ALL TABLES, TABLE t  -- error at TABLE

#### decisionPoints [8]

**nonterminal**: PublicationObjSpec

**line**: 10818

**problem**:

The first token must select among TABLE, TABLES IN SCHEMA, CURRENT_SCHEMA, ONLY and the ColId continuation forms. TABLES (unreserved) is also a ColId.

**procedure**:

TABLE: TABLE relation_expr opt_column_list OptWhereClause. TABLES with peek(1)==IN_P: TABLES IN SCHEMA, then CURRENT_SCHEMA or ColId (nothing may follow). CURRENT_SCHEMA (a type_func_name keyword, not a ColId): continuation CURRENT_SCHEMA, with nothing after it. ONLY: extended_relation_expr (ONLY qualified_name | ONLY '(' qualified_name ')') plus optional cols and WHERE. Any other ColId token, including TABLES not followed by IN: see the next entry. Anything else: syntax error at tok.

**lookahead**: 2 tokens (TABLES IN)

##### examples (3)

- CREATE PUBLICATION p FOR TABLE t, tables  -- 'tables' is a table name
- CREATE PUBLICATION p FOR TABLES IN SCHEMA s, CURRENT_SCHEMA
- CREATE PUBLICATION p FOR TABLES IN SCHEMA s (a)  -- error at '('

#### decisionPoints [9]

**nonterminal**: PublicationObjSpec

**line**: 10841

**problem**:

After a ColId, the input can continue as a plain continuation (10841), ColId indirection (10868), or extended_relation_expr 'qualified_name *' (10879). Bison's default reduction in states 2942/3764 is an empty opt_column_list.

**procedure**:

After the ColId: if tok is '.' or '[', parse indirection. Then if tok=='*', validate it as qualified_name immediately (check_qualified_name and the too-many-dots check; parser_yyerror reports at '*'), consume '*', and build an extended object with location left at 0. Otherwise build the 'ColId indirection' continuation: parse opt_column_list and OptWhereClause, then validate. A parser_yyerror here reports at the WHERE clause's ')' if a WHERE was parsed, else at the current token; too-many-dots reports at @1. If tok=='*' directly after the ColId, take the extended form. Otherwise it is a 'ColId' continuation with optional cols and WHERE. Any unexpected token just ends the object; it is not an error here.

**lookahead**: 1 token (after indirection)

##### examples (3)

- CREATE PUBLICATION p FOR TABLE x, s.t (a) WHERE (a > 0)
- CREATE PUBLICATION p FOR TABLE x, t *
- CREATE PUBLICATION p FOR TABLE x, a[1] WHERE (true)  -- syntax error at the final ')'

#### decisionPoints [10]

**nonterminal**: PublicationAllObjSpec

**line**: 10907

**problem**: ALL TABLES may be followed by an EXCEPT list; in that list TABLE is optional after the first item (opt_table, 10943).

**procedure**:

ALL, then TABLES or SEQUENCES (anything else is an error). After ALL TABLES: EXCEPT, then '(' TABLE relation_expr { ',' [TABLE] relation_expr } ')'. TABLE is consumed if tok==TABLE, since relation_expr never starts with TABLE. ALL SEQUENCES takes no EXCEPT; an EXCEPT there is reported as a syntax error only after the statement's duplicate checks.

**lookahead**: 1 token

##### examples (3)

- CREATE PUBLICATION p FOR ALL TABLES EXCEPT (TABLE a, ONLY b, TABLE c *)
- CREATE PUBLICATION p FOR ALL TABLES EXCEPT (a)  -- error at a
- CREATE PUBLICATION p FOR ALL SEQUENCES EXCEPT (TABLE a)  -- error at EXCEPT

#### decisionPoints [11]

**nonterminal**: AlterPublicationStmt

**line**: 10971

**problem**:

After name, SET starts three alternatives: definition, pub_obj_list and pub_all_obj_type_list. It also shares a prefix with OWNER TO (10731) and RENAME TO (9673).

**procedure**:

OWNER: TO RoleSpec. RENAME: TO name. ADD_P or DROP: pub_obj_list (ALL is a syntax error). SET: if tok=='(' parse definition; if tok==ALL parse pub_all_obj_type_list; otherwise parse pub_obj_list (no PublicationObjSpec starts with '('). Run the preprocess_* check when the statement completes.

**lookahead**: 2 tokens (SET + next)

##### examples (3)

- ALTER PUBLICATION p SET (publish = 'insert')
- ALTER PUBLICATION p SET ALL TABLES EXCEPT (TABLE t)
- ALTER PUBLICATION p ADD ALL TABLES  -- error at ALL

#### decisionPoints [12]

**nonterminal**: AlterSubscriptionStmt

**line**: 11063

**problem**:

Alternatives share the prefixes SET (definition | PUBLICATION ...) and REFRESH (PUBLICATION | SEQUENCES), plus siblings OWNER TO and RENAME TO.

**procedure**:

Left-factor. SET: '(' gives definition, PUBLICATION gives name_list opt_definition. REFRESH: PUBLICATION gives opt_definition; SEQUENCES. ADD_P or DROP: PUBLICATION name_list opt_definition. CONNECTION Sconst; SERVER name; ENABLE_P; DISABLE_P; SKIP definition; OWNER TO RoleSpec; RENAME TO name. Any other token is the error token.

**lookahead**: 2 tokens

##### examples (3)

- ALTER SUBSCRIPTION s REFRESH SEQUENCES
- ALTER SUBSCRIPTION s SET PUBLICATION p WITH (refresh = false)
- ALTER SUBSCRIPTION s SERVER srv

#### decisionPoints [13]

**nonterminal**: DropSubscriptionStmt

**line**: 11195

**problem**:

IF_P (unreserved) starts IF EXISTS or is the subscription name itself. Bison state 1194 reduces IF to a name before CASCADE, RESTRICT, ';' or EOF, and shifts EXISTS.

**procedure**:

If tok==IF_P and peek(1)==EXISTS: consume IF EXISTS, then name. Otherwise parse name (may be 'if'). Then opt_drop_behavior. Errors land on the same token as Bison.

**lookahead**: 2 tokens

##### examples (3)

- DROP SUBSCRIPTION if CASCADE  -- drops subscription "if"
- DROP SUBSCRIPTION IF EXISTS s RESTRICT
- DROP SUBSCRIPTION if exists  -- error at end of input

#### decisionPoints [14]

**nonterminal**: ViewStmt

**line**: 11526

**problem**:

CREATE dispatch. OR REPLACE is shared by ViewStmt (explicit OR REPLACE) and opt_or_replace users (RuleStmt 11212, functions, triggers, ...). OptTemp is shared with CreateStmt, CreateAsStmt and CreateSeqStmt, and UNLOGGED also with CreateMatViewStmt. Bison state 1119 reduces OptTemp to empty before VIEW/RECURSIVE, otherwise opt_or_replace.

**procedure**:

After CREATE: OR requires REPLACE. Then tok in {TEMPORARY, TEMP, LOCAL, GLOBAL, UNLOGGED, VIEW, RECURSIVE} gives ViewStmt (OR REPLACE forms); RULE gives RuleStmt; FUNCTION/PROCEDURE/AGGREGATE/TRIGGER/CONSTRAINT/TRUSTED/PROCEDURAL/LANGUAGE/TRANSFORM go to the other statements; anything else is an error at tok. Without OR: parse OptTemp (LOCAL and GLOBAL require TEMP|TEMPORARY next; GLOBAL emits its WARNING as soon as OptTemp is complete). Then VIEW or RECURSIVE VIEW gives ViewStmt; TABLE or SEQUENCE go to the other statements. RULE, PUBLICATION, SUBSCRIPTION and DATABASE are only valid with empty OptTemp.

**lookahead**: up to 3 tokens (CREATE OR REPLACE x, CREATE LOCAL TEMP x)

##### examples (3)

- CREATE OR REPLACE TEMP RECURSIVE VIEW v (n) AS SELECT 1
- CREATE OR REPLACE RULE r AS ON INSERT TO t DO NOTHING
- CREATE OR REPLACE TEMP TABLE t (a int)  -- error at TABLE

#### decisionPoints [15]

**nonterminal**: RuleActionList

**line**: 11232

**problem**:

'(' after DO [INSTEAD|ALSO] can start '( RuleActionMulti )' or select_with_parens via RuleActionStmt -> SelectStmt. Bison resolves the ')' shift/reduce conflict in favor of shifting (SelectStmt %prec UMINUS < ')', states 6425/6426), so '(' select ')' becomes a select_with_parens.

**procedure**:

NOTHING gives Nothing. tok in {SELECT, VALUES, TABLE, WITH, WITH_LA, INSERT, UPDATE, DELETE_P, NOTIFY} gives a single RuleActionStmt. '(': consume it, then branch on tok. (a) ')' or ';': multi-list, first item empty. (b) INSERT, UPDATE, DELETE_P or NOTIFY: multi-list. (c) WITH or WITH_LA: parse with_clause; if tok is then INSERT, UPDATE or DELETE_P, the DML statement starts a multi-list; otherwise continue it as a select, S. (d) SELECT, VALUES, TABLE or '(': parse a full SelectStmt S (greedy). (e) Anything else: syntax error at tok. With a select S: if tok==')', consume it, wrap P = select_with_parens('(' S ')'), and continue parsing a SelectStmt whose leading select_clause is P (UNION/INTERSECT/EXCEPT, ORDER BY, LIMIT/OFFSET/FETCH, FOR locking); the result is a single action. If tok==';', it is a multi-list with S first. Otherwise syntax error at tok.

**lookahead**: 1 token, with the decision deferred until the first inner item is parsed (no backtracking)

##### examples (3)

- CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2  -- accepted
- CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3  -- error at UNION
- CREATE RULE r AS ON INSERT TO t DO INSTEAD ((SELECT 1) ORDER BY 1)

#### decisionPoints [16]

**nonterminal**: RuleActionStmt

**line**: 11251

**problem**:

WITH and WITH_LA start SelectStmt (with_clause select_clause) as well as Insert, Update and Delete (opt_with_clause). The choice is only known after the full with_clause.

**procedure**:

Parse with_clause (WITH_LA is used when the first CTE is named time or ordinality). Then INSERT gives InsertStmt, UPDATE gives UpdateStmt, DELETE_P gives DeleteStmt, and SELECT/VALUES/TABLE/'(' give a select. Anything else is a syntax error at tok; MERGE is not allowed in rule actions.

**lookahead**: unbounded prefix (with_clause), then 1 token

##### examples (3)

- CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) INSERT INTO u SELECT * FROM q
- CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) SELECT * FROM q
- CREATE RULE r AS ON INSERT TO t DO INSTEAD WITH q AS (SELECT 1) MERGE INTO u USING q ON true WHEN MATCHED THEN DO NOTHING  -- error at MERGE

#### decisionPoints [17]

**nonterminal**: RuleActionMulti

**line**: 11236

**problem**: An empty alternative inside a ';'-separated list. Items may be empty, and the terminator ')' cannot start an item.

**procedure**:

Inside the parentheses: if tok is ';' or ')', the item is empty; otherwise parse RuleActionStmt. While tok==';', consume it and parse the next item, which may be empty. Then require ')' (error at tok otherwise). Keep empty items as zero-width nodes in the CST; drop them in the AST. '()' and '(;;)' are valid.

**lookahead**: 1 token

##### examples (3)

- CREATE RULE r AS ON DELETE TO t DO ()
- CREATE RULE r AS ON DELETE TO t DO ALSO (; NOTIFY ch; )
- CREATE RULE r AS ON DELETE TO t DO (NOTIFY a NOTIFY b)  -- error at second NOTIFY

#### decisionPoints [18]

**nonterminal**: TransactionStmt

**line**: 11403

**problem**:

SAVEPOINT (unreserved) can be the optional keyword or the savepoint name itself, in 'ROLLBACK opt_transaction TO [SAVEPOINT] ColId' (11403/11412) and 'RELEASE [SAVEPOINT] ColId' (11385/11394). Bison states 2067/830 reduce SAVEPOINT to a name only before ';' or EOF.

**procedure**:

ROLLBACK: PREPARED gives PREPARED Sconst; otherwise optional WORK|TRANSACTION, then TO gives the savepoint form, AND gives the chain, else the statement ends. After TO, and after RELEASE: if tok==SAVEPOINT and peek(1) is a ColId token (IDENT, unreserved or col_name kind; filtered *_LA kinds do not count), consume SAVEPOINT and then ColId; otherwise parse ColId, so SAVEPOINT itself is the name. The TO forms take no AND CHAIN.

**lookahead**: 2 tokens

##### examples (3)

- ROLLBACK TO SAVEPOINT  -- savepoint named "savepoint"
- RELEASE SAVEPOINT savepoint
- ROLLBACK TO SAVEPOINT nulls first  -- NULLS_LA is not a ColId: error at nulls

#### decisionPoints [19]

**nonterminal**: TransactionStmt

**line**: 11421

**problem**:

PREPARE TRANSACTION Sconst (two-phase commit) conflicts with PrepareStmt 'PREPARE name ...', where name may be the unreserved word TRANSACTION. Bison state 825 shifts SCONST and otherwise reduces TRANSACTION to a name.

**procedure**:

At a statement-initial PREPARE: if peek(1)==TRANSACTION and peek(2)==SCONST (USCONST is already folded to SCONST), parse PrepareTransactionStatement. Otherwise parse PrepareStmt with name = ColId.

**lookahead**: 3 tokens from statement start

##### examples (3)

- PREPARE TRANSACTION 'gid1'
- PREPARE transaction AS SELECT 1
- PREPARE transaction (int) AS SELECT $1

#### decisionPoints [20]

**nonterminal**: transaction_mode_list

**line**: 11496

**problem**: Separators are optional (11499 vs 11501), so the list cannot be a plain separated list.

**procedure**:

After each item: if tok==',', consume it and require another item; else if tok in {ISOLATION, READ, DEFERRABLE, NOT}, parse the next item without a comma; else stop. Items: ISOLATION LEVEL iso_level (READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE); READ ONLY|WRITE; DEFERRABLE; NOT DEFERRABLE. NOT here is plain NOT: the filter only makes NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR.

**lookahead**: 1 token

##### examples (3)

- BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY, NOT DEFERRABLE
- START TRANSACTION READ WRITE,
- START TRANSACTION READ COMMITTED  -- error at COMMITTED

#### decisionPoints [21]

**nonterminal**: TransactionStmtLegacy

**line**: 11450

**problem**:

BEGIN/END statements exist only in toplevel_stmt (line 995). stmt, and therefore routine_body_stmt and RuleActionStmt, excludes them, so their meaning depends on context.

**procedure**:

Give the RD statement parser a context flag. At top level, BEGIN_P/END_P start TransactionStmtLegacy. Inside BEGIN ATOMIC bodies, END_P ends the body and BEGIN_P is a syntax error. TransactionStmt itself is part of stmt, so it is accepted inside routine bodies.

**lookahead**: 1 token plus context

##### examples (3)

- BEGIN WORK
- END TRANSACTION AND NO CHAIN
- CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC BEGIN; END  -- error at second BEGIN

#### decisionPoints [22]

**nonterminal**: ViewStmt

**line**: 11554

**problem**: Optional clauses in a fixed order, each with a distinct first token. RECURSIVE makes the column list mandatory.

**procedure**:

After qualified_name: '(' parses columnList ')' (required for RECURSIVE; otherwise the current token, e.g. AS, is the error). Then WITH parses reloptions, and '(' must follow. Then AS SelectStmt, then opt_check_option. No other order is accepted.

**lookahead**: 1 token

##### examples (3)

- CREATE VIEW v (a) WITH (security_barrier) AS SELECT 1
- CREATE RECURSIVE VIEW v AS SELECT 1  -- error at AS
- CREATE VIEW v WITH CHECK OPTION AS SELECT 1  -- error at CHECK

#### decisionPoints [23]

**nonterminal**: opt_check_option

**line**: 11594

**problem**:

An optional clause after a greedy SelectStmt. Its follow set also includes CREATE and GRANT, because ViewStmt is a CREATE SCHEMA element (schema_stmt, 1643). The a_expr rule 'IS [NOT] JSON ...' takes WITH by precedence.

**procedure**:

After the view query: WITH gives CHECK OPTION | CASCADED CHECK OPTION | LOCAL CHECK OPTION (error at the token after WITH otherwise); else the clause is empty. The select parser never consumes plain WITH, except after IS [NOT] JSON [VALUE|ARRAY|OBJECT|SCALAR], where WITH (and WITHOUT) are always taken as the start of WITH UNIQUE [KEYS]. Consequently '... IS JSON WITH CHECK OPTION' fails at CHECK.

**lookahead**: 1 token

##### examples (3)

- CREATE VIEW v AS SELECT 1 WITH LOCAL CHECK OPTION
- CREATE VIEW v AS SELECT 1 IS JSON WITH UNIQUE WITH CHECK OPTION
- CREATE SCHEMA s CREATE VIEW v AS SELECT 1 GRANT SELECT ON v TO PUBLIC

#### decisionPoints [24]

**nonterminal**: CreatedbStmt

**line**: 11624

**problem**: opt_with accepts WITH, WITH_LA or empty, and createdb_opt_list may be empty.

**procedure**:

After name: if tok is WITH or WITH_LA, consume it. Then parse createdb_opt_item while tok is one of IDENT, CONNECTION, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE. Zero items is valid, even after WITH. After WITH_LA (WITH before TIME/ORDINALITY), the following TIME or ORDINALITY word is the error token.

**lookahead**: 1 token

##### examples (3)

- CREATE DATABASE d WITH
- CREATE DATABASE d OWNER = bob TEMPLATE template0 CONNECTION LIMIT -1
- CREATE DATABASE d WITH ordinality 1  -- error at ordinality


### precedenceUses (3)

#### precedenceUses [1]

**line**: 11232

**rule**:

RuleActionList: '(' RuleActionMulti ')' against select_with_parens: '(' select_no_parens ')' and '(' select_with_parens ')'. The conflicting reductions are SelectStmt: select_no_parens %prec UMINUS and select_with_parens %prec UMINUS (13088-13089).

**prec**: UMINUS (line 900) < ')' (line 902), so shift (bison states 6426 and 6425: 'resolved as shift (UMINUS < ')')')

**effect**:

If the first item after the action-list '(' is a SELECT directly followed by ')', the parentheses form a select_with_parens. The action list is then one SelectStmt that may continue with UNION/INTERSECT/EXCEPT, ORDER BY, LIMIT/OFFSET/FETCH or FOR locking. The multi-action form applies only when the first item is empty, non-SELECT, or followed by ';'.

#### precedenceUses [2]

**line**: 10503

**rule**:

operator_def_arg: qual_all_Op, where qual_all_Op: OPERATOR '(' any_operator ')' (16962), against func_type via the reduction unreserved_keyword: OPERATOR.

**prec**: OPERATOR (line 893) < '(' (line 902), so shift (bison state 4583: 'resolved as shift (OPERATOR < '(')')

**effect**:

'name = OPERATOR(' always starts a qualified operator, so a type 'operator' with typmods cannot be written. OPERATOR followed by ',', ')', '.', '[' or ARRAY is the type name 'operator'. def_arg (6642) behaves the same way.

#### precedenceUses [3]

**line**: 11594

**rule**:

opt_check_option 'WITH ...' after the view's SelectStmt, against json_key_uniqueness_constraint_opt: /*EMPTY*/ %prec UNBOUNDED (17450) after a_expr IS [NOT] json_predicate_type_constraint (15664/15675).

**prec**: UNBOUNDED (line 890) < WITH and WITHOUT (line 891), so shift (bison states 3420/4229)

**effect**:

A view query ending in IS [NOT] JSON[ VALUE|ARRAY|OBJECT|SCALAR] steals the WITH of WITH CHECK OPTION, giving a syntax error at CHECK, CASCADED or LOCAL. Writing WITH UNIQUE [KEYS] first, or parenthesizing the predicate, avoids it.


### actionChecks (16)

#### actionChecks [1]

**line**: 10786

**nonterminal**: CreatePublicationStmt

**message**: invalid publication object list

**sqlstate**: 42601

**position**: obj->location = @1 (the ALL token) of the second ALL TABLES item

**condition**:

pub_all_obj_type_list contains ALL TABLES twice (preprocess_pub_all_objtype_list, 19897-19901). Runs when the statement reduces, after WITH definition; trailing junk does not pre-empt it.

**hint**: DETAIL: ALL TABLES can be specified only once.

#### actionChecks [2]

**line**: 10786

**nonterminal**: CreatePublicationStmt

**message**: invalid publication object list

**sqlstate**: 42601

**position**: @1 (the ALL token) of the second ALL SEQUENCES item

**condition**: ALL SEQUENCES appears twice (19909-19913). Items are checked in list order.

**hint**: DETAIL: ALL SEQUENCES can be specified only once.

#### actionChecks [3]

**line**: 10800

**nonterminal**: CreatePublicationStmt

**message**: invalid publication object list

**sqlstate**: 42601

**position**:

First object's location: @1 of its ColId or CURRENT_SCHEMA. For the ONLY rel / rel * forms the location is never set (makeNode zeroes it), so it is 0 and the cursor is at character 1 of the whole input string.

**condition**:

The first PublicationObjSpec is a continuation, i.e. has no TABLE or TABLES IN SCHEMA prefix (preprocess_pubobj_list, 19936-19940). Checked before the loop.

**hint**: DETAIL: One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.

#### actionChecks [4]

**line**: 10800

**nonterminal**: CreatePublicationStmt

**message**: invalid table name

**sqlstate**: 42601

**position**: @1 of the CURRENT_SCHEMA token

**condition**: A CURRENT_SCHEMA continuation whose inherited type is TABLE: it has neither a name nor pubtable (19953-19956).

#### actionChecks [5]

**line**: 10800

**nonterminal**: CreatePublicationStmt

**message**: WHERE clause not allowed for schema

**sqlstate**: 42601

**position**: Continuation location: @1 of the ColId, or 0 (cursor 1) for the ONLY/'*' forms

**condition**: A continuation after TABLES IN SCHEMA carries a WHERE clause (19974-19977). Checked before the column list.

#### actionChecks [6]

**line**: 10800

**nonterminal**: CreatePublicationStmt

**message**: column specification not allowed for schema

**sqlstate**: 42601

**position**: Continuation location: @1 of the ColId, or 0 (cursor 1) for the ONLY/'*' forms

**condition**: A continuation after TABLES IN SCHEMA has a column list and no WHERE clause (19981-19984).

#### actionChecks [7]

**line**: 10800

**nonterminal**: CreatePublicationStmt

**message**: invalid schema name

**sqlstate**: 42601

**position**: @1 of the first ColId for dotted or subscripted names; 0 (cursor 1) for ONLY rel / rel *

**condition**:

A continuation after TABLES IN SCHEMA is ColId indirection or extended_relation_expr, i.e. pubtable is set without WHERE or columns (19995-19998).

#### actionChecks [8]

**line**: 10873

**nonterminal**: PublicationObjSpec

**message**:

syntax error at or near "<token>" / syntax error at end of input (parser_yyerror("syntax error") via makeRangeVarFromQualifiedName -> check_qualified_name, 19204)

**sqlstate**: 42601

**position**:

The most recently lexed token when the rule reduces. That is the ')' closing OptWhereClause if a WHERE clause is present (Bison states 5737/5066 reduce without a lookahead). Otherwise it is the token after the object (the fetched lookahead).

**condition**: The indirection of 'ColId indirection opt_column_list OptWhereClause' contains a subscript or slice [..] or '.*'.

#### actionChecks [9]

**line**: 10873

**nonterminal**: PublicationObjSpec

**message**: improper qualified name (too many dotted names): %s (all names joined with '.', e.g. a.b.c.d)

**sqlstate**: 42601

**position**: @1 (first ColId)

**condition**:

ColId followed by 3 or more further names (makeRangeVarFromQualifiedName default case, 19700-19706). Checked after the subscript check.

#### actionChecks [10]

**line**: 10987

**nonterminal**: AlterPublicationStmt

**message**:

Same checks, messages and positions as preprocess_pubobj_list at line 10800 (invalid publication object list / invalid table name / WHERE clause not allowed for schema / column specification not allowed for schema / invalid schema name)

**sqlstate**: 42601

**position**: As for line 10800

**condition**:

ALTER PUBLICATION name ADD pub_obj_list. Runs at statement reduction (state 2939 default reduction), so it precedes a syntax error on the next token.

#### actionChecks [11]

**line**: 10998

**nonterminal**: AlterPublicationStmt

**message**: Same checks as line 10800 (preprocess_pubobj_list)

**sqlstate**: 42601

**position**: As for line 10800

**condition**: ALTER PUBLICATION name SET pub_obj_list

#### actionChecks [12]

**line**: 11009

**nonterminal**: AlterPublicationStmt

**message**:

invalid publication object list (DETAIL: ALL TABLES can be specified only once. / ALL SEQUENCES can be specified only once.)

**sqlstate**: 42601

**position**: @1 (ALL) of the repeated item

**condition**: ALTER PUBLICATION name SET pub_all_obj_type_list with a duplicate kind (preprocess_pub_all_objtype_list)

#### actionChecks [13]

**line**: 11021

**nonterminal**: AlterPublicationStmt

**message**: Same checks as line 10800 (preprocess_pubobj_list)

**sqlstate**: 42601

**position**: As for line 10800

**condition**: ALTER PUBLICATION name DROP pub_obj_list

#### actionChecks [14]

**line**: 11562

**nonterminal**: ViewStmt

**message**:

none: makeRecursiveViewSelect cannot raise (it calls makeColumnRef with NIL indirection and makeRangeVar). The same applies at line 11581.

**sqlstate**: -

**position**: -

**condition**: CREATE [OR REPLACE] OptTemp RECURSIVE VIEW. It runs before the check-option test below.

#### actionChecks [15]

**line**: 11567

**nonterminal**: ViewStmt

**message**: WITH CHECK OPTION not supported on recursive views

**sqlstate**: 0A000

**position**: @12 = the WITH token of opt_check_option

**condition**:

CREATE OptTemp RECURSIVE VIEW ... with a non-empty opt_check_option. It fires right after OPTION is shifted (states 6052/6201 are consistent), before the next token is lexed, so trailing junk or even a lexer error cannot pre-empt it.

#### actionChecks [16]

**line**: 11586

**nonterminal**: ViewStmt

**message**: WITH CHECK OPTION not supported on recursive views

**sqlstate**: 0A000

**position**: @14 = the WITH token of opt_check_option

**condition**: CREATE OR REPLACE OptTemp RECURSIVE VIEW ... with a non-empty opt_check_option (same timing as line 11567)


### notices (2)

#### notices [1]

**message**: GLOBAL is deprecated in temporary table creation

**level**: WARNING

**line**: 3836

#### notices [2]

**message**:

Not in this chunk: the WARNING above comes from OptTemp (3833 GLOBAL TEMPORARY, 3840 GLOBAL TEMP; position @1 = GLOBAL) and is triggered here by CREATE [OR REPLACE] GLOBAL TEMP[ORARY] [RECURSIVE] VIEW. It is emitted as soon as OptTemp reduces (consistent state), so it appears even if the statement later fails.

**level**: INFO


### crossRefs (61)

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

### tests (30)

#### tests [1]

**sql**: ALTER OPERATOR class.+ (int4, int4) OWNER TO bob

**expect**: accept

**reason**: CLASS followed by '.' is the schema ColId of a qualified operator, not ALTER OPERATOR CLASS.

#### tests [2]

**sql**:

ALTER OPERATOR === (int4, int4) SET (restrict = eqsel, join = NONE, commutator = OPERATOR(public.===), negator = operator, hashes, x = -1, y = +)

**expect**: accept

**reason**:

Covers operator_def_arg: func_type, the NONE alternative, OPERATOR '(' as qual_all_Op by precedence, OPERATOR before ',' as a type name, a bare label, signed NumericOnly, and '+' before ')' as MathOp.

#### tests [3]

**sql**: ALTER SCHEMA s OWNER TO none

**expect**: reject

**reason**: RoleSpec action (cross-chunk): role name "none" is reserved, SQLSTATE 42939, cursor at 'none' (position 25).

#### tests [4]

**sql**: ALTER DATABASE d OWNER bob

**expect**: accept

**reason**:

OWNER is not followed by TO, so this is an AlterDatabaseStmt createdb option (OWNER [=] value). The raw parser accepts it.

#### tests [5]

**sql**:

CREATE PUBLICATION p FOR TABLE t1 (a, b) WHERE (a > 0), t2, TABLES IN SCHEMA s1, s2, CURRENT_SCHEMA WITH (publish = 'insert')

**expect**: accept

**reason**:

Continuations t2 (table), s2 (schema) and CURRENT_SCHEMA (current schema) inherit the previous type; preprocess_pubobj_list passes.

#### tests [6]

**sql**: CREATE PUBLICATION p FOR t1

**expect**: reject

**reason**:

invalid publication object list, DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.', 42601, cursor at t1 (position 26).

#### tests [7]

**sql**: CREATE PUBLICATION p FOR ONLY t1

**expect**: reject

**reason**:

Same message and DETAIL as the previous test, but the extended_relation_expr object has location 0, so the cursor is at position 1.

#### tests [8]

**sql**: CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, s2.t

**expect**: reject

**reason**: invalid schema name, 42601, cursor at s2 (position 47).

#### tests [9]

**sql**: CREATE PUBLICATION p FOR TABLES IN SCHEMA s1, t (a)

**expect**: reject

**reason**: column specification not allowed for schema, 42601, cursor at t (position 47).

#### tests [10]

**sql**: CREATE PUBLICATION p FOR TABLES IN SCHEMA s1 (a)

**expect**: reject

**reason**:

The TABLES IN SCHEMA item takes no column list. The statement checks pass, then: syntax error at or near "(" (position 46).

#### tests [11]

**sql**: CREATE PUBLICATION p FOR TABLE t, CURRENT_SCHEMA

**expect**: reject

**reason**: invalid table name, 42601, cursor at CURRENT_SCHEMA (position 35).

#### tests [12]

**sql**: CREATE PUBLICATION p FOR TABLE x, a[1] WHERE (true)

**expect**: reject

**reason**:

check_qualified_name runs when the continuation rule reduces, with no lookahead fetched: syntax error at or near ")" at the final ')' (position 51).

#### tests [13]

**sql**: CREATE PUBLICATION p FOR TABLE a[1] WHERE (true)

**expect**: reject

**reason**:

On the TABLE path the check runs at the qualified_name reduction, with lookahead WHERE: syntax error at or near "WHERE" (position 37).

#### tests [14]

**sql**: CREATE PUBLICATION p FOR ALL TABLES EXCEPT (TABLE t1, ONLY t2, TABLE s.t3 *), ALL SEQUENCES

**expect**: accept

**reason**: EXCEPT list with an optional TABLE after ',', ONLY and '*' forms, and a second ALL spec of a different kind.

#### tests [15]

**sql**: CREATE PUBLICATION p FOR ALL SEQUENCES, ALL SEQUENCES

**expect**: reject

**reason**:

invalid publication object list, DETAIL 'ALL SEQUENCES can be specified only once.', 42601, cursor at the second ALL (position 41).

#### tests [16]

**sql**: CREATE PUBLICATION p FOR ALL TABLES, TABLE t

**expect**: reject

**reason**: Lists cannot mix: syntax error at or near "TABLE" (position 38).

#### tests [17]

**sql**: CREATE PUBLICATION p FOR t junk

**expect**: reject

**reason**:

Default reductions complete the statement before the junk token is rejected: invalid publication object list (with DETAIL) at t (position 26), not a syntax error at junk.

#### tests [18]

**sql**: ALTER PUBLICATION p SET tables

**expect**: reject

**reason**:

TABLES not followed by IN is a ColId continuation: invalid publication object list (with DETAIL) at 'tables' (position 25).

#### tests [19]

**sql**: CREATE SUBSCRIPTION s SERVER srv PUBLICATION p1, p2 WITH (enabled = false)

**expect**: accept

**reason**: The REL_19 SERVER alternative of CreateSubscriptionStmt.

#### tests [20]

**sql**: DROP SUBSCRIPTION if exists

**expect**: reject

**reason**: IF followed by EXISTS is taken as IF EXISTS, which then needs a name: syntax error at end of input.

#### tests [21]

**sql**: CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2

**expect**: accept

**reason**: Precedence (UMINUS < ')') makes '(SELECT 1)' a select_with_parens, so UNION can continue it.

#### tests [22]

**sql**: CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3

**expect**: reject

**reason**: With ';' inside, the parentheses are a RuleActionMulti, which nothing may follow: syntax error at or near "UNION".

#### tests [23]

**sql**:

CREATE OR REPLACE RULE r AS ON UPDATE TO t WHERE old.a <> new.a DO ALSO (; NOTIFY ch, 'x'; ; WITH q AS (SELECT 1) INSERT INTO log SELECT * FROM q;)

**expect**: accept

**reason**: Empty items, NOTIFY with a payload, and a WITH-prefixed INSERT inside a multi-action list.

#### tests [24]

**sql**: ROLLBACK TO SAVEPOINT

**expect**: accept

**reason**: SAVEPOINT before EOF is reduced to a ColId: rolls back to the savepoint named "savepoint".

#### tests [25]

**sql**: PREPARE transaction AS SELECT 1

**expect**: accept

**reason**: TRANSACTION not followed by SCONST is a PrepareStmt name.

#### tests [26]

**sql**: BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY, NOT DEFERRABLE

**expect**: accept

**reason**: Transaction modes separated by juxtaposition and by commas; NOT DEFERRABLE uses plain NOT.

#### tests [27]

**sql**: ROLLBACK TO sp AND CHAIN

**expect**: reject

**reason**: The ROLLBACK TO forms take no opt_transaction_chain: syntax error at or near "AND".

#### tests [28]

**sql**: CREATE RECURSIVE VIEW v (n) AS SELECT 1 WITH CHECK OPTION junk

**expect**: reject

**reason**:

The action fires right after OPTION, before junk is lexed: WITH CHECK OPTION not supported on recursive views, 0A000, cursor at WITH (position 41).

#### tests [29]

**sql**: CREATE VIEW v AS SELECT 1 IS JSON WITH CHECK OPTION

**expect**: reject

**reason**: After IS JSON, WITH is shifted as WITH UNIQUE (UNBOUNDED < WITH): syntax error at or near "CHECK".

#### tests [30]

**sql**: CREATE DATABASE d WITH

**expect**: accept

**reason**: opt_with followed by an empty createdb_opt_list.


### notes (14)

- The LALR facts cited here (state numbers, default reductions, conflict resolutions) were checked with GNU Bison 3.8.2 in WSL: 'bison --report=all' on the REL_19 gram.y, with the report sent to stdout and no files written. None of the tests were run against a server, because this task is read-only; PostgreSQL was not built even though the build dependencies are now available.
- No %prec appears in lines 10476-11634. EXCEPT (834), AND (837), NOT (838), IN_P (841), SET/WITH (891) and OPERATOR (893) are used here, but the only precedence-resolved conflicts are the three listed under precedenceUses.
- Default reductions decide which error is reported first. An LALR error is detected at the same token canonical LR would detect it, but enclosing rules may already have been reduced and their actions run. Here, preprocess_pubobj_list / preprocess_pub_all_objtype_list (statement level) and makeRangeVarFromQualifiedName (object level) run before a syntax error on a trailing token. RD equivalent: when a token cannot continue, complete the current production with empty optionals, run its checks, then return so the caller reports the error.
- Some checks fire without fetching a lookahead, because the reducing state is consistent: the recursive-view WITH CHECK OPTION error, RoleSpec 'none' (cross-chunk), oper_argtypes 'missing argument' (cross-chunk) and the OptTemp GLOBAL warning. Later tokens are never lexed, so even a lexer error in later text (e.g. an unterminated quote after OPTION) loses. The RD lexer must therefore be lazy, or defer lexer diagnostics until Bison would have fetched that token.
- parser_yyerror reports the most recently lexed token, per scan.l scanner_yyerror. This is the fetched lookahead if Bison needed one to reduce, otherwise the last shifted token. For the 'ColId indirection' continuation with a WHERE clause it is that clause's closing ')'.
- The location quirk: PublicationObjSpec objects built from extended_relation_expr ('ONLY rel', 'ONLY (rel)', 'rel *') never set location, which makeNode leaves at 0. Errors that use it report cursor position 1, the first character of the whole input string, even when the statement is not the first in the string.
- ViewStmt is also a CREATE SCHEMA element (schema_stmt 1643). Its follow set therefore includes CREATE and GRANT. Both are reserved and not bare labels, so they terminate the view query. All four ViewStmt forms, including OR REPLACE and RECURSIVE, are accepted by the grammar inside CREATE SCHEMA, and the recursive-view check applies there too.
- Accepted by raw_parser but rejected later or semantically odd: CREATE UNLOGGED [RECURSIVE] VIEW; ALTER LARGE OBJECT -1.5 OWNER TO r (any signed NumericOnly); ALTER DATABASE d OWNER r (an option, not an owner change); ALTER DATABASE d with no options; DROP of publication objects with WHERE or column lists; BEGIN READ ONLY, READ WRITE (conflicting modes); CREATE DATABASE d WITH; ROLLBACK TO SAVEPOINT / RELEASE SAVEPOINT (savepoint named "savepoint"); DROP SUBSCRIPTION if; PREPARE transaction AS ...; OWNER TO public (ROLESPEC_PUBLIC); TransactionStmt inside BEGIN ATOMIC bodies.
- Rejected by the grammar: ALTER PUBLICATION ... ADD/DROP ALL ...; mixing ALL specs with object specs; EXCEPT without TABLE before the first item; EXCEPT after ALL SEQUENCES; WHERE without parentheses in publication objects; column list or WHERE after TABLES IN SCHEMA x (allowed syntactically only on continuation items, which then fail semantically); DROP SUBSCRIPTION with a list; ROLLBACK TO ... AND CHAIN; MERGE or other utility statements as rule actions; RECURSIVE VIEW without a column list; LOAD with an identifier instead of a string.
- Interactions with the token filter: WITH_LA satisfies opt_with in CREATE DATABASE, after which TIME or ORDINALITY is the error token. NOT DEFERRABLE stays NOT. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA are never ColId, ColLabel or reserved_keyword, so for example 'ROLLBACK TO SAVEPOINT nulls first' makes SAVEPOINT the name and fails at 'nulls'. A CTE named time or ordinality makes a rule action start with WITH_LA. Sconst also covers USCONST (with optional UESCAPE), which the filter turns into SCONST; N'..' arrives as NCHAR + SCONST and B'..'/X'..' as BCONST/XCONST, none of which are Sconst.
- Keyword-as-identifier decisions here, all resolved with at most 2 tokens of lookahead (PREPARE TRANSACTION needs 3 from statement start): TABLES (IN_P), SAVEPOINT (ColId next), TRANSACTION (SCONST next), IF_P (EXISTS next), CLASS/FAMILY ('.' next), OWNER in ALTER DATABASE (TO next), OPERATOR in definitions ('(' next).
- Fixed clause order: view [(cols)] [WITH (relopts)] AS query [WITH ... CHECK OPTION]; publication [FOR ...] [WITH (...)]; subscription CONNECTION|SERVER, then PUBLICATION list, then [WITH (...)]; rule [WHERE expr] DO [INSTEAD|ALSO] actions; transactions opt_transaction before modes or chain.
- CST notes: DefinitionElementSyntax and DefinitionArgumentSyntax can be shared with def_elem and def_arg. Store WITH_LA as an ordinary WITH keyword token, since the kind only matters while parsing. Keep RuleActionMulti empty slots as zero-width nodes. transaction_mode_list items carry an optional leading comma. TransactionStmt and TransactionStmtLegacy build the same AST node but should be distinct CST classes (BEGIN vs START, END vs COMMIT, ABORT vs ROLLBACK).
- Order inside preprocess_pubobj_list: first the 'first item is a continuation' check, then one pass in list order. Within an item the order is: invalid table name (TABLE type); WHERE, then columns, then invalid schema name (schema type). The first failure wins. EXCEPT tables of ALL TABLES are never checked.
