# gram19-rd-spec / spec 14: xml_root_version…

> Verbatim rendering of agent `a3b6609f7646e612a` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`14-spec-14-xml-root-version.json`](14-spec-14-xml-root-version.json). Review fixes from later agents are NOT applied here.

### nonterminals (93)

#### nonterminals [1]

**name**: xml_root_version

**line**: 16549

**role**: option

**summary**: XMLROOT version argument: VERSION a_expr, or VERSION NO VALUE meaning no version (NULL constant).

**proposedSyntax**: XmlRootVersionSyntax (VERSION + ExpressionSyntax | VERSION NO VALUE tokens)

**first**: VERSION_P

#### nonterminals [2]

**name**: opt_xml_root_standalone

**line**: 16555

**role**: option

**summary**: Optional ', STANDALONE YES | NO | NO VALUE' in XMLROOT; omitted means XML_STANDALONE_OMITTED.

**proposedSyntax**: XmlRootStandaloneSyntax (optional)

**first**: ',' (then STANDALONE_P); empty before ')'

#### nonterminals [3]

**name**: xml_attributes

**line**: 16565

**role**: clause

**summary**: XMLATTRIBUTES ( labeled_expr_list ) inside XMLELEMENT.

**proposedSyntax**: XmlAttributesSyntax

**first**: XMLATTRIBUTES (col_name_keyword; only when followed by '(')

#### nonterminals [4]

**name**: labeled_expr_list

**line**: 16568

**role**: list

**summary**: Comma-separated labeled expressions of XMLATTRIBUTES / XMLFOREST.

**proposedSyntax**: SeparatedSyntaxList<XmlLabeledExpressionSyntax>

**first**: FIRST(a_expr)

#### nonterminals [5]

**name**: labeled_expr

**line**: 16572

**role**: expression

**summary**: a_expr with optional AS ColLabel; no bare-label form.

**proposedSyntax**: XmlLabeledExpressionSyntax (Expression, optional AS token, optional label token)

**first**: FIRST(a_expr)

#### nonterminals [6]

**name**: document_or_content

**line**: 16590

**role**: keyword-category

**summary**: DOCUMENT or CONTENT for XMLPARSE, XMLSERIALIZE and SET XML OPTION.

**proposedSyntax**: token

**first**: DOCUMENT_P | CONTENT_P

#### nonterminals [7]

**name**: xml_indent_option

**line**: 16594

**role**: option

**summary**: XMLSERIALIZE trailing INDENT | NO INDENT | empty (false).

**proposedSyntax**: XmlIndentOptionSyntax (optional NO token + INDENT token), optional

**first**: INDENT | NO; empty before ')'

#### nonterminals [8]

**name**: xml_whitespace_option

**line**: 16599

**role**: option

**summary**: XMLPARSE trailing PRESERVE WHITESPACE | STRIP WHITESPACE | empty (false).

**proposedSyntax**: XmlWhitespaceOptionSyntax, optional

**first**: PRESERVE | STRIP_P; empty before ')'

#### nonterminals [9]

**name**: xmlexists_argument

**line**: 16605

**role**: clause

**summary**: PASSING [BY REF|VALUE] c_expr [BY REF|VALUE] for XMLEXISTS and XMLTABLE; mechanisms are noise.

**proposedSyntax**: XmlPassingClauseSyntax (PASSING, optional leading mech, ExpressionSyntax, optional trailing mech)

**first**: PASSING

#### nonterminals [10]

**name**: xml_passing_mech

**line**: 16624

**role**: option

**summary**: Noise passing mechanism BY REF or BY VALUE.

**proposedSyntax**: XmlPassingMechanismSyntax (BY + REF|VALUE token)

**first**: BY

#### nonterminals [11]

**name**: WaitStmt

**line**: 16635

**role**: statement

**summary**: WAIT FOR LSN 'lsn' [WITH (options)] (new in PG 19); LSN must be a string constant.

**proposedSyntax**: WaitForLsnStatementSyntax

**first**: WAIT

#### nonterminals [12]

**name**: opt_wait_with_clause

**line**: 16646

**role**: option

**summary**: Optional WITH ( utility_option_list ) of WAIT FOR LSN.

**proposedSyntax**: UtilityOptionsClauseSyntax (WITH '(' SeparatedSyntaxList<UtilityOptionSyntax> ')'), optional

**first**: WITH; empty at statement end

#### nonterminals [13]

**name**: within_group_clause

**line**: 16654

**role**: clause

**summary**: WITHIN GROUP ( ORDER BY ... ) for ordered-set aggregates; empty allowed.

**proposedSyntax**: WithinGroupClauseSyntax, optional

**first**: WITHIN

#### nonterminals [14]

**name**: filter_clause

**line**: 16659

**role**: clause

**summary**: FILTER ( WHERE a_expr ) aggregate filter; empty allowed.

**proposedSyntax**: FilterClauseSyntax, optional

**first**: FILTER

#### nonterminals [15]

**name**: null_treatment

**line**: 16668

**role**: option

**summary**: IGNORE NULLS | RESPECT NULLS for window functions (new in 19); empty allowed.

**proposedSyntax**: NullTreatmentClauseSyntax, optional

**first**: IGNORE_P | RESPECT_P

#### nonterminals [16]

**name**: window_clause

**line**: 16674

**role**: clause

**summary**: SELECT's WINDOW name AS (spec) [, ...] clause; empty allowed.

**proposedSyntax**: WindowClauseSyntax, optional

**first**: WINDOW

#### nonterminals [17]

**name**: window_definition_list

**line**: 16679

**role**: list

**summary**: Comma-separated window definitions.

**proposedSyntax**: SeparatedSyntaxList<WindowDefinitionSyntax>

**first**: ColId

#### nonterminals [18]

**name**: window_definition

**line**: 16685

**role**: clause

**summary**: ColId AS window_specification.

**proposedSyntax**: WindowDefinitionSyntax

**first**: ColId

#### nonterminals [19]

**name**: over_clause

**line**: 16695

**role**: clause

**summary**: OVER (window_specification) | OVER window_name | empty.

**proposedSyntax**: OverClauseSyntax (OVER + WindowSpecificationSyntax | name token), optional

**first**: OVER

#### nonterminals [20]

**name**: window_specification

**line**: 16715

**role**: clause

**summary**: ( [existing window] [PARTITION BY] [ORDER BY] [frame] ).

**proposedSyntax**: WindowSpecificationSyntax

**first**: '('

#### nonterminals [21]

**name**: opt_existing_window_name

**line**: 16743

**role**: name

**summary**: Optional referenced window name; PARTITION/RANGE/ROWS/GROUPS excluded by %prec Op on the empty rule.

**proposedSyntax**: inline optional name token in WindowSpecificationSyntax

**first**: ColId except PARTITION, RANGE, ROWS, GROUPS

#### nonterminals [22]

**name**: opt_partition_clause

**line**: 16747

**role**: clause

**summary**: PARTITION BY expr_list; empty allowed.

**proposedSyntax**: WindowPartitionClauseSyntax, optional

**first**: PARTITION

#### nonterminals [23]

**name**: opt_frame_clause

**line**: 16755

**role**: clause

**summary**: RANGE|ROWS|GROUPS frame_extent [exclusion]; empty gives default frame.

**proposedSyntax**: WindowFrameClauseSyntax, optional

**first**: RANGE | ROWS | GROUPS

#### nonterminals [24]

**name**: frame_extent

**line**: 16791

**role**: clause

**summary**: Single start bound or BETWEEN bound AND bound; action rejects invalid bound combinations.

**proposedSyntax**: FrameExtentSyntax (closed: SingleFrameExtentSyntax, BetweenFrameExtentSyntax)

**first**: BETWEEN | UNBOUNDED | CURRENT_P | FIRST(a_expr)

#### nonterminals [25]

**name**: frame_bound

**line**: 16854

**role**: clause

**summary**: UNBOUNDED PRECEDING/FOLLOWING, CURRENT ROW, or a_expr PRECEDING/FOLLOWING.

**proposedSyntax**: FrameBoundSyntax (closed: UnboundedFrameBoundSyntax, CurrentRowFrameBoundSyntax, OffsetFrameBoundSyntax)

**first**: UNBOUNDED | CURRENT_P | FIRST(a_expr)

#### nonterminals [26]

**name**: opt_window_exclusion_clause

**line**: 16902

**role**: option

**summary**: EXCLUDE CURRENT ROW | GROUP | TIES | NO OTHERS; empty allowed.

**proposedSyntax**: FrameExclusionClauseSyntax, optional

**first**: EXCLUDE

#### nonterminals [27]

**name**: row

**line**: 16921

**role**: expression

**summary**: Row operand of OVERLAPS: ROW(list), ROW(), or (a, b, ...) with at least two items.

**proposedSyntax**: inline: operands of OverlapsExpressionSyntax are RowConstructorExpressionSyntax

**first**: ROW | '('

#### nonterminals [28]

**name**: explicit_row

**line**: 16926

**role**: expression

**summary**: ROW ( [expr_list] ) row constructor (c_expr).

**proposedSyntax**: RowConstructorExpressionSyntax (ROW token present)

**first**: ROW (only when followed by '(')

#### nonterminals [29]

**name**: implicit_row

**line**: 16930

**role**: expression

**summary**: ( a_expr , a_expr [, ...] ) row constructor without ROW (c_expr).

**proposedSyntax**: RowConstructorExpressionSyntax (ROW token absent)

**first**: '('

#### nonterminals [30]

**name**: sub_type

**line**: 16933

**role**: keyword-category

**summary**: ANY | SOME | ALL quantifier of subquery or array comparisons.

**proposedSyntax**: token

**first**: ANY | SOME | ALL

#### nonterminals [31]

**name**: all_Op

**line**: 16938

**role**: keyword-category

**summary**: Any single operator token: Op or MathOp.

**proposedSyntax**: token

**first**: Op | MathOp tokens

#### nonterminals [32]

**name**: MathOp

**line**: 16942

**role**: keyword-category

**summary**: Built-in operator tokens + - * / % ^ < > = <= >= <> (NOT_EQUALS also lexes '!=').

**proposedSyntax**: token

**first**: '+' '-' '*' '/' '%' '^' '<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS

#### nonterminals [33]

**name**: qual_Op

**line**: 16956

**role**: name

**summary**: Generic operator: Op token or OPERATOR(schema.op).

**proposedSyntax**: OperatorNameSyntax (closed: SimpleOperatorNameSyntax token, QualifiedOperatorNameSyntax OPERATOR '(' any_operator ')')

**first**: Op | OPERATOR

#### nonterminals [34]

**name**: qual_all_Op

**line**: 16962

**role**: name

**summary**: qual_Op plus MathOp tokens; used by ORDER BY USING and definition args.

**proposedSyntax**: OperatorNameSyntax

**first**: Op | MathOp tokens | OPERATOR

#### nonterminals [35]

**name**: subquery_Op

**line**: 16969

**role**: name

**summary**: Operator before ANY/SOME/ALL: all_Op, OPERATOR(...), [NOT] LIKE, [NOT] ILIKE (no SIMILAR TO).

**proposedSyntax**: OperatorNameSyntax (+ KeywordOperatorNameSyntax for [NOT] LIKE/ILIKE)

