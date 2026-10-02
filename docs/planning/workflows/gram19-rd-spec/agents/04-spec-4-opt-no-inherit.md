# gram19-rd-spec / spec 4: opt_no_inherit…

> Verbatim rendering of agent `a2305255cdcd92028` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`04-spec-4-opt-no-inherit.json`](04-spec-4-opt-no-inherit.json). Review fixes from later agents are NOT applied here.

### nonterminals (74)

#### nonterminals [1]

**name**: opt_no_inherit

**line**: 4487

**role**: option

**summary**: Optional NO INHERIT after column-level NOT NULL and CHECK(...) constraints (ColConstraintElem 4026, 4071).

**proposedSyntax**: NoInheritClauseSyntax (NO, INHERIT); optional member of the NotNull/Check column-constraint nodes

**first**: NO | ε

#### nonterminals [2]

**name**: opt_without_overlaps

**line**: 4491

**role**: option

**summary**: Optional WITHOUT OVERLAPS after the last key column inside UNIQUE/PRIMARY KEY (...) table constraints (4310, 4345).

**proposedSyntax**: WithoutOverlapsSyntax (WITHOUT, OVERLAPS); optional

**first**: WITHOUT (plain token, never WITHOUT_LA) | ε

#### nonterminals [3]

**name**: opt_column_list

**line**: 4496

**role**: list

**summary**:

Optional non-empty parenthesized column-name list (CTAS/matview targets, REFERENCES, SET NULL/DEFAULT, COPY, privileges, views, publications).

**proposedSyntax**: ColumnNameListSyntax ('(' SeparatedSyntaxList<ColumnNameSyntax> ')'); null when absent

**first**: '(' | ε

#### nonterminals [4]

**name**: columnList

**line**: 4501

**role**: list

**summary**: One or more ColId column names separated by commas.

**proposedSyntax**: SeparatedSyntaxList<ColumnNameSyntax>

**first**: ColId: IDENT | unreserved_keyword | col_name_keyword

#### nonterminals [5]

**name**: optionalPeriodName

**line**: 4506

**role**: clause

**summary**: Temporal-FK suffix ', PERIOD column' inside FOREIGN KEY (...) and inside the referenced-column list.

**proposedSyntax**: PeriodColumnSyntax (',' PERIOD ColumnNameSyntax), owns its comma; optional

**first**: ',' followed by PERIOD and a ColId | ε

#### nonterminals [6]

**name**: opt_column_and_period_list

**line**: 4511

**role**: list

**summary**: Optional referenced-column list of a table-level FOREIGN KEY, allowing a trailing PERIOD column.

**proposedSyntax**: ColumnAndPeriodListSyntax ('(' SeparatedSyntaxList<ColumnNameSyntax> PeriodColumnSyntax? ')'); optional

**first**: '(' | ε

#### nonterminals [7]

**name**: columnElem

**line**: 4516

**role**: name

**summary**: A single column name.

**proposedSyntax**: ColumnNameSyntax (wraps one ColId token)

**first**: IDENT | unreserved_keyword | col_name_keyword

#### nonterminals [8]

**name**: opt_c_include

**line**: 4522

**role**: clause

**summary**: Optional INCLUDE (columns) of UNIQUE / PRIMARY KEY / EXCLUDE table constraints.

**proposedSyntax**: IncludeColumnsClauseSyntax (INCLUDE, ColumnNameListSyntax); optional

**first**: INCLUDE | ε

#### nonterminals [9]

**name**: key_match

**line**: 4526

**role**: clause

**summary**: Optional MATCH FULL | PARTIAL | SIMPLE of FK constraints; PARTIAL is rejected with 0A000 when reduced.

**proposedSyntax**: ForeignKeyMatchClauseSyntax (MATCH, FULL|PARTIAL|SIMPLE); optional

**first**: MATCH | ε

#### nonterminals [10]

**name**: ExclusionConstraintList

**line**: 4548

**role**: list

**summary**: Comma-separated exclusion elements inside EXCLUDE [USING am] ( ... ).

**proposedSyntax**: SeparatedSyntaxList<ExclusionElementSyntax>

**first**: FIRST(index_elem): '(' | ColId | type_func_name kw | func_expr_common_subexpr keywords | JSON_OBJECTAGG | JSON_ARRAYAGG

#### nonterminals [11]

**name**: ExclusionConstraintElem

**line**: 4554

**role**: other

**summary**: index_elem WITH operator, or index_elem WITH OPERATOR(operator) (decoration emitted by ruleutils).

**proposedSyntax**:

ExclusionElementSyntax (IndexElementSyntax, WITH, ExclusionOperatorSyntax = closed {OperatorNameSyntax | OperatorKeywordFormSyntax(OPERATOR '(' OperatorNameSyntax ')')})

**first**: same as index_elem

#### nonterminals [12]

**name**: OptWhereClause

**line**: 4565

**role**: clause

**summary**: Optional WHERE ( a_expr ) with its own mandatory parentheses (EXCLUDE predicate, publication row filter).

**proposedSyntax**: ParenthesizedWhereClauseSyntax (WHERE, '(', ExpressionSyntax, ')'); optional

**first**: WHERE | ε

#### nonterminals [13]

**name**: key_actions

**line**: 4570

**role**: list

**summary**: Zero to two referential action clauses: ON UPDATE and/or ON DELETE, either order, each kind at most once.

**proposedSyntax**: SyntaxList<ReferentialActionClauseSyntax> (0..2, source order)

**first**: ON | ε

#### nonterminals [14]

**name**: key_update

**line**: 4621

**role**: clause

**summary**: ON UPDATE key_action; a SET NULL/SET DEFAULT column list is rejected (0A000 at ON).

**proposedSyntax**: ReferentialActionClauseSyntax (ON, UPDATE, ReferentialActionSyntax)

**first**: ON (then UPDATE)

#### nonterminals [15]

**name**: key_delete

**line**: 4633

**role**: clause

**summary**: ON DELETE key_action (column list allowed for SET NULL/SET DEFAULT).

**proposedSyntax**: ReferentialActionClauseSyntax (ON, DELETE, ReferentialActionSyntax)

**first**: ON (then DELETE_P)

#### nonterminals [16]

**name**: key_action

**line**: 4639

**role**: option

**summary**: NO ACTION | RESTRICT | CASCADE | SET NULL [(cols)] | SET DEFAULT [(cols)].

**proposedSyntax**: ReferentialActionSyntax (action keyword tokens + optional ColumnNameListSyntax)

**first**: NO | RESTRICT | CASCADE | SET

#### nonterminals [17]

**name**: OptInherit

**line**: 4682

**role**: clause

**summary**: Optional INHERITS (qualified_name, ...) of CREATE TABLE / CREATE FOREIGN TABLE.

**proposedSyntax**: InheritsClauseSyntax (INHERITS '(' SeparatedSyntaxList<QualifiedNameSyntax> ')'); optional

**first**: INHERITS | ε

#### nonterminals [18]

**name**: OptPartitionSpec

**line**: 4687

**role**: clause

**summary**: Optional PartitionSpec in the CREATE TABLE variants.

**proposedSyntax**: inline in CreateTableStatementSyntax as PartitionByClauseSyntax?

**first**: PARTITION | ε

#### nonterminals [19]

**name**: PartitionSpec

**line**: 4691

**role**: clause

**summary**: PARTITION BY strategy ( part_params ); strategy ColId checked (list/range/hash, case-insensitive) right after ')'.

**proposedSyntax**: PartitionByClauseSyntax (PARTITION, BY, strategy name token, '(' SeparatedSyntaxList<PartitionElementSyntax> ')')

**first**: PARTITION

#### nonterminals [20]

**name**: part_params

**line**: 4703

**role**: list

**summary**: Comma-separated partition key elements.

**proposedSyntax**: SeparatedSyntaxList<PartitionElementSyntax>

**first**: FIRST(part_elem)

#### nonterminals [21]

**name**: part_elem

**line**: 4707

**role**: expression

**summary**: Column, function-call expression, or parenthesized a_expr, each with optional COLLATE and operator class.

**proposedSyntax**:

PartitionElementSyntax (Key = closed {ColumnNameSyntax | FunctionCallExpressionSyntax | ParenthesizedKeyExpressionSyntax}, CollateClauseSyntax?, OperatorClass QualifiedNameSyntax?)

**first**:

'(' | ColId | type_func_name kw | CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG CAST (special functions via col_name kw + '(')

#### nonterminals [22]

**name**: table_access_method_clause

**line**: 4742

**role**: clause

**summary**: Optional USING access_method for CREATE TABLE, CTAS and materialized views.

**proposedSyntax**: UsingAccessMethodClauseSyntax (USING, name token); optional

**first**: USING | ε

#### nonterminals [23]

**name**: OptWith

**line**: 4748

**role**: clause

**summary**: Optional WITH (reloptions) or legacy WITHOUT OIDS (CREATE TABLE, CTAS).

**proposedSyntax**:

TableStorageOptionsSyntax closed {WithReloptionsSyntax (WITH ReloptionListSyntax) | WithoutOidsSyntax (WITHOUT OIDS)}; optional

**first**: WITH | WITHOUT | ε (plain tokens only, never WITH_LA/WITHOUT_LA)

#### nonterminals [24]

**name**: OnCommitOption

**line**: 4754

**role**: clause

**summary**: Optional ON COMMIT DROP | DELETE ROWS | PRESERVE ROWS.

