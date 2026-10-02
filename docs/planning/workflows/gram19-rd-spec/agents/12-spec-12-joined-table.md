# gram19-rd-spec / spec 12: joined_table…

> Verbatim rendering of agent `a16615a4655b6ee5b` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`12-spec-12-joined-table.json`](12-spec-12-joined-table.json). Review fixes from later agents are NOT applied here.

### nonterminals (59)

#### nonterminals [1]

**name**: joined_table

**line**: 13989

**role**: other

**summary**:

Join expression: '(' joined_table ')', CROSS JOIN, [join_type] JOIN ... ON/USING, NATURAL [join_type] JOIN; left-recursive over table_ref.

**proposedSyntax**:

JoinedTableSyntax : TableReferenceSyntax (closed: ParenthesizedJoinedTableSyntax, CrossJoinSyntax, QualifiedJoinSyntax, NaturalJoinSyntax)

**first**:

'(' | FIRST(table_ref): '(' LATERAL_P ONLY ROWS XMLTABLE JSON_TABLE ColId type_function_name func_expr_common_subexpr-keywords JSON_OBJECTAGG JSON_ARRAYAGG

#### nonterminals [2]

**name**: alias_clause

**line**: 14080

**role**: clause

**summary**: Table alias [AS] ColId with optional '(' name_list ')' column aliases.

**proposedSyntax**: AliasClauseSyntax (AsKeyword?, Name, ColumnAliases: '(' SeparatedSyntaxList<NameSyntax> ')' ?)

**first**: AS | ColId (IDENT, unreserved, col_name)

#### nonterminals [3]

**name**: opt_alias_clause

**line**: 14105

**role**: option

**summary**: Optional alias_clause.

**proposedSyntax**: inline: AliasClauseSyntax? in parent table reference

**first**: AS | ColId | empty

#### nonterminals [4]

**name**: opt_alias_clause_for_join_using

**line**: 14115

**role**: option

**summary**: Optional AS ColId naming a JOIN ... USING; bare ColId and column list are not allowed.

**proposedSyntax**: inline in JoinUsingClauseSyntax (AsKeyword?, AliasName?)

**first**: AS | empty

#### nonterminals [5]

**name**: func_alias_clause

**line**: 14129

**role**: option

**summary**: Function-table alias: alias_clause, or column-definition list AS (..), AS name (..), name (..), or empty.

**proposedSyntax**:

AliasClauseSyntax | FunctionColumnDefinitionAliasSyntax (AsKeyword?, Name?, '(' SeparatedSyntaxList<TableFunctionElementSyntax> ')')

**first**: AS | ColId | empty

#### nonterminals [6]

**name**: join_type

**line**: 14158

**role**: other

**summary**: FULL/LEFT/RIGHT [OUTER] or INNER.

**proposedSyntax**: JoinTypeSyntax (KindKeyword, OuterKeyword?)

**first**: FULL LEFT RIGHT INNER_P

#### nonterminals [7]

**name**: opt_outer

**line**: 14165

**role**: option

**summary**: Noise word OUTER after FULL/LEFT/RIGHT.

**proposedSyntax**: token (OuterKeyword? inside JoinTypeSyntax)

**first**: OUTER_P | empty

#### nonterminals [8]

**name**: join_qual

**line**: 14181

**role**: clause

**summary**: USING '(' name_list ')' [AS alias] or ON a_expr.

**proposedSyntax**: JoinQualificationSyntax (closed: JoinOnClauseSyntax, JoinUsingClauseSyntax)

**first**: USING ON

#### nonterminals [9]

**name**: relation_expr

**line**: 14192

**role**: name

**summary**: Relation reference: qualified_name (implicit inheritance) or extended_relation_expr.

**proposedSyntax**: RelationExpressionSyntax (OnlyKeyword?, OpenParen?, QualifiedNameSyntax, CloseParen?, StarToken?)

**first**: ONLY | ColId

#### nonterminals [10]

**name**: extended_relation_expr

**line**: 14206

**role**: name

**summary**: name '*', ONLY name, ONLY '(' name ')'; also used directly by PublicationObjSpec.

**proposedSyntax**: inline in RelationExpressionSyntax

**first**: ONLY | ColId

#### nonterminals [11]

**name**: relation_expr_list

**line**: 14231

**role**: list

**summary**: Comma list of relation_expr (TRUNCATE, LOCK, IMPORT FOREIGN SCHEMA LIMIT TO/EXCEPT, ...).

**proposedSyntax**: SeparatedSyntaxList<RelationExpressionSyntax>

**first**: ONLY | ColId

#### nonterminals [12]

**name**: relation_expr_opt_alias

**line**: 14246

**role**: other

**summary**: UPDATE/DELETE/MERGE target: relation_expr [[AS] ColId]; bare alias can never be SET (%prec UMINUS).

**proposedSyntax**: AliasedRelationSyntax (RelationExpressionSyntax, AsKeyword?, AliasName?)

**first**: ONLY | ColId

#### nonterminals [13]

**name**: tablesample_clause

**line**: 14271

**role**: clause

**summary**: TABLESAMPLE func_name '(' expr_list ')' [REPEATABLE '(' a_expr ')'] after relation_expr [alias].

**proposedSyntax**:

TableSampleClauseSyntax (TablesampleKeyword, Method QualifiedNameSyntax, '(' SeparatedSyntaxList<ExpressionSyntax> ')', RepeatableClauseSyntax?)

**first**: TABLESAMPLE

#### nonterminals [14]

**name**: opt_repeatable_clause

**line**: 14285

**role**: option

**summary**: Optional REPEATABLE '(' a_expr ')' seed.

**proposedSyntax**: RepeatableClauseSyntax? (RepeatableKeyword, '(' ExpressionSyntax ')')

**first**: REPEATABLE | empty

#### nonterminals [15]

**name**: func_table

**line**: 14302

**role**: other

**summary**: FROM function: func_expr_windowless or ROWS FROM '(' rowsfrom_list ')', either with optional WITH ORDINALITY.

**proposedSyntax**: FunctionTableSyntax (closed: FunctionCallTableSyntax, RowsFromTableSyntax) + WithOrdinalitySyntax?

**first**:

ROWS | func_name starts (type_function_name, ColId+indirection) | func_expr_common_subexpr keywords | JSON_OBJECTAGG JSON_ARRAYAGG

#### nonterminals [16]

**name**: rowsfrom_item

**line**: 14326

**role**: other

**summary**: One function inside ROWS FROM with optional AS (column definitions).

**proposedSyntax**: RowsFromItemSyntax (Function ExpressionSyntax, ColumnDefinitionListClauseSyntax?)

**first**: FIRST(func_expr_windowless)

#### nonterminals [17]

**name**: rowsfrom_list

**line**: 14330

**role**: list

**summary**: Comma list (>=1) of rowsfrom_item.

**proposedSyntax**: SeparatedSyntaxList<RowsFromItemSyntax>

**first**: FIRST(func_expr_windowless)

#### nonterminals [18]

**name**: opt_col_def_list

**line**: 14335

**role**: option

**summary**: AS '(' TableFuncElementList ')' with no alias name.

**proposedSyntax**: ColumnDefinitionListClauseSyntax? (AsKeyword, '(' SeparatedSyntaxList<TableFunctionElementSyntax> ')')

**first**: AS | empty

#### nonterminals [19]

**name**: opt_ordinality

**line**: 14339

**role**: option