**first**: all_Op tokens | OPERATOR | LIKE | ILIKE | NOT_LA

#### nonterminals [36]

**name**: expr_list

**line**: 16992

**role**: list

**summary**: Comma-separated a_exprs.

**proposedSyntax**: SeparatedSyntaxList<ExpressionSyntax>

**first**: FIRST(a_expr)

#### nonterminals [37]

**name**: func_arg_list

**line**: 17003

**role**: list

**summary**: Comma-separated function arguments, positional or named.

**proposedSyntax**: SeparatedSyntaxList<FunctionArgumentSyntax>

**first**: FIRST(a_expr)

#### nonterminals [38]

**name**: func_arg_expr

**line**: 17013

**role**: expression

**summary**: a_expr, or param_name := a_expr, or param_name => a_expr.

**proposedSyntax**: FunctionArgumentSyntax (closed: PositionalArgumentSyntax, NamedArgumentSyntax)

**first**: FIRST(a_expr); named form: type_function_name then COLON_EQUALS | EQUALS_GREATER

#### nonterminals [39]

**name**: func_arg_list_opt

**line**: 17039

**role**: list

**summary**: Optional func_arg_list for the plain-call fallbacks of OVERLAY and SUBSTRING.

**proposedSyntax**: SeparatedSyntaxList<FunctionArgumentSyntax> (may be empty)

**first**: FIRST(a_expr); empty before ')'

#### nonterminals [40]

**name**: type_list

**line**: 17043

**role**: list

**summary**: Comma-separated type names.

**proposedSyntax**: SeparatedSyntaxList<TypeNameSyntax>

**first**: FIRST(Typename)

#### nonterminals [41]

**name**: array_expr

**line**: 17047

**role**: expression

**summary**: Bracketed array body: [expr_list], [sub-arrays], or [] (after ARRAY or nested).

**proposedSyntax**: ArrayBracketExpressionSyntax ('[' elements ']')

**first**: '['

#### nonterminals [42]

**name**: array_expr_list

**line**: 17061

**role**: list

**summary**: Comma-separated nested bracketed sub-arrays.

**proposedSyntax**: SeparatedSyntaxList<ArrayBracketExpressionSyntax>

**first**: '['

#### nonterminals [43]

**name**: extract_list

**line**: 17066

**role**: expression

**summary**: EXTRACT arguments: field FROM a_expr.

**proposedSyntax**: inline in ExtractExpressionSyntax (field token, FROM, ExpressionSyntax)

**first**: IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST

#### nonterminals [44]

**name**: extract_arg

**line**: 17076

**role**: keyword-category

**summary**: EXTRACT field: identifier, one of six datetime keywords, or string constant.

**proposedSyntax**: token

**first**: IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST

#### nonterminals [45]

**name**: unicode_normal_form

**line**: 17087

**role**: keyword-category

**summary**: NFC | NFD | NFKC | NFKD.

**proposedSyntax**: token

**first**: NFC | NFD | NFKC | NFKD

#### nonterminals [46]

**name**: overlay_list

**line**: 17095

**role**: expression

**summary**: OVERLAY arguments: a PLACING b FROM c [FOR d].

**proposedSyntax**: inline in OverlayExpressionSyntax

**first**: FIRST(a_expr)

#### nonterminals [47]

**name**: position_list

**line**: 17109

**role**: expression

**summary**: POSITION arguments b_expr IN b_expr (b_expr avoids the general IN ambiguity).

**proposedSyntax**: inline in PositionExpressionSyntax

**first**: FIRST(b_expr)

#### nonterminals [48]

**name**: substr_list

**line**: 17130

**role**: expression

**summary**: SUBSTRING args: FROM/FOR either order, single FROM or FOR, or SIMILAR pattern ESCAPE escape.

**proposedSyntax**: inline in SubstringExpressionSyntax

**first**: FIRST(a_expr)

#### nonterminals [49]

**name**: trim_list

**line**: 17174

**role**: expression

**summary**: TRIM arguments: a_expr FROM expr_list, FROM expr_list, or expr_list.

**proposedSyntax**: inline in TrimExpressionSyntax

**first**: FROM | FIRST(a_expr)

#### nonterminals [50]

**name**: case_expr

**line**: 17186

**role**: expression

**summary**: CASE [operand] WHEN ... THEN ... [ELSE ...] END.

**proposedSyntax**: CaseExpressionSyntax

**first**: CASE

#### nonterminals [51]

**name**: when_clause_list

**line**: 17199

**role**: list

**summary**: One or more WHEN clauses.

**proposedSyntax**: SyntaxList<WhenClauseSyntax>

**first**: WHEN

#### nonterminals [52]

**name**: when_clause

**line**: 17205

**role**: clause

**summary**: WHEN a_expr THEN a_expr.

**proposedSyntax**: WhenClauseSyntax

**first**: WHEN

#### nonterminals [53]

**name**: case_default

**line**: 17217

**role**: clause

**summary**: Optional ELSE a_expr.

**proposedSyntax**: ElseClauseSyntax, optional

**first**: ELSE

#### nonterminals [54]

**name**: case_arg

**line**: 17222

**role**: expression

**summary**: Optional simple-CASE operand.

**proposedSyntax**: inline optional ExpressionSyntax in CaseExpressionSyntax

**first**: FIRST(a_expr); empty before WHEN

#### nonterminals [55]

**name**: columnref

**line**: 17226

**role**: expression

**summary**: ColId with optional indirection; makeColumnRef checks '*' placement and splits off subscripts.

**proposedSyntax**: ColumnReferenceSyntax (name token + SyntaxList<IndirectionSyntax>)

**first**: ColId

#### nonterminals [56]

**name**: indirection_el

**line**: 17236

**role**: other

**summary**: One of .name, .*, [expr], [lo:hi] (bounds optional).

**proposedSyntax**: IndirectionSyntax (closed: FieldSelectionSyntax, StarSelectionSyntax, SubscriptSyntax, SliceSyntax)

**first**: '.' | '['

#### nonterminals [57]

**name**: opt_slice_bound

**line**: 17265

**role**: expression

**summary**: Optional slice bound.

**proposedSyntax**: inline optional ExpressionSyntax in SliceSyntax

**first**: FIRST(a_expr); empty before ':' or ']'

#### nonterminals [58]

**name**: indirection

**line**: 17270

**role**: list

**summary**: Non-empty sequence of indirection elements.

**proposedSyntax**: SyntaxList<IndirectionSyntax>

**first**: '.' | '['

#### nonterminals [59]

**name**: opt_indirection

**line**: 17275

**role**: list

**summary**: Possibly empty sequence of indirection elements (PARAM, parenthesized expr, PL/pgSQL targets).

**proposedSyntax**: SyntaxList<IndirectionSyntax>

**first**: '.' | '['

#### nonterminals [60]

**name**: opt_asymmetric

**line**: 17280

**role**: option

**summary**: Optional ASYMMETRIC noise word after BETWEEN.

**proposedSyntax**: inline optional token in BetweenExpressionSyntax

**first**: ASYMMETRIC

#### nonterminals [61]

**name**: json_passing_clause_opt

**line**: 17285

**role**: clause

**summary**: Optional PASSING json_arguments for JSON_QUERY/JSON_VALUE/JSON_EXISTS/JSON_TABLE.

**proposedSyntax**: JsonPassingClauseSyntax, optional

**first**: PASSING

#### nonterminals [62]

**name**: json_arguments

**line**: 17290

**role**: list

**summary**: Comma-separated PASSING arguments.

**proposedSyntax**: SeparatedSyntaxList<JsonArgumentSyntax>

**first**: FIRST(a_expr)

#### nonterminals [63]

**name**: json_argument

**line**: 17295

**role**: clause

**summary**: json_value_expr AS ColLabel (AS mandatory).

**proposedSyntax**: JsonArgumentSyntax

**first**: FIRST(a_expr)

#### nonterminals [64]

**name**: json_wrapper_behavior

**line**: 17307

**role**: option