**proposedSyntax**: OnCommitClauseSyntax (ON, COMMIT, DROP | DELETE ROWS | PRESERVE ROWS); optional

**first**: ON | ε

#### nonterminals [25]

**name**: OptTableSpace

**line**: 4760

**role**: clause

**summary**: Optional TABLESPACE name.

**proposedSyntax**: TablespaceClauseSyntax (TABLESPACE, name token); optional

**first**: TABLESPACE | ε

#### nonterminals [26]

**name**: OptConsTableSpace

**line**: 4764

**role**: clause

**summary**: Optional USING INDEX TABLESPACE name of UNIQUE / PRIMARY KEY / EXCLUDE constraints.

**proposedSyntax**: IndexTablespaceClauseSyntax (USING, INDEX, TABLESPACE, name token); optional

**first**: USING | ε

#### nonterminals [27]

**name**: ExistingIndex

**line**: 4768

**role**: clause

**summary**: USING INDEX name for table UNIQUE/PRIMARY KEY constraints built on an existing index.

**proposedSyntax**: UsingIndexClauseSyntax (USING, INDEX, name token)

**first**: USING

#### nonterminals [28]

**name**: CreateStatsStmt

**line**: 4787

**role**: statement

**summary**: CREATE STATISTICS [[IF NOT EXISTS] name] [(kinds)] ON stats_params FROM from_list.

**proposedSyntax**: CreateStatisticsStatementSyntax

**first**: CREATE (then STATISTICS)

#### nonterminals [29]

**name**: stats_params

**line**: 4823

**role**: list

**summary**: Comma-separated statistics targets, terminated by FROM.

**proposedSyntax**: SeparatedSyntaxList<StatisticsElementSyntax>

**first**: FIRST(stats_param)

#### nonterminals [30]

**name**: stats_param

**line**: 4827

**role**: expression

**summary**: Column name, function-call expression, or parenthesized a_expr.

**proposedSyntax**: StatisticsElementSyntax closed {ColumnNameSyntax | FunctionCallExpressionSyntax | ParenthesizedKeyExpressionSyntax}

**first**: same as part_elem

#### nonterminals [31]

**name**: AlterStatsStmt

**line**: 4855

**role**: statement

**summary**: ALTER STATISTICS [IF EXISTS] any_name SET STATISTICS SignedIconst | DEFAULT.

**proposedSyntax**: AlterStatisticsStatementSyntax

**first**: ALTER (then STATISTICS)

#### nonterminals [32]

**name**: CreateAsStmt

**line**: 4886

**role**: statement

**summary**: CREATE [OptTemp] TABLE [IF NOT EXISTS] create_as_target AS SelectStmt [WITH [NO] DATA].

**proposedSyntax**:

CreateTableAsStatementSyntax (Query = closed {SelectStatementSyntax | ExecuteQuerySyntax for the ExecuteStmt form at 12397})

**first**: CREATE

#### nonterminals [33]

**name**: create_as_target

**line**: 4917

**role**: clause

**summary**: qualified_name [(cols)] [USING am] [WITH (...) | WITHOUT OIDS] [ON COMMIT ...] [TABLESPACE ts], fixed order.

**proposedSyntax**: CreateTableAsTargetSyntax

**first**: ColId (qualified_name)

#### nonterminals [34]

**name**: opt_with_data

**line**: 4933

**role**: option

**summary**: Optional WITH DATA | WITH NO DATA (CTAS, matview, REFRESH, CTAS ... EXECUTE).

**proposedSyntax**: WithDataClauseSyntax (WITH, NO?, DATA); optional

**first**: WITH (plain) | ε

#### nonterminals [35]

**name**: CreateMatViewStmt

**line**: 4947

**role**: statement

**summary**: CREATE [UNLOGGED] MATERIALIZED VIEW [IF NOT EXISTS] create_mv_target AS SelectStmt [WITH [NO] DATA].

**proposedSyntax**: CreateMaterializedViewStatementSyntax

**first**: CREATE

#### nonterminals [36]

**name**: create_mv_target

**line**: 4978

**role**: clause

**summary**: qualified_name [(cols)] [USING am] [WITH (reloptions)] [TABLESPACE ts]; no ON COMMIT, no WITHOUT OIDS.

**proposedSyntax**: MaterializedViewTargetSyntax

**first**: ColId (qualified_name)

#### nonterminals [37]

**name**: OptNoLog

**line**: 4993

**role**: option

**summary**: Optional UNLOGGED before MATERIALIZED VIEW.

**proposedSyntax**: token (UNLOGGED), optional

**first**: UNLOGGED | ε

#### nonterminals [38]

**name**: RefreshMatViewStmt

**line**: 5005

**role**: statement

**summary**: REFRESH MATERIALIZED VIEW [CONCURRENTLY] qualified_name [WITH [NO] DATA].

**proposedSyntax**: RefreshMaterializedViewStatementSyntax

**first**: REFRESH

#### nonterminals [39]

**name**: CreateSeqStmt

**line**: 5026

**role**: statement

**summary**: CREATE [OptTemp] SEQUENCE [IF NOT EXISTS] qualified_name [SeqOptElem ...]; also allowed as a CREATE SCHEMA element.

**proposedSyntax**: CreateSequenceStatementSyntax

**first**: CREATE

#### nonterminals [40]

**name**: AlterSeqStmt

**line**: 5051

**role**: statement

**summary**: ALTER SEQUENCE [IF EXISTS] qualified_name SeqOptElem+; competes with AlterTableStmt, RENAME and SET SCHEMA forms.

**proposedSyntax**: AlterSequenceStatementSyntax

**first**: ALTER

#### nonterminals [41]

**name**: OptSeqOptList

**line**: 5073

**role**: list

**summary**: Zero or more sequence options (CREATE SEQUENCE).

**proposedSyntax**: SyntaxList<SequenceOptionSyntax> (possibly empty)

**first**: FIRST(SeqOptElem) | ε

#### nonterminals [42]

**name**: OptParenthesizedSeqOptList

**line**: 5077

**role**: list

**summary**: Optional ( SeqOptElem+ ) after GENERATED ... AS IDENTITY.

**proposedSyntax**: SequenceOptionListSyntax ('(' SyntaxList<SequenceOptionSyntax> ')'); optional

**first**: '(' | ε

#### nonterminals [43]

**name**: SeqOptList

**line**: 5081

**role**: list

**summary**: One or more sequence options without separators.

**proposedSyntax**: SyntaxList<SequenceOptionSyntax> (>= 1)

**first**: FIRST(SeqOptElem)

#### nonterminals [44]

**name**: SeqOptElem

**line**: 5085

**role**: option

**summary**:

AS type, CACHE/INCREMENT [BY]/MAXVALUE/MINVALUE/START [WITH]/RESTART [[WITH] n], [NO] CYCLE, NO MAX/MINVALUE, OWNED BY, SEQUENCE NAME, [UN]LOGGED.

**proposedSyntax**:

SequenceOptionSyntax closed {SequenceAsTypeOptionSyntax, SequenceValueOptionSyntax, SequenceFlagOptionSyntax, SequenceOwnedByOptionSyntax, SequenceNameOptionSyntax, SequenceRestartOptionSyntax}

**first**: AS CACHE CYCLE NO INCREMENT LOGGED MAXVALUE MINVALUE OWNED SEQUENCE START RESTART UNLOGGED

#### nonterminals [45]

**name**: opt_by

**line**: 5151

**role**: other

**summary**: Optional noise word BY after INCREMENT.

**proposedSyntax**: token (BY), optional; inline in SequenceValueOptionSyntax

**first**: BY | ε

#### nonterminals [46]

**name**: NumericOnly

**line**: 5155

**role**: expression

**summary**: Optionally signed numeric literal: [+|-] FCONST, or SignedIconst ([+|-] ICONST).

**proposedSyntax**: SignedNumericLiteralSyntax (sign token?, ICONST|FCONST token)

**first**: ICONST | FCONST | '+' | '-'

#### nonterminals [47]

**name**: NumericOnly_list

**line**: 5168

**role**: list

**summary**: Comma-separated NumericOnly (GRANT/REVOKE ... ON LARGE OBJECT list).

**proposedSyntax**: SeparatedSyntaxList<SignedNumericLiteralSyntax>

**first**: ICONST | FCONST | '+' | '-'

#### nonterminals [48]

**name**: CreatePLangStmt

**line**: 5180

**role**: statement

**summary**: CREATE [OR REPLACE] [TRUSTED] [PROCEDURAL] LANGUAGE name [HANDLER h [INLINE i] [VALIDATOR v | NO VALIDATOR]].

**proposedSyntax**: CreateLanguageStatementSyntax (handler part optional)

**first**: CREATE

#### nonterminals [49]

**name**: opt_trusted

**line**: 5212

**role**: option

**summary**: Optional TRUSTED.

**proposedSyntax**: token (TRUSTED), optional

**first**: TRUSTED | ε

#### nonterminals [50]

**name**: handler_name

**line**: 5221

**role**: name

**summary**: Function name name {'.' ColLabel}; plain func_name is avoided because of reduce/reduce conflicts.

**proposedSyntax**: QualifiedNameSyntax (ColId token, then '.' + ColLabel parts)

**first**: IDENT | unreserved_keyword | col_name_keyword

#### nonterminals [51]

**name**: opt_inline_handler

**line**: 5226

**role**: clause