**summary**: WITH ORDINALITY; WITH arrives as WITH_LA from the lookahead filter.

**proposedSyntax**: WithOrdinalitySyntax? (WithToken[kind WITH_LA], OrdinalityKeyword)

**first**: WITH_LA | empty

#### nonterminals [20]

**name**: where_clause

**line**: 14344

**role**: clause

**summary**: Optional WHERE a_expr.

**proposedSyntax**: WhereClauseSyntax? (WhereKeyword, ExpressionSyntax)

**first**: WHERE | empty

#### nonterminals [21]

**name**: where_or_current_clause

**line**: 14350

**role**: clause

**summary**: UPDATE/DELETE WHERE: a_expr, CURRENT OF cursor_name, or empty.

**proposedSyntax**: WhereClauseSyntax | WhereCurrentOfClauseSyntax (WHERE, CURRENT, OF, CursorName); optional

**first**: WHERE | empty

#### nonterminals [22]

**name**: OptTableFuncElementList

**line**: 14365

**role**: list

**summary**: Possibly empty TableFuncElementList (CREATE TYPE x AS ()).

**proposedSyntax**: SeparatedSyntaxList<TableFunctionElementSyntax> (may be empty)

**first**: ColId | empty

#### nonterminals [23]

**name**: TableFuncElementList

**line**: 14370

**role**: list

**summary**: Comma list (>=1) of TableFuncElement.

**proposedSyntax**: SeparatedSyntaxList<TableFunctionElementSyntax>

**first**: ColId

#### nonterminals [24]

**name**: TableFuncElement

**line**: 14381

**role**: other

**summary**: Column definition ColId Typename [COLLATE any_name].

**proposedSyntax**: TableFunctionElementSyntax (Name, TypeNameSyntax, CollateClauseSyntax?)

**first**: ColId

#### nonterminals [25]

**name**: xmltable

**line**: 14405

**role**: other

**summary**: XMLTABLE '(' [XMLNAMESPACES '(' list ')' ','] c_expr xmlexists_argument COLUMNS xmltable_column_list ')'.

**proposedSyntax**:

XmlTableSyntax (XMLTABLE, '(', XmlNamespacesClauseSyntax?, Comma?, Row ExpressionSyntax, XmlPassingSyntax, COLUMNS, SeparatedSyntaxList<XmlTableColumnSyntax>, ')')

**first**: XMLTABLE

#### nonterminals [26]

**name**: xmltable_column_list

**line**: 14431

**role**: list

**summary**: Comma list (>=1) of XMLTABLE columns.

**proposedSyntax**: SeparatedSyntaxList<XmlTableColumnSyntax>

**first**: ColId

#### nonterminals [27]

**name**: xmltable_column_el

**line**: 14435

**role**: other

**summary**: ColId FOR ORDINALITY or ColId Typename [options]; options validated in action (duplicates, conflicts, unknown names).

**proposedSyntax**:

XmlTableColumnSyntax (closed: XmlTableOrdinalityColumnSyntax, XmlTableValueColumnSyntax(Name, TypeNameSyntax, SyntaxList<XmlTableColumnOptionSyntax>))

**first**: ColId

#### nonterminals [28]

**name**: xmltable_column_option_list

**line**: 14520

**role**: list

**summary**: Unseparated sequence (>=1) of column options.

**proposedSyntax**: SyntaxList<XmlTableColumnOptionSyntax>

**first**: IDENT DEFAULT NOT NULL_P PATH

#### nonterminals [29]

**name**: xmltable_column_option_el

**line**: 14527

**role**: option

**summary**: IDENT b_expr | DEFAULT b_expr | NOT NULL | NULL | PATH b_expr; IDENT __pg__is_not_null rejected.

**proposedSyntax**:

XmlTableColumnOptionSyntax (closed: XmlTableNamedOptionSyntax, XmlTableDefaultOptionSyntax, XmlTablePathOptionSyntax, XmlTableNullabilityOptionSyntax)

**first**: IDENT DEFAULT NOT NULL_P PATH

#### nonterminals [30]

**name**: xml_namespace_list

**line**: 14547

**role**: list

**summary**: Comma list (>=1) of namespace declarations.

**proposedSyntax**: SeparatedSyntaxList<XmlNamespaceSyntax>

**first**: DEFAULT | FIRST(b_expr)

#### nonterminals [31]

**name**: xml_namespace_el

**line**: 14554

**role**: other

**summary**: b_expr AS ColLabel or DEFAULT b_expr.

**proposedSyntax**: XmlNamespaceSyntax (DefaultKeyword?, Uri ExpressionSyntax, AsKeyword?, Prefix(ColLabel token)?)

**first**: DEFAULT | FIRST(b_expr)

#### nonterminals [32]

**name**: json_table

**line**: 14573

**role**: other

**summary**: JSON_TABLE '(' json_value_expr ',' path a_expr [AS name] [PASSING ...] COLUMNS '(' cols ')' [behavior ON ERROR] ')'.

**proposedSyntax**:

JsonTableSyntax (JSON_TABLE, '(', JsonValueExpressionSyntax, ',', Path ExpressionSyntax, JsonTablePathNameSyntax?, JsonPassingClauseSyntax?, COLUMNS, '(' SeparatedSyntaxList<JsonTableColumnSyntax> ')', JsonBehaviorClauseSyntax?, ')')

**first**: JSON_TABLE

#### nonterminals [33]

**name**: json_table_path_name_opt

**line**: 14601

**role**: option

**summary**: Optional AS name for a JSON path.

**proposedSyntax**: JsonTablePathNameSyntax? (AsKeyword, Name)

**first**: AS | empty

#### nonterminals [34]

**name**: json_table_column_definition_list

**line**: 14606

**role**: list

**summary**: Comma list (>=1) of JSON_TABLE column definitions.

**proposedSyntax**: SeparatedSyntaxList<JsonTableColumnSyntax>

**first**: ColId | NESTED

#### nonterminals [35]

**name**: json_table_column_definition

**line**: 14613

**role**: other

**summary**:

ColId FOR ORDINALITY; ColId Typename [FORMAT JSON] regular tail; ColId Typename EXISTS tail; NESTED [PATH] Sconst [AS name] COLUMNS (...).

**proposedSyntax**:

JsonTableColumnSyntax (closed: JsonTableOrdinalityColumnSyntax, JsonTableRegularColumnSyntax (JsonFormatClauseSyntax? covers FORMATTED), JsonTableExistsColumnSyntax, JsonTableNestedColumnSyntax)

**first**: ColId | NESTED

#### nonterminals [36]

**name**: path_opt

**line**: 14707

**role**: option

**summary**: Noise PATH before a NESTED path string.

**proposedSyntax**: token (PathKeyword? in JsonTableNestedColumnSyntax)

**first**: PATH | empty

#### nonterminals [37]

**name**: json_table_column_path_clause_opt

**line**: 14712

**role**: option

**summary**: Optional PATH Sconst of a column.

**proposedSyntax**: JsonTablePathClauseSyntax? (PathKeyword, StringLiteralToken)

**first**: PATH | empty

#### nonterminals [38]

**name**: Typename

**line**: 14729

**role**: type

**summary**: [SETOF] SimpleTypename with '[' [n] ']' bounds or ARRAY ['[' n ']'].

**proposedSyntax**: TypeNameSyntax (SetofKeyword?, SimpleTypeNameSyntax, SyntaxList<ArrayBoundSyntax> | ArrayKeywordSuffixSyntax?)