**summary**: WITH [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER | WITHOUT [ARRAY] WRAPPER | empty.

**proposedSyntax**: JsonWrapperClauseSyntax, optional

**first**: WITH | WITHOUT

#### nonterminals [65]

**name**: json_behavior

**line**: 17319

**role**: clause

**summary**: DEFAULT a_expr or a behavior keyword (ERROR, NULL, TRUE, FALSE, UNKNOWN, EMPTY [ARRAY|OBJECT]).

**proposedSyntax**: JsonBehaviorSyntax (closed: JsonDefaultBehaviorSyntax, JsonKeywordBehaviorSyntax)

**first**: DEFAULT | ERROR_P | NULL_P | TRUE_P | FALSE_P | UNKNOWN | EMPTY_P

#### nonterminals [66]

**name**: json_behavior_type

**line**: 17326

**role**: keyword-category

**summary**: Behavior keywords; bare EMPTY (Oracle compatibility) means EMPTY ARRAY.

**proposedSyntax**: inline tokens in JsonKeywordBehaviorSyntax

**first**: ERROR_P | NULL_P | TRUE_P | FALSE_P | UNKNOWN | EMPTY_P

#### nonterminals [67]

**name**: json_behavior_clause_opt

**line**: 17338

**role**: clause

**summary**: behavior ON EMPTY, behavior ON ERROR, or both in that order; empty allowed.

**proposedSyntax**: inline: optional JsonOnEmptyClauseSyntax + optional JsonOnErrorClauseSyntax

**first**: FIRST(json_behavior)

#### nonterminals [68]

**name**: json_on_error_clause_opt

**line**: 17349

**role**: clause

**summary**: Optional behavior ON ERROR only (JSON_EXISTS, JSON_TABLE).

**proposedSyntax**: JsonOnErrorClauseSyntax, optional

**first**: FIRST(json_behavior)

#### nonterminals [69]

**name**: json_value_expr

**line**: 17356

**role**: expression

**summary**: a_expr with optional FORMAT JSON [ENCODING ...].

**proposedSyntax**: JsonValueExpressionSyntax (ExpressionSyntax + optional JsonFormatClauseSyntax)

**first**: FIRST(a_expr)

#### nonterminals [70]

**name**: json_format_clause

**line**: 17365

**role**: clause

**summary**: FORMAT JSON [ENCODING utf8|utf16|utf32]; other encoding names are rejected in the action.

**proposedSyntax**: JsonFormatClauseSyntax

**first**: FORMAT_LA

#### nonterminals [71]

**name**: json_format_clause_opt

**line**: 17390

**role**: option

**summary**: Optional json_format_clause.

**proposedSyntax**: optional JsonFormatClauseSyntax

**first**: FORMAT_LA

#### nonterminals [72]

**name**: json_quotes_clause_opt

**line**: 17401

**role**: option

**summary**: KEEP|OMIT QUOTES [ON SCALAR STRING]; empty allowed.

**proposedSyntax**: JsonQuotesClauseSyntax, optional

**first**: KEEP | OMIT

#### nonterminals [73]

**name**: json_returning_clause_opt

**line**: 17409

**role**: clause

**summary**: RETURNING Typename [FORMAT JSON ...]; empty allowed.

**proposedSyntax**: JsonReturningClauseSyntax, optional

**first**: RETURNING

#### nonterminals [74]

**name**: json_predicate_type_constraint

**line**: 17432

**role**: keyword-category

**summary**: JSON [VALUE|ARRAY|OBJECT|SCALAR] after IS [NOT]; bare JSON has %prec UNBOUNDED.

**proposedSyntax**: inline tokens in IsJsonExpressionSyntax

**first**: JSON

#### nonterminals [75]

**name**: json_key_uniqueness_constraint_opt

**line**: 17445

**role**: option

**summary**: WITH|WITHOUT UNIQUE [KEYS]; KEYS is noise; KEYS-less and empty forms have %prec UNBOUNDED.

**proposedSyntax**: JsonKeyUniquenessClauseSyntax, optional

**first**: WITH | WITHOUT

#### nonterminals [76]

**name**: json_name_and_value_list

**line**: 17453

**role**: list

**summary**: Comma-separated JSON key/value pairs.

**proposedSyntax**: SeparatedSyntaxList<JsonKeyValueSyntax>

**first**: FIRST(a_expr)

#### nonterminals [77]

**name**: json_name_and_value

**line**: 17460

**role**: expression

**summary**: c_expr VALUE json_value_expr, or a_expr ':' json_value_expr (KEY form commented out).

**proposedSyntax**: JsonKeyValueSyntax (key ExpressionSyntax, VALUE or ':' token, JsonValueExpressionSyntax)

**first**: FIRST(a_expr)

#### nonterminals [78]

**name**: json_object_constructor_null_clause_opt

**line**: 17474

**role**: option

**summary**: NULL ON NULL | ABSENT ON NULL; empty means NULL ON NULL.

**proposedSyntax**: JsonNullClauseSyntax, optional

**first**: NULL_P | ABSENT

#### nonterminals [79]

**name**: json_array_constructor_null_clause_opt

**line**: 17480

**role**: option

**summary**: NULL ON NULL | ABSENT ON NULL; empty means ABSENT ON NULL.

**proposedSyntax**: JsonNullClauseSyntax, optional

**first**: NULL_P | ABSENT

#### nonterminals [80]

**name**: json_value_expr_list

**line**: 17486

**role**: list

**summary**: Comma-separated json_value_exprs of JSON_ARRAY.

**proposedSyntax**: SeparatedSyntaxList<JsonValueExpressionSyntax>

**first**: FIRST(a_expr)

#### nonterminals [81]

**name**: json_aggregate_func

**line**: 17491

**role**: expression

**summary**: JSON_OBJECTAGG(key/value ...) or JSON_ARRAYAGG(value [ORDER BY] ...) with null, unique and returning options.

**proposedSyntax**: JsonAggregateExpressionSyntax (closed: JsonObjectAggExpressionSyntax, JsonArrayAggExpressionSyntax)

**first**: JSON_OBJECTAGG | JSON_ARRAYAGG (then '(')

#### nonterminals [82]

**name**: json_array_aggregate_order_by_clause_opt

**line**: 17529

**role**: clause

**summary**: Optional ORDER BY sortby_list inside JSON_ARRAYAGG.

**proposedSyntax**: OrderByClauseSyntax (shared with sort_clause), optional

**first**: ORDER

#### nonterminals [83]

**name**: opt_target_list

**line**: 17540

**role**: list

**summary**: Possibly empty SELECT target list.

**proposedSyntax**: SeparatedSyntaxList<TargetElementSyntax> (may be empty)

**first**: '*' | FIRST(a_expr); empty otherwise

#### nonterminals [84]

**name**: target_list

**line**: 17544

**role**: list

**summary**: Non-empty comma-separated target elements (SELECT, RETURNING).

**proposedSyntax**: SeparatedSyntaxList<TargetElementSyntax>

**first**: '*' | FIRST(a_expr)

#### nonterminals [85]

**name**: target_el

**line**: 17549

**role**: expression

**summary**: a_expr [AS ColLabel | BareColLabel], or bare '*'.

**proposedSyntax**: TargetElementSyntax (closed: ExpressionTargetSyntax with optional AS and label tokens, StarTargetSyntax)

**first**: '*' | FIRST(a_expr)

#### nonterminals [86]

**name**: qualified_name_list

**line**: 17595

**role**: list

**summary**: Comma-separated qualified relation names.

**proposedSyntax**: SeparatedSyntaxList<QualifiedNameSyntax>

**first**: ColId

#### nonterminals [87]

**name**: qualified_name

**line**: 17607

**role**: name

**summary**: Relation name of 1-3 parts; parsed with full indirection syntax, then validated by makeRangeVarFromQualifiedName.

**proposedSyntax**: QualifiedNameSyntax (ColId token + SyntaxList<IndirectionSyntax>)

**first**: ColId

#### nonterminals [88]

**name**: name_list

**line**: 17618

**role**: list

**summary**: Comma-separated simple names.

**proposedSyntax**: SeparatedSyntaxList<NameSyntax>

**first**: ColId

#### nonterminals [89]

**name**: name

**line**: 17625

**role**: name

**summary**: Simple name: ColId.

**proposedSyntax**: token (NameSyntax wrapper)

**first**: IDENT | unreserved_keyword | col_name_keyword

#### nonterminals [90]

**name**: attr_name

**line**: 17627

**role**: name

**summary**: Field name after '.': ColLabel, i.e. any keyword allowed.

**proposedSyntax**: token

**first**: IDENT | any keyword

#### nonterminals [91]

**name**: file_name

**line**: 17629

**role**: name

**summary**: String constant file name (LOAD).

**proposedSyntax**: token

**first**: SCONST

#### nonterminals [92]

**name**: func_name

**line**: 17639

**role**: name

**summary**: type_function_name, or ColId indirection validated by check_func_name to contain only .names.

**proposedSyntax**: QualifiedNameSyntax (shared with qualified_name)

**first**: type_function_name | ColId followed by '.' or '['

#### nonterminals [93]

**name**: AexprConst

**line**: 17652

**role**: expression

**summary**:

Literals: numbers, strings, bit strings, booleans, NULL, and typed literals type 'string', including typmods and INTERVAL forms.

**proposedSyntax**:

LiteralExpressionSyntax (token) | TypedLiteralExpressionSyntax (TypeNameSyntax + string token) | IntervalLiteralExpressionSyntax

**first**:

ICONST FCONST SCONST BCONST XCONST TRUE_P FALSE_P NULL_P | func_name starts | ConstTypename keywords (INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME JSON) | INTERVAL


### decisionPoints (40)

#### decisionPoints [1]

**nonterminal**: xml_root_version

**line**: 16549

**problem**:

NO is an unreserved keyword (ColId), so after VERSION_P both 'NO VALUE_P' and an a_expr that starts with the column 'no' are viable.

**procedure**:

After VERSION_P: if cur==NO and LA2==VALUE_P, consume NO VALUE_P (NULL version). Otherwise parse a_expr, where NO is a ColId columnref. Bison state 5320 shifts only VALUE_P after NO and default-reduces NO to unreserved_keyword, so errors land on the same token.

**lookahead**: LA(2)

##### examples (3)

- SELECT xmlroot(x, version no value) FROM t
- SELECT xmlroot(x, version no, standalone yes) FROM t
- SELECT xmlroot(x, version no || '1.0') FROM t

#### decisionPoints [2]

**nonterminal**: xml_attributes

**line**: 16565

**problem**:

Inside XMLELEMENT(NAME n, ...) the element after ',' may be XMLATTRIBUTES(...) or the first expr_list item. XMLATTRIBUTES is a col_name_keyword, so it can also be a columnref.

**procedure**:

After XMLELEMENT '(' NAME_P ColLabel ',': if cur==XMLATTRIBUTES and LA2=='(', parse xml_attributes, then ')' or ',' expr_list ')'. Otherwise parse expr_list ')', with XMLATTRIBUTES as a columnref. Matches state 5308, which shifts only '(' and otherwise reduces col_name_keyword.

**lookahead**: LA(2)

##### examples (3)

- SELECT xmlelement(name a, xmlattributes(1 AS b), 'c')
- SELECT xmlelement(name a, xmlattributes) FROM t
- SELECT xmlelement(name a, xmlattributes || 'x') FROM t

#### decisionPoints [3]

**nonterminal**: labeled_expr

**line**: 16572

**problem**: The label after the a_expr is optional, and unlike target_el there is no bare-label alternative.

**procedure**:

After a_expr: if cur==AS, consume AS and a ColLabel (IDENT or any keyword, reserved included). Otherwise there is no label. An IDENT or keyword directly after the a_expr is a syntax error at that token.

**lookahead**: LA(1)

##### examples (2)

- SELECT xmlforest(a AS from, b) FROM t
- SELECT xmlforest(a b) FROM t  -- error at b

#### decisionPoints [4]

**nonterminal**: xmlexists_argument

**line**: 16605

**problem**:

BY is unreserved. After PASSING it may start xml_passing_mech or the c_expr (columnref 'by', a call by(...), or the typed literal by 'x'). After the c_expr, BY is always the mechanism.

**procedure**:

After PASSING: if cur==BY and LA2 is REF_P or VALUE_P, parse the leading mechanism. Then parse exactly one c_expr: no operators, casts or COLLATE, and BY here is an ordinary ColId. Then if cur==BY, require BY followed by REF_P or VALUE_P; otherwise report the error at the token after BY. The caller then expects ')' (XMLEXISTS) or COLUMNS (XMLTABLE). Matches states 4824, 4826, 4825, 5315 and 5313.

**lookahead**: LA(2)

##### examples (3)

- SELECT xmlexists('//a' PASSING BY VALUE x BY REF) FROM t
- SELECT xmlexists('//a' PASSING by) FROM t
- SELECT xmlexists('//a' PASSING BY REF BY REF '<a/>')  -- error at 2nd REF

#### decisionPoints [5]

**nonterminal**: within_group_clause / filter_clause / null_treatment / over_clause

**line**: 16654

**problem**:

Four optional suffixes follow func_application in a fixed order. Other callers allow fewer: JSON_OBJECTAGG/JSON_ARRAYAGG allow only FILTER and OVER, and func_expr_common_subexpr allows none.

**procedure**:

After a func_application call, parse in this order, each optional: WITHIN GROUP '(' sort_clause ')', then FILTER '(' WHERE a_expr ')', then IGNORE_P|RESPECT_P NULLS_P, then OVER. None of WITHIN, FILTER, IGNORE, RESPECT or OVER is a bare label, so testing cur is enough, and a leader out of order is a syntax error at that leader. NULLS directly before FIRST/LAST arrives as NULLS_LA, which is an error at NULLS. After JSON_OBJECTAGG/JSON_ARRAYAGG only FILTER then OVER are allowed. Special forms (substring(), overlay(), trim(), ...) take no suffix.

**lookahead**: LA(1)

##### examples (3)

- SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY x) FILTER (WHERE x > 0) FROM t
- SELECT lag(x) IGNORE NULLS FIRST OVER () FROM t  -- error at NULLS
- SELECT count(*) OVER () FILTER (WHERE true) FROM t  -- error at FILTER

#### decisionPoints [6]

**nonterminal**: over_clause

**line**: 16695

**problem**: After OVER comes either a window specification or a window name.

**procedure**:

After OVER: '(' starts window_specification. Any ColId (IDENT, unreserved keywords including ROWS/RANGE/PARTITION/GROUPS, col_name keywords) is a window name. Anything else is a syntax error at that token.