**summary**: Optional INLINE handler_name.

**proposedSyntax**: InlineHandlerClauseSyntax (INLINE, QualifiedNameSyntax); optional

**first**: INLINE_P | ε

#### nonterminals [52]

**name**: validator_clause

**line**: 5231

**role**: clause

**summary**: VALIDATOR handler_name | NO VALIDATOR.

**proposedSyntax**: ValidatorClauseSyntax (NO?, VALIDATOR, QualifiedNameSyntax?)

**first**: VALIDATOR | NO

#### nonterminals [53]

**name**: opt_validator

**line**: 5236

**role**: clause

**summary**: Optional validator_clause.

**proposedSyntax**: ValidatorClauseSyntax?, optional

**first**: VALIDATOR | NO | ε

#### nonterminals [54]

**name**: opt_procedural

**line**: 5241

**role**: option

**summary**: Optional noise word PROCEDURAL (also used by drop_type_name and ALTER LANGUAGE).

**proposedSyntax**: token (PROCEDURAL), optional

**first**: PROCEDURAL | ε

#### nonterminals [55]

**name**: CreateTableSpaceStmt

**line**: 5253

**role**: statement

**summary**: CREATE TABLESPACE name [OWNER role] LOCATION 'dir' [WITH (options)].

**proposedSyntax**: CreateTablespaceStatementSyntax

**first**: CREATE

#### nonterminals [56]

**name**: OptTableSpaceOwner

**line**: 5265

**role**: clause

**summary**: Optional OWNER RoleSpec.

**proposedSyntax**: OwnerClauseSyntax (OWNER, RoleSpecSyntax); optional

**first**: OWNER | ε

#### nonterminals [57]

**name**: DropTableSpaceStmt

**line**: 5279

**role**: statement

**summary**: DROP TABLESPACE [IF EXISTS] name; exactly one name, no CASCADE/RESTRICT.

**proposedSyntax**: DropTablespaceStatementSyntax

**first**: DROP

#### nonterminals [58]

**name**: CreateExtensionStmt

**line**: 5305

**role**: statement

**summary**: CREATE EXTENSION [IF NOT EXISTS] name [WITH] {SCHEMA s | VERSION v | FROM v | CASCADE}*.

**proposedSyntax**: CreateExtensionStatementSyntax

**first**: CREATE

#### nonterminals [59]

**name**: create_extension_opt_list

**line**: 5325

**role**: list

**summary**: Zero or more CREATE EXTENSION options, any order, repeats allowed.

**proposedSyntax**: SyntaxList<CreateExtensionOptionSyntax>

**first**: SCHEMA | VERSION_P | FROM | CASCADE | ε

#### nonterminals [60]

**name**: create_extension_opt_item

**line**: 5332

**role**: option

**summary**: SCHEMA name | VERSION NonReservedWord_or_Sconst | FROM ... (0A000 error) | CASCADE.

**proposedSyntax**: CreateExtensionOptionSyntax closed {Schema, Version, From, Cascade}

**first**: SCHEMA | VERSION_P | FROM | CASCADE

#### nonterminals [61]

**name**: AlterExtensionStmt

**line**: 5360

**role**: statement

**summary**: ALTER EXTENSION name UPDATE [TO version]*.

**proposedSyntax**: AlterExtensionUpdateStatementSyntax

**first**: ALTER

#### nonterminals [62]

**name**: alter_extension_opt_list

**line**: 5370

**role**: list

**summary**: Zero or more TO version items.

**proposedSyntax**: SyntaxList<ExtensionUpdateToOptionSyntax>

**first**: TO | ε

#### nonterminals [63]

**name**: alter_extension_opt_item

**line**: 5377

**role**: option

**summary**: TO NonReservedWord_or_Sconst.

**proposedSyntax**: ExtensionUpdateToOptionSyntax (TO, version token)

**first**: TO

#### nonterminals [64]

**name**: AlterExtensionContentsStmt

**line**: 5390

**role**: statement

**summary**: ALTER EXTENSION name ADD|DROP member object, 13 object-kind forms.

**proposedSyntax**: AlterExtensionAddDropStatementSyntax (ADD|DROP token, ObjectReferenceSyntax closed hierarchy)

**first**: ALTER

#### nonterminals [65]

**name**: CreateFdwStmt

**line**: 5530

**role**: statement

**summary**: CREATE FOREIGN DATA WRAPPER name [fdw_option ...] [OPTIONS (...)].

**proposedSyntax**: CreateForeignDataWrapperStatementSyntax

**first**: CREATE

#### nonterminals [66]

**name**: fdw_option

**line**: 5541

**role**: option

**summary**: HANDLER|VALIDATOR|CONNECTION handler_name, or NO HANDLER|VALIDATOR|CONNECTION.

**proposedSyntax**: FdwFunctionOptionSyntax (NO?, kind token, QualifiedNameSyntax?)

**first**: HANDLER | NO | VALIDATOR | CONNECTION

#### nonterminals [67]

**name**: fdw_options

**line**: 5550

**role**: list

**summary**: One or more fdw_option, no separators.

**proposedSyntax**: SyntaxList<FdwFunctionOptionSyntax> (>= 1)

**first**: HANDLER | NO | VALIDATOR | CONNECTION

#### nonterminals [68]

**name**: opt_fdw_options

**line**: 5555

**role**: list

**summary**: Zero or more fdw_option.

**proposedSyntax**: SyntaxList<FdwFunctionOptionSyntax> (possibly empty)

**first**: HANDLER | NO | VALIDATOR | CONNECTION | ε

#### nonterminals [69]

**name**: AlterFdwStmt

**line**: 5567

**role**: statement

**summary**: ALTER FOREIGN DATA WRAPPER name fdw_option* OPTIONS(...), or name fdw_option+ without OPTIONS.

**proposedSyntax**: AlterForeignDataWrapperStatementSyntax (SyntaxList<FdwFunctionOptionSyntax>, AlterGenericOptionsClauseSyntax?)

**first**: ALTER

#### nonterminals [70]

**name**: create_generic_options

**line**: 5588

**role**: clause

**summary**: Optional OPTIONS (name 'value', ...).

**proposedSyntax**: GenericOptionsClauseSyntax (OPTIONS '(' SeparatedSyntaxList<GenericOptionSyntax> ')'); optional

**first**: OPTIONS | ε

#### nonterminals [71]

**name**: generic_option_list

**line**: 5593

**role**: list

**summary**: Comma-separated ColLabel Sconst pairs.

**proposedSyntax**: SeparatedSyntaxList<GenericOptionSyntax>

**first**: ColLabel: IDENT | any keyword (never *_LA)

#### nonterminals [72]

**name**: alter_generic_options

**line**: 5605

**role**: clause

**summary**: Mandatory OPTIONS ( alter_generic_option_list ).

**proposedSyntax**: AlterGenericOptionsClauseSyntax (OPTIONS '(' SeparatedSyntaxList<AlterGenericOptionSyntax> ')')

**first**: OPTIONS

#### nonterminals [73]

**name**: alter_generic_option_list

**line**: 5609

**role**: list

**summary**: Comma-separated alter_generic_option_elem.

**proposedSyntax**: SeparatedSyntaxList<AlterGenericOptionSyntax>

**first**: ColLabel (incl. SET, ADD_P, DROP)

#### nonterminals [74]

**name**: alter_generic_option_elem

**line**: 5620

**role**: option

**summary**: name 'v' | SET name 'v' | ADD name 'v' | DROP name; SET/ADD/DROP directly followed by a string are option names.

**proposedSyntax**: AlterGenericOptionSyntax (action token? SET|ADD|DROP, name token, value SCONST?)

**first**: ColLabel (incl. SET, ADD_P, DROP)


### decisionPoints (28)

#### decisionPoints [1]

**nonterminal**: CreateAsStmt / create_as_target vs CreateStmt (3692) vs ExecuteStmt CTAS (12397)

**line**: 4887

**problem**:

After CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name both CreateStmt and create_as_target are live (LALR state 1930: shift '(' OF PARTITION, default-reduce empty opt_column_list). The '(' is shared by '(' OptTableElementList ')' and opt_column_list; Bison decides only after the first ColId (state 3985: reduce columnElem on ',' or ')', else shift into Typename).

**procedure**:

If parsing a CREATE SCHEMA element (schema_stmt 1637), only CreateStmt is possible. Otherwise: t0=='(' -> if t1 is ColIdTok (IDENT|unreserved|col_name, incl. EXCLUDE) and t2 in {',' , ')'} -> CTAS column list; else (incl. t1==')') -> CreateStmt element list. t0 in {OF, PARTITION} -> CreateStmt. Any other t0 -> CTAS target: parse USING / WITH|WITHOUT / ON COMMIT / TABLESPACE in that order, then require AS (the first token fitting none is the syntax-error token, same as Bison after its default reductions). After AS: EXECUTE -> ExecuteStmt CTAS form; else SelectStmt (SELECT, VALUES, TABLE, WITH, WITH_LA, '(').

**lookahead**: LL(3) when t0=='(' else LL(1)

##### examples (3)

- CREATE TABLE t (a, b) AS SELECT 1, 2
- CREATE TABLE t (a, b int) -> syntax error at "int"
- CREATE TABLE t () AS SELECT 1 -> syntax error at "AS"

#### decisionPoints [2]

**nonterminal**:

IF [NOT] EXISTS vs object named 'if' (CreateStatsStmt, CreateAsStmt, CreateMatViewStmt, CreateSeqStmt, CreateExtensionStmt, AlterSeqStmt, AlterStatsStmt, DropTableSpaceStmt)

**line**: 4801

**problem**:

IF_P is unreserved and can start the name; Bison shifts IF_P and decides on the next token (e.g. state 1128: reduce IF_P->unreserved_keyword on ON '(' '.', shift NOT; state 1928 similar for CREATE TABLE).

**procedure**:

CREATE forms: t0==IF_P && t1==NOT -> IF NOT EXISTS (then EXISTS required, else error at that token; the name is mandatory afterwards); otherwise IF is the first ColId of the name. ALTER SEQUENCE / ALTER STATISTICS / DROP TABLESPACE: t0==IF_P && t1==EXISTS -> IF EXISTS, else name. NOT here is plain NOT (the filter only makes NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR).

**lookahead**: LL(2)

##### examples (3)

- CREATE STATISTICS if ON a, b FROM t (statistics named if)
- CREATE STATISTICS IF NOT EXISTS ON a FROM t -> syntax error at "ON"
- DROP TABLESPACE IF EXISTS -> syntax error at end of input

#### decisionPoints [3]

**nonterminal**: CREATE dispatch: OptTemp vs OptNoLog vs opt_or_replace/opt_trusted/opt_procedural

**line**: 4948

**problem**:

UNLOGGED belongs to OptTemp (TABLE/SEQUENCE/VIEW/RECURSIVE) and to OptNoLog (MATERIALIZED); LALR state 712 reduces UNLOGGED by lookahead. OR REPLACE / TRUSTED / PROCEDURAL are optional prefixes of LANGUAGE.

**procedure**:

After CREATE: UNLOGGED+MATERIALIZED or MATERIALIZED -> CreateMatViewStmt. TEMP|TEMPORARY|LOCAL (TEMP|TEMPORARY)|GLOBAL (TEMP|TEMPORARY)|UNLOGGED -> OptTemp (emit the GLOBAL WARNING right after TEMP/TEMPORARY), then require TABLE|SEQUENCE|VIEW|RECURSIVE (MATERIALIZED -> syntax error at MATERIALIZED). [OR REPLACE] then TRUSTED|PROCEDURAL|LANGUAGE -> CreatePLangStmt. STATISTICS -> CreateStatsStmt; TABLESPACE -> CreateTableSpaceStmt; EXTENSION -> CreateExtensionStmt; FOREIGN+DATA -> CreateFdwStmt (FOREIGN+TABLE -> foreign table, other chunk).

**lookahead**: LL(2)

##### examples (3)

- CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1
- CREATE TEMP MATERIALIZED VIEW mv AS SELECT 1 -> syntax error at "MATERIALIZED"
- CREATE TRUSTED FUNCTION f -> syntax error at "FUNCTION"

#### decisionPoints [4]

**nonterminal**: part_elem / stats_param / index_elem (in ExclusionConstraintElem): head classification

**line**: 4707

**problem**:

ColId vs func_expr_windowless vs '(' a_expr ')' share leading tokens: IDENT/unreserved are both ColId and type_function_name (state 237 reduces to type_function_name only on '(' or SCONST); col_name keywords are ColId but start special functions with '('; '.'/'[' after a ColId continue a func_name (states 6210, 3962); type_func_name keywords can only start a function.

**procedure**:

t0=='(' -> parenthesized element (next DP). t0 in {IDENT, unreserved}: t1=='(' -> func_application; t1 in {'.','['} -> func_name = ColId indirection, then '(' required (else syntax error at that token; a '*'/subscript indirection gives 'syntax error' at the token after it via check_func_name, even if it is '('); otherwise ColId element. t0 col_name_keyword: t1=='(' and t0 in {COALESCE EXTRACT GREATEST LEAST NORMALIZE NULLIF OVERLAY POSITION SUBSTRING TREAT TRIM XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON JSON_ARRAY JSON_OBJECT JSON_SCALAR JSON_SERIALIZE JSON_QUERY JSON_EXISTS JSON_VALUE MERGE_ACTION JSON_ARRAYAGG JSON_OBJECTAGG} -> that special form; t1 in {'.','['} -> func_name indirection; else ColId element (so 'int(' fails at '('). t0 type_func_name_keyword: COLLATION+FOR -> COLLATION FOR (...); CURRENT_SCHEMA without '(' -> SQL value function; otherwise commit to func_application and require '(' (error at t1). t0 in {CURRENT_DATE CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG} -> bare; {CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP} -> optional '(' Iconst ')'; CAST -> CAST(...). Else syntax error at t0. No WITHIN GROUP/FILTER/OVER/'::'/subscript may follow a function head.

**lookahead**: LL(2)

##### examples (3)

- PARTITION BY RANGE (lower(a), coalesce, current_user, operator(a))
- CREATE STATISTICS s ON a.b FROM t -> syntax error at "FROM"
- PARTITION BY RANGE (left) -> syntax error at ")"

#### decisionPoints [5]

**nonterminal**: parenthesized element '(' a_expr ')' (part_elem 4729, stats_param 4839, index_elem, OptWhereClause 4565)

**line**: 4729

**problem**:

The '(' is the element's own token, not the start of a c_expr/select_with_parens: the inner a_expr cannot start with SELECT, and only the element suffix may follow ')'. Routing the '(' through the generic expression parser would accept too much.

**procedure**:

Consume '(' explicitly, ParseAExpr(), require ')'. Then: part_elem -> [COLLATE any_name] [opclass any_name] then ',' or ')'; index_elem -> index_elem_options then WITH; stats_param -> ',' or FROM; OptWhereClause -> done. '((SELECT 1))' is valid because the inner paren is a select_with_parens.

**lookahead**: LL(1)

##### examples (3)

- CREATE STATISTICS s ON (SELECT 1) FROM t -> syntax error at "SELECT"
- PARTITION BY RANGE ((a) + 1) -> syntax error at "+"
- EXCLUDE (a WITH =) WHERE (SELECT true) -> syntax error at "SELECT"; WHERE ((SELECT true)) accepted

#### decisionPoints [6]

**nonterminal**: optionalPeriodName vs next columnElem (FOREIGN KEY 4399, opt_column_and_period_list 4512)

**line**: 4506

**problem**:

PERIOD is unreserved: after ',' it can be a column name or start ', PERIOD col'. Bison shifts PERIOD and decides on the following token (state 5711: reduce PERIOD->ColId on ',' or ')', shift ColId tokens, default-reduce otherwise).

**procedure**:

Only in FOREIGN KEY (...) and REFERENCES t (...) of table constraints: on ',' with t1==PERIOD and t2 in ColIdTok -> PeriodColumnSyntax, then ')' required; otherwise ',' columnElem. In every other columnList PERIOD is an ordinary ColId (', PERIOD b' fails at b). The first list element is always a columnElem.

**lookahead**: LL(3) from ','

##### examples (3)

- FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y)
- FOREIGN KEY (a, period) REFERENCES p (column named period)
- FOREIGN KEY (a, PERIOD b, c) -> syntax error at the second ","

#### decisionPoints [7]

**nonterminal**: opt_without_overlaps after columnList (UNIQUE 4310, PRIMARY KEY 4345)

**line**: 4491

**problem**: WITHOUT is unreserved (ColId) and may also start WITHOUT OVERLAPS after a key column.

**procedure**:

First element is always columnElem (a leading WITHOUT is a column name). After each element: ',' -> next element; plain WITHOUT -> require OVERLAPS then ')'; ')' -> end. WITHOUT_LA (WITHOUT before TIME) is neither a ColId nor this clause -> syntax error at it.

**lookahead**: LL(1) on filtered tokens

##### examples (3)

- UNIQUE (a, b WITHOUT OVERLAPS)
- PRIMARY KEY (a WITHOUT OVERLAPS, b) -> syntax error at ","
- UNIQUE (without overlaps) -> syntax error at "overlaps"

#### decisionPoints [8]

**nonterminal**: key_actions

**line**: 4570

**problem**:

Both clauses start with ON; order is free, each kind at most once; Bison shifts ON before seeing UPDATE/DELETE (state 6019: shift ON, default reduce key_actions).

**procedure**:

seenU=seenD=false; while t0==ON and !(seenU&&seenD): t1==UPDATE && !seenU -> key_update; t1==DELETE_P && !seenD -> key_delete; else syntax error at t1. After both clauses stop; a further ON is a syntax error at that ON (no caller continues with ON). Run the key_update column-list check right after its key_action.

**lookahead**: LL(2)

##### examples (3)

- REFERENCES p ON DELETE SET NULL (a) ON UPDATE CASCADE
- ... ON DELETE CASCADE ON DELETE CASCADE -> syntax error at second "DELETE"
- ... ON DELETE CASCADE ON UPDATE CASCADE ON DELETE CASCADE -> syntax error at third "ON"; REFERENCES p ON COMMIT -> error at "COMMIT"

#### decisionPoints [9]

**nonterminal**: key_action / key_match

**line**: 4639

**problem**: Multi-token alternatives sharing first tokens (NO ACTION; SET NULL|DEFAULT [cols]; MATCH FULL|PARTIAL|SIMPLE).

**procedure**:

NO -> require ACTION. SET -> NULL_P or DEFAULT, then optional '(' columnList ')' ('(' never follows a key_action otherwise; state 6405). MATCH -> FULL | PARTIAL (emit 0A000 at MATCH immediately) | SIMPLE. Any other token after NO/SET/MATCH -> syntax error at it.