**first**: SETOF | FIRST(SimpleTypename)

#### nonterminals [39]

**name**: opt_array_bounds

**line**: 14765

**role**: option

**summary**: Zero or more '[' [ICONST] ']'.

**proposedSyntax**: SyntaxList<ArrayBoundSyntax> ('[' IntegerLiteral? ']')

**first**: '[' | empty

#### nonterminals [40]

**name**: SimpleTypename

**line**: 14774

**role**: type

**summary**: Generic, numeric, bit, character, datetime, interval (fields or precision) or JSON type.

**proposedSyntax**:

SimpleTypeNameSyntax (closed: GenericTypeNameSyntax, NumericTypeNameSyntax, BitTypeNameSyntax, CharacterTypeNameSyntax, DateTimeTypeNameSyntax, IntervalTypeNameSyntax, JsonTypeNameSyntax)

**first**:

IDENT unreserved(incl. DOUBLE_P) type_func_name | INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME INTERVAL JSON

#### nonterminals [41]

**name**: ConstTypename

**line**: 14805

**role**: type

**summary**: Type prefix of typed string literals in AexprConst: Numeric, ConstBit, ConstCharacter, ConstDatetime, JsonType.

**proposedSyntax**: no own node: SimpleTypeNameSyntax subset inside TypedStringLiteralSyntax

**first**:

INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME JSON

#### nonterminals [42]

**name**: GenericType

**line**: 14820

**role**: type

**summary**: type_function_name {'.' ColLabel} ['(' expr_list ')']; modifiers are arbitrary expressions syntactically.

**proposedSyntax**: GenericTypeNameSyntax (SeparatedSyntaxList<NameToken> by '.', TypeModifiersSyntax?)

**first**: IDENT | unreserved | type_func_name

#### nonterminals [43]

**name**: opt_type_modifiers

**line**: 14835

**role**: option

**summary**: Optional '(' expr_list ')' type modifiers.

**proposedSyntax**: TypeModifiersSyntax? ('(' SeparatedSyntaxList<ExpressionSyntax> ')')

**first**: '(' | empty

#### nonterminals [44]

**name**: Numeric

**line**: 14842

**role**: type

**summary**: INT, INTEGER, SMALLINT, BIGINT, REAL, FLOAT[(p)], DOUBLE PRECISION, DECIMAL/DEC/NUMERIC[(mods)], BOOLEAN.

**proposedSyntax**: NumericTypeNameSyntax (Keyword, PrecisionKeyword?, TypeLengthSyntax? | TypeModifiersSyntax?)

**first**: INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P

#### nonterminals [45]

**name**: opt_float

**line**: 14902

**role**: option

**summary**: FLOAT precision '(' ICONST ')' checked in action: 1..24 float4, 25..53 float8, else error.

**proposedSyntax**: TypeLengthSyntax? ('(' IntegerLiteral ')')

**first**: '(' | empty

#### nonterminals [46]

**name**: Bit

**line**: 14933

**role**: type

**summary**: BitWithLength | BitWithoutLength in type contexts (plain BIT means bit(1)).

**proposedSyntax**: BitTypeNameSyntax (BitKeyword, VaryingKeyword?, TypeModifiersSyntax?)

**first**: BIT

#### nonterminals [47]

**name**: ConstBit

**line**: 14945

**role**: type

**summary**: Bit for typed literals: BIT without length stays unconstrained.

**proposedSyntax**: BitTypeNameSyntax (same node; semantic difference only)

**first**: BIT

#### nonterminals [48]

**name**: BitWithLength

**line**: 14956

**role**: type

**summary**: BIT [VARYING] '(' expr_list ')'.

**proposedSyntax**: BitTypeNameSyntax with TypeModifiersSyntax

**first**: BIT

#### nonterminals [49]

**name**: BitWithoutLength

**line**: 14968

**role**: type

**summary**: BIT [VARYING] without length.

**proposedSyntax**: BitTypeNameSyntax without modifiers

**first**: BIT

#### nonterminals [50]

**name**: Character

**line**: 14990

**role**: type

**summary**: Character type with or without '(' ICONST ')' (plain CHAR means char(1)).

**proposedSyntax**: CharacterTypeNameSyntax (NationalKeyword?, Keyword, VaryingKeyword?, TypeLengthSyntax?)

**first**: CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

#### nonterminals [51]

**name**: ConstCharacter

**line**: 15000

**role**: type

**summary**: Character for typed literals: no length means unconstrained.

**proposedSyntax**: CharacterTypeNameSyntax (same node)

**first**: CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

#### nonterminals [52]

**name**: CharacterWithLength

**line**: 15017

**role**: type

**summary**: character '(' ICONST ')'.

**proposedSyntax**: CharacterTypeNameSyntax with TypeLengthSyntax

**first**: CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

#### nonterminals [53]

**name**: CharacterWithoutLength

**line**: 15025

**role**: type

**summary**: character without length.

**proposedSyntax**: CharacterTypeNameSyntax without length

**first**: CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

#### nonterminals [54]

**name**: character

**line**: 15035

**role**: type

**summary**: CHARACTER|CHAR [VARYING], VARCHAR, NATIONAL CHARACTER|CHAR [VARYING], NCHAR [VARYING].

**proposedSyntax**: inline in CharacterTypeNameSyntax (keyword tokens)

**first**: CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

#### nonterminals [55]

**name**: opt_varying

**line**: 15049

**role**: option

**summary**: Optional VARYING.

**proposedSyntax**: token (VaryingKeyword?)

**first**: VARYING | empty

#### nonterminals [56]

**name**: ConstDatetime

**line**: 15057

**role**: type

**summary**: TIMESTAMP|TIME ['(' ICONST ')'] [WITH|WITHOUT TIME ZONE].

**proposedSyntax**: DateTimeTypeNameSyntax (Keyword, TypeLengthSyntax?, TimeZoneSpecSyntax?)

**first**: TIMESTAMP TIME

#### nonterminals [57]

**name**: ConstInterval

**line**: 15094

**role**: type

**summary**: The INTERVAL keyword; fields or precision attached by SimpleTypename/AexprConst.

**proposedSyntax**: token (IntervalKeyword in IntervalTypeNameSyntax / interval literal)

**first**: INTERVAL

#### nonterminals [58]

**name**: opt_timezone

**line**: 15102

**role**: option

**summary**: WITH_LA TIME ZONE | WITHOUT_LA TIME ZONE | empty.

**proposedSyntax**: TimeZoneSpecSyntax? (WithOrWithoutToken, TimeKeyword, ZoneKeyword)

**first**: WITH_LA WITHOUT_LA | empty

#### nonterminals [59]

**name**: opt_interval

**line**: 15108

**role**: option

**summary**: Interval qualifier: single field, field TO field, SECOND ['(' ICONST ')'].

**proposedSyntax**: IntervalQualifierSyntax? (StartField, ToKeyword?, EndField?, SecondsPrecision TypeLengthSyntax?)

**first**: YEAR_P MONTH_P DAY_P HOUR_P MINUTE_P SECOND_P | empty


### decisionPoints (26)

#### decisionPoints [1]

**nonterminal**: joined_table / table_ref '(' forms

**line**: 13990

**problem**:

'(' at table_ref start may open select_with_parens or '(' joined_table ')' [alias_clause]; the join's first operand may itself be a subquery/nested paren, so Bison shifts '(' and decides later (states 3510, 4287, 4891).

**procedure**:

ParseParen(): eat '('. If cur=='(' -> inner=ParseParen(). Elif cur in {SELECT,TABLE,WITH,WITH_LA} or (cur==VALUES && next=='(') -> select_no_parens, expect ')' => S. Else (VALUES alone is a ColId relation) -> primary table_ref, join loop requiring >=1 join op, expect ')' => J. After inner S: ')' -> wrap S; UNION|INTERSECT|EXCEPT|ORDER|LIMIT|OFFSET|FETCH|FOR -> continue select_no_parens with S as first select_clause, expect ')' => S; otherwise S is a table_ref: opt_alias_clause, join loop requiring >=1, expect ')' => J. After inner J: ')' -> J (nested); else optional alias_clause (AS|ColId), join loop requiring >=1, expect ')' => J. At table_ref level: S -> opt_alias_clause; J -> alias_clause if AS|ColId else bare joined_table; then normal join loop. Every test uses the token Bison decides on, so errors coincide.

**lookahead**: 1 token per paren level (2 for VALUES '('); recursive, no backtracking

##### examples (3)

- ((SELECT 1) x JOIN t ON true)
- ((SELECT 1) UNION (SELECT 2)) s
- (values v JOIN t ON true)

#### decisionPoints [2]

**nonterminal**: joined_table join loop

**line**: 13994

**problem**:

After CROSS/NATURAL joins a following join keyword is a S/R conflict resolved as reduce (%left); qualified joins cannot reduce before join_qual, so following joins nest into their right operand.

**procedure**:

loop: CROSS -> expect JOIN, right=ParsePrimaryTableRef() (no join loop), left=Cross; NATURAL -> optional join_type, expect JOIN, right=Primary, left=Natural; JOIN|FULL|LEFT|RIGHT|INNER_P -> optional join_type, expect JOIN, right=ParseTableRef() (primary plus its own greedy join loop), then require ON a_expr | USING '(' name_list ')' [AS ColId], else error at cur; any other token ends the loop.

**lookahead**: 1

##### examples (3)

- a JOIN b JOIN c ON x ON y  => a JOIN (b JOIN c ON x) ON y
- a CROSS JOIN b JOIN c ON x => (a CROSS JOIN b) JOIN c ON x
- a JOIN b CROSS JOIN c ON x => a JOIN (b CROSS JOIN c) ON x

#### decisionPoints [3]

**nonterminal**: join_type / opt_outer

**line**: 14158

**problem**: join_type cannot be empty in the LALR grammar (comment at 13977); RD only needs an optional join_type before JOIN.

**procedure**:

FULL|LEFT|RIGHT -> eat, eat OUTER if present; INNER_P -> eat; then expect JOIN. NATURAL may be followed by join_type; CROSS may not. OUTER_P alone is type_func_name (not ColId alias) -> error at OUTER.

**lookahead**: 1

##### examples (3)

- a NATURAL LEFT OUTER JOIN b
- a OUTER JOIN b ON true -> error at OUTER
- a NATURAL CROSS JOIN b -> error at CROSS

#### decisionPoints [4]

**nonterminal**: join_qual / opt_alias_clause_for_join_using

**line**: 14115

**problem**: After USING (...) only AS ColId may name the join; a bare ColId must not be consumed.

**procedure**: after ')': if cur==AS -> eat, require ColId; else no alias (caller then fails at that token).

**lookahead**: 1

##### examples (3)

- a JOIN b USING (x) AS j
- a JOIN b USING (x) j -> error at j
- a JOIN b USING (x) AS j(c) -> error at (

#### decisionPoints [5]

**nonterminal**: alias_clause / opt_alias_clause

**line**: 14080

**problem**:

Optional alias whose name is a keyword-category token; must not swallow type_func_name/reserved keywords (LEFT, JOIN, TABLESAMPLE...) nor filtered *_LA tokens.

**procedure**:

alias present iff cur==AS or cur in ColId (IDENT|unreserved|col_name; WITH_LA/WITHOUT_LA/NULLS_LA/FORMAT_LA/NOT_LA are never ColId). After AS a ColId is mandatory. Then if cur=='(' -> name_list ')' (>=1 ColId).

**lookahead**: 1

##### examples (3)

- FROM t int (alias int)
- FROM t left JOIN u ON true
- FROM t AS left -> error at left

#### decisionPoints [6]

**nonterminal**: func_alias_clause

**line**: 14129

**problem**:

alias_clause (name list) and coldef-list alternatives share AS? ColId '('; Bison decides at the token after the first element name.

**procedure**:

if AS: eat; if cur=='(' -> '(' TableFuncElementList ')' (no alias name). Else if (after AS) or cur in ColId: take ColId; if cur=='(' peek t1=next, t2=next2: t1 in ColId && t2 in {',',')'} -> name_list; else TableFuncElementList (ColId Typename [COLLATE any_name] {, ...}). Without AS and cur not ColId -> empty.

**lookahead**: 3 ('(' ColId next)

##### examples (3)

- f() AS x(a, b)
- f() x(a int, b text)
- f() AS x(a, b int) -> error at int

#### decisionPoints [7]

**nonterminal**: relation_expr_opt_alias

**line**: 14246

**problem**:

UPDATE t set ...: SET can be alias or keyword; %prec UMINUS reduces on SET in LALR state 1514 shared with DELETE FROM and MERGE INTO.

**procedure**:

after relation_expr: AS -> AS ColId (SET allowed); elif cur in ColId && cur!=SET -> bare alias; else none. Same rule in UPDATE, DELETE and MERGE.

**lookahead**: 1

##### examples (3)

- UPDATE t set SET a = 1 -> error at a
- DELETE FROM t set -> error at set
- UPDATE t AS set SET a = 1

#### decisionPoints [8]

**nonterminal**: relation_expr / extended_relation_expr

**line**: 14206

**problem**: ONLY forms vs plain name; '*' allowed only after a non-ONLY qualified_name.

**procedure**:

if ONLY: eat; if cur=='(' -> '(' qualified_name ')' else qualified_name; never consume '*'. Else qualified_name (ColId [indirection], qualified_name action checks) then eat '*' if cur=='*'.

**lookahead**: 1

##### examples (3)

- ONLY (t)
- t *
- ONLY t * -> error at *

#### decisionPoints [9]

**nonterminal**: func_table

**line**: 14313

**problem**: ROWS is unreserved: ROWS FROM (...) vs function rows(...) vs relation rows.

**procedure**:

cur==ROWS && next==FROM -> ROWS FROM '(' rowsfrom_list ')' opt_ordinality; otherwise ROWS is an ordinary name (table_ref decides function vs relation on '(').

**lookahead**: 2

##### examples (3)

- ROWS FROM (f(), g() AS (a int))
- rows(1) WITH ORDINALITY
- FROM rows

#### decisionPoints [10]

**nonterminal**: opt_ordinality (+ func_alias_clause order)

**line**: 14339

**problem**: WITH ORDINALITY must precede the alias; WITH is WITH_LA only before ORDINALITY/TIME.

**procedure**:

after the function (or ROWS FROM ')'): if cur==WITH_LA -> expect ORDINALITY; then func_alias_clause. A WITH_LA after the alias is an error.

**lookahead**: 1

##### examples (2)

- f() WITH ORDINALITY AS t(a, n)
- f() AS t WITH ORDINALITY -> error at WITH

#### decisionPoints [11]

**nonterminal**: rowsfrom_item / opt_col_def_list

**line**: 14335

**problem**: Per-function coldef list allows only AS (...), no alias name.

**procedure**: after func_expr_windowless: if AS -> expect '(' TableFuncElementList ')'; ',' or ')' ends the item.

**lookahead**: 1

##### examples (2)

- ROWS FROM (f() AS (a int), g())
- ROWS FROM (f() AS x(a int)) -> error at x

#### decisionPoints [12]

**nonterminal**: where_or_current_clause

**line**: 14352

**problem**: CURRENT is unreserved and may be a column.

**procedure**:

after WHERE: cur==CURRENT_P && next==OF -> CURRENT OF ColId; else a_expr. where_clause (SELECT etc.) has no CURRENT OF form.

**lookahead**: 2

##### examples (3)

- DELETE FROM t WHERE CURRENT OF c
- DELETE FROM t WHERE current = 1
- SELECT * FROM t WHERE CURRENT OF c -> error at OF

#### decisionPoints [13]

**nonterminal**: tablesample_clause / opt_repeatable_clause

**line**: 14271

**problem**: TABLESAMPLE only after relation_expr opt_alias_clause; REPEATABLE optional.

**procedure**:

in table_ref after relation_expr [alias]: if TABLESAMPLE -> func_name '(' expr_list(>=1) ')' then if REPEATABLE -> '(' a_expr ')'. Not offered after functions, xmltable, json_table, subqueries (error at TABLESAMPLE) nor after it (alias after TABLESAMPLE is an error).

**lookahead**: 1

##### examples (3)

- t AS x TABLESAMPLE system (10) REPEATABLE (1)
- t TABLESAMPLE system (10) AS x -> error at AS
- f() TABLESAMPLE system (1) -> error at TABLESAMPLE

#### decisionPoints [14]

**nonterminal**: xmltable

**line**: 14417

**problem**: XMLNAMESPACES is col_name, so it may start the row c_expr as a column reference.

**procedure**:

after XMLTABLE '(': cur==XMLNAMESPACES && next=='(' -> namespace list ')' then expect ',' then c_expr; else c_expr. Row expr is c_expr: unparenthesised operators fail at the operator.

**lookahead**: 2

##### examples (3)

- XMLTABLE(XMLNAMESPACES('u' AS x), '/r' PASSING d COLUMNS a int)
- XMLTABLE(xmlnamespaces PASSING d COLUMNS a int)
- XMLTABLE('/a' || '/b' PASSING d COLUMNS a int) -> error at ||

#### decisionPoints [15]

**nonterminal**: xmltable_column_el / xmltable_column_option_list

**line**: 14435

**problem**: FOR ORDINALITY vs Typename; open-ended option list whose IDENT alternative accepts only the IDENT token kind.

**procedure**:

ColId; FOR -> FOR ORDINALITY. Else Typename (greedy), then while cur in {IDENT, DEFAULT, NOT, NULL_P, PATH}: IDENT b_expr (run __pg__is_not_null check right after b_expr) | DEFAULT b_expr | NOT NULL_P | NULL_P | PATH b_expr. When the loop stops (any other token, valid or not) run the column checks before diagnosing that token.

**lookahead**: 1

##### examples (3)

- a int PATH 'x' DEFAULT 1 NOT NULL
- a int version 1 -> error at version
- a FOR ORDINALITY PATH 'x' -> error at PATH

#### decisionPoints [16]

**nonterminal**: xml_namespace_el

**line**: 14554

**problem**: DEFAULT b_expr vs b_expr AS ColLabel.

**procedure**: cur==DEFAULT -> DEFAULT b_expr; else b_expr, expect AS, ColLabel (any keyword).

**lookahead**: 1

##### examples (2)

- XMLNAMESPACES('u' AS x, DEFAULT 'v')
- XMLNAMESPACES('u' x) -> error at x

#### decisionPoints [17]

**nonterminal**: json_table_column_definition (NESTED)

**line**: 14681

**problem**: NESTED is unreserved: column named nested vs NESTED [PATH] Sconst; S/R vs PATH resolved as shift (NESTED < PATH).

**procedure**:

cur==NESTED && next in {PATH, SCONST} -> nested column: [PATH] Sconst [AS name] COLUMNS '(' list ')'; else NESTED is the ColId of an ordinality/regular/exists column.

**lookahead**: 2

##### examples (3)

- NESTED PATH '$.a' AS n COLUMNS (b int)
- nested int, nested nested (columns named nested)
- nested path) -> error at )