**lookahead**: LA(1)

##### examples (2)

- SELECT count(*) OVER rows FROM t WINDOW rows AS ()
- SELECT count(*) OVER (w) FROM t WINDOW w AS ()

#### decisionPoints [7]

**nonterminal**: opt_existing_window_name

**line**: 16743

**problem**:

The unreserved keywords PARTITION, RANGE, ROWS and GROUPS are ColIds and also start the clauses that follow. Bison resolves this with %prec Op on the empty rule (state 4251).

**procedure**:

After the '(' of window_specification: if cur is a ColId other than PARTITION, RANGE, ROWS or GROUPS, consume it as the existing window name. Otherwise there is no name. Then parse optional PARTITION BY, ORDER BY, frame clause, and ')'.

**lookahead**: LA(1)

##### examples (3)

- SELECT count(*) OVER (w ORDER BY x) FROM t WINDOW w AS ()
- SELECT count(*) OVER (rows) FROM t  -- syntax error at ')'
- SELECT count(*) OVER ("rows") FROM t WINDOW "rows" AS ()

#### decisionPoints [8]

**nonterminal**: frame_extent

**line**: 16809

**problem**:

BETWEEN is a col_name_keyword (ColId). After RANGE/ROWS/GROUPS it can be the frame BETWEEN or a column that starts 'a_expr PRECEDING'. Bison state 6096 resolves this by token precedence.

**procedure**:

After RANGE|ROWS|GROUPS, if cur!=BETWEEN, parse one frame_bound. If cur==BETWEEN, decide on LA2. (a) LA2 is BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: syntax error at LA2 (an explicit %nonassoc error). (b) LA2 is IS, ISNULL, NOTNULL, TYPECAST, '.', '[', '<', '>', '=', LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS, '*', '/', '%', '^', AND, OR, IN_P or COLLATE: BETWEEN is a columnref, so parse one frame_bound starting with it. (c) Anything else, including PRECEDING, FOLLOWING, UNBOUNDED, CURRENT_P, '+', '-', Op, OPERATOR, AT, '(', constants and identifiers: consume BETWEEN, then frame_bound, AND, frame_bound. Run the frame checks immediately after the last token of the bound.

**lookahead**: LA(2)

##### examples (3)

- SELECT sum(x) OVER (ROWS BETWEEN + 1 PRECEDING AND CURRENT ROW) FROM t
- SELECT sum(x) OVER (ROWS between::int PRECEDING) FROM t
- SELECT sum(x) OVER (ROWS between PRECEDING) FROM t  -- error at ')'

#### decisionPoints [9]

**nonterminal**: frame_bound

**line**: 16854

**problem**: UNBOUNDED and CURRENT_P are unreserved ColIds that also start the keyword bounds.

**procedure**:

If cur==UNBOUNDED and LA2 is PRECEDING or FOLLOWING, it is the keyword bound (UNBOUNDED has lower precedence than PRECEDING/FOLLOWING; state 6098). If cur==CURRENT_P and LA2==ROW, it is CURRENT ROW (state 6097). Otherwise parse a full a_expr, then require PRECEDING or FOLLOWING; these never continue an a_expr.

**lookahead**: LA(2)

##### examples (3)

- SELECT sum(x) OVER (ROWS UNBOUNDED PRECEDING) FROM t
- SELECT sum(x) OVER (ROWS unbounded + 1 PRECEDING) FROM t  -- column unbounded
- SELECT sum(x) OVER (ROWS current PRECEDING) FROM t  -- column current

#### decisionPoints [10]

**nonterminal**: row / explicit_row / implicit_row

**line**: 16921

**problem**:

ROW(...) and (a, b, ...) reduce either to explicit_row/implicit_row (a c_expr) or to row (operand of the a_expr rule 'row OVERLAPS row'). Bison decides only by whether OVERLAPS follows the ')' (states 4183 and 4838).

**procedure**:

ROW is a row constructor only when LA2=='('; otherwise it is a columnref. Consider a complete ROW(...) or a parenthesized list of 2 or more a_exprs at an a_expr primary position. That includes operands of prefix and infix operators, but not b_expr-only or c_expr-only positions. If cur==OVERLAPS there, consume it and require a second row: ROW '(' ... ')' or '(' with 2 or more items ')'. Anything else is a syntax error at that token. Immediately apply the two-element checks of gram.y 15434/15439, then treat the result as a primary in the operator loop. Otherwise the construct is a RowExpr c_expr, and no indirection may follow it.

**lookahead**: LA(1) after ')'

##### examples (3)

- SELECT (DATE '2001-02-16', DATE '2001-12-21') OVERLAPS (DATE '2001-10-30', DATE '2002-10-30')
- SELECT - (1,2) OVERLAPS (3,4)  -- '-' applies to the OVERLAPS result
- SELECT x BETWEEN (1,2) OVERLAPS (3,4) AND y FROM t  -- error at OVERLAPS (b_expr position)

#### decisionPoints [11]

**nonterminal**: implicit_row

**line**: 16930

**problem**: A '(' may start implicit_row, '(' a_expr ')' opt_indirection, or select_with_parens.

**procedure**:

Decide subquery vs expression with the c_expr parenthesis rule from the other chunk: after the run of '(' look for SELECT, TABLE, WITH, or VALUES followed by '('. select_with_parens absorbs extra ')' levels because of %prec UMINUS, and set operators, ORDER, LIMIT, OFFSET, FETCH or FOR continue a select_no_parens. For an expression, parse an a_expr. Then ',' makes it an implicit row: parse the remaining a_exprs separated by ',' and then ')'. A ')' instead makes it a parenthesized a_expr with opt_indirection. A one-element '(a)' is never a row.

**lookahead**: paren scan + LA(1) after the first a_expr

##### examples (3)

- SELECT (1, 2)
- SELECT (t).x FROM t
- SELECT (1, 2).x  -- error at '.'

#### decisionPoints [12]

**nonterminal**: subquery_Op / sub_type

**line**: 16969

**problem**:

MathOp, Op, OPERATOR(...), LIKE, ILIKE, NOT LIKE and NOT ILIKE are either a binary operator or a subquery_Op before ANY/SOME/ALL. Bison reduces, for example, MathOp '=' only on lookahead ANY, ALL or SOME (state 2601).

**procedure**:

In the a_expr operator loop (not in b_expr), decide whether the operator applies at this level from the operator token's own precedence: MathOp tokens have their own levels, Op and OPERATOR share the Op level, and LIKE/ILIKE/NOT_LA share the LIKE level, nonassoc errors included. Consume the operator token or tokens: all of OPERATOR '(' any_operator ')', or NOT_LA plus LIKE/ILIKE. If cur is then ANY, SOME or ALL, consume sub_type and require '('. Parse either select_with_parens or '(' a_expr ')' using the paren rule. The result is a finished a_expr (Bison states 4243 and 5335 are consistent). It becomes the left operand at the same loop level, with no pending nonassoc state. Otherwise parse the right operand normally. SIMILAR TO and b_expr have no subquery form.

**lookahead**: LA(1) after the operator tokens

##### examples (3)

- SELECT x FROM t WHERE x = ANY (ARRAY[1]) = true  -- accepted
- SELECT x FROM t WHERE true = x = ANY (ARRAY[1])  -- error at 2nd '='
- SELECT 'a' SIMILAR TO ANY (ARRAY['a'])  -- error at ANY

#### decisionPoints [13]

**nonterminal**: qual_Op

**line**: 16956

**problem**:

OPERATOR is unreserved. At the start of an expression, 'OPERATOR (' could be a call of a function named operator or the prefix operator syntax.

**procedure**:

At an a_expr or b_expr primary position, OPERATOR with LA2=='(' is always the prefix qual_Op OPERATOR '(' any_operator ')'. Bison prefers the shift because OPERATOR has lower precedence than '(' (state 1342; same for qual_all_Op in def_arg, state 4583). Otherwise OPERATOR is an ordinary ColId or type_function_name. In the infix position of a target_el's outermost loop, OPERATOR followed by FOLLOW_T is a bare label (state 2409).

**lookahead**: LA(2)

##### examples (3)

- SELECT OPERATOR(pg_catalog.-) 1
- SELECT operator(1)  -- error at 1
- SELECT 1 operator FROM t  -- label

#### decisionPoints [14]

**nonterminal**: func_arg_expr

**line**: 17013

**problem**: A named argument (param_name := or =>) and a positional a_expr can start with the same identifier.

**procedure**:

If cur is a type_function_name (IDENT, unreserved, or type_func_name keyword) and LA2 is COLON_EQUALS or EQUALS_GREATER, parse a named argument. Otherwise parse an a_expr. col_name and reserved keywords are never parameter names: they become columnrefs, and the arrow is then a syntax error.

**lookahead**: LA(2)

##### examples (2)

- SELECT f(a => 1, left := 2)
- SELECT f(json => 1)  -- error at =>

#### decisionPoints [15]

**nonterminal**: func_arg_list

**line**: 17003

**problem**: In func_application, the comma after func_arg_list may introduce VARIADIC (state 3057).

**procedure**:

After ',' in a func_application argument list: VARIADIC starts the final variadic argument, followed only by opt_sort_clause and ')'. Anything else is the next func_arg_expr. The argument lists of the OVERLAY/SUBSTRING plain-call fallbacks and of legacy JSON_OBJECT have no VARIADIC, ALL, DISTINCT or ORDER BY; those tokens are errors there.

**lookahead**: LA(1)

##### examples (2)

- SELECT concat('a', VARIADIC ARRAY['b'])
- SELECT json_object(VARIADIC ARRAY['a','b'])  -- error at VARIADIC

#### decisionPoints [16]

**nonterminal**: array_expr

**line**: 17047

**problem**: The body of '[' is an expr_list, a list of nested bracketed arrays, or empty.

**procedure**:

After '[': ']' means empty. '[' means array_expr_list, where every element must start with '[' (an a_expr or ARRAY there is an error at it). Anything else means expr_list, where a later '[' element is an error. In c_expr, no subscript may follow ARRAY[...] directly.

**lookahead**: LA(1)

##### examples (3)

- SELECT ARRAY[[1,2],[3,4]]
- SELECT ARRAY[[1,2], ARRAY[3,4]]  -- error at ARRAY
- SELECT ARRAY[1,2][1]  -- error at second '['

#### decisionPoints [17]

**nonterminal**: extract_list

**line**: 17066

**problem**: The field token is restricted, and EXTRACT itself is also a columnref.

**procedure**:

EXTRACT with LA2=='(' is the special form, because a col_name_keyword cannot be a func_name. Otherwise EXTRACT is a columnref. The field must be IDENT, YEAR_P, MONTH_P, DAY_P, HOUR_P, MINUTE_P, SECOND_P or SCONST; any other keyword is a syntax error at the field. Then FROM a_expr ')'. There is no comma form.

**lookahead**: LA(2) at EXTRACT, LA(1) inside

##### examples (3)

- SELECT extract(epoch FROM now())
- SELECT extract('day' FROM now())
- SELECT extract(value FROM now())  -- error at value

#### decisionPoints [18]

**nonterminal**: overlay_list

**line**: 17095

**problem**: OVERLAY '(' may start the SQL syntax (overlay_list) or a plain call (func_arg_list_opt, gram.y 16188).

**procedure**:

After OVERLAY '(': ')' is an empty plain call. A type_function_name followed by := or => starts a func_arg_list. Otherwise parse an a_expr. If PLACING follows, it is overlay_list: a_expr FROM a_expr [FOR a_expr] ')'. If ',' or ')' follows, continue the func_arg_list (state 3349). OVERLAY without '(' is a columnref.

**lookahead**: LA(2), then LA(1) after the first a_expr

##### examples (2)

- SELECT overlay('abc' PLACING 'x' FROM 2 FOR 1)
- SELECT overlay('abc', 'x', 2)

#### decisionPoints [19]

**nonterminal**: substr_list

**line**: 17130

**problem**:

SUBSTRING '(' arguments may be substr_list (5 forms) or func_arg_list_opt. SIMILAR may be the substring keyword or the start of the SIMILAR TO operator (state 4186).

**procedure**:

After SUBSTRING '(': ')' is an empty call, and a named-argument start begins a func_arg_list. Otherwise parse the first a_expr. Its OUTERMOST operator loop stops at SIMILAR when LA2 is not TO. Nested loops, for example under NOT, still treat SIMILAR as SIMILAR TO and fail at LA2. Then: FROM a_expr [FOR a_expr]; or FOR a_expr [FROM a_expr]; or SIMILAR a_expr ESCAPE a_expr; or ',' / ')' continuing a func_arg_list. In the SIMILAR form the pattern is a full a_expr, and an ESCAPE directly after an inner LIKE, ILIKE or SIMILAR TO binds to that inner operator.

**lookahead**: LA(2) at SIMILAR

##### examples (3)

- SELECT substring('abc' FOR 2 FROM 1)
- SELECT substring('abc' SIMILAR 'a' ESCAPE '#')
- SELECT substring('abc' similar 'a' like 'b' escape '#')  -- error at ')'

#### decisionPoints [20]

**nonterminal**: position_list

**line**: 17109

**problem**:

IN has to end the first operand, so b_expr is used. b_expr has no IN, AND, OR, NOT, IS NULL, LIKE, BETWEEN, COLLATE or AT.

**procedure**:

After POSITION '(': parse b_expr, require IN_P, parse b_expr, then ')'. An a_expr-only operator in either operand is a syntax error at that operator. POSITION without '(' is a columnref.

**lookahead**: LA(1)

##### examples (2)

- SELECT position('b' IN 'abc')
- SELECT position('a' COLLATE "C" IN 'abc')  -- error at COLLATE

#### decisionPoints [21]

**nonterminal**: trim_list

**line**: 17174

**problem**: The arguments start with FROM, or are 'a_expr FROM expr_list', or a plain expr_list.

**procedure**:

After TRIM '(' [BOTH|LEADING|TRAILING]: FROM means FROM expr_list. Otherwise parse an a_expr. Then FROM means expr_list follows; ',' means the rest of an expr_list, where a later FROM is an error; ')' ends the arguments.

**lookahead**: LA(1)

##### examples (3)

- SELECT trim(both 'x' FROM 'xax')
- SELECT trim(FROM ' a ')
- SELECT trim('a', 'b' FROM 'c')  -- error at FROM

#### decisionPoints [22]

**nonterminal**: case_arg

**line**: 17222

**problem**: An optional operand may come before the first WHEN.

**procedure**:

After CASE: WHEN means there is no operand. Otherwise parse an a_expr; WHEN is reserved, so it never starts one. Then one or more WHEN a_expr THEN a_expr, an optional ELSE a_expr, and END_P.

**lookahead**: LA(1)

##### examples (2)

- SELECT CASE WHEN true THEN 1 END
- SELECT CASE x WHEN 1 THEN 'a' ELSE 'b' END FROM t

#### decisionPoints [23]

**nonterminal**: columnref / indirection

**line**: 17226

**problem**:

ColId indirection is shared by columnref, func_name (before '(' or SCONST) and qualified_name. Which validity check applies depends on the token that follows (state 2624).

**procedure**:

After ColId, parse indirection_el while cur is '.' or '['. After '.', '*' is a star and anything else must be a ColLabel; '[' follows the slice rule. Then: cur=='(' makes it a func_name (run check_func_name) followed by a call. cur==SCONST makes it 'func_name Sconst', a typed literal (also check_func_name). Anything else makes it a columnref (run the makeColumnRef '*' check). Each check runs before anything after cur is consumed and reports its error at cur, or 'at end of input'.

**lookahead**: LA(1) after the indirection

##### examples (3)

- SELECT t.* FROM t
- SELECT a.*.b FROM t  -- improper use of "*" at or near "FROM"
- SELECT a[1](2)  -- syntax error at '('

#### decisionPoints [24]

**nonterminal**: indirection_el

**line**: 17254

**problem**: '[' a_expr ']' versus '[' opt_slice_bound ':' opt_slice_bound ']', where either bound may be empty.

**procedure**:

After '[': if cur==':', it is a slice with an empty lower bound. Otherwise parse an a_expr, then ']' makes a subscript and ':' makes a slice. After ':', ']' means an empty upper bound; otherwise parse an a_expr and then ']'. ':' never continues an a_expr.

**lookahead**: LA(1)

##### examples (1)

- SELECT a[1:2], a[:2], a[2:], a[:] FROM t

#### decisionPoints [25]

**nonterminal**: func_name / AexprConst / columnref (c_expr start)

**line**: 17639

**problem**:

An identifier-like token can start a columnref, a function call, a generic typed literal, a ConstTypename literal, or a special form.

**procedure**:

IDENT or unreserved keyword: LA2=='(' starts the call path, and a typmod literal is decided after the ')'. LA2==SCONST is 'func_name Sconst'. LA2 '.' or '[' is ColId indirection. DOUBLE_P followed by PRECISION is a ConstTypename. OPERATOR followed by '(' is the prefix operator. Otherwise it is a columnref. type_func_name keyword: LA2 '(' is a call and LA2 SCONST is a typed literal; COLLATION FOR and bare CURRENT_SCHEMA are special forms. Otherwise it is a syntax error at LA2. col_name keyword: if LA2=='(', its special form (EXTRACT, JSON_*, XML*, ROW, COALESCE, ...). A ConstTypename or ConstInterval if LA2 continues the type. ColId indirection if LA2 is '.' or '['. Otherwise a columnref.

**lookahead**: LA(2)

##### examples (3)

- SELECT date '2020-01-01', pg_catalog.int4 '1', double precision '1'
- SELECT left 'x'  -- typed literal of type left
- SELECT between FROM t  -- columnref

#### decisionPoints [26]

**nonterminal**: AexprConst

**line**: 17685

**problem**: func_name '(' func_arg_list opt_sort_clause ')' is a function call unless an SCONST follows (state 4877).

**procedure**:

After a plain-form call f(args [ORDER BY ...]): if cur==SCONST, it is a typed literal with type modifiers. Consume the SCONST and immediately run the named-argument and ORDER BY checks. Otherwise continue as func_application with WITHIN GROUP, FILTER and the other suffixes. The forms f(), f(*), f(ALL ...), f(DISTINCT ...) and f(... VARIADIC ...) followed by SCONST are syntax errors at the SCONST.

**lookahead**: LA(1) after ')'

##### examples (3)

- SELECT mytype(1,2) 'lit'
- SELECT foo(x := 1) 'bar'  -- type modifier cannot have parameter name
- SELECT foo() 'bar'  -- error at 'bar'

#### decisionPoints [27]

**nonterminal**: AexprConst (ConstTypename / ConstInterval)

**line**: 17719

**problem**: Type keywords are col_name keywords, so they can also be columnrefs, and some take modifiers before the literal.

**procedure**:

Treat type keyword K as the start of a typed literal if and only if LA2 is SCONST or continues the type. Continuations: '(' after FLOAT_P, DECIMAL_P, DEC, NUMERIC, BIT, CHARACTER, CHAR_P, VARCHAR, NCHAR, TIMESTAMP, TIME or INTERVAL; VARYING after BIT, CHARACTER, CHAR_P or NCHAR; CHARACTER or CHAR_P after NATIONAL; WITH_LA or WITHOUT_LA after TIMESTAMP or TIME (or after their '(' p ')'); PRECISION after DOUBLE_P. The SCONST is then mandatory. INTERVAL 'x' may be followed by opt_interval, but INTERVAL '(' Iconst ')' SCONST may not. Otherwise K is a columnref. JSON '(' is the JSON() constructor, not a type.

**lookahead**: LA(2), more for multi-word types

##### examples (3)

- SELECT interval '1' day, interval(3) '1.2345 s', timestamp(2) with time zone '2020-01-01'
- SELECT interval FROM t  -- columnref
- SELECT numeric(10,2)  -- error at end of input

#### decisionPoints [28]

**nonterminal**: json_wrapper_behavior

**line**: 17307

**problem**: A multi-token optional clause that starts with plain WITH or WITHOUT.

**procedure**:

WITH is followed by [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER. WITHOUT is followed by [ARRAY] WRAPPER. Otherwise the clause is absent. A preceding RETURNING Typename only absorbs WITH_LA/WITHOUT_LA (before TIME), so a plain WITH here always starts the wrapper clause.

**lookahead**: LA(1) inside

##### examples (2)

- SELECT json_query('[1]', '$' RETURNING timestamp WITH TIME ZONE WITH WRAPPER)
- SELECT json_query('[1]', '$' WITHOUT ARRAY WRAPPER)

#### decisionPoints [29]

**nonterminal**: json_behavior / json_behavior_type

**line**: 17319

**problem**: EMPTY_P is optionally followed by ARRAY or OBJECT_P, and DEFAULT is followed by any a_expr.

**procedure**:

EMPTY_P: consume ARRAY or OBJECT_P if present (state 5603); otherwise it is a bare EMPTY. DEFAULT: parse a full a_expr, which may itself be DEFAULT. ON is required next.

**lookahead**: LA(1)

##### examples (2)

- SELECT json_value('1', '$' EMPTY OBJECT ON ERROR)
- SELECT json_value('1', '$' DEFAULT DEFAULT ON EMPTY)

#### decisionPoints [30]

**nonterminal**: json_behavior_clause_opt / json_on_error_clause_opt

**line**: 17338

**problem**: An ON EMPTY clause may be followed by an ON ERROR clause. JSON_EXISTS and JSON_TABLE allow only ON ERROR.

**procedure**:

The clause starts only if cur is DEFAULT, ERROR_P, NULL_P, TRUE_P, FALSE_P, UNKNOWN or EMPTY_P. Parse a behavior, then ON, then EMPTY_P or ERROR_P. After ON EMPTY, if cur starts another behavior, parse 'behavior ON ERROR_P'. json_on_error_clause_opt accepts only 'behavior ON ERROR_P'; ON EMPTY there is an error at EMPTY.

**lookahead**: LA(1)

##### examples (3)

- SELECT json_value('1', '$' NULL ON EMPTY ERROR ON ERROR)
- SELECT json_exists('{}', '$' NULL ON EMPTY)  -- error at EMPTY
- SELECT json_value('1', '$' ERROR ON ERROR NULL ON EMPTY)  -- error at NULL

#### decisionPoints [31]

**nonterminal**: json_format_clause

**line**: 17365

**problem**: FORMAT is unreserved. Only the filtered FORMAT_LA token (FORMAT immediately before JSON) starts the clause.

**procedure**:

If cur==FORMAT_LA, consume FORMAT_LA and JSON. If cur==ENCODING, consume ENCODING and a name (ColId), and run the encoding check immediately. Outside the JSON constructs, an a_expr followed by FORMAT_LA is a syntax error at 'FORMAT'. A plain FORMAT after a target a_expr is a bare label.

**lookahead**: LA(1) on the filtered token

##### examples (3)

- SELECT json_serialize('{}' FORMAT JSON ENCODING utf8)
- SELECT 1 format json  -- error at format
- SELECT 1 format  -- label

#### decisionPoints [32]

**nonterminal**: json_predicate_type_constraint / json_key_uniqueness_constraint_opt

**line**: 17432

**problem**:

After IS [NOT] JSON, VALUE, OBJECT and SCALAR could be bare labels, WITH/WITHOUT could follow the expression, and KEYS after UNIQUE could be a label. %prec UNBOUNDED resolves all of these (states 3409, 3420, 4768, 4769).

**procedure**:

After IS [NOT] JSON, consume VALUE_P, ARRAY, OBJECT_P or SCALAR if present. Then, if cur is WITH or WITHOUT, consume it, require UNIQUE, and consume KEYS if present. Never treat these words as labels or as the start of a following clause.

**lookahead**: LA(1)

##### examples (3)

- SELECT x IS JSON value FROM t  -- IS JSON VALUE, no label
- SELECT x IS JSON foo FROM t  -- label foo
- CREATE TABLE t2 AS SELECT '{}' IS JSON WITH DATA  -- error at DATA

#### decisionPoints [33]

**nonterminal**: json_name_and_value

**line**: 17460

**problem**:

The key may be 'c_expr VALUE' or 'a_expr :', and a c_expr is a prefix of an a_expr. State 3331 shifts VALUE_P only directly after a c_expr.

**procedure**:

Parse the key with the a_expr parser, but check right after the first primary at the start of the element. If that primary is a c_expr (no prefix operator, not DEFAULT, not UNIQUE(...), not row OVERLAPS) and cur==VALUE_P, stop there: the key is that c_expr, so consume VALUE and parse a json_value_expr. Otherwise finish the a_expr and require ':'. VALUE after a key that is not a c_expr, such as a cast, is a syntax error at VALUE.

**lookahead**: LA(1) after the first primary

##### examples (3)

- SELECT json_object(k VALUE v, 'a' || 'b' : 1) FROM t
- SELECT json_object('a'::text VALUE 1)  -- error at VALUE
- SELECT json_object(KEY 'a' VALUE 1)  -- key is the typed literal key 'a'

#### decisionPoints [34]

**nonterminal**: json_name_and_value_list (JSON_OBJECT arguments)

**line**: 17453

**problem**: JSON_OBJECT '(' may start a legacy func_arg_list (16378), a key/value list (16384), or only a RETURNING clause (16398).

**procedure**:

After JSON_OBJECT '(': ')' or RETURNING is the no-argument form. A type_function_name followed by := or => starts a legacy func_arg_list. Otherwise parse the first element as for json_name_and_value. VALUE or ':' makes it a key/value list, followed by optional NULL|ABSENT ON NULL, optional WITH|WITHOUT UNIQUE [KEYS], optional RETURNING, and ')'. ',' or ')' makes it a legacy func_arg_list of a_exprs and named arguments only, then ')'. Mixing the two forms fails at the first mismatching token.

**lookahead**: LA(2), then LA(1) after the first element

##### examples (3)

- SELECT json_object('a', 1)
- SELECT json_object('a' : 1 ABSENT ON NULL WITH UNIQUE RETURNING jsonb)
- SELECT json_object('a' : 1, 'b')  -- error at ')'

#### decisionPoints [35]

**nonterminal**: json_value_expr_list (JSON_ARRAY arguments)

**line**: 17486

**problem**: JSON_ARRAY '(' may start a value list (16409), a query select_no_parens (16423), or only a RETURNING clause (16439).

**procedure**:

After JSON_ARRAY '(': ')' or RETURNING is the no-argument form. SELECT, TABLE, WITH, or VALUES followed by '(' starts select_no_parens, then optional FORMAT JSON..., optional RETURNING, and ')'. If cur=='(', parse the parenthesized primary. If it turns out to be a select_with_parens immediately followed by UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH or FOR, it starts the query form; otherwise it is the first json_value_expr. In all other cases parse json_value_expr_list, then optional NULL|ABSENT ON NULL, optional RETURNING, and ')'.

**lookahead**: LA(2), or LA(1) after the parenthesized primary

##### examples (3)

- SELECT json_array(SELECT 1 UNION SELECT 2)
- SELECT json_array((SELECT 1) ORDER BY 1)
- SELECT json_array((SELECT 1), 2 ABSENT ON NULL)

#### decisionPoints [36]

**nonterminal**: json_aggregate_func

**line**: 17491

**problem**: JSON_OBJECTAGG and JSON_ARRAYAGG are col_name keywords, so they are columnrefs unless followed by '('.

**procedure**:

With LA2=='(', parse the aggregate. JSON_OBJECTAGG takes exactly one json_name_and_value (there is no legacy list, so ',' is an error), then optional NULL|ABSENT ON NULL, optional WITH|WITHOUT UNIQUE [KEYS], optional RETURNING, and ')'. JSON_ARRAYAGG takes a json_value_expr, then optional ORDER BY sortby_list, optional NULL|ABSENT ON NULL, optional RETURNING, and ')'. After either, only FILTER and OVER may follow.

**lookahead**: LA(2)

##### examples (2)

- SELECT json_arrayagg(x ORDER BY x NULL ON NULL) FILTER (WHERE x > 0) OVER () FROM t
- SELECT json_objectagg(k, v) FROM t  -- error at ','

#### decisionPoints [37]

**nonterminal**: target_el

**line**: 17549

**problem**:

After an a_expr, some bare-label keywords also continue an a_expr: AND, OR, IS, LIKE, ILIKE, SIMILAR, BETWEEN, IN_P, COLLATE, AT and OPERATOR. Such a keyword may be the column label or the next operator. Bison shifts it and decides on the following token (states 2152, 2412, 2326, 2354, 2300, 2500, 2168, 2305, 2192, 2161, 2409).

**procedure**:

If cur=='*', it is a star target. Otherwise parse the a_expr with a target flag on its OUTERMOST operator loop only. When that loop meets one of these keywords T and no nonassoc violation applies, T is the BareColLabel if and only if LA2 is in FOLLOW_T = {EOF, ',', ')', ';', FROM, INTO, WHERE, GROUP_P, HAVING, WINDOW, UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, ON, RETURNING, WITH, CREATE, GRANT, FORMAT_LA}. Otherwise T is the operator. Inner loops (operands of tighter-binding pending operators, for example under AND, OR, NOT, '+' or '=') always take T as the operator. After the a_expr: AS takes a ColLabel; an IDENT or any other bare_label_keyword is a BareColLabel; otherwise there is no label.

**lookahead**: LA(2)

##### examples (3)

- SELECT 1 is, 2 and, 3 collate FROM t  -- three labels
- SELECT true AND false IS  -- error at end of input
- SELECT 1 + 1 collate  -- error at end of input

#### decisionPoints [38]

**nonterminal**: opt_target_list

**line**: 17540

**problem**: The target list may be empty.

**procedure**:

Parse a target_list if and only if cur=='*' or cur is in FIRST(a_expr). FIRST(a_expr) is disjoint from the tokens that can follow (INTO, FROM, WHERE, ..., ')', EOF), so one token of lookahead decides.

**lookahead**: LA(1)

##### examples (3)

- SELECT
- SELECT FROM t
- SELECT ALL * FROM t

#### decisionPoints [39]

**nonterminal**: qualified_name

**line**: 17607

**problem**:

A qualified_name is parsed with the full indirection syntax and validated afterwards. In FROM it shares its prefix with func_name (state 4312).

**procedure**:

Parse a ColId and its indirection greedily, exactly as for columnref. If the caller allows a func_name here (FROM) and cur=='(', it is a func_name. Otherwise check immediately. If any element is '.*' or a subscript, report 'syntax error' at cur (check_qualified_name). Else, if there are more than 3 names, report 'improper qualified name (too many dotted names)' at the ColId. Then return to the caller.

**lookahead**: LA(1) after the indirection

##### examples (3)

- SELECT * FROM a.b.c.d  -- improper qualified name
- SELECT * FROM pg_class.*  -- syntax error at end of input
- INSERT INTO s.t[1] VALUES (1)  -- syntax error at VALUES

#### decisionPoints [40]

**nonterminal**: opt_wait_with_clause

**line**: 16646

**problem**:

An optional WITH option list at the end of the statement. The lexer filter turns WITH before TIME or ORDINALITY into WITH_LA.

**procedure**:

After WAIT FOR LSN_P SCONST: if cur==WITH, parse '(' utility_option_list ')'. Otherwise the statement ends at ';' or EOF. WITH_LA (as in WITH TIME ...) is a syntax error at WITH.

**lookahead**: LA(1)

##### examples (2)

- WAIT FOR LSN '0/306EE20' WITH (timeout '10s')
- WAIT FOR LSN 1  -- error at 1


### precedenceUses (10)

#### precedenceUses [1]

**line**: 16744

**rule**: opt_existing_window_name: /*EMPTY*/ %prec Op

**prec**: Op (893) > PARTITION, RANGE, ROWS, GROUPS (IDENT level, 891)

**effect**:

The shift/reduce conflict in state 4251 resolves as reduce, so these four keywords are never an existing window name inside a window specification. OVER (rows) is a syntax error at ')', while OVER rows and WINDOW rows AS () stay valid.

#### precedenceUses [2]

**line**: 16855

**rule**: frame_bound: UNBOUNDED PRECEDING | UNBOUNDED FOLLOWING versus reducing unreserved_keyword: UNBOUNDED

**prec**: UNBOUNDED (890) < PRECEDING, FOLLOWING (891)

**effect**:

State 6098 shifts, so UNBOUNDED PRECEDING/FOLLOWING is always the keyword bound. A column named unbounded can only serve as an offset inside a longer expression or when quoted.

#### precedenceUses [3]

**line**: 16809

**rule**: frame_extent: BETWEEN frame_bound AND frame_bound versus col_name_keyword: BETWEEN

**prec**: rule precedence BETWEEN (841, %nonassoc) against the lookahead token

**effect**:

In state 6096: shift (frame BETWEEN) on PRECEDING, FOLLOWING, '+', '-', Op, OPERATOR and AT; reduce (BETWEEN is a column) on IS, ISNULL and NOTNULL; explicit error on BETWEEN, LIKE, ILIKE, SIMILAR and NOT_LA.

#### precedenceUses [4]

**line**: 16956

**rule**: qual_Op / qual_all_Op: OPERATOR '(' any_operator ')' versus unreserved_keyword: OPERATOR

**prec**: OPERATOR (893) < '(' (902)

**effect**:

States 1342 and 4583 shift, so 'OPERATOR (' at the start of an expression, and in def_arg, is always the operator syntax. A function named operator cannot be called unqualified: SELECT operator(1) fails at 1.

#### precedenceUses [5]

**line**: 17433

**rule**: json_predicate_type_constraint: JSON %prec UNBOUNDED

**prec**: UNBOUNDED (890) < VALUE_P, OBJECT_P, SCALAR (891)

**effect**:

State 3409 shifts, so after IS [NOT] JSON these words are always the item type and never a bare column label. ARRAY is reserved and causes no conflict.

#### precedenceUses [6]

**line**: 17447

**rule**: json_key_uniqueness_constraint_opt: WITH UNIQUE %prec UNBOUNDED, and WITHOUT UNIQUE %prec UNBOUNDED (17449)

**prec**: UNBOUNDED (890) < KEYS (891)

**effect**: States 4768 and 4769 shift KEYS, so the noise word is always consumed and never becomes a label.

#### precedenceUses [7]

**line**: 17450

**rule**: json_key_uniqueness_constraint_opt: /*EMPTY*/ %prec UNBOUNDED

**prec**: UNBOUNDED (890) < WITH, WITHOUT (891)

**effect**:

State 3420 shifts, so WITH or WITHOUT right after IS [NOT] JSON [type] always starts the uniqueness clause. For example, CREATE TABLE t AS SELECT x IS JSON WITH DATA fails at DATA.

#### precedenceUses [8]

**line**: 15298

**rule**: a_expr: a_expr LIKE|ILIKE|SIMILAR TO a_expr (reduce) versus shifting ESCAPE (other chunk, affects substr_list 17168)

**prec**: LIKE/ILIKE/SIMILAR (841) < ESCAPE (842)

**effect**:

An ESCAPE directly after such a pattern binds to that operator. Inside the SIMILAR form of substr_list this takes the substring's ESCAPE ('substring(a similar b like c escape d)' fails at ')'). In target_el, an ESCAPE after LIKE is never a label.

#### precedenceUses [9]

**line**: 15254

**rule**: binary/prefix a_expr rules (15250-15291) versus bare-label operator keywords (IS, COLLATE, AT, AND, OR, LIKE, ...)

**prec**: operator levels at gram.y 834-904

**effect**:

When such a keyword binds tighter than the pending operator, it is shifted into that operator's operand, where target_el's BareColLabel alternative does not exist. So 'SELECT true AND false IS' and 'SELECT 1 + 1 collate' fail at end of input, while 'SELECT 1 is' labels the column.

#### precedenceUses [10]

**line**: 15588

**rule**: a_expr: a_expr subquery_Op sub_type select_with_parens | '(' a_expr ')' %prec Op (15600)

**prec**: Op

**effect**:

These %prec annotations resolve no conflict; Bison reports none. Both rules are reduced in consistent states (4243, 5335), so 'a op ANY(...)' behaves as a finished operand.


### actionChecks (13)

#### actionChecks [1]

**line**: 16797

**nonterminal**: frame_extent

**message**: frame start cannot be UNBOUNDED FOLLOWING

**sqlstate**: 42P20

**position**: @1: first token of the single bound (UNBOUNDED)

**condition**:

frame_extent: frame_bound where the bound is UNBOUNDED FOLLOWING (no BETWEEN). Raised on reduction in consistent state 6101, before any later token is read.

#### actionChecks [2]

**line**: 16802

**nonterminal**: frame_extent

**message**: frame starting from following row cannot end with current row

**sqlstate**: 42P20

**position**: @1: first token of the offset a_expr

**condition**: A single bound '<expr> FOLLOWING', whose implicit end is CURRENT ROW. Raised before the next token is read.

#### actionChecks [3]

**line**: 16821

**nonterminal**: frame_extent

**message**: frame start cannot be UNBOUNDED FOLLOWING

**sqlstate**: 42P20

**position**: @2: first token of the first bound

**condition**:

BETWEEN UNBOUNDED FOLLOWING AND ...; this is the first BETWEEN check. Raised in consistent state 6434 without reading a lookahead.

#### actionChecks [4]

**line**: 16826

**nonterminal**: frame_extent

**message**: frame end cannot be UNBOUNDED PRECEDING

**sqlstate**: 42P20

**position**: @4: first token of the second bound

**condition**: BETWEEN ... AND UNBOUNDED PRECEDING; second check, so it also fires for CURRENT ROW or FOLLOWING starts.

#### actionChecks [5]

**line**: 16832

**nonterminal**: frame_extent

**message**: frame starting from current row cannot have preceding rows

**sqlstate**: 42P20

**position**: @4: first token of the second bound

**condition**: BETWEEN CURRENT ROW AND <expr> PRECEDING; third check.

#### actionChecks [6]

**line**: 16839

**nonterminal**: frame_extent

**message**: frame starting from following row cannot have preceding rows

**sqlstate**: 42P20

**position**: @4: first token of the second bound

**condition**: BETWEEN <expr> FOLLOWING AND (<expr> PRECEDING | CURRENT ROW); fourth check.

#### actionChecks [7]

**line**: 17377

**nonterminal**: json_format_clause

**message**: unrecognized JSON encoding: %s

**sqlstate**: 22023

**position**: @4: the name token after ENCODING

**condition**:

FORMAT JSON ENCODING name where name is not case-insensitively utf8, utf16 or utf32. The %s is the ColId string: downcased identifier, quoted text verbatim, or keyword in lower case. Raised on reduction in state 5597 without reading a lookahead.

#### actionChecks [8]

**line**: 17702

**nonterminal**: AexprConst

**message**: type modifier cannot have parameter name

**sqlstate**: 42601

**position**: arg->location: first token (param_name) of the first named argument in list order

**condition**:

func_name '(' func_arg_list opt_sort_clause ')' Sconst (typed literal with typmods) where an argument is 'name := expr' or 'name => expr'. Raised right after the Sconst (consistent state 5347).

#### actionChecks [9]

**line**: 17708

**nonterminal**: AexprConst

**message**: type modifier cannot have ORDER BY

**sqlstate**: 42601

**position**: @4: the ORDER token

**condition**: The same production with a non-empty ORDER BY inside the parentheses and no named arguments.

#### actionChecks [10]

**line**: 17232

**nonterminal**: columnref (makeColumnRef gram.y 19073, check_indirection 19248)

**message**:

parser_yyerror("improper use of \"*\"") -> 'improper use of "*" at or near "<tok>"' or 'improper use of "*" at end of input'

**sqlstate**: 42601

**position**: The lookahead token after the columnref, which state 2624 fetches before reducing.

**condition**:

An indirection element '.*' that is not the last element, either before the first subscript or in the subscripted tail (a.*.b, a.*[1], a[1].*.b).

#### actionChecks [11]

**line**: 17614

**nonterminal**: qualified_name (makeRangeVarFromQualifiedName -> check_qualified_name gram.y 19211)

**message**: parser_yyerror("syntax error") -> 'syntax error at or near "<tok>"' or 'syntax error at end of input'

**sqlstate**: 42601

**position**: The token after the qualified_name (states 1434/4312 fetch it).

**condition**:

The indirection contains '.*' or a subscript, as in FROM t.* or INSERT INTO s.t[1]. Checked before the dotted-name count.

#### actionChecks [12]

**line**: 17614

**nonterminal**: qualified_name (makeRangeVarFromQualifiedName gram.y 19699)

**message**: improper qualified name (too many dotted names): %s

**sqlstate**: 42601

**position**: @1: the leading ColId

**condition**: A ColId plus 3 or more '.name' elements. The %s is all names joined with '.', unquoted (NameListToString).

#### actionChecks [13]

**line**: 17643

**nonterminal**: func_name (check_func_name gram.y 19228)

**message**: parser_yyerror("syntax error") -> 'syntax error at or near "<tok>"'

**sqlstate**: 42601

**position**: The token after the func_name: '(' or the SCONST in expressions, or whatever follows in DDL.

**condition**:

func_name of the form ColId indirection where the indirection contains '.*' or a subscript, for example a[1](2), a.*(1), or a.b[1] 'x'.


### notices (0)


### crossRefs (21)

- a_expr (15215)
- b_expr (15726)
- c_expr (15791)
- ColId (17930)
- ColLabel (17953)
- BareColLabel (17963)
- type_function_name (17937)
- param_name (8715)
- any_operator (9251)
- utility_option_list (1164)
- sort_clause (13496)
- opt_sort_clause (13491)
- sortby_list (13500)
- Typename (14729)
- ConstTypename (14805)
- ConstInterval (15094)
- opt_interval (15108)
- Iconst (17750)
- Sconst (17751)
- keyword categories: unreserved_keyword (17983), col_name_keyword (18331), type_func_name_keyword (18407), reserved_keyword (18439), bare_label_keyword (18529)
- consumers: func_application (15928), func_expr (16017), func_expr_windowless (16074), func_expr_common_subexpr (16083), xmltable (14405), json_table (14573), simple_select (13200), sortby (13505), def_arg (6642), a_expr rules using row/subquery_Op/unicode_normal_form/json_predicate_type_constraint (15432, 15588, 15641, 15664)

### tests (30)

#### tests [1]

**sql**: SELECT sum(x) OVER (ORDER BY x ROWS UNBOUNDED FOLLOWING) FROM (VALUES (1)) v(x)

**expect**: reject

**reason**: 42P20 'frame start cannot be UNBOUNDED FOLLOWING' at UNBOUNDED (frame_extent 16797).

#### tests [2]

**sql**: SELECT sum(x) OVER (ORDER BY x ROWS 1 FOLLOWING EXCLUDE bogus) FROM (VALUES (1)) v(x)

**expect**: reject

**reason**:

42P20 'frame starting from following row cannot end with current row' at '1'. The action fires in consistent state 6101, before the bad token 'bogus' is read.

#### tests [3]

**sql**: SELECT sum(x) OVER (ORDER BY x ROWS BETWEEN 1 FOLLOWING AND CURRENT ROW) FROM (VALUES (1)) v(x)

**expect**: reject

**reason**: 42P20 'frame starting from following row cannot have preceding rows' at CURRENT (@4).

#### tests [4]

**sql**: SELECT sum(x) OVER (ORDER BY x ROWS BETWEEN + 1 PRECEDING AND CURRENT ROW) FROM (VALUES (1)) v(x)

**expect**: accept

**reason**: BETWEEN followed by '+' is shifted as the frame BETWEEN (state 6096, BETWEEN < '+').

#### tests [5]

**sql**: SELECT sum(x) OVER (ROWS between PRECEDING) FROM (VALUES (1)) v(x)

**expect**: reject

**reason**:

Syntax error at or near ')'. PRECEDING after BETWEEN forces the BETWEEN form and becomes a columnref, so PRECEDING/FOLLOWING is then missing.

#### tests [6]

**sql**: SELECT sum(x) OVER (ROWS BETWEEN LIKE PRECEDING AND CURRENT ROW) FROM (VALUES (1)) v(x)

**expect**: reject

**reason**: Syntax error at or near 'LIKE', an explicit %nonassoc error in state 6096.

#### tests [7]

**sql**: SELECT count(*) OVER (rows) FROM (VALUES (1)) v(x) WINDOW rows AS ()

**expect**: reject

**reason**: Syntax error at or near ')'. ROWS cannot be an existing window name (%prec Op), so it starts a frame clause.

#### tests [8]

**sql**: SELECT count(*) OVER rows FROM (VALUES (1)) v(x) WINDOW rows AS ()

**expect**: accept

**reason**: OVER ColId and window_definition ColId both accept the unreserved keyword ROWS.

#### tests [9]

**sql**: SELECT a.*.b FROM (VALUES (1)) a(b)

**expect**: reject

**reason**: 42601 'improper use of "*" at or near "FROM"' from makeColumnRef, reported at the lookahead token.

#### tests [10]

**sql**: SELECT * FROM a.b.c.d

**expect**: reject

**reason**: 42601 'improper qualified name (too many dotted names): a.b.c.d' with the cursor at 'a'.

#### tests [11]

**sql**: SELECT * FROM pg_class.*

**expect**: reject

**reason**: 42601 'syntax error at end of input' from check_qualified_name; the grammar's indirection accepts '.*'.

#### tests [12]

**sql**: SELECT foo(x := 1) 'bar'

**expect**: reject

**reason**: 42601 'type modifier cannot have parameter name' at 'x'.

#### tests [13]

**sql**: SELECT foo(1 ORDER BY 2) 'bar'

**expect**: reject

**reason**: 42601 'type modifier cannot have ORDER BY' at 'ORDER'.

#### tests [14]

**sql**: SELECT json_serialize('{}' FORMAT JSON ENCODING latin1)

**expect**: reject

**reason**: 22023 'unrecognized JSON encoding: latin1' at 'latin1'.

#### tests [15]

**sql**: SELECT 1 is, 2 and, 3 collate, 4 format FROM (VALUES (1)) v(x)

**expect**: accept

**reason**: Bare-label keywords followed by ',' or FROM become column labels (states 2326, 2152, 2192, 2283).

#### tests [16]

**sql**: SELECT true AND false IS

**expect**: reject

**reason**:

Syntax error at end of input. IS binds tighter than AND, so it is shifted into AND's right operand, where no label alternative exists.

#### tests [17]

**sql**: SELECT x FROM (VALUES (1)) v(x) WHERE x = ANY (ARRAY[1]) = true

**expect**: accept

**reason**: 'x = ANY(...)' is a finished a_expr, and the following '=' applies to it.

#### tests [18]

**sql**: SELECT x FROM (VALUES (1)) v(x) WHERE true = x = ANY (ARRAY[1])

**expect**: reject

**reason**: Syntax error at or near '=' (the second one). The nonassoc '=' is decided before ANY is seen.

#### tests [19]

**sql**: SELECT 'abc' SIMILAR TO ANY (ARRAY['a%'])

**expect**: reject

**reason**: Syntax error at or near 'ANY': SIMILAR TO is not a subquery_Op.

#### tests [20]

**sql**: SELECT json_object('a'::text VALUE 1)

**expect**: reject

**reason**: Syntax error at or near 'VALUE': only a bare c_expr may precede VALUE.

#### tests [21]

**sql**: SELECT json_object('a' || 'b' : 1, k VALUE 2) FROM (VALUES ('x')) v(k)

**expect**: accept

**reason**: The 'a_expr :' and 'c_expr VALUE' forms can be mixed in one key/value list.

#### tests [22]

**sql**: SELECT operator(1)

**expect**: reject

**reason**: Syntax error at or near '1'. 'OPERATOR (' always starts OPERATOR(any_operator) (state 1342).

#### tests [23]

**sql**: SELECT xmlexists('//a' PASSING BY REF BY REF '<a/>')

**expect**: reject

**reason**:

Syntax error at or near the second 'REF'. After the leading mechanism, BY is a columnref c_expr, and REF cannot follow it.

#### tests [24]

**sql**: SELECT lag(1) IGNORE NULLS FIRST OVER ()

**expect**: reject

**reason**: Syntax error at or near 'NULLS': NULLS before FIRST is filtered to NULLS_LA.

#### tests [25]

**sql**: SELECT extract(value FROM now())

**expect**: reject

**reason**: Syntax error at or near 'value': extract_arg accepts only IDENT, six datetime keywords, or a string constant.

#### tests [26]

**sql**: SELECT substring('abc' similar 'a' like 'b' escape '#')

**expect**: reject

**reason**:

Syntax error at or near ')'. ESCAPE binds to the inner LIKE (LIKE < ESCAPE), so the substring SIMILAR form has no ESCAPE left.

#### tests [27]

**sql**: SELECT ARRAY[[1,2], ARRAY[3,4]]

**expect**: reject

**reason**: Syntax error at or near the second 'ARRAY': array_expr_list elements must be bracketed sub-arrays.

#### tests [28]

**sql**: CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA

**expect**: reject

**reason**:

Syntax error at or near 'DATA'. WITH after IS JSON is always shifted into json_key_uniqueness_constraint_opt (state 3420).

#### tests [29]

**sql**: SELECT 1 format json

**expect**: reject

**reason**:

Syntax error at or near 'format'. FORMAT before JSON becomes FORMAT_LA, which is not a bare label and cannot follow a target.

#### tests [30]

**sql**: WAIT FOR LSN 1

**expect**: reject

**reason**: Syntax error at or near '1': WaitStmt requires a string constant for the LSN.


### notes (16)

- Evidence: claims about the automaton were checked with Bison 3.8.2 on REL_19 gram.y (bison --report=state,lookaheads,solved, 6574 states). In this chunk, only these states have precedence-resolved conflicts: 4251 (window name), 6098 (UNBOUNDED), 6096 (frame BETWEEN), 1342 and 4583 (OPERATOR '('), and 3409, 3420, 4768, 4769 (IS JSON). Everything else in 16549-17749 is conflict-free LALR(1). The cited state numbers come from that run. The tests have not been run against a server.
- Action timing: frame_extent (states 6101/6434), json_format_clause with ENCODING (5597), the typmod typed literal in AexprConst (5347) and a_expr 'row OVERLAPS row' (3448) are reduced in consistent states without fetching a lookahead. Their ereports therefore fire before any later token is examined, and a later syntax error never wins. columnref, func_name and qualified_name with indirection are reduced only after the following token has been fetched (states 2624, 1057, 1434, 4312), so their parser_yyerror reports that token.
- parser_yyerror text is '<msg> at or near "<raw source text of the token>"' or '<msg> at end of input', with SQLSTATE 42601. The cursor is the 1-based character position of that token. The quoted text is the raw lexeme: string literals keep their quotes and identifiers keep their original case and quotes. check_qualified_name and check_func_name use the message 'syntax error', which looks the same as an ordinary grammar error.
- Locations: YYLLOC_DEFAULT (gram.y 72) takes the first RHS symbol whose location is >= 0. So @n is the first token of symbol n, and empty optional clauses have no location (-1). For frame bounds, @ is the first token of the bound's a_expr, for example '(' or '-'.
- FOLLOW_T for bare labels after a target a_expr (state 1384 lookahead set): EOF, ',', ')', ';', FROM, INTO, WHERE, GROUP_P, HAVING, WINDOW, UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, ON, RETURNING, WITH, CREATE, GRANT, FORMAT_LA. If LA2 is in neither this set nor the operator continuation, Bison reports the error at LA2 under either interpretation. NOT, NULL, ESCAPE, FORMAT, JSON, VALUE, ROW, SELECT and TABLE are plain bare labels after a target. For example, 'SELECT 1 null' labels the column 'null', and 'SELECT 1 NOT NULL' fails at NULL.
- Keywords that are not bare labels make the optional suffixes LL(1): WITHIN, FILTER, IGNORE, RESPECT and OVER after calls; YEAR through SECOND in opt_interval; VARYING; PRECISION; WITH; WITHOUT; ARRAY. They can never become labels, so 'SELECT f() over' is a syntax error at end of input.
- Special forms introduced by a col_name keyword followed by '(' (SUBSTRING, OVERLAY, TRIM, POSITION, EXTRACT, NORMALIZE, XML*, JSON*, COALESCE, ...) are func_expr_common_subexpr. They take no WITHIN GROUP, FILTER, IGNORE NULLS or OVER: 'SELECT substring('a', 1) OVER ()' fails at OVER. Their plain-call fallbacks allow no VARIADIC, ALL, DISTINCT, ORDER BY or '*'. A schema-qualified name gives an ordinary call.
- Subquery comparisons: 'a op ANY(...)' is a finished a_expr. 'x = ANY(arr)::text' parses as '(x = ANY(arr))::text', and 'a = ANY(b) = c' as '(a = ANY(b)) = c'. 'a = b = ANY(c)' fails at the second '=' because nonassoc is decided at the operator token. 'x = ANY((SELECT ...))' with doubled parentheses is still the subquery form.
- Interplay with the token filter: FORMAT before JSON is FORMAT_LA everywhere, so 'SELECT 1 format json' fails while 'SELECT 1 format' labels the column. 'IGNORE NULLS FIRST' fails at NULLS (NULLS_LA). NOT before BETWEEN, IN, LIKE, ILIKE or SIMILAR is NOT_LA, which is never a bare label and is an explicit error right after the frame BETWEEN. Plain WITH/WITHOUT start the JSON wrapper and uniqueness clauses, because a Typename only absorbs WITH_LA/WITHOUT_LA before TIME.
- OVERLAPS (gram.y 15432, other chunk) raises 42601 'wrong number of parameters on left side of OVERLAPS expression' or '... right side ...' at @1/@3, the first token of the offending row. It fires right after the right row: SELECT (1,2) OVERLAPS ROW(3) fails at ROW. Rows take no indirection: '(1,2).x' and 'ROW(1).x' fail at '.'.
- AexprConst: a generic typed literal 'name 'lit'' accepts any type_function_name or ColId-indirection name, including unreserved and type_func_name keywords. 'left 'x'' parses as a literal, and so does JSON_OBJECT(KEY 'a' VALUE 1), whose key is a literal of type key; the KEY c_expr VALUE syntax at 17462 is commented out. col_name keywords form typed literals only through their ConstTypename productions. INTERVAL '(' p ')' 'lit' takes no trailing interval fields.
- Lists: a ',' after a list element always continues the list, except in '(' expr_list ',' a_expr ')' (row/implicit_row) and 'func_arg_list ',' VARIADIC', where the comma is shared with the parent (Bison states 3388, 4795, 4865, 3057).
- ColId versus ColLabel: window names, existing-window references, columnref heads, qualified_name and func_name heads, and name all use ColId, so reserved and type_func_name keywords are rejected there. attr_name after '.', labels after AS, and json_argument labels accept every keyword. func_arg_expr parameter names use type_function_name, so col_name keywords are not allowed there.
- frameOptions encoding (parsenodes.h 610-639): START_x << 1 equals END_x. The BETWEEN checks run in this order: start UNBOUNDED FOLLOWING; end UNBOUNDED PRECEDING; CURRENT ROW start with a PRECEDING end; FOLLOWING start with a PRECEDING or CURRENT ROW end.
- These chunk constructs are new in 19: WaitStmt and null_treatment. The func_expr checks tied to within_group_clause (cannot use multiple ORDER BY clauses / DISTINCT / VARIADIC with WITHIN GROUP, gram.y 16029-16045) are raw-parser errors, but they belong to the func_expr chunk.
- There are no WARNING or NOTICE ereports in 16549-17749, and the makefuncs helpers called here (makeJsonFormat, makeJsonBehavior, makeJsonKeyValue, makeJsonValueExpr, makeTypeNameFromNameList) raise no errors.