**lookahead**: LL(1)

##### examples (3)

- REFERENCES p MATCH SIMPLE ON DELETE NO ACTION
- REFERENCES p ON DELETE SET DEFAULT (a, b)
- REFERENCES p MATCH PARTIAL x -> 0A000 at MATCH before any syntax error

#### decisionPoints [10]

**nonterminal**: ExclusionConstraintElem

**line**: 4554

**problem**:

OPERATOR is unreserved: after WITH it is either the OPERATOR(op) decoration or a schema name in any_operator (state 5706: shift '(' else reduce to ColId).

**procedure**:

Require plain WITH (WITH_LA, produced when the next token is TIME or ORDINALITY, is a syntax error at WITH). Then t0==OPERATOR && t1=='(' -> OPERATOR '(' any_operator ')'; else any_operator: all_Op token (Op, + - * / % ^ < > = <= >= <>) or ColIdTok '.' any_operator (OPERATOR counts as ColId).

**lookahead**: LL(2)

##### examples (3)

- EXCLUDE USING gist (c WITH &&)
- EXCLUDE (c WITH OPERATOR(pg_catalog.=))
- EXCLUDE (c WITH time.=) -> syntax error at "WITH"

#### decisionPoints [11]

**nonterminal**: OptWith (CreateStmt tail, create_as_target) / opt_reloptions (create_mv_target)

**line**: 4748

**problem**: WITH/WITHOUT introduce different continuations; matview targets only allow WITH (reloptions).

**procedure**:

OptWith: plain WITH -> '(' reloption_list ')' required; plain WITHOUT -> OIDS required; else empty. create_mv_target: only WITH '(' ...; WITHOUT is a syntax error. WITH_LA/WITHOUT_LA never match.

**lookahead**: LL(1)

##### examples (3)

- CREATE TABLE t (a int) WITH OIDS -> syntax error at "OIDS"
- CREATE TABLE t WITHOUT OIDS AS SELECT 1
- CREATE MATERIALIZED VIEW mv WITHOUT OIDS AS SELECT 1 -> syntax error at "WITHOUT"

#### decisionPoints [12]

**nonterminal**: opt_with_data (after SelectStmt in CTAS/matview)

**line**: 4933

**problem**:

Optional WITH [NO] DATA after a query; the expression grammar may itself consume a WITH after IS [NOT] JSON (precedence-resolved shift, states 3420/4229).

**procedure**:

After the query: plain WITH -> DATA | NO DATA required, else syntax error at that token. Inside the query the a_expr parser must, directly after IS [NOT] JSON [VALUE|ARRAY|OBJECT|SCALAR], always consume WITH/WITHOUT as WITH|WITHOUT UNIQUE [KEYS]; hence '... IS JSON WITH DATA' fails at DATA.

**lookahead**: LL(2)

##### examples (3)

- CREATE TABLE t AS SELECT 1 WITH NO DATA
- CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA -> syntax error at "DATA"
- CREATE MATERIALIZED VIEW mv AS SELECT 1 WITH CHECK OPTION -> syntax error at "CHECK"

#### decisionPoints [13]

**nonterminal**: CreateStatsStmt optional parts

**line**: 4787

**problem**: Name, IF NOT EXISTS and the kinds list are optional and precede ON.

**procedure**:

After STATISTICS: IF+NOT -> IF NOT EXISTS any_name (name mandatory); ColIdTok -> any_name; then optional '(' name_list ')'; then ON; stats_params (',' separated; FROM is reserved so it always terminates); FROM from_list; statement end.

**lookahead**: LL(2)

##### examples (3)

- CREATE STATISTICS (dependencies) ON a, b FROM t
- CREATE STATISTICS ON (a + b) FROM t
- CREATE STATISTICS s ON a FROM t WHERE x -> syntax error at "WHERE"

#### decisionPoints [14]

**nonterminal**: AlterStatsStmt vs RenameStmt (10034) / AlterObjectSchemaStmt (10328) / AlterOwnerStmt (10677)

**line**: 4855

**problem**: All start with ALTER STATISTICS any_name; SET is shared by SET STATISTICS and SET SCHEMA.

**procedure**:

After any_name: SET+STATISTICS -> AlterStatsStmt (SignedIconst | DEFAULT; FCONST incl. int32-overflowing integers is an error); SET+SCHEMA -> set schema; RENAME / OWNER -> other statements. After IF EXISTS any_name only SET STATISTICS is valid.

**lookahead**: LL(2)

##### examples (3)

- ALTER STATISTICS s SET STATISTICS -1
- ALTER STATISTICS IF EXISTS s RENAME TO x -> syntax error at "RENAME"
- ALTER STATISTICS s SET STATISTICS 1.5 -> syntax error at "1.5"

#### decisionPoints [15]

**nonterminal**: AlterSeqStmt vs AlterTableStmt (2284) / RenameStmt (9745) / AlterObjectSchemaStmt (10378)

**line**: 5051

**problem**:

After ALTER SEQUENCE [IF EXISTS] qualified_name (state 1025) SeqOptElem and alter_table_cmd starters overlap on NO (state 1670: NO CYCLE|MAXVALUE|MINVALUE vs NO INHERIT|FORCE).

**procedure**:

t0 in {AS CACHE CYCLE INCREMENT LOGGED MAXVALUE MINVALUE OWNED SEQUENCE START RESTART UNLOGGED} -> AlterSeqStmt; t0==NO: t1 in {CYCLE MAXVALUE MINVALUE} -> AlterSeqStmt, t1 in {INHERIT FORCE} -> AlterTableStmt, else syntax error at t1; RENAME -> RenameStmt; SET+SCHEMA -> AlterObjectSchemaStmt; other alter_table_cmd starters (ADD_P ALTER CLUSTER DISABLE_P DROP ENABLE_P FORCE INHERIT NOT OF OPTIONS OWNER REPLICA RESET SET VALIDATE) -> AlterTableStmt; else error at t0. Once committed, SeqOptList has no commas and alter_table_cmds no SeqOptElem.

**lookahead**: LL(2)

##### examples (3)

- ALTER SEQUENCE s NO MAXVALUE RESTART
- ALTER SEQUENCE s NO FOO -> syntax error at "FOO"
- ALTER SEQUENCE s RESTART, OWNER TO x -> syntax error at ","

#### decisionPoints [16]

**nonterminal**: SeqOptElem

**line**: 5085

**problem**:

NO-prefixed alternatives; RESTART with optional [WITH] value (state 1673); optional noise words BY/WITH; AS SimpleTypename boundary.

**procedure**:

Inside SeqOptList, NO must be followed by CYCLE|MAXVALUE|MINVALUE (error at t1 otherwise). RESTART: t1 in {WITH, WITH_LA, ICONST, FCONST, '+', '-'} -> RESTART [WITH] NumericOnly, else bare RESTART. INCREMENT [BY] NumericOnly; START [WITH|WITH_LA] NumericOnly. AS SimpleTypename: no array bounds, never absorbs a following option keyword. OWNED BY any_name; SEQUENCE NAME any_name.

**lookahead**: LL(2)

##### examples (3)

- CREATE SEQUENCE s RESTART 5 RESTART
- ALTER SEQUENCE s CYCLE NO INHERIT x -> syntax error at "INHERIT"
- CREATE SEQUENCE s AS integer[] -> syntax error at "["

#### decisionPoints [17]

**nonterminal**: NumericOnly

**line**: 5155

**problem**: '+'/'-' are shared by the FCONST and SignedIconst alternatives.

**procedure**:

Optional '+' or '-', then FCONST -> float literal, ICONST -> integer literal; anything else after a sign -> syntax error at it. Integers overflowing int32 arrive as FCONST from the lexer.

**lookahead**: LL(2)

##### examples (3)

- CREATE SEQUENCE s INCREMENT BY -1 MINVALUE -10 MAXVALUE 10.5 START WITH +1
- MAXVALUE -9223372036854775808 (FCONST)
- CREATE SEQUENCE s CACHE - -> syntax error at end of input

#### decisionPoints [18]

**nonterminal**: CreatePLangStmt alt1 vs alt2, handler_name

**line**: 5197

**problem**:

Both alternatives share CREATE ... LANGUAGE name; alt2 continues with HANDLER (state 4024: reduce alt1 on $end/';', shift HANDLER).

**procedure**:

After LANGUAGE name: HANDLER -> handler_name (ColId {'.' ColLabel}), then optional INLINE handler_name, then optional VALIDATOR handler_name | NO VALIDATOR (NO must be followed by VALIDATOR); fixed order. Else statement end.

**lookahead**: LL(2)

##### examples (3)

- CREATE LANGUAGE plpgsql
- CREATE OR REPLACE TRUSTED PROCEDURAL LANGUAGE l HANDLER h INLINE i NO VALIDATOR
- CREATE LANGUAGE l HANDLER h VALIDATOR v INLINE i -> syntax error at "INLINE"

#### decisionPoints [19]

**nonterminal**: CreateTableSpaceStmt / OptTableSpaceOwner

**line**: 5253

**problem**: Optional OWNER before mandatory LOCATION.

**procedure**: After name (single ColId): OWNER -> RoleSpec; then LOCATION Sconst (SCONST only); then optional WITH reloptions.

**lookahead**: LL(1)

##### examples (3)