#### decisionPoints [18]

**nonterminal**: json_table_column_definition (ColId forms)

**line**: 14613

**problem**: FOR ORDINALITY vs Typename; then formatted / exists / regular variants with fixed-order optional tails.

**procedure**:

ColId; FOR -> FOR ORDINALITY. Else Typename; then FORMAT_LA -> json_format_clause + regular tail; EXISTS -> [PATH Sconst] [json_behavior ON ERROR]; else regular tail: [PATH Sconst] [WITH|WITHOUT wrapper] [KEEP|OMIT QUOTES [ON SCALAR STRING]] [behavior ON EMPTY [behavior ON ERROR] | behavior ON ERROR]. Behaviors start with DEFAULT ERROR_P NULL_P TRUE_P FALSE_P UNKNOWN EMPTY_P.

**lookahead**: 1

##### examples (3)

- a int PATH '$' WITH WRAPPER KEEP QUOTES NULL ON EMPTY
- a bool EXISTS NULL ON EMPTY -> error at EMPTY
- a int WITH WRAPPER PATH '$' -> error at PATH

#### decisionPoints [19]

**nonterminal**: json_table

**line**: 14573

**problem**: Optional AS name, PASSING, and trailing ON ERROR clause.

**procedure**:

JSON_TABLE '(' a_expr [FORMAT_LA JSON [ENCODING name]] ',' a_expr; AS -> name; PASSING -> json_arguments; expect COLUMNS '(' list ')'; if cur in behavior starts -> json_behavior ON ERROR_P (ON EMPTY not allowed); expect ')'; then immediately (no peek) run the path-constant check.

**lookahead**: 1

##### examples (2)

- JSON_TABLE(j, '$' AS p PASSING 1 AS x COLUMNS (a int) ERROR ON ERROR)
- ... COLUMNS (a int) NULL ON EMPTY) -> error at EMPTY

#### decisionPoints [20]

**nonterminal**: Typename / opt_array_bounds

**line**: 14729

**problem**: Array suffix variants after SimpleTypename.

**procedure**:

[SETOF] SimpleTypename; if cur==ARRAY -> eat; if cur=='[' -> '[' ICONST ']' exactly once (ICONST mandatory). Else while cur=='[' -> '[' [ICONST] ']'. '[' never follows a complete Typename in any context.

**lookahead**: 1

##### examples (3)

- int[][3]
- int ARRAY[3]
- '{}'::int ARRAY[3][4] -> error at second [

#### decisionPoints [21]

**nonterminal**: Numeric / GenericType (DOUBLE)

**line**: 14872

**problem**: DOUBLE_P is unreserved (type_function_name) and also starts DOUBLE PRECISION.

**procedure**: cur==DOUBLE_P && next==PRECISION -> Numeric; else GenericType with name double (then '.'/'(' as usual).

**lookahead**: 2

##### examples (3)

- x::double precision
- x::double
- XMLTABLE ... COLUMNS a double PATH 'x'

#### decisionPoints [22]

**nonterminal**: SimpleTypename dispatch

**line**: 14774

**problem**: type_function_name vs keyword-introduced types (those keywords are col_name, never type_function_name).

**procedure**:

INT_P|INTEGER|SMALLINT|BIGINT|REAL|BOOLEAN_P -> Numeric (no modifiers); FLOAT_P -> ['(' ICONST ')']; DECIMAL_P|DEC|NUMERIC -> ['(' expr_list ')']; DOUBLE_P -> see DOUBLE; BIT -> [VARYING] ['(' expr_list ')']; CHARACTER|CHAR_P|NCHAR -> [VARYING] ['(' ICONST ')']; VARCHAR -> ['(' ICONST ')']; NATIONAL -> CHARACTER|CHAR_P [VARYING] ['(' ICONST ')']; TIMESTAMP|TIME -> datetime; INTERVAL -> interval; JSON -> JsonType; other type_function_name -> GenericType {'.' ColLabel} ['(' expr_list ')']; else error at cur.

**lookahead**: 1

##### examples (3)

- x::int(4) -> error at (
- x::bit(n)
- x::char(1+1) -> error at +

#### decisionPoints [23]

**nonterminal**: SimpleTypename (ConstInterval) / opt_interval

**line**: 14780

**problem**: INTERVAL '(' p ')' vs field qualifier; TO-sequences.

**procedure**:

INTERVAL; if cur=='(' -> '(' ICONST ')' and stop (no fields). Else optional: YEAR [TO MONTH] | MONTH | DAY [TO HOUR|MINUTE|SECOND['(' ICONST ')']] | HOUR [TO MINUTE|SECOND['(' ICONST ')']] | MINUTE [TO SECOND['(' ICONST ')']] | SECOND ['(' ICONST ')']; TO after a field is always consumed and must be followed by an allowed field.

**lookahead**: 1

##### examples (3)

- interval day to second(3)
- interval(3) second -> error at second
- interval year to day -> error at day

#### decisionPoints [24]

**nonterminal**: ConstDatetime / opt_timezone

**line**: 15057

**problem**: Optional precision and time-zone spec; relies on WITH_LA/WITHOUT_LA.

**procedure**:

TIME|TIMESTAMP; if '(' -> '(' ICONST ')'; if WITH_LA|WITHOUT_LA -> expect TIME ZONE. Plain WITH/WITHOUT never belong to the type (e.g. JSON wrapper clause).

**lookahead**: 1

##### examples (3)

- timestamp(3) with time zone[]
- a time WITH WRAPPER (json_table column)
- x::time with zone -> error at with

#### decisionPoints [25]

**nonterminal**: character / opt_varying / Bit

**line**: 15035

**problem**: Optional VARYING and length after character/bit keywords.

**procedure**:

VARYING (unreserved, not a bare label) is always consumed after CHARACTER, CHAR_P, NCHAR, NATIONAL CHARACTER|CHAR_P and BIT; VARCHAR takes none; then optional '(' length per dispatch.

**lookahead**: 1

##### examples (3)

- character varying(10)
- national char varying(3)
- x::varchar varying -> error at varying

#### decisionPoints [26]

**nonterminal**: ConstTypename (called from AexprConst)

**line**: 14805

**problem**: ConstTypename keywords are col_name keywords that may also be column refs; JSON also starts JSON(...).

**procedure**:

Take the typed-literal path only if: INT_P|INTEGER|SMALLINT|BIGINT|REAL|BOOLEAN_P + SCONST; FLOAT_P|NUMERIC|DECIMAL_P|DEC + ('(' or SCONST); BIT|CHARACTER|CHAR_P|NCHAR + (VARYING|'('|SCONST); VARCHAR + ('('|SCONST); NATIONAL + (CHARACTER|CHAR_P); TIME|TIMESTAMP + ('('|WITH_LA|WITHOUT_LA|SCONST); JSON + SCONST ('(' = JSON() constructor); INTERVAL + ('('|SCONST); DOUBLE_P + PRECISION. Otherwise column/function name.

**lookahead**: 2

##### examples (3)

- SELECT float(0) '1' -> precision error
- SELECT char varying(3) 'x'
- SELECT time FROM t


### precedenceUses (4)

#### precedenceUses [1]

**line**: 14246

**rule**: relation_expr_opt_alias: relation_expr %prec UMINUS

**prec**: UMINUS (%right, line 899) > token SET (%nonassoc IDENT level, line 891)

**effect**:

S/R on SET resolved as reduce in LALR state 1514, whose lookaheads {$end, RETURNING, SET, USING, WHERE, ')', ';'} merge UPDATE, DELETE FROM and MERGE INTO targets: a bare alias is never SET in any of them; AS set is fine.

#### precedenceUses [2]

**line**: 13994

**rule**: joined_table: table_ref CROSS JOIN table_ref

**prec**: rule prec = JOIN (last terminal); %left JOIN CROSS LEFT FULL RIGHT INNER_P NATURAL (line 912)

**effect**:

After the right operand, lookahead CROSS/JOIN/NATURAL/LEFT/RIGHT/FULL/INNER_P -> reduce (left-assoc, state 5361): CROSS JOIN's right operand is a single table_ref.

#### precedenceUses [3]

**line**: 14051

**rule**: joined_table: table_ref NATURAL join_type JOIN table_ref | table_ref NATURAL JOIN table_ref (14064)

**prec**: rule prec = JOIN; same %left level (line 912)

**effect**:

Same reduce on following join keywords (states 5659, 5365): NATURAL joins are left-associative. Qualified joins (14008, 14029) never conflict because join_qual is mandatory, so following joins nest into their right operand.

#### precedenceUses [4]

**line**: 14681

**rule**: json_table_column_definition: NESTED path_opt Sconst ... (also 14693) vs unreserved_keyword: NESTED

**prec**: %nonassoc UNBOUNDED NESTED (line 889) < %nonassoc IDENT ... PATH (line 891)

**effect**:

In state 6441, lookahead PATH after NESTED is shifted (path_opt) instead of reducing NESTED to ColId: NESTED PATH always begins a nested column, so a column named nested of type path is impossible.


### actionChecks (8)

#### actionChecks [1]

**line**: 14471

**nonterminal**: xmltable_column_el

**message**: only one DEFAULT value is allowed

**sqlstate**: 42601

**position**: defel->location = first token of the 2nd option named default (DEFAULT keyword or IDENT "default")

**condition**:

Second option with defname 'default' (DEFAULT b_expr, or quoted IDENT "default" b_expr). Checked in list order when ColId Typename option_list is reduced, i.e. after reading the token following the option list (default reduction, even if that token is invalid); per column, before later columns are parsed.

#### actionChecks [2]

**line**: 14480

**nonterminal**: xmltable_column_el

**message**: only one PATH value per column is allowed

**sqlstate**: 42601

**position**: defel->location = first token of the 2nd path option (PATH keyword or IDENT "path")

**condition**: Second option with defname 'path'; same timing/order as above.

#### actionChecks [3]

**line**: 14489

**nonterminal**: xmltable_column_el

**message**: conflicting or redundant NULL / NOT NULL declarations for column "%s" (%s = column name as scanned)

**sqlstate**: 42601

**position**: defel->location = NOT or NULL token of the 2nd nullability option

**condition**: Second NULL / NOT NULL option (any combination); same timing/order.

#### actionChecks [4]

**line**: 14498

**nonterminal**: xmltable_column_el

**message**: unrecognized column option "%s" (%s = IDENT text, downcased unless quoted)

**sqlstate**: 42601

**position**: defel->location = the IDENT token

**condition**:

IDENT option whose name is not default/path/__pg__is_not_null; first offending option in list order wins; raised only at column reduction.

#### actionChecks [5]

**line**: 14531

**nonterminal**: xmltable_column_option_el

**message**: option name "%s" cannot be used in XMLTABLE (%s = __pg__is_not_null)

**sqlstate**: 42601

**position**: @1 = the IDENT token

**condition**:

IDENT text exactly '__pg__is_not_null'; raised when IDENT b_expr is reduced (one token after b_expr is read), i.e. before later options and before the column-level checks.

#### actionChecks [6]

**line**: 14587

**nonterminal**: json_table

**message**: only string constants are supported in JSON_TABLE path specification

**sqlstate**: 0A000

**position**: @5 = first token of the path a_expr ('(' if parenthesised)

**condition**:

Path a_expr is not an A_Const holding a String (numbers, NULL, B''/X'', N'' cast, typed literals, casts, operators, params, column refs). Parenthesised string passes. Raised right after JSON_TABLE's closing ')' in a consistent state, before any lookahead is read, so it beats later syntax errors.

#### actionChecks [7]

**line**: 14909

**nonterminal**: opt_float

**message**: precision for type float must be at least 1 bit

**sqlstate**: 22023

**position**: @2 = the ICONST

**condition**:

FLOAT '(' ICONST ')' with value < 1 (i.e. 0). Raised immediately after ')' (consistent state, no lookahead) in any Typename/ConstTypename context.

#### actionChecks [8]

**line**: 14918

**nonterminal**: opt_float

**message**: precision for type float must be less than 54 bits

**sqlstate**: 22023

**position**: @2 = the ICONST

**condition**: ICONST > 53; same timing. Values >= 2^31 are FCONST and give a plain syntax error instead.


### notices (0)


### crossRefs (29)

- table_ref (13881, uses joined_table/alias forms; '(' joined_table ')' alias_clause at 13949)
- select_with_parens (13092, via table_ref '(' decision)
- ColId (17930)
- name (17625)
- name_list (17618)
- ColLabel (17953)
- type_function_name (17937)
- attrs (7210)
- qualified_name (17607; makeRangeVarFromQualifiedName/check_qualified_name)
- func_name (17639; check_func_name)
- cursor_name (13027)
- a_expr (15215)
- b_expr (15726)
- c_expr (15791)
- expr_list (16992)
- func_expr_windowless (16074)
- opt_collate_clause (3086)
- xmlexists_argument (16605)
- json_value_expr (17356)
- json_passing_clause_opt (17285)
- json_on_error_clause_opt (17349)
- json_format_clause (17365)
- json_wrapper_behavior (17307)
- json_quotes_clause_opt (17401)
- json_behavior_clause_opt (17338)
- Sconst (17751)
- Iconst (17750)
- JsonType (15179)
- interval_second (15167)

### tests (30)

#### tests [1]

**sql**: SELECT * FROM a JOIN b JOIN c ON true ON true

**expect**: accept

**reason**:

Qualified join cannot reduce before join_qual, so the second JOIN nests into the right operand: a JOIN (b JOIN c ON true) ON true.

#### tests [2]

**sql**: SELECT * FROM a CROSS JOIN b ON true

**expect**: reject

**reason**: CROSS JOIN has no qualification: syntax error at or near "ON" (42601), position 30.

#### tests [3]

**sql**: SELECT * FROM a JOIN b USING (x) j

**expect**: reject

**reason**: USING alias only as AS ColId: syntax error at or near "j", position 34.

#### tests [4]

**sql**: SELECT * FROM (a JOIN b USING (x)) AS j(y)

**expect**: accept

**reason**: table_ref: '(' joined_table ')' alias_clause with column alias list.

#### tests [5]

**sql**: SELECT * FROM (t)

**expect**: reject

**reason**: A parenthesised FROM item must be a subquery or contain a join: syntax error at or near ")", position 17.

#### tests [6]

**sql**: SELECT * FROM ((SELECT 1) x JOIN t ON true)

**expect**: accept

**reason**: Inner select_with_parens followed by alias becomes the left table_ref of a parenthesised join.

#### tests [7]

**sql**: SELECT * FROM ((SELECT 1) x)

**expect**: reject

**reason**: Aliased subquery inside parens must be followed by a join: syntax error at or near ")", position 28.

#### tests [8]

**sql**: SELECT * FROM ((SELECT 1) UNION (SELECT 2)) s

**expect**: accept

**reason**: Inner select_with_parens followed by UNION continues select_no_parens; outer paren is select_with_parens with alias s.

#### tests [9]

**sql**: SELECT * FROM (values v JOIN t ON true)

**expect**: accept

**reason**: VALUES not followed by '(' is a col_name ColId relation, so the paren is a joined_table.

#### tests [10]

**sql**: DELETE FROM t set

**expect**: reject

**reason**: %prec UMINUS reduce on SET in the LALR state shared with UPDATE: syntax error at or near "set", position 15.

#### tests [11]

**sql**: SELECT * FROM ONLY t *

**expect**: reject

**reason**: '*' only after a non-ONLY qualified_name: syntax error at or near "*", position 22.

#### tests [12]

**sql**: SELECT * FROM f() AS x(a, b int)

**expect**: reject

**reason**: ',' after the first name selects name_list: syntax error at or near "int", position 29.

#### tests [13]

**sql**: SELECT * FROM f() AS (format json)

**expect**: reject

**reason**: Filter makes FORMAT before JSON into FORMAT_LA, which is not a ColId: syntax error at or near "format", position 23.

#### tests [14]

**sql**: SELECT * FROM ROWS FROM (f() AS x(a int))

**expect**: reject

**reason**: opt_col_def_list is only AS '(' ... ')': syntax error at or near "x", position 33.

#### tests [15]

**sql**: SELECT * FROM t WHERE CURRENT OF c

**expect**: reject

**reason**: where_clause has no CURRENT OF; current parses as a column: syntax error at or near "OF", position 31.

#### tests [16]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int version 1)

**expect**: reject

**reason**: XMLTABLE option names must be IDENT tokens, VERSION is a keyword: syntax error at or near "version", position 53.

#### tests [17]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int "default" 1 DEFAULT 2)

**expect**: reject

**reason**: Quoted IDENT "default" counts as DEFAULT: 42601 only one DEFAULT value is allowed, position 65.

#### tests [18]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b', b garbage garbage)

**expect**: reject

**reason**:

Column a is checked when ',' is read, before column b's syntax error: 42601 only one PATH value per column is allowed, position 62.

#### tests [19]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int NULL NOT NULL)

**expect**: reject

**reason**: 42601 conflicting or redundant NULL / NOT NULL declarations for column "a", position 58.

#### tests [20]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int foo 1)

**expect**: reject

**reason**: 42601 unrecognized column option "foo", position 53.

#### tests [21]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int __pg__is_not_null 1)

**expect**: reject

**reason**: 42601 option name "__pg__is_not_null" cannot be used in XMLTABLE, position 53.

#### tests [22]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested path))

**expect**: reject

**reason**: NESTED < PATH: NESTED PATH is nested-column syntax, Sconst expected: syntax error at or near ")", position 62.

#### tests [23]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested int, nested nested))

**expect**: accept

**reason**: NESTED not followed by PATH/SCONST is a ColId column name; second column has generic type nested.

#### tests [24]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', 1 COLUMNS (a int)) x y z

**expect**: reject

**reason**:

Path check fires at JSON_TABLE's ')' before the later syntax error: 0A000 only string constants are supported in JSON_TABLE path specification, position 38.