- CREATE TABLESPACE ts OWNER CURRENT_USER LOCATION '/x' WITH (seq_page_cost = 1)
- CREATE TABLESPACE owner OWNER u LOCATION ''
- CREATE TABLESPACE ts LOCATION x -> syntax error at "x"

#### decisionPoints [20]

**nonterminal**: CreateExtensionStmt option list

**line**: 5305

**problem**: Optional WITH followed by an unordered, repeatable, possibly empty item list.

**procedure**:

After name: optional WITH or WITH_LA (opt_with); then loop on SCHEMA name | VERSION_P NonReservedWord_or_Sconst | FROM NonReservedWord_or_Sconst (emit 0A000 at FROM right after its argument) | CASCADE; stop on any other token.

**lookahead**: LL(1)

##### examples (3)

- CREATE EXTENSION foo WITH
- CREATE EXTENSION foo FROM bar baz -> 0A000 at FROM
- CREATE EXTENSION foo VERSION 1.0 -> syntax error at "1.0"

#### decisionPoints [21]

**nonterminal**: ALTER EXTENSION dispatch and AlterExtensionContentsStmt object kinds

**line**: 5390

**problem**:

UPDATE / ADD|DROP / SET SCHEMA share ALTER EXTENSION name (state 972); within ADD|DROP, OPERATOR CLASS/FAMILY vs operator_with_argtypes whose any_operator may start with a schema named class/family/operator (state 3632); FOREIGN TABLE vs FOREIGN DATA WRAPPER.

**procedure**:

After name: UPDATE -> AlterExtensionStmt (loop TO NonReservedWord_or_Sconst); ADD_P|DROP -> contents; SET -> SET SCHEMA (other chunk). Object kind: OPERATOR: t1 in {CLASS, FAMILY} and t2 != '.' -> OPERATOR CLASS|FAMILY any_name USING name, else operator_with_argtypes; FOREIGN: t1==TABLE -> any_name, t1==DATA -> DATA WRAPPER name; MATERIALIZED VIEW, TEXT SEARCH {PARSER|DICTIONARY|TEMPLATE|CONFIGURATION}, ACCESS METHOD, EVENT TRIGGER, [PROCEDURAL] LANGUAGE are fixed sequences; object_type_name kinds take a single name, object_type_any_name kinds take any_name.

**lookahead**: LL(3)

##### examples (3)

- ALTER EXTENSION e ADD OPERATOR class.+ (int4, int4)
- ALTER EXTENSION e DROP OPERATOR CLASS c USING btree
- ALTER EXTENSION e ADD SCHEMA a.b -> syntax error at "."

#### decisionPoints [22]

**nonterminal**: fdw_option

**line**: 5541

**problem**: Three alternatives start with NO.

**procedure**:

NO -> t1 must be HANDLER | VALIDATOR | CONNECTION, else syntax error at t1; HANDLER|VALIDATOR|CONNECTION -> handler_name.

**lookahead**: LL(2)

##### examples (2)

- CREATE FOREIGN DATA WRAPPER w NO HANDLER CONNECTION pg_catalog.c VALIDATOR v
- ALTER FOREIGN DATA WRAPPER w NO OPTIONS (a 'b') -> syntax error at "OPTIONS"

#### decisionPoints [23]

**nonterminal**: AlterFdwStmt alt1 vs alt2 vs RenameStmt/AlterOwnerStmt

**line**: 5567

**problem**:

OPTIONS is mandatory only when no fdw_option is present (state 2829: default-reduce empty opt_fdw_options; shift CONNECTION HANDLER NO OWNER RENAME VALIDATOR).

**procedure**:

After name: RENAME/OWNER -> other statements. Parse fdw_option*; then OPTIONS -> alter_generic_options; else if >= 1 fdw_option -> done (alt2); else syntax error at the current token.

**lookahead**: LL(1)

##### examples (3)

- ALTER FOREIGN DATA WRAPPER w NO VALIDATOR
- ALTER FOREIGN DATA WRAPPER w HANDLER h OPTIONS (a 'b')
- ALTER FOREIGN DATA WRAPPER w -> syntax error at end of input

#### decisionPoints [24]

**nonterminal**: alter_generic_option_elem

**line**: 5620

**problem**: SET, ADD_P and DROP are also ColLabels (option names); state 3711 reduces SET to a name only on SCONST.

**procedure**:

t0 in {SET, ADD_P, DROP} && t1==SCONST -> plain option named set/add/drop; t0 in {SET, ADD_P} -> action + ColLabel SCONST; t0==DROP -> DROP ColLabel (no value); else plain ColLabel SCONST. ColLabel = IDENT or any keyword (never *_LA).

**lookahead**: LL(2)

##### examples (3)

- OPTIONS (SET 'x', ADD a 'b', DROP c, SET d 'e')
- OPTIONS (DROP a 'b') -> syntax error at "'b'"
- OPTIONS (SET) -> syntax error at ")"

#### decisionPoints [25]

**nonterminal**: optional clause order (CreateStmt tail, create_as_target, create_mv_target)

**line**: 4917

**problem**: Several optional clauses, each recognized by its first token, in a fixed order.

**procedure**:

Try each optional clause once in grammar order; a clause token appearing after a later clause is a syntax error at that token (Bison default-reduces the empty clauses and errors at the same token).

**lookahead**: LL(1)

##### examples (3)

- CREATE TABLE t (a int) USING heap PARTITION BY RANGE (a) -> syntax error at "PARTITION"
- CREATE TABLE t TABLESPACE x USING heap AS SELECT 1 -> syntax error at "USING"
- CREATE MATERIALIZED VIEW mv ON COMMIT DROP AS SELECT 1 -> syntax error at "ON"

#### decisionPoints [26]

**nonterminal**: PartitionSpec / part_elem suffix

**line**: 4691

**problem**:

Strategy is any ColId; after a ColId head, COLLATE, opclass ColId, '.', '[' and ',' / ')' must be told apart (state 6210).

**procedure**:

PARTITION BY ColIdTok '(' part_params ')' then strategy check. After a ColId head: COLLATE any_name (optional), then ColIdTok -> opclass any_name (optional), then ',' or ')'. '.'/'[' right after the head mean func_name (DP head classification). After a function or parenthesized head: same COLLATE/opclass suffix.

**lookahead**: LL(1)

##### examples (3)

- PARTITION BY LIST (a COLLATE "C" text_pattern_ops)
- PARTITION BY RANGE (a int4_ops COLLATE "C") -> syntax error at "COLLATE"
- PARTITION BY RANGE (a.b) -> syntax error at ")"

#### decisionPoints [27]

**nonterminal**: opt_no_inherit

**line**: 4487

**problem**: NO after NOT NULL / CHECK(...) in a column constraint; no other ColQualList item starts with NO.

**procedure**:

After NOT NULL or CHECK (...) in ColConstraintElem: NO -> require INHERIT. A second NO INHERIT is a syntax error at that NO.

**lookahead**: LL(1)

##### examples (2)

- a int NOT NULL NO INHERIT CHECK (a > 0) NO INHERIT
- a int NOT NULL NO INHERIT NO INHERIT -> syntax error at second "NO"

#### decisionPoints [28]

**nonterminal**: OptConsTableSpace vs ExistingIndex

**line**: 4768

**problem**: Both start with USING INDEX, but in different positions; TABLESPACE is unreserved and can be an index name.

**procedure**:

Directly after UNIQUE / PRIMARY KEY of a table constraint: USING -> ExistingIndex (USING INDEX name, name may be 'tablespace'). After the column list / opt_definition (or in column constraints): USING must be USING INDEX TABLESPACE name.

**lookahead**: LL(1)

##### examples (3)

- PRIMARY KEY USING INDEX tablespace
- UNIQUE (a) USING INDEX TABLESPACE ts
- UNIQUE (a) USING INDEX foo -> syntax error at "foo"


### precedenceUses (3)

#### precedenceUses [1]

**line**: 4487

**rule**: all rules of lines 4487-5640 (bison rules 567-750)

**prec**: none (no %prec in the chunk)

**effect**:

bison 3.8.2 --report=solved on REL_19 gram.y: none of the 1455 precedence-resolved conflicts has a reduce rule from this chunk. All alternatives here are separated by plain LALR(1) lookahead; the IDENT-level %nonassoc of WITH, WITHOUT, SET, PARTITION, RANGE and %left OPERATOR never fires inside these rules.

#### precedenceUses [2]

**line**: 17450

**rule**:

json_key_uniqueness_constraint_opt: /*EMPTY*/ %prec UNBOUNDED, reduced after a_expr IS [NOT] json_predicate_type_constraint (15664; LALR states 3420/4229)

**prec**: UNBOUNDED < WITH, WITHOUT: shift

**effect**:

WITH right after IS [NOT] JSON[...] is always taken as WITH UNIQUE [KEYS], so opt_with_data (4933) cannot follow a CTAS/matview query that ends in such a predicate: 'AS SELECT x IS JSON WITH DATA' fails at DATA, 'WITH NO DATA' at NO. Parenthesizing the predicate avoids it.

#### precedenceUses [3]

**line**: 16958

**rule**:

qual_Op: OPERATOR '(' any_operator ')' vs unreserved_keyword: OPERATOR (bison rule 2707), a_expr operand position (state 1342)

**prec**: OPERATOR < '(': shift

**effect**:

Inside the parenthesized a_expr of part_elem/stats_param/index_elem/OptWhereClause, 'OPERATOR(' always starts a qualified prefix operator, never a function named operator: PARTITION BY RANGE ((operator(a))) fails at ')'. At an element head (outside the parens) no qual_Op item exists, so PARTITION BY RANGE (operator(a)) is a function call and is accepted.


### actionChecks (4)

#### actionChecks [1]

**line**: 4532

**nonterminal**: key_match

**message**: MATCH PARTIAL not yet implemented

**sqlstate**: 0A000

**position**: @1: start of the MATCH token

**condition**:

Alternative MATCH PARTIAL (4530). Reduced in consistent state 6015 right after PARTIAL, without reading a lookahead, so it precedes any syntax or lexer error in later tokens.

#### actionChecks [2]

**line**: 4624

**nonterminal**: key_update

**message**:

a column list with SET NULL is only supported for ON DELETE actions | a column list with SET DEFAULT is only supported for ON DELETE actions (%s = 'SET NULL' if action is SET NULL else 'SET DEFAULT')

**sqlstate**: 0A000

**position**: @1: start of the ON token of the ON UPDATE clause

**condition**:

key_action has a non-empty column list (SET NULL (cols) / SET DEFAULT (cols)) under ON UPDATE. The opt_column_list, key_action and key_update reductions all happen in consistent states (3230, 6456, 6320), so the error fires immediately after the closing ')'.

#### actionChecks [3]

**line**: 4695

**nonterminal**: PartitionSpec (helper parsePartitionStrategy, 19860)

**message**:

unrecognized partitioning strategy "%s" (%s = the ColId value: unquoted identifiers downcased, quoted ones verbatim, keywords in lowercase)

**sqlstate**: 22023

**position**: @3: start of the strategy ColId token

**condition**:

pg_strcasecmp(value, 'list'/'range'/'hash') all non-zero (so quoted "LIST" or "Range" pass). Raised when PartitionSpec reduces in consistent state 6332, i.e. right after the closing ')' of part_params: after any syntax error inside the parentheses, before anything that follows.

#### actionChecks [4]

**line**: 5343

**nonterminal**: create_extension_opt_item

**message**: CREATE EXTENSION ... FROM is no longer supported

**sqlstate**: 0A000

**position**: @1: start of the FROM token

**condition**:

Alternative FROM NonReservedWord_or_Sconst (5341). Reductions of NonReservedWord_or_Sconst (state 1158) and the item (state 4611) are consistent, so the error fires right after the FROM argument, before the next token is read.


### notices (2)

#### notices [1]

**message**: No WARNING/NOTICE-level ereport occurs in the actions of lines 4487-5640.

**level**: none

**line**: 4487

#### notices [2]

**message**:

GLOBAL is deprecated in temporary table creation (cross-chunk OptTemp action, reached via CreateAsStmt/CreateSeqStmt here). Position @1 = GLOBAL token. OptTemp: GLOBAL TEMP|TEMPORARY reduces in a consistent state right after TEMP/TEMPORARY, so the WARNING is emitted before any later syntax error, e.g. CREATE GLOBAL TEMP MATERIALIZED VIEW ... warns and then fails at MATERIALIZED.

**level**: WARNING

**line**: 3835


### crossRefs (36)

- ColId (17930)
- name (17625)
- any_name (7206)
- attrs (7210; attr_name = ColLabel 17953)
- qualified_name (17607; makeRangeVarFromQualifiedName / check_qualified_name)
- qualified_name_list (17595)
- opt_qualified_name (1138)
- opt_collate (8472)
- index_elem (8444) / index_elem_options (8410)
- any_operator (9251)
- a_expr (15215)
- func_expr_windowless (16074) -> func_application (15928), func_expr_common_subexpr (16083), json_aggregate_func (17491), func_name (17639, check_func_name)
- reloptions (3139)
- opt_reloptions (3143)
- opt_name_list (12268)
- from_list (13873)
- set_statistics_value (3206)
- OptTemp (3829; GLOBAL WARNING at 3835/3842)
- SelectStmt (13088)
- opt_concurrently (1143)
- SimpleTypename (14774)
- SignedIconst (17753)
- opt_with (1228; accepts WITH and WITH_LA)
- opt_or_replace (8559)
- Sconst (17751)
- RoleSpec (17800; 'none' reserved check)
- NonReservedWord_or_Sconst (1963)
- add_drop (1556)
- object_type_name (7175) / drop_type_name (7183)
- object_type_any_name (7153)
- aggregate_with_argtypes (8834)
- Typename (14729)
- function_with_argtypes (8579)
- operator_with_argtypes (9264)
- generic_option_elem (5641)
- generic_option_name (5648; ColLabel)

### tests (30)

#### tests [1]

**sql**: CREATE TABLE t (a, b int)

**expect**: reject

**reason**:

syntax error at or near "int" (42601, position 22): '(' ColId ',' commits to the CTAS column list (state 3985), so a type cannot follow.

#### tests [2]

**sql**: CREATE TABLE t () AS SELECT 1

**expect**: reject

**reason**:

syntax error at or near "AS" (position 19): empty () is only a CreateStmt element list; the CTAS column list must be non-empty.

#### tests [3]

**sql**: CREATE TABLE t (a, b) WITH (fillfactor = 70) AS SELECT 1, 2 WITH NO DATA

**expect**: accept

**reason**: CTAS with column list, OptWith reloptions and WITH NO DATA.

#### tests [4]

**sql**: CREATE SCHEMA s CREATE TABLE t (a, b)

**expect**: reject

**reason**:

syntax error at or near "," (position 34): CreateAsStmt is not a schema_stmt, so after '(' a only a column definition is possible.

#### tests [5]

**sql**: CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA

**expect**: reject

**reason**:

syntax error at or near "DATA" (position 44): WITH after IS JSON is shifted as WITH UNIQUE [KEYS] (EMPTY %prec UNBOUNDED < WITH).

#### tests [6]

**sql**: CREATE TABLE t AS SELECT ('{}' IS JSON) WITH DATA

**expect**: accept

**reason**: The parenthesis closes the IS JSON predicate, so WITH DATA is opt_with_data.

#### tests [7]

**sql**: CREATE STATISTICS s ON a.b FROM t

**expect**: reject

**reason**: syntax error at or near "FROM" (position 28): ColId '.' can only continue a func_name, which needs '('.

#### tests [8]

**sql**: CREATE STATISTICS s ON (SELECT 1) FROM t

**expect**: reject

**reason**:

syntax error at or near "SELECT" (position 25): the '(' belongs to stats_param '(' a_expr ')' and a_expr cannot start with SELECT.

#### tests [9]

**sql**: CREATE STATISTICS if ON a, b FROM t

**expect**: accept

**reason**: IF not followed by NOT is the statistics name 'if'.

#### tests [10]

**sql**: CREATE TABLE p (a int) PARTITION BY RANGE ((a) + 1)

**expect**: reject

**reason**:

syntax error at or near "+" (position 48): part_elem '(' a_expr ')' may only be followed by COLLATE, an opclass, ',' or ')'.

#### tests [11]

**sql**: CREATE TABLE p (a int) PARTITION BY "LIST" (a)

**expect**: accept

**reason**: parsePartitionStrategy uses pg_strcasecmp, so quoted "LIST" matches list.

#### tests [12]

**sql**: CREATE TABLE p (a int) PARTITION BY foo (a) garbage

**expect**: reject

**reason**:

ERROR 22023 'unrecognized partitioning strategy "foo"' at position 37, raised when PartitionSpec reduces right after ')', before the syntax error at "garbage".

#### tests [13]

**sql**: CREATE TABLE f (a int, b daterange, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))

**expect**: accept

**reason**: optionalPeriodName on both sides: ', PERIOD ColId'.

#### tests [14]

**sql**: CREATE TABLE f (a int, period int, FOREIGN KEY (a, period) REFERENCES p)

**expect**: accept

**reason**: PERIOD followed by ')' reduces to a ColId column name (state 5711); PERIOD is also usable as a column definition name.

#### tests [15]

**sql**: CREATE TABLE f (a int REFERENCES p MATCH PARTIAL garbage)

**expect**: reject

**reason**: ERROR 0A000 'MATCH PARTIAL not yet implemented' at position 36 (MATCH); fires before the syntax error at "garbage".

#### tests [16]

**sql**: CREATE TABLE f (a int REFERENCES p ON UPDATE SET NULL (a) ON DELETE CASCADE)

**expect**: reject

**reason**: ERROR 0A000 'a column list with SET NULL is only supported for ON DELETE actions' at position 36 (the ON of ON UPDATE).

#### tests [17]

**sql**: CREATE TABLE f (a int REFERENCES p ON DELETE CASCADE ON DELETE CASCADE)

**expect**: reject

**reason**:

syntax error at or near "DELETE" (position 57): after key_delete only ON UPDATE may follow; the second ON is shifted, the error is at the second DELETE.

#### tests [18]

**sql**: CREATE TABLE f (a int REFERENCES p ON DELETE SET DEFAULT (a) ON UPDATE CASCADE)

**expect**: accept

**reason**: Column list allowed for ON DELETE; delete-then-update order is allowed.

#### tests [19]

**sql**: ALTER SEQUENCE s NO FOO

**expect**: reject

**reason**:

syntax error at or near "FOO" (position 21): after NO only CYCLE/MAXVALUE/MINVALUE (AlterSeqStmt) or INHERIT/FORCE (AlterTableStmt) are possible (state 1670).