#### tests [25]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', ('$') COLUMNS (a int))

**expect**: accept

**reason**: Parentheses are transparent in c_expr, path is an A_Const String.

#### tests [26]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (a bool EXISTS NULL ON EMPTY))

**expect**: reject

**reason**: EXISTS column only takes ON ERROR: syntax error at or near "EMPTY", position 73.

#### tests [27]

**sql**: SELECT 1::float(0) x y

**expect**: reject

**reason**:

opt_float reduced without lookahead: 22023 precision for type float must be at least 1 bit, position 17 (beats syntax error at y).

#### tests [28]

**sql**: SELECT 1::float(54)

**expect**: reject

**reason**: 22023 precision for type float must be less than 54 bits, position 17.

#### tests [29]

**sql**: SELECT '{}'::int ARRAY[3][4]

**expect**: reject

**reason**: ARRAY form allows exactly one [n]: syntax error at or near "[", position 26.

#### tests [30]

**sql**: SELECT 1::char(1+1)

**expect**: reject

**reason**: CHAR length is Iconst only (BIT takes expr_list): syntax error at or near "+", position 17.


### notes (19)

- Verification: rule numbers 1871-2043 and all conflict claims were checked against bison 3.8.2 LALR tables of REL_19 gram.y. Every test above (and about 150 more) was run through a table-driven LALR simulation with the parser.c filter applied. Syntax outcomes are confirmed; action-check outcomes were derived by reading the actions, and their timing was confirmed via reduction traces.
- Lookahead-filter interplay at ColId positions: FORMAT before JSON (FORMAT_LA), WITHOUT before TIME (WITHOUT_LA), NULLS before FIRST/LAST (NULLS_LA) and WITH before TIME/ORDINALITY (WITH_LA) are not ColId. So `f() AS (format json)`, `AS (without time)` and `FROM t nulls first` fail at that word. opt_ordinality/opt_timezone see only the _LA kinds; JSON wrapper clauses see plain WITH/WITHOUT.
- LALR merge quirk: the relation_expr_opt_alias state is shared by UPDATE, DELETE FROM and MERGE INTO, so `DELETE FROM t set` and `MERGE INTO t set USING ...` are rejected at set, and `UPDATE t set SET a = 1` at a. Use AS to alias as set.
- Action timing: opt_float and json_table reduce in consistent states (states 3485 and 6537), so their checks run right after ')' before the next token is lexed. The RD must not pre-lex or peek there; a lexer error in the next token must not win. The xmltable option and column checks run after exactly one token past the b_expr or option list (default reduction), even when that token is invalid. They run per column, before later columns.
- Locations: YYLLOC_DEFAULT is the first RHS symbol with location >= 0 (empty rule gives -1). json_table @5 is the first token of the path expression. xmltable defel->location is the option's first token. opt_float @2 is the ICONST. Cursor position is the character offset + 1.
- Iconst-only slots: array bounds, ARRAY[n], CHAR/VARCHAR/NCHAR(n), TIME/TIMESTAMP(p), INTERVAL(p), SECOND(p) and FLOAT(p). No sign, no expression; literals >= 2^31 lex as FCONST and give a syntax error. BIT(...), NUMERIC/DECIMAL/DEC(...) and GenericType modifiers take a full expr_list. INT/INTEGER/SMALLINT/BIGINT/REAL/BOOLEAN take no modifiers, so `int(4)` errors at '('.
- Typename always admits SETOF. raw_parser therefore accepts `1::setof int`, `CAST(x AS setof int)` and `AS (a setof int)`. SimpleTypename-only contexts (CREATE SEQUENCE AS, XMLSERIALIZE AS) reject array suffixes.
- Typename continuation tokens are consumed greedily in every context, because none of them can follow a complete Typename: VARYING, PRECISION, YEAR..SECOND, TO, WITH_LA/WITHOUT_LA, '(', '.', '[' and ARRAY. For example `x::interval year` qualifies the type and `x::int year` is a syntax error at year.
- Bit/ConstBit and Character/ConstCharacter differ only in typmod defaults: a column BIT/CHAR means length 1, a literal BIT/CHAR is unconstrained. They should share CST nodes and let the semantic layer decide from context.
- Cross-chunk helper errors reached through this chunk: relation_expr -> qualified_name -> makeRangeVarFromQualifiedName. For `FROM t.*` or `t[1]` it gives parser_yyerror("syntax error") at the token after the name (end of input if none). For `a.b.c.d` it gives 42601 improper qualified name (too many dotted names): a.b.c.d at @1. The TABLESAMPLE func_name goes through check_func_name the same way.
- table_ref ordering: relation_expr [alias] [TABLESAMPLE ...]; func_table [WITH ORDINALITY] [func_alias_clause]; xmltable/json_table/subquery [opt_alias_clause] (name list only, no coldefs). OVER, FILTER and WITHIN are unreserved, so after a FROM function they parse as aliases (`f() over ()` fails at ')').
- Parenthesis rules: `FROM (t)` is invalid but `FROM ONLY (t)` is valid with exactly one paren level. `(join) alias` is allowed only as a table_ref (top level or join operand), never directly inside another paren: `((a JOIN b ON true) j)` fails at ')'. `((a JOIN b ON true))` is valid.
- The select continuation after a parenthesised select inside a FROM paren is exactly {UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR} (state 4287). The RD select parser needs an entry point that continues select_no_parens from an already-parsed select_with_parens.
- XMLTABLE options compare scanned identifier text (unquoted names are downcased). Quoted "default" and "path" behave as DEFAULT and PATH. Other IDENTs fail only at column reduction. __pg__is_not_null fails earlier, at option reduction. Unreserved keywords cannot be option names (syntax error).
- JSON_TABLE path: only an A_Const String passes (plain, E'', $$, U&'' strings, also parenthesised). B''/X'' bit strings, N'' (NCHAR typed literal), numbers, NULL, casts, operators and $n fail with 0A000. Errors raised inside JSON_TABLE (e.g. unrecognized JSON encoding) come first because they reduce earlier.
- col_name keywords such as XMLTABLE, JSON_TABLE, COALESCE and VALUES are plain relation names unless the construct-specific '(' follows: `FROM json_table`, `FROM xmltable.x` and `FROM (values v JOIN t ON true)` are accepted, and `FROM values(1)` fails at '('.
- CST shape: successive joins are left-deep; a qualified join's right operand may be an unparenthesised join chain; CROSS/NATURAL right operands are single table refs. ParenthesizedJoinedTableSyntax.Alias exists only for the table_ref-level form. WITH_LA, WITHOUT_LA and FORMAT_LA tokens keep their source text (WITH/WITHOUT/FORMAT) for round-tripping.
- OptTableFuncElementList allows `CREATE TYPE x AS ()`. TableFuncElementList, name_list, rowsfrom_list, xmltable/json_table column lists and TABLESAMPLE expr_list all require at least 1 element; an empty '()' fails at ')'.
- No WARNING/NOTICE ereports exist in lines 13989-15166.