#### tests [20]

**sql**: ALTER SEQUENCE IF EXISTS s NO CYCLE RESTART WITH 5 OWNED BY NONE

**expect**: accept

**reason**: AlterSeqStmt; NONE is a col_name keyword and valid as any_name.

#### tests [21]

**sql**: CREATE SEQUENCE s AS integer[]

**expect**: reject

**reason**: syntax error at or near "[" (position 29): SeqOptElem takes SimpleTypename, which has no array bounds.

#### tests [22]

**sql**: CREATE EXTENSION foo WITH

**expect**: accept

**reason**: opt_with followed by an empty create_extension_opt_list.

#### tests [23]

**sql**: CREATE EXTENSION foo FROM bar baz

**expect**: reject

**reason**:

ERROR 0A000 'CREATE EXTENSION ... FROM is no longer supported' at position 22 (FROM); raised before the syntax error at "baz".

#### tests [24]

**sql**: ALTER EXTENSION e ADD OPERATOR class.+ (int4, int4)

**expect**: accept

**reason**: CLASS followed by '.' is a schema name in any_operator, not OPERATOR CLASS.

#### tests [25]

**sql**: ALTER FOREIGN DATA WRAPPER w OPTIONS (SET 'x', ADD a 'b', DROP c, SET d 'e')

**expect**: accept

**reason**: SET directly followed by a string is an option named set; the other items are SET/ADD/DROP actions.

#### tests [26]

**sql**: ALTER FOREIGN DATA WRAPPER w OPTIONS (DROP a 'b')

**expect**: reject

**reason**: syntax error at or near "'b'" (position 46): DROP takes only an option name.

#### tests [27]

**sql**: CREATE TABLE t (a int) WITH OIDS

**expect**: reject

**reason**: syntax error at or near "OIDS" (position 29): OptWith WITH requires '(' reloptions; only WITHOUT OIDS remains.

#### tests [28]

**sql**: CREATE GLOBAL TEMP MATERIALIZED VIEW mv AS SELECT 1

**expect**: reject

**reason**:

WARNING 'GLOBAL is deprecated in temporary table creation' (position 8) is emitted first, then syntax error at or near "MATERIALIZED" (position 20): only UNLOGGED may precede MATERIALIZED.

#### tests [29]

**sql**: CREATE TABLE t (c int, EXCLUDE (c WITH time.=))

**expect**: reject

**reason**:

syntax error at or near "WITH" (position 35): the filter turns WITH before TIME into WITH_LA, which ExclusionConstraintElem does not accept.

#### tests [30]

**sql**: CREATE TABLE t (a int, UNIQUE (without overlaps))

**expect**: reject

**reason**:

syntax error at or near "overlaps" (position 40): the first list element is always a columnElem (named without); OVERLAPS cannot follow a column.


### notes (16)

- Token classes on filtered kinds: ColIdTok = IDENT | unreserved_keyword | col_name_keyword; ColLabelTok = IDENT | any keyword. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA belong to no category. WITH/WITHOUT-introduced clauses here (OptWith, opt_with_data, ExclusionConstraintElem, opt_without_overlaps) accept only the plain tokens; only opt_with (CREATE EXTENSION, START/RESTART) also accepts WITH_LA.
- Action-error timing: all four checks reduce in consistent LALR states, so Bison raises them before reading the next token. The RD parser must emit them as soon as the construct's last token is consumed, before peeking or lexing further; a later syntax or lexer error must not win. Exception inherited from parser.c: if that last token is NOT/NULLS/WITH/WITHOUT/FORMAT/UIDENT/USCONST, the filter has already lexed the next token, so a lexer error there comes first.
- The grammar accepts duplicate or conflicting items in SeqOptList, create_extension_opt_list, alter_extension_opt_list, fdw_options and generic option lists, in any order. 'conflicting or redundant options' errors come from later stages; the parser must not raise them.
- CreateAsStmt is not a schema_stmt (1637) but CreateSeqStmt is. Inside CREATE SCHEMA, 'CREATE TABLE t (a, b)' fails at ','. A schema CreateSeqStmt's option list can be followed by the next element: CREATE and GRANT are in the lookahead of SeqOptElem: RESTART (state 1673).
- parsePartitionStrategy compares the ColId value case-insensitively. Unquoted list/RANGE/Hash and quoted "LIST"/"Range" are accepted. The message shows the value: unquoted identifiers downcased, quoted ones verbatim, keywords in lowercase. Example: PARTITION BY int (a) gives 'unrecognized partitioning strategy "int"'.
- Without HANDLER, CREATE [OR REPLACE] [TRUSTED] [PROCEDURAL] LANGUAGE name builds a CreateExtensionStmt (OR REPLACE becomes if_not_exists; TRUSTED is ignored). The CST should still be a single CreateLanguageStatementSyntax with an optional handler part.
- Fixed clause orders (an out-of-order clause is a syntax error at its first token):
  - CreateStmt tail: INHERITS, PARTITION BY, USING, WITH(...)/WITHOUT OIDS, ON COMMIT, TABLESPACE.
  - CTAS target: (cols), USING, WITH/WITHOUT OIDS, ON COMMIT, TABLESPACE, AS.
  - Matview target: (cols), USING, WITH(...), TABLESPACE, AS.
  - CREATE LANGUAGE: HANDLER, INLINE, VALIDATOR.
  - CREATE TABLESPACE: OWNER, LOCATION, WITH.
  - UNIQUE/PK: (cols [WITHOUT OVERLAPS]), INCLUDE, WITH, USING INDEX TABLESPACE, attributes. EXCLUDE adds WHERE (...) before the attributes.
- Cross-chunk errors reachable from this chunk:
  - qualified_name (17607) accepts '[..]' and '.*' indirection. check_qualified_name then gives 'syntax error' at the token after the name; makeRangeVarFromQualifiedName gives 42601 'improper qualified name (too many dotted names): a.b.c.d' at the name start.
  - func_name (17639) check_func_name gives 'syntax error' at the token after a subscripted or starred name, even when that token is '('.
  - RoleSpec (17800) raises 42939 'role name "none" is reserved' at the role token immediately, also for quoted "none" (e.g. CREATE TABLESPACE t OWNER none LOCATION '/x').
- Element heads (part_elem, stats_param, index_elem) are not a_expr positions. 'operator(a)' and 'left(a)' are function calls there; 'a::text', 'f(a)[1]', 'f(a) OVER ()' and 'a COLLATE x' (in stats) are syntax errors at '::', '[', 'OVER' and 'COLLATE'. Only inside the element's own parentheses do full a_expr rules apply.
- CTAS details: the target column list holds names only and must be non-empty. ON COMMIT is accepted syntactically for non-temp tables. The AS body may start with SELECT, VALUES, TABLE, WITH, WITH_LA (a CTE named time/ordinality), '(' or EXECUTE (ExecuteStmt form, 12397, which reuses create_as_target and opt_with_data).
- Bare forms the grammar accepts: CREATE EXTENSION x WITH; ALTER EXTENSION x UPDATE; ALTER EXTENSION x UPDATE TO '1' TO '2'; CREATE FOREIGN DATA WRAPPER w; CREATE STATISTICS ON a FROM t; CREATE STATISTICS (kinds) ON ...; CREATE SEQUENCE s RESTART 5 RESTART.
- SignedIconst-only positions (ALTER STATISTICS ... SET STATISTICS) reject FCONST. That includes integers that overflow int32, which the lexer returns as FCONST. NumericOnly accepts both.
- CST ownership:
  - PeriodColumnSyntax owns its leading ','.
  - key_actions keeps source order; the semantic update/delete slots do not depend on order.
  - NumericOnly's sign is part of the literal node, not a unary expression.
  - handler_name and any_name are dotted names whose later parts are ColLabels.
  - Generic option names are single ColLabel tokens (any keyword, including reserved ones).
  - OptNoLog, opt_trusted, opt_procedural and opt_by are optional tokens.
- Callers outside the chunk:
  - CreateStmt (3692): OptInherit .. OptTableSpace.
  - ColConstraintElem (4025): opt_no_inherit, opt_column_list, key_match, key_actions, OptConsTableSpace, OptParenthesizedSeqOptList.
  - ConstraintElem (4282): columnList, opt_without_overlaps, opt_c_include, OptConsTableSpace, ExistingIndex, ExclusionConstraintList, OptWhereClause, optionalPeriodName, opt_column_and_period_list.
  - alter_identity_column_option (3180): SET SeqOptElem.
  - CreateAmStmt (6073): handler_name.
  - columnDef and foreign server/table/user-mapping/import statements: create_generic_options.
  - alter_table_cmd and ALTER SERVER/USER MAPPING: alter_generic_options.
  - privilege_target: NumericOnly_list.
  - COPY, privilege, ViewStmt and publications: opt_column_list / OptWhereClause.
- Verification: all syntax-level outcomes in decisionPoints and tests were checked by simulating Bison's REL_19 LALR tables (bison 3.8.2, --report=states,lookaheads on the git-show gram.y) over hand-tokenized inputs. Cited state numbers refer to that report. Action-error outcomes follow from the consistent-state analysis.
- Error token text: 'at or near' prints the offending token's source text. Quoted identifiers and strings keep their quotes, keywords appear as typed, and *_LA tokens show the original word. At end of input the message is 'syntax error at end of input', with the cursor at the end of the string.
