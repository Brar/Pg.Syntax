# Grammar spec, chunk 14: `xml_root_version` … `AexprConst`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 14](../planning/workflows/gram19-rd-spec/agents/14-spec-14-xml-root-version.md) and its adversarial review [verify 14](../planning/workflows/gram19-rd-spec/agents/29-verify-14-xml-root-version.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-14-nn`, `PREC-14-nn`, `CHK-14-nn`, `T-14-nnn`, `N-14-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **93 nonterminals** (gram.y lines 16549–17652), 41 decision procedures, 10 precedence entries, 13 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `xml_root_version`

gram.y 16549 · role: option

- **Summary:** XMLROOT version argument: VERSION a_expr, or VERSION NO VALUE meaning no version (NULL constant).
- **Node mapping:** XmlRootVersionSyntax (VERSION + ExpressionSyntax | VERSION NO VALUE tokens)
- **FIRST:** VERSION_P

### `opt_xml_root_standalone`

gram.y 16555 · role: option

- **Summary:** Optional ', STANDALONE YES | NO | NO VALUE' in XMLROOT; omitted means XML_STANDALONE_OMITTED.
- **Node mapping:** XmlRootStandaloneSyntax (optional)
- **FIRST:** ',' (then STANDALONE_P); empty before ')'

### `xml_attributes`

gram.y 16565 · role: clause

- **Summary:** XMLATTRIBUTES ( labeled_expr_list ) inside XMLELEMENT.
- **Node mapping:** XmlAttributesSyntax
- **FIRST:** XMLATTRIBUTES (col_name_keyword; only when followed by '(')

### `labeled_expr_list`

gram.y 16568 · role: list

- **Summary:** Comma-separated labeled expressions of XMLATTRIBUTES / XMLFOREST.
- **Node mapping:** SeparatedSyntaxList\<XmlLabeledExpressionSyntax>
- **FIRST:** FIRST(a_expr)

### `labeled_expr`

gram.y 16572 · role: expression

- **Summary:** a_expr with optional AS ColLabel; no bare-label form.
- **Node mapping:** XmlLabeledExpressionSyntax (Expression, optional AS token, optional label token)
- **FIRST:** FIRST(a_expr)

### `document_or_content`

gram.y 16590 · role: keyword-category

- **Summary:** DOCUMENT or CONTENT for XMLPARSE, XMLSERIALIZE and SET XML OPTION.
- **Node mapping:** token
- **FIRST:** DOCUMENT_P | CONTENT_P

### `xml_indent_option`

gram.y 16594 · role: option

- **Summary:** XMLSERIALIZE trailing INDENT | NO INDENT | empty (false).
- **Node mapping:** XmlIndentOptionSyntax (optional NO token + INDENT token), optional
- **FIRST:** INDENT | NO; empty before ')'

### `xml_whitespace_option`

gram.y 16599 · role: option

- **Summary:** XMLPARSE trailing PRESERVE WHITESPACE | STRIP WHITESPACE | empty (false).
- **Node mapping:** XmlWhitespaceOptionSyntax, optional
- **FIRST:** PRESERVE | STRIP_P; empty before ')'

### `xmlexists_argument`

gram.y 16605 · role: clause

- **Summary:** PASSING [BY REF|VALUE] c_expr [BY REF|VALUE] for XMLEXISTS and XMLTABLE; mechanisms are noise.
- **Node mapping:** XmlPassingClauseSyntax (PASSING, optional leading mech, ExpressionSyntax, optional trailing mech)
- **FIRST:** PASSING

### `xml_passing_mech`

gram.y 16624 · role: option

- **Summary:** Noise passing mechanism BY REF or BY VALUE.
- **Node mapping:** XmlPassingMechanismSyntax (BY + REF|VALUE token)
- **FIRST:** BY

### `WaitStmt`

gram.y 16635 · role: statement

- **Summary:** WAIT FOR LSN 'lsn' [WITH (options)] (new in PG 19); LSN must be a string constant.
- **Node mapping:** WaitForLsnStatementSyntax
- **FIRST:** WAIT

### `opt_wait_with_clause`

gram.y 16646 · role: option

- **Summary:** Optional WITH ( utility_option_list ) of WAIT FOR LSN.
- **Node mapping:** UtilityOptionsClauseSyntax (WITH '(' SeparatedSyntaxList\<UtilityOptionSyntax> ')'), optional
- **FIRST:** WITH; empty at statement end

### `within_group_clause`

gram.y 16654 · role: clause

- **Summary:** WITHIN GROUP ( ORDER BY ... ) for ordered-set aggregates; empty allowed.
- **Node mapping:** WithinGroupClauseSyntax, optional
- **FIRST:** WITHIN

### `filter_clause`

gram.y 16659 · role: clause

- **Summary:** FILTER ( WHERE a_expr ) aggregate filter; empty allowed.
- **Node mapping:** FilterClauseSyntax, optional
- **FIRST:** FILTER

### `null_treatment`

gram.y 16668 · role: option

- **Summary:** IGNORE NULLS | RESPECT NULLS for window functions (new in 19); empty allowed.
- **Node mapping:** NullTreatmentClauseSyntax, optional
- **FIRST:** IGNORE_P | RESPECT_P

### `window_clause`

gram.y 16674 · role: clause

- **Summary:** SELECT's WINDOW name AS (spec) [, ...] clause; empty allowed.
- **Node mapping:** WindowClauseSyntax, optional
- **FIRST:** WINDOW

### `window_definition_list`

gram.y 16679 · role: list

- **Summary:** Comma-separated window definitions.
- **Node mapping:** SeparatedSyntaxList\<WindowDefinitionSyntax>
- **FIRST:** ColId

### `window_definition`

gram.y 16685 · role: clause

- **Summary:** ColId AS window_specification.
- **Node mapping:** WindowDefinitionSyntax
- **FIRST:** ColId

### `over_clause`

gram.y 16695 · role: clause

- **Summary:** OVER (window_specification) | OVER window_name | empty.
- **Node mapping:** OverClauseSyntax (OVER + WindowSpecificationSyntax | name token), optional
- **FIRST:** OVER

### `window_specification`

gram.y 16715 · role: clause

- **Summary:** ( [existing window] [PARTITION BY] [ORDER BY] [frame] ).
- **Node mapping:** WindowSpecificationSyntax
- **FIRST:** '('

### `opt_existing_window_name`

gram.y 16743 · role: name

- **Summary:** Optional referenced window name; PARTITION/RANGE/ROWS/GROUPS excluded by %prec Op on the empty rule.
- **Node mapping:** inline optional name token in WindowSpecificationSyntax
- **FIRST:** ColId except PARTITION, RANGE, ROWS, GROUPS

### `opt_partition_clause`

gram.y 16747 · role: clause

- **Summary:** PARTITION BY expr_list; empty allowed.
- **Node mapping:** WindowPartitionClauseSyntax, optional
- **FIRST:** PARTITION

### `opt_frame_clause`

gram.y 16755 · role: clause

- **Summary:** RANGE|ROWS|GROUPS frame_extent [exclusion]; empty gives default frame.
- **Node mapping:** WindowFrameClauseSyntax, optional
- **FIRST:** RANGE | ROWS | GROUPS

### `frame_extent`

gram.y 16791 · role: clause

- **Summary:** Single start bound or BETWEEN bound AND bound; action rejects invalid bound combinations.
- **Node mapping:** FrameExtentSyntax (closed: SingleFrameExtentSyntax, BetweenFrameExtentSyntax)
- **FIRST:** BETWEEN | UNBOUNDED | CURRENT_P | FIRST(a_expr)

### `frame_bound`

gram.y 16854 · role: clause

- **Summary:** UNBOUNDED PRECEDING/FOLLOWING, CURRENT ROW, or a_expr PRECEDING/FOLLOWING.
- **Node mapping:** FrameBoundSyntax (closed: UnboundedFrameBoundSyntax, CurrentRowFrameBoundSyntax, OffsetFrameBoundSyntax)
- **FIRST:** UNBOUNDED | CURRENT_P | FIRST(a_expr)

### `opt_window_exclusion_clause`

gram.y 16902 · role: option

- **Summary:** EXCLUDE CURRENT ROW | GROUP | TIES | NO OTHERS; empty allowed.
- **Node mapping:** FrameExclusionClauseSyntax, optional
- **FIRST:** EXCLUDE

### `row`

gram.y 16921 · role: expression

- **Summary:** Row operand of OVERLAPS: ROW(list), ROW(), or (a, b, ...) with at least two items.
- **Node mapping:** inline: operands of OverlapsExpressionSyntax are RowConstructorExpressionSyntax
- **FIRST:** ROW | '('

### `explicit_row`

gram.y 16926 · role: expression

- **Summary:** ROW ( [expr_list] ) row constructor (c_expr).
- **Node mapping:** RowConstructorExpressionSyntax (ROW token present)
- **FIRST:** ROW (only when followed by '(')

### `implicit_row`

gram.y 16930 · role: expression

- **Summary:** ( a_expr , a_expr [, ...] ) row constructor without ROW (c_expr).
- **Node mapping:** RowConstructorExpressionSyntax (ROW token absent)
- **FIRST:** '('

### `sub_type`

gram.y 16933 · role: keyword-category

- **Summary:** ANY | SOME | ALL quantifier of subquery or array comparisons.
- **Node mapping:** token
- **FIRST:** ANY | SOME | ALL

### `all_Op`

gram.y 16938 · role: keyword-category

- **Summary:** Any single operator token: Op or MathOp.
- **Node mapping:** token
- **FIRST:** Op | MathOp tokens

### `MathOp`

gram.y 16942 · role: keyword-category

- **Summary:** Built-in operator tokens + - \* / % ^ \< > = \<= >= \<> (NOT_EQUALS also lexes '!=').
- **Node mapping:** token
- **FIRST:** '+' '-' '\*' '/' '%' '^' '\<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS

### `qual_Op`

gram.y 16956 · role: name

- **Summary:** Generic operator: Op token or OPERATOR(schema.op).
- **Node mapping:** OperatorNameSyntax (closed: SimpleOperatorNameSyntax token, QualifiedOperatorNameSyntax OPERATOR '(' any_operator ')')
- **FIRST:** Op | OPERATOR

### `qual_all_Op`

gram.y 16962 · role: name

- **Summary:** qual_Op plus MathOp tokens; used by ORDER BY USING and definition args.
- **Node mapping:** OperatorNameSyntax
- **FIRST:** Op | MathOp tokens | OPERATOR

### `subquery_Op`

gram.y 16969 · role: name

- **Summary:** Operator before ANY/SOME/ALL: all_Op, OPERATOR(...), [NOT] LIKE, [NOT] ILIKE (no SIMILAR TO).
- **Node mapping:** OperatorNameSyntax (+ KeywordOperatorNameSyntax for [NOT] LIKE/ILIKE)
- **FIRST:** all_Op tokens | OPERATOR | LIKE | ILIKE | NOT_LA

### `expr_list`

gram.y 16992 · role: list

- **Summary:** Comma-separated a_exprs.
- **Node mapping:** SeparatedSyntaxList\<ExpressionSyntax>
- **FIRST:** FIRST(a_expr)

### `func_arg_list`

gram.y 17003 · role: list

- **Summary:** Comma-separated function arguments, positional or named.
- **Node mapping:** SeparatedSyntaxList\<FunctionArgumentSyntax>
- **FIRST:** FIRST(a_expr)

### `func_arg_expr`

gram.y 17013 · role: expression

*Corrected by review item R-13-OC-8.*

- **Summary:** a_expr, or param_name := a_expr, or param_name => a_expr.
- **Node mapping:** FunctionArgumentSyntax (closed: PositionalArgumentSyntax, NamedArgumentSyntax), with an optional VARIADIC keyword that only the last argument of a func_application carries (no separate VariadicArgumentSyntax, so the ',' before VARIADIC is an ordinary separator)
- **FIRST:** FIRST(a_expr); named form: type_function_name then COLON_EQUALS | EQUALS_GREATER

### `func_arg_list_opt`

gram.y 17039 · role: list

- **Summary:** Optional func_arg_list for the plain-call fallbacks of OVERLAY and SUBSTRING.
- **Node mapping:** SeparatedSyntaxList\<FunctionArgumentSyntax> (may be empty)
- **FIRST:** FIRST(a_expr); empty before ')'

### `type_list`

gram.y 17043 · role: list

- **Summary:** Comma-separated type names.
- **Node mapping:** SeparatedSyntaxList\<TypeNameSyntax>
- **FIRST:** FIRST(Typename)

### `array_expr`

gram.y 17047 · role: expression

- **Summary:** Bracketed array body: [expr_list], [sub-arrays], or [] (after ARRAY or nested).
- **Node mapping:** ArrayBracketExpressionSyntax ('[' elements ']')
- **FIRST:** '['

### `array_expr_list`

gram.y 17061 · role: list

- **Summary:** Comma-separated nested bracketed sub-arrays.
- **Node mapping:** SeparatedSyntaxList\<ArrayBracketExpressionSyntax>
- **FIRST:** '['

### `extract_list`

gram.y 17066 · role: expression

- **Summary:** EXTRACT arguments: field FROM a_expr.
- **Node mapping:** inline in ExtractExpressionSyntax (field token, FROM, ExpressionSyntax)
- **FIRST:** IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST

### `extract_arg`

gram.y 17076 · role: keyword-category

- **Summary:** EXTRACT field: identifier, one of six datetime keywords, or string constant.
- **Node mapping:** token
- **FIRST:** IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST

### `unicode_normal_form`

gram.y 17087 · role: keyword-category

- **Summary:** NFC | NFD | NFKC | NFKD.
- **Node mapping:** token
- **FIRST:** NFC | NFD | NFKC | NFKD

### `overlay_list`

gram.y 17095 · role: expression

- **Summary:** OVERLAY arguments: a PLACING b FROM c [FOR d].
- **Node mapping:** inline in OverlayExpressionSyntax
- **FIRST:** FIRST(a_expr)

### `position_list`

gram.y 17109 · role: expression

- **Summary:** POSITION arguments b_expr IN b_expr (b_expr avoids the general IN ambiguity).
- **Node mapping:** inline in PositionExpressionSyntax
- **FIRST:** FIRST(b_expr)

### `substr_list`

gram.y 17130 · role: expression

- **Summary:** SUBSTRING args: FROM/FOR either order, single FROM or FOR, or SIMILAR pattern ESCAPE escape.
- **Node mapping:** inline in SubstringExpressionSyntax
- **FIRST:** FIRST(a_expr)

### `trim_list`

gram.y 17174 · role: expression

- **Summary:** TRIM arguments: a_expr FROM expr_list, FROM expr_list, or expr_list.
- **Node mapping:** inline in TrimExpressionSyntax
- **FIRST:** FROM | FIRST(a_expr)

### `case_expr`

gram.y 17186 · role: expression

- **Summary:** CASE [operand] WHEN ... THEN ... [ELSE ...] END.
- **Node mapping:** CaseExpressionSyntax
- **FIRST:** CASE

### `when_clause_list`

gram.y 17199 · role: list

- **Summary:** One or more WHEN clauses.
- **Node mapping:** SyntaxList\<WhenClauseSyntax>
- **FIRST:** WHEN

### `when_clause`

gram.y 17205 · role: clause

- **Summary:** WHEN a_expr THEN a_expr.
- **Node mapping:** WhenClauseSyntax
- **FIRST:** WHEN

### `case_default`

gram.y 17217 · role: clause

- **Summary:** Optional ELSE a_expr.
- **Node mapping:** ElseClauseSyntax, optional
- **FIRST:** ELSE

### `case_arg`

gram.y 17222 · role: expression

- **Summary:** Optional simple-CASE operand.
- **Node mapping:** inline optional ExpressionSyntax in CaseExpressionSyntax
- **FIRST:** FIRST(a_expr); empty before WHEN

### `columnref`

gram.y 17226 · role: expression

- **Summary:** ColId with optional indirection; makeColumnRef checks '\*' placement and splits off subscripts.
- **Node mapping:** ColumnReferenceSyntax (name token + SyntaxList\<IndirectionSyntax>)
- **FIRST:** ColId

### `indirection_el`

gram.y 17236 · role: other

- **Summary:** One of .name, .\*, [expr], [lo:hi] (bounds optional).
- **Node mapping:** IndirectionSyntax (closed: FieldSelectionSyntax, StarSelectionSyntax, SubscriptSyntax, SliceSyntax)
- **FIRST:** '.' | '['

### `opt_slice_bound`

gram.y 17265 · role: expression

- **Summary:** Optional slice bound.
- **Node mapping:** inline optional ExpressionSyntax in SliceSyntax
- **FIRST:** FIRST(a_expr); empty before ':' or ']'

### `indirection`

gram.y 17270 · role: list

- **Summary:** Non-empty sequence of indirection elements.
- **Node mapping:** SyntaxList\<IndirectionSyntax>
- **FIRST:** '.' | '['

### `opt_indirection`

gram.y 17275 · role: list

- **Summary:** Possibly empty sequence of indirection elements (PARAM, parenthesized expr, PL/pgSQL targets).
- **Node mapping:** SyntaxList\<IndirectionSyntax>
- **FIRST:** '.' | '['

### `opt_asymmetric`

gram.y 17280 · role: option

- **Summary:** Optional ASYMMETRIC noise word after BETWEEN.
- **Node mapping:** inline optional token in BetweenExpressionSyntax
- **FIRST:** ASYMMETRIC

### `json_passing_clause_opt`

gram.y 17285 · role: clause

- **Summary:** Optional PASSING json_arguments for JSON_QUERY/JSON_VALUE/JSON_EXISTS/JSON_TABLE.
- **Node mapping:** JsonPassingClauseSyntax, optional
- **FIRST:** PASSING

### `json_arguments`

gram.y 17290 · role: list

- **Summary:** Comma-separated PASSING arguments.
- **Node mapping:** SeparatedSyntaxList\<JsonArgumentSyntax>
- **FIRST:** FIRST(a_expr)

### `json_argument`

gram.y 17295 · role: clause

- **Summary:** json_value_expr AS ColLabel (AS mandatory).
- **Node mapping:** JsonArgumentSyntax
- **FIRST:** FIRST(a_expr)

### `json_wrapper_behavior`

gram.y 17307 · role: option

- **Summary:** WITH [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER | WITHOUT [ARRAY] WRAPPER | empty.
- **Node mapping:** JsonWrapperClauseSyntax, optional
- **FIRST:** WITH | WITHOUT

### `json_behavior`

gram.y 17319 · role: clause

- **Summary:** DEFAULT a_expr or a behavior keyword (ERROR, NULL, TRUE, FALSE, UNKNOWN, EMPTY [ARRAY|OBJECT]).
- **Node mapping:** JsonBehaviorSyntax (closed: JsonDefaultBehaviorSyntax, JsonKeywordBehaviorSyntax)
- **FIRST:** DEFAULT | ERROR_P | NULL_P | TRUE_P | FALSE_P | UNKNOWN | EMPTY_P

### `json_behavior_type`

gram.y 17326 · role: keyword-category

- **Summary:** Behavior keywords; bare EMPTY (Oracle compatibility) means EMPTY ARRAY.
- **Node mapping:** inline tokens in JsonKeywordBehaviorSyntax
- **FIRST:** ERROR_P | NULL_P | TRUE_P | FALSE_P | UNKNOWN | EMPTY_P

### `json_behavior_clause_opt`

gram.y 17338 · role: clause

- **Summary:** behavior ON EMPTY, behavior ON ERROR, or both in that order; empty allowed.
- **Node mapping:** inline: optional JsonOnEmptyClauseSyntax + optional JsonOnErrorClauseSyntax
- **FIRST:** FIRST(json_behavior)

### `json_on_error_clause_opt`

gram.y 17349 · role: clause

- **Summary:** Optional behavior ON ERROR only (JSON_EXISTS, JSON_TABLE).
- **Node mapping:** JsonOnErrorClauseSyntax, optional
- **FIRST:** FIRST(json_behavior)

### `json_value_expr`

gram.y 17356 · role: expression

- **Summary:** a_expr with optional FORMAT JSON [ENCODING ...].
- **Node mapping:** JsonInputSyntax (ExpressionSyntax + optional JsonFormatClauseSyntax)
- **FIRST:** FIRST(a_expr)

### `json_format_clause`

gram.y 17365 · role: clause

- **Summary:** FORMAT JSON [ENCODING utf8|utf16|utf32]; other encoding names are rejected in the action.
- **Node mapping:** JsonFormatClauseSyntax
- **FIRST:** FORMAT_LA

### `json_format_clause_opt`

gram.y 17390 · role: option

- **Summary:** Optional json_format_clause.
- **Node mapping:** optional JsonFormatClauseSyntax
- **FIRST:** FORMAT_LA

### `json_quotes_clause_opt`

gram.y 17401 · role: option

- **Summary:** KEEP|OMIT QUOTES [ON SCALAR STRING]; empty allowed.
- **Node mapping:** JsonQuotesClauseSyntax, optional
- **FIRST:** KEEP | OMIT

### `json_returning_clause_opt`

gram.y 17409 · role: clause

- **Summary:** RETURNING Typename [FORMAT JSON ...]; empty allowed.
- **Node mapping:** JsonReturningClauseSyntax, optional
- **FIRST:** RETURNING

### `json_predicate_type_constraint`

gram.y 17432 · role: keyword-category

- **Summary:** JSON [VALUE|ARRAY|OBJECT|SCALAR] after IS [NOT]; bare JSON has %prec UNBOUNDED.
- **Node mapping:** inline tokens in IsJsonExpressionSyntax
- **FIRST:** JSON

### `json_key_uniqueness_constraint_opt`

gram.y 17445 · role: option

- **Summary:** WITH|WITHOUT UNIQUE [KEYS]; KEYS is noise; KEYS-less and empty forms have %prec UNBOUNDED.
- **Node mapping:** JsonKeyUniquenessClauseSyntax, optional
- **FIRST:** WITH | WITHOUT

### `json_name_and_value_list`

gram.y 17453 · role: list

- **Summary:** Comma-separated JSON key/value pairs.
- **Node mapping:** SeparatedSyntaxList\<JsonKeyValueSyntax>
- **FIRST:** FIRST(a_expr)

### `json_name_and_value`

gram.y 17460 · role: expression

- **Summary:** c_expr VALUE json_value_expr, or a_expr ':' json_value_expr (KEY form commented out).
- **Node mapping:** JsonKeyValueSyntax (key ExpressionSyntax, VALUE or ':' token, JsonInputSyntax)
- **FIRST:** FIRST(a_expr)

### `json_object_constructor_null_clause_opt`

gram.y 17474 · role: option

- **Summary:** NULL ON NULL | ABSENT ON NULL; empty means NULL ON NULL.
- **Node mapping:** JsonNullClauseSyntax, optional
- **FIRST:** NULL_P | ABSENT

### `json_array_constructor_null_clause_opt`

gram.y 17480 · role: option

- **Summary:** NULL ON NULL | ABSENT ON NULL; empty means ABSENT ON NULL.
- **Node mapping:** JsonNullClauseSyntax, optional
- **FIRST:** NULL_P | ABSENT

### `json_value_expr_list`

gram.y 17486 · role: list

- **Summary:** Comma-separated json_value_exprs of JSON_ARRAY.
- **Node mapping:** SeparatedSyntaxList\<JsonInputSyntax>
- **FIRST:** FIRST(a_expr)

### `json_aggregate_func`

gram.y 17491 · role: expression

- **Summary:** JSON_OBJECTAGG(key/value ...) or JSON_ARRAYAGG(value [ORDER BY] ...) with null, unique and returning options.
- **Node mapping:** JsonAggregateExpressionSyntax (closed: JsonObjectAggExpressionSyntax, JsonArrayAggExpressionSyntax)
- **FIRST:** JSON_OBJECTAGG | JSON_ARRAYAGG (then '(')

### `json_array_aggregate_order_by_clause_opt`

gram.y 17529 · role: clause

- **Summary:** Optional ORDER BY sortby_list inside JSON_ARRAYAGG.
- **Node mapping:** OrderByClauseSyntax (shared with sort_clause), optional
- **FIRST:** ORDER

### `opt_target_list`

gram.y 17540 · role: list

- **Summary:** Possibly empty SELECT target list.
- **Node mapping:** SeparatedSyntaxList\<TargetElementSyntax> (may be empty)
- **FIRST:** '\*' | FIRST(a_expr); empty otherwise

### `target_list`

gram.y 17544 · role: list

- **Summary:** Non-empty comma-separated target elements (SELECT, RETURNING).
- **Node mapping:** SeparatedSyntaxList\<TargetElementSyntax>
- **FIRST:** '\*' | FIRST(a_expr)

### `target_el`

gram.y 17549 · role: expression

- **Summary:** a_expr [AS ColLabel | BareColLabel], or bare '\*'.
- **Node mapping:** TargetElementSyntax (closed: ExpressionTargetSyntax with optional AS and label tokens, StarTargetSyntax)
- **FIRST:** '\*' | FIRST(a_expr)

### `qualified_name_list`

gram.y 17595 · role: list

- **Summary:** Comma-separated qualified relation names.
- **Node mapping:** SeparatedSyntaxList\<QualifiedNameSyntax>
- **FIRST:** ColId

### `qualified_name`

gram.y 17607 · role: name

- **Summary:** Relation name of 1-3 parts; parsed with full indirection syntax, then validated by makeRangeVarFromQualifiedName.
- **Node mapping:** QualifiedNameSyntax (ColId token + SyntaxList\<IndirectionSyntax>)
- **FIRST:** ColId

### `name_list`

gram.y 17618 · role: list

- **Summary:** Comma-separated simple names.
- **Node mapping:** SeparatedSyntaxList\<NameSyntax>
- **FIRST:** ColId

### `name`

gram.y 17625 · role: name

- **Summary:** Simple name: ColId.
- **Node mapping:** token (NameSyntax wrapper)
- **FIRST:** IDENT | unreserved_keyword | col_name_keyword

### `attr_name`

gram.y 17627 · role: name

- **Summary:** Field name after '.': ColLabel, i.e. any keyword allowed.
- **Node mapping:** token
- **FIRST:** IDENT | any keyword

### `file_name`

gram.y 17629 · role: name

- **Summary:** String constant file name (LOAD).
- **Node mapping:** token
- **FIRST:** SCONST

### `func_name`

gram.y 17639 · role: name

- **Summary:** type_function_name, or ColId indirection validated by check_func_name to contain only .names.
- **Node mapping:** FunctionNameSyntax (ColId or type_function_name token + SyntaxList\<IndirectionSyntax>); before the string of a typed literal the name of a GenericTypeNameSyntax
- **FIRST:** type_function_name | ColId followed by '.' or '['

### `AexprConst`

gram.y 17652 · role: expression

- **Summary:** Literals: numbers, strings, bit strings, booleans, NULL, and typed literals type 'string', including typmods and INTERVAL forms.
- **Node mapping:** LiteralExpressionSyntax (token) | TypedLiteralExpressionSyntax (TypeNameSyntax + string token) | IntervalLiteralExpressionSyntax
- **FIRST:** ICONST FCONST SCONST BCONST XCONST TRUE_P FALSE_P NULL_P | func_name starts | ConstTypename keywords (INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME JSON) | INTERVAL

## Decision procedures

### DP-14-01 · xml_root_version · gram.y 16549

- **Problem:** NO is an unreserved keyword (ColId), so after VERSION_P both 'NO VALUE_P' and an a_expr that starts with the column 'no' are viable.
- **Lookahead:** LA(2)
- **Procedure:** After VERSION_P: if cur==NO and LA2==VALUE_P, consume NO VALUE_P (NULL version). Otherwise parse a_expr, where NO is a ColId columnref. Bison state 5320 shifts only VALUE_P after NO and default-reduces NO to unreserved_keyword, so errors land on the same token.
- **Examples:**
  - SELECT xmlroot(x, version no value) FROM t
  - SELECT xmlroot(x, version no, standalone yes) FROM t
  - SELECT xmlroot(x, version no || '1.0') FROM t

### DP-14-02 · xml_attributes · gram.y 16565

- **Problem:** Inside XMLELEMENT(NAME n, ...) the element after ',' may be XMLATTRIBUTES(...) or the first expr_list item. XMLATTRIBUTES is a col_name_keyword, so it can also be a columnref.
- **Lookahead:** LA(2)
- **Procedure:** After XMLELEMENT '(' NAME_P ColLabel ',': if cur==XMLATTRIBUTES and LA2=='(', parse xml_attributes, then ')' or ',' expr_list ')'. Otherwise parse expr_list ')', with XMLATTRIBUTES as a columnref. Matches state 5308, which shifts only '(' and otherwise reduces col_name_keyword.
- **Examples:**
  - SELECT xmlelement(name a, xmlattributes(1 AS b), 'c')
  - SELECT xmlelement(name a, xmlattributes) FROM t
  - SELECT xmlelement(name a, xmlattributes || 'x') FROM t

### DP-14-03 · labeled_expr · gram.y 16572

- **Problem:** The label after the a_expr is optional, and unlike target_el there is no bare-label alternative.
- **Lookahead:** LA(1)
- **Procedure:** After a_expr: if cur==AS, consume AS and a ColLabel (IDENT or any keyword, reserved included). Otherwise there is no label. An IDENT or keyword directly after the a_expr is a syntax error at that token.
- **Examples:**
  - SELECT xmlforest(a AS from, b) FROM t
  - SELECT xmlforest(a b) FROM t  -- error at b

### DP-14-04 · xmlexists_argument · gram.y 16605

- **Problem:** BY is unreserved. After PASSING it may start xml_passing_mech or the c_expr (columnref 'by', a call by(...), or the typed literal by 'x'). After the c_expr, BY is always the mechanism.
- **Lookahead:** LA(2)
- **Procedure:** After PASSING: if cur==BY and LA2 is REF_P or VALUE_P, parse the leading mechanism. Then parse exactly one c_expr: no operators, casts or COLLATE, and BY here is an ordinary ColId. Then if cur==BY, require BY followed by REF_P or VALUE_P; otherwise report the error at the token after BY. The caller then expects ')' (XMLEXISTS) or COLUMNS (XMLTABLE). Matches states 4824, 4826, 4825, 5315 and 5313.
- **Examples:**
  - SELECT xmlexists('//a' PASSING BY VALUE x BY REF) FROM t
  - SELECT xmlexists('//a' PASSING by) FROM t
  - SELECT xmlexists('//a' PASSING BY REF BY REF '\<a/>')  -- error at 2nd REF

### DP-14-05 · within_group_clause / filter_clause / null_treatment / over_clause · gram.y 16654

- **Problem:** Four optional suffixes follow func_application in a fixed order. Other callers allow fewer: JSON_OBJECTAGG/JSON_ARRAYAGG allow only FILTER and OVER, and func_expr_common_subexpr allows none.
- **Lookahead:** LA(1)
- **Procedure:** After a func_application call, parse in this order, each optional: WITHIN GROUP '(' sort_clause ')', then FILTER '(' WHERE a_expr ')', then IGNORE_P|RESPECT_P NULLS_P, then OVER. None of WITHIN, FILTER, IGNORE, RESPECT or OVER is a bare label, so testing cur is enough, and a leader out of order is a syntax error at that leader. NULLS directly before FIRST/LAST arrives as NULLS_LA, which is an error at NULLS. After JSON_OBJECTAGG/JSON_ARRAYAGG only FILTER then OVER are allowed. Special forms (substring(), overlay(), trim(), ...) take no suffix.
- **Examples:**
  - SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY x) FILTER (WHERE x > 0) FROM t
  - SELECT lag(x) IGNORE NULLS FIRST OVER () FROM t  -- error at NULLS
  - SELECT count(\*) OVER () FILTER (WHERE true) FROM t  -- error at FILTER

### DP-14-06 · over_clause · gram.y 16695

- **Problem:** After OVER comes either a window specification or a window name.
- **Lookahead:** LA(1)
- **Procedure:** After OVER: '(' starts window_specification. Any ColId (IDENT, unreserved keywords including ROWS/RANGE/PARTITION/GROUPS, col_name keywords) is a window name. Anything else is a syntax error at that token.
- **Examples:**
  - SELECT count(\*) OVER rows FROM t WINDOW rows AS ()
  - SELECT count(\*) OVER (w) FROM t WINDOW w AS ()

### DP-14-07 · opt_existing_window_name · gram.y 16743

- **Problem:** The unreserved keywords PARTITION, RANGE, ROWS and GROUPS are ColIds and also start the clauses that follow. Bison resolves this with %prec Op on the empty rule (state 4251).
- **Lookahead:** LA(1)
- **Procedure:** After the '(' of window_specification: if cur is a ColId other than PARTITION, RANGE, ROWS or GROUPS, consume it as the existing window name. Otherwise there is no name. Then parse optional PARTITION BY, ORDER BY, frame clause, and ')'.
- **Examples:**
  - SELECT count(\*) OVER (w ORDER BY x) FROM t WINDOW w AS ()
  - SELECT count(\*) OVER (rows) FROM t  -- syntax error at ')'
  - SELECT count(\*) OVER ("rows") FROM t WINDOW "rows" AS ()

### DP-14-08 · frame_extent · gram.y 16809

- **Problem:** BETWEEN is a col_name_keyword (ColId). After RANGE/ROWS/GROUPS it can be the frame BETWEEN or a column that starts 'a_expr PRECEDING'. Bison state 6096 resolves this by token precedence.
- **Lookahead:** LA(2)
- **Procedure:** After RANGE|ROWS|GROUPS, if cur!=BETWEEN, parse one frame_bound. If cur==BETWEEN, decide on LA2. (a) LA2 is BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: syntax error at LA2 (an explicit %nonassoc error). (b) LA2 is IS, ISNULL, NOTNULL, TYPECAST, '.', '[', '\<', '>', '=', LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS, '\*', '/', '%', '^', AND, OR, IN_P or COLLATE: BETWEEN is a columnref, so parse one frame_bound starting with it. (c) Anything else, including PRECEDING, FOLLOWING, UNBOUNDED, CURRENT_P, '+', '-', Op, OPERATOR, AT, '(', constants and identifiers: consume BETWEEN, then frame_bound, AND, frame_bound. Run the frame checks immediately after the last token of the bound.
- **Examples:**
  - SELECT sum(x) OVER (ROWS BETWEEN + 1 PRECEDING AND CURRENT ROW) FROM t
  - SELECT sum(x) OVER (ROWS between::int PRECEDING) FROM t
  - SELECT sum(x) OVER (ROWS between PRECEDING) FROM t  -- error at ')'

### DP-14-09 · frame_bound · gram.y 16854

- **Problem:** UNBOUNDED and CURRENT_P are unreserved ColIds that also start the keyword bounds.
- **Lookahead:** LA(2)
- **Procedure:** If cur==UNBOUNDED and LA2 is PRECEDING or FOLLOWING, it is the keyword bound (UNBOUNDED has lower precedence than PRECEDING/FOLLOWING; state 6098). If cur==CURRENT_P and LA2==ROW, it is CURRENT ROW (state 6097). Otherwise parse a full a_expr, then require PRECEDING or FOLLOWING; these never continue an a_expr.
- **Examples:**
  - SELECT sum(x) OVER (ROWS UNBOUNDED PRECEDING) FROM t
  - SELECT sum(x) OVER (ROWS unbounded + 1 PRECEDING) FROM t  -- column unbounded
  - SELECT sum(x) OVER (ROWS current PRECEDING) FROM t  -- column current

### DP-14-10 · row / explicit_row / implicit_row · gram.y 16921

- **Problem:** ROW(...) and (a, b, ...) reduce either to explicit_row/implicit_row (a c_expr) or to row (operand of the a_expr rule 'row OVERLAPS row'). Bison decides only by whether OVERLAPS follows the ')' (states 4183 and 4838).
- **Lookahead:** LA(1) after ')'
- **Procedure:** ROW is a row constructor only when LA2=='('; otherwise it is a columnref. Consider a complete ROW(...) or a parenthesized list of 2 or more a_exprs at an a_expr primary position. That includes operands of prefix and infix operators, but not b_expr-only or c_expr-only positions. If cur==OVERLAPS there, consume it and require a second row: ROW '(' ... ')' or '(' with 2 or more items ')'. Anything else is a syntax error at that token. Immediately apply the two-element checks of gram.y 15434/15439, then treat the result as a primary in the operator loop. Otherwise the construct is a RowExpr c_expr, and no indirection may follow it.
- **Examples:**
  - SELECT (DATE '2001-02-16', DATE '2001-12-21') OVERLAPS (DATE '2001-10-30', DATE '2002-10-30')
  - SELECT - (1,2) OVERLAPS (3,4)  -- '-' applies to the OVERLAPS result
  - SELECT x BETWEEN (1,2) OVERLAPS (3,4) AND y FROM t  -- error at OVERLAPS (b_expr position)

### DP-14-11 · implicit_row · gram.y 16930

- **Problem:** A '(' may start implicit_row, '(' a_expr ')' opt_indirection, or select_with_parens.
- **Lookahead:** paren scan + LA(1) after the first a_expr
- **Procedure:** Decide subquery vs expression with the c_expr parenthesis rule from the other chunk: after the run of '(' look for SELECT, TABLE, WITH, or VALUES followed by '('. select_with_parens absorbs extra ')' levels because of %prec UMINUS, and set operators, ORDER, LIMIT, OFFSET, FETCH or FOR continue a select_no_parens. For an expression, parse an a_expr. Then ',' makes it an implicit row: parse the remaining a_exprs separated by ',' and then ')'. A ')' instead makes it a parenthesized a_expr with opt_indirection. A one-element '(a)' is never a row.
- **Examples:**
  - SELECT (1, 2)
  - SELECT (t).x FROM t
  - SELECT (1, 2).x  -- error at '.'

### DP-14-12 · subquery_Op / sub_type · gram.y 16969

- **Problem:** MathOp, Op, OPERATOR(...), LIKE, ILIKE, NOT LIKE and NOT ILIKE are either a binary operator or a subquery_Op before ANY/SOME/ALL. Bison reduces, for example, MathOp '=' only on lookahead ANY, ALL or SOME (state 2601).
- **Lookahead:** LA(1) after the operator tokens
- **Procedure:** In the a_expr operator loop (not in b_expr), decide whether the operator applies at this level from the operator token's own precedence: MathOp tokens have their own levels, Op and OPERATOR share the Op level, and LIKE/ILIKE/NOT_LA share the LIKE level, nonassoc errors included. Consume the operator token or tokens: all of OPERATOR '(' any_operator ')', or NOT_LA plus LIKE/ILIKE. If cur is then ANY, SOME or ALL, consume sub_type and require '('. Parse either select_with_parens or '(' a_expr ')' using the paren rule. The result is a finished a_expr (Bison states 4243 and 5335 are consistent). It becomes the left operand at the same loop level, with no pending nonassoc state. Otherwise parse the right operand normally. SIMILAR TO and b_expr have no subquery form.
- **Examples:**
  - SELECT x FROM t WHERE x = ANY (ARRAY[1]) = true  -- accepted
  - SELECT x FROM t WHERE true = x = ANY (ARRAY[1])  -- error at 2nd '='
  - SELECT 'a' SIMILAR TO ANY (ARRAY['a'])  -- error at ANY

### DP-14-13 · qual_Op · gram.y 16956

*Corrected by review item R-10-OC-4 (chunk 10): two examples added.*

- **Problem:** OPERATOR is unreserved. At the start of an expression, 'OPERATOR (' could be a call of a function named operator or the prefix operator syntax.
- **Lookahead:** LA(2)
- **Procedure:** At an a_expr or b_expr primary position, OPERATOR with LA2=='(' is always the prefix qual_Op OPERATOR '(' any_operator ')'. Bison prefers the shift because OPERATOR has lower precedence than '(' (state 1342; same for qual_all_Op in def_arg, state 4583). Otherwise OPERATOR is an ordinary ColId or type_function_name. In the infix position of a target_el's outermost loop, OPERATOR followed by FOLLOW_T is a bare label (state 2409).
- **Examples:**
  - SELECT OPERATOR(pg_catalog.-) 1
  - SELECT operator(1)  -- error at 1
  - EXECUTE p (operator(1))  -- error at 1
  - UPDATE t SET a = operator(1)  -- error at 1
  - SELECT 1 operator FROM t  -- label

### DP-14-14 · func_arg_expr · gram.y 17013

*Corrected by review item R-14-OC-4.*

- **Problem:** A named argument (param_name := or =>) and a positional a_expr can start with the same identifier.
- **Lookahead:** LA(2)
- **Procedure:** If cur is a type_function_name (IDENT, unreserved, or type_func_name keyword) and LA2 is COLON_EQUALS or EQUALS_GREATER, parse a named argument. Otherwise parse an a_expr. col_name and reserved keywords are never parameter names. col_name keywords become columnrefs, and the arrow is then a syntax error. Reserved keywords never become columnrefs: SELECT f(from => 1) and SELECT f(select := 1) fail at the keyword itself (pos 10). Only reserved words that start an expression (NULL, TRUE, USER, CURRENT_DATE, DEFAULT, ...) and VARIADIC reach the arrow, as in f(null => 1) and f(variadic => 1).
- **Examples:**
  - SELECT f(a => 1, left := 2)
  - SELECT f(json => 1)  -- error at =>
  - SELECT f(from => 1)  -- error at from

### DP-14-15 · func_arg_list · gram.y 17003

- **Problem:** In func_application, the comma after func_arg_list may introduce VARIADIC (state 3057).
- **Lookahead:** LA(1)
- **Procedure:** After ',' in a func_application argument list: VARIADIC starts the final variadic argument, followed only by opt_sort_clause and ')'. Anything else is the next func_arg_expr. The argument lists of the OVERLAY/SUBSTRING plain-call fallbacks and of legacy JSON_OBJECT have no VARIADIC, ALL, DISTINCT or ORDER BY; those tokens are errors there.
- **Examples:**
  - SELECT concat('a', VARIADIC ARRAY['b'])
  - SELECT json_object(VARIADIC ARRAY['a','b'])  -- error at VARIADIC

### DP-14-16 · array_expr · gram.y 17047

- **Problem:** The body of '[' is an expr_list, a list of nested bracketed arrays, or empty.
- **Lookahead:** LA(1)
- **Procedure:** After '[': ']' means empty. '[' means array_expr_list, where every element must start with '[' (an a_expr or ARRAY there is an error at it). Anything else means expr_list, where a later '[' element is an error. In c_expr, no subscript may follow ARRAY[...] directly.
- **Examples:**
  - SELECT ARRAY[[1,2],[3,4]]
  - SELECT ARRAY[[1,2], ARRAY[3,4]]  -- error at ARRAY
  - SELECT ARRAY[1,2][1]  -- error at second '['

### DP-14-17 · extract_list · gram.y 17066

- **Problem:** The field token is restricted, and EXTRACT itself is also a columnref.
- **Lookahead:** LA(2) at EXTRACT, LA(1) inside
- **Procedure:** EXTRACT with LA2=='(' is the special form, because a col_name_keyword cannot be a func_name. Otherwise EXTRACT is a columnref. The field must be IDENT, YEAR_P, MONTH_P, DAY_P, HOUR_P, MINUTE_P, SECOND_P or SCONST; any other keyword is a syntax error at the field. Then FROM a_expr ')'. There is no comma form.
- **Examples:**
  - SELECT extract(epoch FROM now())
  - SELECT extract('day' FROM now())
  - SELECT extract(value FROM now())  -- error at value

### DP-14-18 · overlay_list · gram.y 17095

- **Problem:** OVERLAY '(' may start the SQL syntax (overlay_list) or a plain call (func_arg_list_opt, gram.y 16188).
- **Lookahead:** LA(2), then LA(1) after the first a_expr
- **Procedure:** After OVERLAY '(': ')' is an empty plain call. A type_function_name followed by := or => starts a func_arg_list. Otherwise parse an a_expr. If PLACING follows, it is overlay_list: a_expr FROM a_expr [FOR a_expr] ')'. If ',' or ')' follows, continue the func_arg_list (state 3349). OVERLAY without '(' is a columnref.
- **Examples:**
  - SELECT overlay('abc' PLACING 'x' FROM 2 FOR 1)
  - SELECT overlay('abc', 'x', 2)

### DP-14-19 · substr_list · gram.y 17130

*Corrected by review item R-14-REF-1.*

- **Problem:** SUBSTRING '(' arguments may be substr_list (5 forms) or func_arg_list_opt. SIMILAR may be the substring keyword or the start of the SIMILAR TO operator (state 4186).
- **Lookahead:** LA(2) at SIMILAR
- **Procedure:** After SUBSTRING '(': ')' is an empty call, and a named-argument start begins a func_arg_list. Otherwise parse the first a_expr. In every operator loop of the first argument, outermost included, apply the %nonassoc check first when cur==SIMILAR. The check fires if the left operand was just completed by a level-841 rule that ends in an a_expr: [NOT] LIKE, [NOT] ILIKE or [NOT] SIMILAR TO (with or without ESCAPE), or [NOT] BETWEEN [SYMMETRIC] b_expr AND a_expr. In that case report 'syntax error at or near "SIMILAR"', whatever LA2 is. The check does not fire after [NOT] IN (...), after the subquery forms (x LIKE ANY (...)), or after postfix IS/ISNULL/NOTNULL forms. For example, substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd') is accepted. Only after the check passes: in the outermost loop, stop at SIMILAR when LA2 != TO and parse 'SIMILAR a_expr ESCAPE a_expr'. In a nested loop where SIMILAR binds tighter than the pending operator (under NOT, AND, '=', '\<', IS DISTINCT FROM, ...), consume SIMILAR as SIMILAR TO and report the error at LA2 if it is not TO. Then: FROM a_expr [FOR a_expr]; or FOR a_expr [FROM a_expr]; or SIMILAR a_expr ESCAPE a_expr; or ',' / ')' continuing a func_arg_list. In the SIMILAR form the pattern is a full a_expr, and an ESCAPE directly after an inner LIKE, ILIKE or SIMILAR TO binds to that inner operator.
- **Examples:**
  - SELECT substring('abc' FOR 2 FROM 1)
  - SELECT substring('abc' SIMILAR 'a' ESCAPE '#')
  - SELECT substring('abc' similar 'a' like 'b' escape '#')  -- error at ')'
  - SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd')  -- error at SIMILAR

### DP-14-20 · position_list · gram.y 17109

*Corrected by review item R-14-REF-2, R-13-REF-1.*

- **Problem:** IN has to end the first operand, so b_expr is used. b_expr has no IN, AND, OR, NOT, IS NULL, LIKE, BETWEEN, COLLATE or AT.
- **Lookahead:** LA(1)
- **Procedure:** After POSITION '(', parse b_expr, then IN_P, then b_expr, then ')'. Inside b_expr, IS starts an operator. After IS [NOT], only DISTINCT FROM b_expr or DOCUMENT_P is valid, so any other IS form fails at the token after IS or IS NOT. Operators that b_expr lacks entirely fail at the operator token itself: AND, OR, prefix NOT, NOT_LA, LIKE, ILIKE, SIMILAR, BETWEEN, a second IN, ISNULL, NOTNULL, COLLATE, AT, and row OVERLAPS. A quantified comparison is not a b_expr form, but its operator is: '=' (like every other MathOp, Op and OPERATOR(...)) is consumed and the error is at ANY, SOME or ALL (DP-13-13). POSITION without '(' is a columnref.
- **Examples:**
  - SELECT position('b' IN 'abc')
  - SELECT position('a' COLLATE "C" IN 'abc')  -- error at COLLATE
  - SELECT position('a' IS NULL IN 'b')  -- error at NULL
  - SELECT position('a' IS NOT DISTINCT FROM 'b' IN 'c')  -- accepted
  - SELECT position('a' = ANY ('{a}') IN 'b')  -- error at ANY

### DP-14-21 · trim_list · gram.y 17174

- **Problem:** The arguments start with FROM, or are 'a_expr FROM expr_list', or a plain expr_list.
- **Lookahead:** LA(1)
- **Procedure:** After TRIM '(' [BOTH|LEADING|TRAILING]: FROM means FROM expr_list. Otherwise parse an a_expr. Then FROM means expr_list follows; ',' means the rest of an expr_list, where a later FROM is an error; ')' ends the arguments.
- **Examples:**
  - SELECT trim(both 'x' FROM 'xax')
  - SELECT trim(FROM ' a ')
  - SELECT trim('a', 'b' FROM 'c')  -- error at FROM

### DP-14-22 · case_arg · gram.y 17222

- **Problem:** An optional operand may come before the first WHEN.
- **Lookahead:** LA(1)
- **Procedure:** After CASE: WHEN means there is no operand. Otherwise parse an a_expr; WHEN is reserved, so it never starts one. Then one or more WHEN a_expr THEN a_expr, an optional ELSE a_expr, and END_P.
- **Examples:**
  - SELECT CASE WHEN true THEN 1 END
  - SELECT CASE x WHEN 1 THEN 'a' ELSE 'b' END FROM t

### DP-14-23 · columnref / indirection · gram.y 17226

- **Problem:** ColId indirection is shared by columnref, func_name (before '(' or SCONST) and qualified_name. Which validity check applies depends on the token that follows (state 2624).
- **Lookahead:** LA(1) after the indirection
- **Procedure:** After ColId, parse indirection_el while cur is '.' or '['. After '.', '\*' is a star and anything else must be a ColLabel; '[' follows the slice rule. Then: cur=='(' makes it a func_name (run check_func_name) followed by a call. cur==SCONST makes it 'func_name Sconst', a typed literal (also check_func_name). Anything else makes it a columnref (run the makeColumnRef '\*' check). Each check runs before anything after cur is consumed and reports its error at cur, or 'at end of input'.
- **Examples:**
  - SELECT t.\* FROM t
  - SELECT a.\*.b FROM t  -- improper use of "\*" at or near "FROM"
  - SELECT a[1](2)  -- syntax error at '('

### DP-14-24 · indirection_el · gram.y 17254

- **Problem:** '[' a_expr ']' versus '[' opt_slice_bound ':' opt_slice_bound ']', where either bound may be empty.
- **Lookahead:** LA(1)
- **Procedure:** After '[': if cur==':', it is a slice with an empty lower bound. Otherwise parse an a_expr, then ']' makes a subscript and ':' makes a slice. After ':', ']' means an empty upper bound; otherwise parse an a_expr and then ']'. ':' never continues an a_expr.
- **Examples:**
  - SELECT a[1:2], a[:2], a[2:], a[:] FROM t

### DP-14-25 · func_name / AexprConst / columnref (c_expr start) · gram.y 17639

*Corrected by review item R-14-OC-3, R-14-OC-6.*

- **Problem:** An identifier-like token can start a columnref, a function call, a generic typed literal, a ConstTypename literal, or a special form.
- **Lookahead:** LA(2)
- **Procedure:** IDENT or unreserved keyword: LA2=='(' starts the call path, and a typmod literal is decided after the ')'. LA2==SCONST is 'func_name Sconst'. LA2 '.' or '[' is ColId indirection. DOUBLE_P followed by PRECISION is a ConstTypename. OPERATOR followed by '(' is the prefix operator where a prefix qual_Op can start (a_expr/b_expr primaries); in c_expr-only and func_expr_windowless positions operator(...) is an ordinary call. Otherwise it is a columnref. type_func_name keyword: LA2 '(' is a call and LA2 SCONST is a typed literal; COLLATION FOR and bare CURRENT_SCHEMA are special forms. Otherwise it is a syntax error at LA2. col_name keyword: if LA2=='(', its special form (EXTRACT, JSON_\*, XML\*, ROW, COALESCE, ...), where it has one. Many col_name keywords have no expression-level '(' form and are not type continuations. These are BETWEEN, BIGINT, BOOLEAN_P, INOUT, INT_P, INTEGER, NATIONAL, NONE, OUT_P, PRECISION, REAL, SETOF, SMALLINT, VALUES, XMLATTRIBUTES (outside XMLELEMENT), XMLNAMESPACES, XMLTABLE and JSON_TABLE. With LA2 '(' they are a syntax error at '(': SELECT int(1), SELECT values(1), SELECT xmltable(1), SELECT between(1) and SELECT inout(1) all fail at '('. A ConstTypename or ConstInterval if LA2 continues the type. ColId indirection if LA2 is '.' or '['. Otherwise a columnref.
- **Examples:**
  - SELECT date '2020-01-01', pg_catalog.int4 '1', double precision '1'
  - SELECT left 'x'  -- typed literal of type left
  - SELECT between FROM t  -- columnref

### DP-14-26 · AexprConst · gram.y 17685

- **Problem:** func_name '(' func_arg_list opt_sort_clause ')' is a function call unless an SCONST follows (state 4877).
- **Lookahead:** LA(1) after ')'
- **Procedure:** After a plain-form call f(args [ORDER BY ...]): if cur==SCONST, it is a typed literal with type modifiers. Consume the SCONST and immediately run the named-argument and ORDER BY checks. Otherwise continue as func_application with WITHIN GROUP, FILTER and the other suffixes. The forms f(), f(\*), f(ALL ...), f(DISTINCT ...) and f(... VARIADIC ...) followed by SCONST are syntax errors at the SCONST.
- **Examples:**
  - SELECT mytype(1,2) 'lit'
  - SELECT foo(x := 1) 'bar'  -- type modifier cannot have parameter name
  - SELECT foo() 'bar'  -- error at 'bar'

### DP-14-27 · AexprConst (ConstTypename / ConstInterval) · gram.y 17719

- **Problem:** Type keywords are col_name keywords, so they can also be columnrefs, and some take modifiers before the literal.
- **Lookahead:** LA(2), more for multi-word types
- **Procedure:** Treat type keyword K as the start of a typed literal if and only if LA2 is SCONST or continues the type. Continuations: '(' after FLOAT_P, DECIMAL_P, DEC, NUMERIC, BIT, CHARACTER, CHAR_P, VARCHAR, NCHAR, TIMESTAMP, TIME or INTERVAL; VARYING after BIT, CHARACTER, CHAR_P or NCHAR; CHARACTER or CHAR_P after NATIONAL; WITH_LA or WITHOUT_LA after TIMESTAMP or TIME (or after their '(' p ')'); PRECISION after DOUBLE_P. The SCONST is then mandatory. INTERVAL 'x' may be followed by opt_interval, but INTERVAL '(' Iconst ')' SCONST may not. Otherwise K is a columnref. JSON '(' is the JSON() constructor, not a type.
- **Examples:**
  - SELECT interval '1' day, interval(3) '1.2345 s', timestamp(2) with time zone '2020-01-01'
  - SELECT interval FROM t  -- columnref
  - SELECT numeric(10,2)  -- error at end of input

### DP-14-28 · json_wrapper_behavior · gram.y 17307

- **Problem:** A multi-token optional clause that starts with plain WITH or WITHOUT.
- **Lookahead:** LA(1) inside
- **Procedure:** WITH is followed by [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER. WITHOUT is followed by [ARRAY] WRAPPER. Otherwise the clause is absent. A preceding RETURNING Typename only absorbs WITH_LA/WITHOUT_LA (before TIME), so a plain WITH here always starts the wrapper clause.
- **Examples:**
  - SELECT json_query('[1]', '$' RETURNING timestamp WITH TIME ZONE WITH WRAPPER)
  - SELECT json_query('[1]', '$' WITHOUT ARRAY WRAPPER)

### DP-14-29 · json_behavior / json_behavior_type · gram.y 17319

- **Problem:** EMPTY_P is optionally followed by ARRAY or OBJECT_P, and DEFAULT is followed by any a_expr.
- **Lookahead:** LA(1)
- **Procedure:** EMPTY_P: consume ARRAY or OBJECT_P if present (state 5603); otherwise it is a bare EMPTY. DEFAULT: parse a full a_expr, which may itself be DEFAULT. ON is required next.
- **Examples:**
  - SELECT json_value('1', '$' EMPTY OBJECT ON ERROR)
  - SELECT json_value('1', '$' DEFAULT DEFAULT ON EMPTY)

### DP-14-30 · json_behavior_clause_opt / json_on_error_clause_opt · gram.y 17338

- **Problem:** An ON EMPTY clause may be followed by an ON ERROR clause. JSON_EXISTS and JSON_TABLE allow only ON ERROR.
- **Lookahead:** LA(1)
- **Procedure:** The clause starts only if cur is DEFAULT, ERROR_P, NULL_P, TRUE_P, FALSE_P, UNKNOWN or EMPTY_P. Parse a behavior, then ON, then EMPTY_P or ERROR_P. After ON EMPTY, if cur starts another behavior, parse 'behavior ON ERROR_P'. json_on_error_clause_opt accepts only 'behavior ON ERROR_P'; ON EMPTY there is an error at EMPTY.
- **Examples:**
  - SELECT json_value('1', '$' NULL ON EMPTY ERROR ON ERROR)
  - SELECT json_exists('{}', '$' NULL ON EMPTY)  -- error at EMPTY
  - SELECT json_value('1', '$' ERROR ON ERROR NULL ON EMPTY)  -- error at NULL

### DP-14-31 · json_format_clause · gram.y 17365

- **Problem:** FORMAT is unreserved. Only the filtered FORMAT_LA token (FORMAT immediately before JSON) starts the clause.
- **Lookahead:** LA(1) on the filtered token
- **Procedure:** If cur==FORMAT_LA, consume FORMAT_LA and JSON. If cur==ENCODING, consume ENCODING and a name (ColId), and run the encoding check immediately. Outside the JSON constructs, an a_expr followed by FORMAT_LA is a syntax error at 'FORMAT'. A plain FORMAT after a target a_expr is a bare label.
- **Examples:**
  - SELECT json_serialize('{}' FORMAT JSON ENCODING utf8)
  - SELECT 1 format json  -- error at format
  - SELECT 1 format  -- label

### DP-14-32 · json_predicate_type_constraint / json_key_uniqueness_constraint_opt · gram.y 17432

*Corrected by review item R-14-OC-1.*

- **Problem:** After IS [NOT] JSON, VALUE, OBJECT and SCALAR could be bare labels, WITH/WITHOUT could follow the expression, and KEYS after UNIQUE could be a label. %prec UNBOUNDED resolves all of these (states 3409, 3420, 4229, 4768, 4769; 4229 is the IS NOT JSON counterpart of 3420).
- **Lookahead:** LA(1)
- **Procedure:** After IS [NOT] JSON, consume VALUE_P, ARRAY, OBJECT_P or SCALAR if present. Then, if cur is WITH or WITHOUT, consume it, require UNIQUE, and consume KEYS if present. Never treat these words as labels or as the start of a following clause.
- **Examples:**
  - SELECT x IS JSON value FROM t  -- IS JSON VALUE, no label
  - SELECT x IS JSON foo FROM t  -- label foo
  - CREATE TABLE t2 AS SELECT '{}' IS JSON WITH DATA  -- error at DATA
  - SELECT x IS NOT JSON WITH DATA  -- error at DATA

### DP-14-33 · json_name_and_value · gram.y 17460

- **Problem:** The key may be 'c_expr VALUE' or 'a_expr :', and a c_expr is a prefix of an a_expr. State 3331 shifts VALUE_P only directly after a c_expr.
- **Lookahead:** LA(1) after the first primary
- **Procedure:** Parse the key with the a_expr parser, but check right after the first primary at the start of the element. If that primary is a c_expr (no prefix operator, not DEFAULT, not UNIQUE(...), not row OVERLAPS) and cur==VALUE_P, stop there: the key is that c_expr, so consume VALUE and parse a json_value_expr. Otherwise finish the a_expr and require ':'. VALUE after a key that is not a c_expr, such as a cast, is a syntax error at VALUE.
- **Examples:**
  - SELECT json_object(k VALUE v, 'a' || 'b' : 1) FROM t
  - SELECT json_object('a'::text VALUE 1)  -- error at VALUE
  - SELECT json_object(KEY 'a' VALUE 1)  -- key is the typed literal key 'a'

### DP-14-34 · json_name_and_value_list (JSON_OBJECT arguments) · gram.y 17453

- **Problem:** JSON_OBJECT '(' may start a legacy func_arg_list (16378), a key/value list (16384), or only a RETURNING clause (16398).
- **Lookahead:** LA(2), then LA(1) after the first element
- **Procedure:** After JSON_OBJECT '(': ')' or RETURNING is the no-argument form. A type_function_name followed by := or => starts a legacy func_arg_list. Otherwise parse the first element as for json_name_and_value. VALUE or ':' makes it a key/value list, followed by optional NULL|ABSENT ON NULL, optional WITH|WITHOUT UNIQUE [KEYS], optional RETURNING, and ')'. ',' or ')' makes it a legacy func_arg_list of a_exprs and named arguments only, then ')'. Mixing the two forms fails at the first mismatching token.
- **Examples:**
  - SELECT json_object('a', 1)
  - SELECT json_object('a' : 1 ABSENT ON NULL WITH UNIQUE RETURNING jsonb)
  - SELECT json_object('a' : 1, 'b')  -- error at ')'

### DP-14-35 · json_value_expr_list (JSON_ARRAY arguments) · gram.y 17486

- **Problem:** JSON_ARRAY '(' may start a value list (16409), a query select_no_parens (16423), or only a RETURNING clause (16439).
- **Lookahead:** LA(2), or LA(1) after the parenthesized primary
- **Procedure:** After JSON_ARRAY '(': ')' or RETURNING is the no-argument form. SELECT, TABLE, WITH, or VALUES followed by '(' starts select_no_parens, then optional FORMAT JSON..., optional RETURNING, and ')'. If cur=='(', parse the parenthesized primary. If it turns out to be a select_with_parens immediately followed by UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH or FOR, it starts the query form; otherwise it is the first json_value_expr. In all other cases parse json_value_expr_list, then optional NULL|ABSENT ON NULL, optional RETURNING, and ')'.
- **Examples:**
  - SELECT json_array(SELECT 1 UNION SELECT 2)
  - SELECT json_array((SELECT 1) ORDER BY 1)
  - SELECT json_array((SELECT 1), 2 ABSENT ON NULL)

### DP-14-36 · json_aggregate_func · gram.y 17491

- **Problem:** JSON_OBJECTAGG and JSON_ARRAYAGG are col_name keywords, so they are columnrefs unless followed by '('.
- **Lookahead:** LA(2)
- **Procedure:** With LA2=='(', parse the aggregate. JSON_OBJECTAGG takes exactly one json_name_and_value (there is no legacy list, so ',' is an error), then optional NULL|ABSENT ON NULL, optional WITH|WITHOUT UNIQUE [KEYS], optional RETURNING, and ')'. JSON_ARRAYAGG takes a json_value_expr, then optional ORDER BY sortby_list, optional NULL|ABSENT ON NULL, optional RETURNING, and ')'. After either, only FILTER and OVER may follow.
- **Examples:**
  - SELECT json_arrayagg(x ORDER BY x NULL ON NULL) FILTER (WHERE x > 0) OVER () FROM t
  - SELECT json_objectagg(k, v) FROM t  -- error at ','

### DP-14-37 · target_el · gram.y 17549

- **Problem:** After an a_expr, some bare-label keywords also continue an a_expr: AND, OR, IS, LIKE, ILIKE, SIMILAR, BETWEEN, IN_P, COLLATE, AT and OPERATOR. Such a keyword may be the column label or the next operator. Bison shifts it and decides on the following token (states 2152, 2412, 2326, 2354, 2300, 2500, 2168, 2305, 2192, 2161, 2409).
- **Lookahead:** LA(2)
- **Procedure:** If cur=='\*', it is a star target. Otherwise parse the a_expr with a target flag on its OUTERMOST operator loop only. When that loop meets one of these keywords T and no nonassoc violation applies, T is the BareColLabel if and only if LA2 is in FOLLOW_T = {EOF, ',', ')', ';', FROM, INTO, WHERE, GROUP_P, HAVING, WINDOW, UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, ON, RETURNING, WITH, CREATE, GRANT, FORMAT_LA}. Otherwise T is the operator. Inner loops (operands of tighter-binding pending operators, for example under AND, OR, NOT, '+' or '=') always take T as the operator. After the a_expr: AS takes a ColLabel; an IDENT or any other bare_label_keyword is a BareColLabel; otherwise there is no label.
- **Examples:**
  - SELECT 1 is, 2 and, 3 collate FROM t  -- three labels
  - SELECT true AND false IS  -- error at end of input
  - SELECT 1 + 1 collate  -- error at end of input

### DP-14-38 · opt_target_list · gram.y 17540

- **Problem:** The target list may be empty.
- **Lookahead:** LA(1)
- **Procedure:** Parse a target_list if and only if cur=='\*' or cur is in FIRST(a_expr). FIRST(a_expr) is disjoint from the tokens that can follow (INTO, FROM, WHERE, ..., ')', EOF), so one token of lookahead decides.
- **Examples:**
  - SELECT
  - SELECT FROM t
  - SELECT ALL \* FROM t

### DP-14-39 · qualified_name · gram.y 17607

- **Problem:** A qualified_name is parsed with the full indirection syntax and validated afterwards. In FROM it shares its prefix with func_name (state 4312).
- **Lookahead:** LA(1) after the indirection
- **Procedure:** Parse a ColId and its indirection greedily, exactly as for columnref. If the caller allows a func_name here (FROM) and cur=='(', it is a func_name. Otherwise check immediately. If any element is '.\*' or a subscript, report 'syntax error' at cur (check_qualified_name). Else, if there are more than 3 names, report 'improper qualified name (too many dotted names)' at the ColId. Then return to the caller.
- **Examples:**
  - SELECT \* FROM a.b.c.d  -- improper qualified name
  - SELECT \* FROM pg_class.\*  -- syntax error at end of input
  - INSERT INTO s.t[1] VALUES (1)  -- syntax error at VALUES

### DP-14-40 · opt_wait_with_clause · gram.y 16646

- **Problem:** An optional WITH option list at the end of the statement. The lexer filter turns WITH before TIME or ORDINALITY into WITH_LA.
- **Lookahead:** LA(1)
- **Procedure:** After WAIT FOR LSN_P SCONST: if cur==WITH, parse '(' utility_option_list ')'. Otherwise the statement ends at ';' or EOF. WITH_LA (as in WITH TIME ...) is a syntax error at WITH.
- **Examples:**
  - WAIT FOR LSN '0/306EE20' WITH (timeout '10s')
  - WAIT FOR LSN 1  -- error at 1

### DP-14-41 · within_group_clause / filter_clause / null_treatment / over_clause (func_expr_windowless callers) · gram.y 16654

*Source: added from review item R-14-MDP-1.*

- **Problem:** The suffix procedure names only JSON_OBJECTAGG/JSON_ARRAYAGG and func_expr_common_subexpr as callers that allow fewer suffixes. func_expr_windowless (gram.y 16074) is missing. It is used for FROM-clause function items, including ROWS FROM, and for CREATE INDEX index_elem. It takes func_application and json_aggregate_func with no suffix at all, and there the unreserved words OVER, FILTER, WITHIN, IGNORE and RESPECT are ordinary names. Examples: SELECT \* FROM generate_series(1,2) over (x) and ... filter (x) are accepted as a table alias with column aliases. ... within group (order by x) fails at '(' (alias 'within', then GROUP BY). ... ignore nulls fails at 'nulls'. CREATE INDEX ON t (f(x) over) uses 'over' as the opclass name.
- **Procedure:** Give the call parser a windowless mode. In that mode, after the closing ')' of func_application or json_aggregate_func, do not check for WITHIN, FILTER, IGNORE, RESPECT or OVER. Return to the caller, whose alias_clause, func_alias_clause or opclass logic treats these words as ColId. Only func_expr reached through c_expr parses the four optional suffixes.

## Precedence

### PREC-14-01 · gram.y 16744

- **Rule:** opt_existing_window_name: /\*EMPTY\*/ %prec Op
- **Precedence:** Op (893) > PARTITION, RANGE, ROWS, GROUPS (IDENT level, 891)
- **Effect:** The shift/reduce conflict in state 4251 resolves as reduce, so these four keywords are never an existing window name inside a window specification. OVER (rows) is a syntax error at ')', while OVER rows and WINDOW rows AS () stay valid.

### PREC-14-02 · gram.y 16855

- **Rule:** frame_bound: UNBOUNDED PRECEDING | UNBOUNDED FOLLOWING versus reducing unreserved_keyword: UNBOUNDED
- **Precedence:** UNBOUNDED (890) \< PRECEDING, FOLLOWING (891)
- **Effect:** State 6098 shifts, so UNBOUNDED PRECEDING/FOLLOWING is always the keyword bound. A column named unbounded can only serve as an offset inside a longer expression or when quoted.

### PREC-14-03 · gram.y 16809

- **Rule:** frame_extent: BETWEEN frame_bound AND frame_bound versus col_name_keyword: BETWEEN
- **Precedence:** rule precedence BETWEEN (841, %nonassoc) against the lookahead token
- **Effect:** In state 6096: shift (frame BETWEEN) on PRECEDING, FOLLOWING, '+', '-', Op, OPERATOR and AT; reduce (BETWEEN is a column) on IS, ISNULL and NOTNULL; explicit error on BETWEEN, LIKE, ILIKE, SIMILAR and NOT_LA.

### PREC-14-04 · gram.y 16956

*Corrected by review item R-14-OC-3.*

- **Rule:** qual_Op / qual_all_Op: OPERATOR '(' any_operator ')' versus unreserved_keyword: OPERATOR
- **Precedence:** OPERATOR (893) \< '(' (902)
- **Effect:** States 1342 and 4583 shift, so 'OPERATOR (' at the start of an expression, and in def_arg, is always the operator syntax. A function named operator cannot be called unqualified there: SELECT operator(1) fails at 1. That holds only where qual_Op or qual_all_Op can start, which is a_expr/b_expr primaries and def_arg. In c_expr-only and func_expr_windowless positions, operator(...) is an ordinary call: SELECT xmlexists(operator(1) PASSING x), SELECT \* FROM operator(1) and CREATE INDEX ON t (operator(x)) are all accepted.

### PREC-14-05 · gram.y 17433

- **Rule:** json_predicate_type_constraint: JSON %prec UNBOUNDED
- **Precedence:** UNBOUNDED (890) \< VALUE_P, OBJECT_P, SCALAR (891)
- **Effect:** State 3409 shifts, so after IS [NOT] JSON these words are always the item type and never a bare column label. ARRAY is reserved and causes no conflict.

### PREC-14-06 · gram.y 17447

- **Rule:** json_key_uniqueness_constraint_opt: WITH UNIQUE %prec UNBOUNDED, and WITHOUT UNIQUE %prec UNBOUNDED (17449)
- **Precedence:** UNBOUNDED (890) \< KEYS (891)
- **Effect:** States 4768 and 4769 shift KEYS, so the noise word is always consumed and never becomes a label.

### PREC-14-07 · gram.y 17450

*Corrected by review item R-14-OC-1.*

- **Rule:** json_key_uniqueness_constraint_opt: /\*EMPTY\*/ %prec UNBOUNDED
- **Precedence:** UNBOUNDED (890) \< WITH, WITHOUT (891)
- **Effect:** States 3420 (IS JSON) and 4229 shift. 4229 is a_expr IS NOT json_predicate_type_constraint . json_key_uniqueness_constraint_opt, where rule 2436 against WITH/WITHOUT is resolved as shift, the same as state 3420 for IS JSON. So WITH or WITHOUT right after IS [NOT] JSON [type] always starts the uniqueness clause. For example, CREATE TABLE t AS SELECT x IS JSON WITH DATA fails at DATA, and SELECT x IS NOT JSON WITH DATA fails at DATA.

### PREC-14-08 · gram.y 15298

*Corrected by review item R-14-OC-2.*

- **Rule:** a_expr: a_expr LIKE|ILIKE|SIMILAR TO a_expr (reduce) versus shifting ESCAPE (other chunk, affects substr_list 17168); the ESCAPE variants themselves are declared %prec LIKE/ILIKE/SIMILAR
- **Precedence:** LIKE/ILIKE/SIMILAR (841) \< ESCAPE (842)
- **Effect:** An ESCAPE directly after such a pattern binds to that operator. Inside the SIMILAR form of substr_list this takes the substring's ESCAPE ('substring(a similar b like c escape d)' fails at ')'). In target_el, an ESCAPE after LIKE is never a label. The ESCAPE variants (a_expr [NOT_LA] LIKE|ILIKE a_expr ESCAPE a_expr, SIMILAR TO ... ESCAPE) are declared %prec LIKE/ILIKE/SIMILAR, so a completed 'a LIKE b ESCAPE c' is still at the nonassoc level 841: SELECT 1 LIKE 'a' ESCAPE 'b' LIKE 'c' fails at the second LIKE. In the other direction, Bison reports nonassoc errors only when the pending level-841 rule ends in an a_expr. SELECT 1 IN (1) IN (true), SELECT 1 IN (1) LIKE 'x', SELECT 'a' LIKE ANY (ARRAY['x']) LIKE 'y' and SELECT 1 in (1) in are all accepted. The precedence-climbing loop has to model this exactly.

### PREC-14-09 · gram.y 15254

- **Rule:** binary/prefix a_expr rules (15250-15291) versus bare-label operator keywords (IS, COLLATE, AT, AND, OR, LIKE, ...)
- **Precedence:** operator levels at gram.y 834-904
- **Effect:** When such a keyword binds tighter than the pending operator, it is shifted into that operator's operand, where target_el's BareColLabel alternative does not exist. So 'SELECT true AND false IS' and 'SELECT 1 + 1 collate' fail at end of input, while 'SELECT 1 is' labels the column.

### PREC-14-10 · gram.y 15588

- **Rule:** a_expr: a_expr subquery_Op sub_type select_with_parens | '(' a_expr ')' %prec Op (15600)
- **Precedence:** Op
- **Effect:** These %prec annotations resolve no conflict; Bison reports none. Both rules are reduced in consistent states (4243, 5335), so 'a op ANY(...)' behaves as a finished operand.

## Action checks

### CHK-14-01 · frame_extent · gram.y 16797

- **Message:** `frame start cannot be UNBOUNDED FOLLOWING`
- **SQLSTATE:** `42P20`
- **Position:** @1: first token of the single bound (UNBOUNDED)
- **Condition:** frame_extent: frame_bound where the bound is UNBOUNDED FOLLOWING (no BETWEEN). Raised on reduction in consistent state 6101, before any later token is read.

### CHK-14-02 · frame_extent · gram.y 16802

- **Message:** `frame starting from following row cannot end with current row`
- **SQLSTATE:** `42P20`
- **Position:** @1: first token of the offset a_expr
- **Condition:** A single bound '\<expr> FOLLOWING', whose implicit end is CURRENT ROW. Raised before the next token is read.

### CHK-14-03 · frame_extent · gram.y 16821

- **Message:** `frame start cannot be UNBOUNDED FOLLOWING`
- **SQLSTATE:** `42P20`
- **Position:** @2: first token of the first bound
- **Condition:** BETWEEN UNBOUNDED FOLLOWING AND ...; this is the first BETWEEN check. Raised in consistent state 6434 without reading a lookahead.

### CHK-14-04 · frame_extent · gram.y 16826

- **Message:** `frame end cannot be UNBOUNDED PRECEDING`
- **SQLSTATE:** `42P20`
- **Position:** @4: first token of the second bound
- **Condition:** BETWEEN ... AND UNBOUNDED PRECEDING; second check, so it also fires for CURRENT ROW or FOLLOWING starts.

### CHK-14-05 · frame_extent · gram.y 16832

- **Message:** `frame starting from current row cannot have preceding rows`
- **SQLSTATE:** `42P20`
- **Position:** @4: first token of the second bound
- **Condition:** BETWEEN CURRENT ROW AND \<expr> PRECEDING; third check.

### CHK-14-06 · frame_extent · gram.y 16839

- **Message:** `frame starting from following row cannot have preceding rows`
- **SQLSTATE:** `42P20`
- **Position:** @4: first token of the second bound
- **Condition:** BETWEEN \<expr> FOLLOWING AND (\<expr> PRECEDING | CURRENT ROW); fourth check.

### CHK-14-07 · json_format_clause · gram.y 17377

*Corrected by review item R-14-OC-7.*

- **Message:** `unrecognized JSON encoding: %s`
- **SQLSTATE:** `22023`
- **Position:** @4: the name token after ENCODING
- **Condition:** FORMAT JSON ENCODING name where name is not case-insensitively utf8, utf16 or utf32. The %s is the ColId string: downcased identifier, quoted text verbatim, or keyword in lower case. Raised on reduction in state 5597 without reading a lookahead. Exception: when the name is a UIDENT (FORMAT JSON ENCODING U&"x"), base_yylex lexes the following token while fetching the name, to look for UESCAPE, so a lexer error in that following token (such as an unterminated literal) is raised before this ereport.

### CHK-14-08 · AexprConst · gram.y 17702

*Corrected by review item R-14-OC-7.*

- **Message:** `type modifier cannot have parameter name`
- **SQLSTATE:** `42601`
- **Position:** arg->location: first token (param_name) of the first named argument in list order
- **Condition:** func_name '(' func_arg_list opt_sort_clause ')' Sconst (typed literal with typmods) where an argument is 'name := expr' or 'name => expr'. Raised right after the Sconst (consistent state 5347). Exception: when the Sconst is a USCONST (f(x := 1) U&'lit'), base_yylex lexes the following token while fetching it, to look for UESCAPE, so a lexer error in that following token (such as an unterminated literal) is raised before this ereport. The same holds for CHK-14-09.

### CHK-14-09 · AexprConst · gram.y 17708

- **Message:** `type modifier cannot have ORDER BY`
- **SQLSTATE:** `42601`
- **Position:** @4: the ORDER token
- **Condition:** The same production with a non-empty ORDER BY inside the parentheses and no named arguments.

### CHK-14-10 · columnref (makeColumnRef gram.y 19073, check_indirection 19248) · gram.y 17232

- **Message:** `parser_yyerror("improper use of \"*\"") -> 'improper use of "*" at or near "<tok>"' or 'improper use of "*" at end of input'`
- **SQLSTATE:** `42601`
- **Position:** The lookahead token after the columnref, which state 2624 fetches before reducing.
- **Condition:** An indirection element '.\*' that is not the last element, either before the first subscript or in the subscripted tail (a.\*.b, a.\*[1], a[1].\*.b).

### CHK-14-11 · qualified_name (makeRangeVarFromQualifiedName -> check_qualified_name gram.y 19211) · gram.y 17614

- **Message:** `parser_yyerror("syntax error") -> 'syntax error at or near "<tok>"' or 'syntax error at end of input'`
- **SQLSTATE:** `42601`
- **Position:** The token after the qualified_name (states 1434/4312 fetch it).
- **Condition:** The indirection contains '.\*' or a subscript, as in FROM t.\* or INSERT INTO s.t[1]. Checked before the dotted-name count.

### CHK-14-12 · qualified_name (makeRangeVarFromQualifiedName gram.y 19699) · gram.y 17614

- **Message:** `improper qualified name (too many dotted names): %s`
- **SQLSTATE:** `42601`
- **Position:** @1: the leading ColId
- **Condition:** A ColId plus 3 or more '.name' elements. The %s is all names joined with '.', unquoted (NameListToString).

### CHK-14-13 · func_name (check_func_name gram.y 19228) · gram.y 17643

- **Message:** `parser_yyerror("syntax error") -> 'syntax error at or near "<tok>"'`
- **SQLSTATE:** `42601`
- **Position:** The token after the func_name: '(' or the SCONST in expressions, or whatever follows in DDL.
- **Condition:** func_name of the form ColId indirection where the indirection contains '.\*' or a subscript, for example a[1](2), a.\*(1), or a.b[1] 'x'.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-14-001** · reject · `SELECT sum(x) OVER (ORDER BY x ROWS UNBOUNDED FOLLOWING) FROM (VALUES (1)) v(x)`  
  42P20 'frame start cannot be UNBOUNDED FOLLOWING' at UNBOUNDED (frame_extent 16797).
- **T-14-002** · reject · `SELECT sum(x) OVER (ORDER BY x ROWS 1 FOLLOWING EXCLUDE bogus) FROM (VALUES (1)) v(x)`  
  42P20 'frame starting from following row cannot end with current row' at '1'. The action fires in consistent state 6101, before the bad token 'bogus' is read.
- **T-14-003** · reject · `SELECT sum(x) OVER (ORDER BY x ROWS BETWEEN 1 FOLLOWING AND CURRENT ROW) FROM (VALUES (1)) v(x)`  
  42P20 'frame starting from following row cannot have preceding rows' at CURRENT (@4).
- **T-14-004** · accept · `SELECT sum(x) OVER (ORDER BY x ROWS BETWEEN + 1 PRECEDING AND CURRENT ROW) FROM (VALUES (1)) v(x)`  
  BETWEEN followed by '+' is shifted as the frame BETWEEN (state 6096, BETWEEN \< '+').
- **T-14-005** · reject · `SELECT sum(x) OVER (ROWS between PRECEDING) FROM (VALUES (1)) v(x)`  
  Syntax error at or near ')'. PRECEDING after BETWEEN forces the BETWEEN form and becomes a columnref, so PRECEDING/FOLLOWING is then missing.
- **T-14-006** · reject · `SELECT sum(x) OVER (ROWS BETWEEN LIKE PRECEDING AND CURRENT ROW) FROM (VALUES (1)) v(x)`  
  Syntax error at or near 'LIKE', an explicit %nonassoc error in state 6096.
- **T-14-007** · reject · `SELECT count(*) OVER (rows) FROM (VALUES (1)) v(x) WINDOW rows AS ()`  
  Syntax error at or near ')'. ROWS cannot be an existing window name (%prec Op), so it starts a frame clause.
- **T-14-008** · accept · `SELECT count(*) OVER rows FROM (VALUES (1)) v(x) WINDOW rows AS ()`  
  OVER ColId and window_definition ColId both accept the unreserved keyword ROWS.
- **T-14-009** · reject · `SELECT a.*.b FROM (VALUES (1)) a(b)`  
  42601 'improper use of "\*" at or near "FROM"' from makeColumnRef, reported at the lookahead token.
- **T-14-010** · reject · `SELECT * FROM a.b.c.d`  
  42601 'improper qualified name (too many dotted names): a.b.c.d' with the cursor at 'a'.
- **T-14-011** · reject · `SELECT * FROM pg_class.*`  
  42601 'syntax error at end of input' from check_qualified_name; the grammar's indirection accepts '.\*'.
- **T-14-012** · reject · `SELECT foo(x := 1) 'bar'`  
  42601 'type modifier cannot have parameter name' at 'x'.
- **T-14-013** · reject · `SELECT foo(1 ORDER BY 2) 'bar'`  
  42601 'type modifier cannot have ORDER BY' at 'ORDER'.
- **T-14-014** · reject · `SELECT json_serialize('{}' FORMAT JSON ENCODING latin1)`  
  22023 'unrecognized JSON encoding: latin1' at 'latin1'.
- **T-14-015** · accept · `SELECT 1 is, 2 and, 3 collate, 4 format FROM (VALUES (1)) v(x)`  
  Bare-label keywords followed by ',' or FROM become column labels (states 2326, 2152, 2192, 2283).
- **T-14-016** · reject · `SELECT true AND false IS`  
  Syntax error at end of input. IS binds tighter than AND, so it is shifted into AND's right operand, where no label alternative exists.
- **T-14-017** · accept · `SELECT x FROM (VALUES (1)) v(x) WHERE x = ANY (ARRAY[1]) = true`  
  'x = ANY(...)' is a finished a_expr, and the following '=' applies to it.
- **T-14-018** · reject · `SELECT x FROM (VALUES (1)) v(x) WHERE true = x = ANY (ARRAY[1])`  
  Syntax error at or near '=' (the second one). The nonassoc '=' is decided before ANY is seen.
- **T-14-019** · reject · `SELECT 'abc' SIMILAR TO ANY (ARRAY['a%'])`  
  Syntax error at or near 'ANY': SIMILAR TO is not a subquery_Op.
- **T-14-020** · reject · `SELECT json_object('a'::text VALUE 1)`  
  Syntax error at or near 'VALUE': only a bare c_expr may precede VALUE.
- **T-14-021** · accept · `SELECT json_object('a' || 'b' : 1, k VALUE 2) FROM (VALUES ('x')) v(k)`  
  The 'a_expr :' and 'c_expr VALUE' forms can be mixed in one key/value list.
- **T-14-022** · reject · `SELECT operator(1)`  
  Syntax error at or near '1'. At an a_expr primary, 'OPERATOR (' always starts OPERATOR(any_operator) (state 1342). *(corrected by R-14-OC-3)*
- **T-14-023** · reject · `SELECT xmlexists('//a' PASSING BY REF BY REF '<a/>')`  
  Syntax error at or near the second 'REF'. After the leading mechanism, BY is a columnref c_expr, and REF cannot follow it.
- **T-14-024** · reject · `SELECT lag(1) IGNORE NULLS FIRST OVER ()`  
  Syntax error at or near 'NULLS': NULLS before FIRST is filtered to NULLS_LA.
- **T-14-025** · reject · `SELECT extract(value FROM now())`  
  Syntax error at or near 'value': extract_arg accepts only IDENT, six datetime keywords, or a string constant.
- **T-14-026** · reject · `SELECT substring('abc' similar 'a' like 'b' escape '#')`  
  Syntax error at or near ')'. ESCAPE binds to the inner LIKE (LIKE \< ESCAPE), so the substring SIMILAR form has no ESCAPE left.
- **T-14-027** · reject · `SELECT ARRAY[[1,2], ARRAY[3,4]]`  
  Syntax error at or near the second 'ARRAY': array_expr_list elements must be bracketed sub-arrays.
- **T-14-028** · reject · `CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA`  
  Syntax error at or near 'DATA'. WITH after IS JSON is always shifted into json_key_uniqueness_constraint_opt (state 3420).
- **T-14-029** · reject · `SELECT 1 format json`  
  Syntax error at or near 'format'. FORMAT before JSON becomes FORMAT_LA, which is not a bare label and cannot follow a target.
- **T-14-030** · reject · `WAIT FOR LSN 1`  
  Syntax error at or near '1': WaitStmt requires a string constant for the LSN.
- **T-14-031** · reject · `SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd')` · *review R-14-XT-1*  
  syntax error at or near "SIMILAR" (pos 31). The %nonassoc conflict between a_expr LIKE a_expr and SIMILAR resolves to an error before the substring SIMILAR form is reached.
- **T-14-032** · reject · `SELECT substring(NOT 'a' LIKE 'b' SIMILAR 'c' ESCAPE 'd')` · *review R-14-XT-2*  
  syntax error at or near "SIMILAR" (pos 35), not at 'c'. The nonassoc check comes before treating SIMILAR as SIMILAR TO in a nested loop.
- **T-14-033** · reject · `SELECT substring('a' LIKE 'b' ESCAPE 'x' SIMILAR 'c' ESCAPE 'd')` · *review R-14-XT-3*  
  syntax error at or near "SIMILAR" (pos 42). a_expr LIKE a_expr ESCAPE a_expr is declared %prec LIKE, so it is still nonassoc with SIMILAR.
- **T-14-034** · accept · `SELECT substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd')` · *review R-14-XT-4*  
  IN's right operand is parenthesized, so no shift/reduce conflict arises. The outermost loop stops at SIMILAR (LA2 is not TO) and takes the substring SIMILAR form.
- **T-14-035** · reject · `SELECT position('a' IS NULL IN 'b')` · *review R-14-XT-5*  
  syntax error at or near "NULL" (pos 24). IS is a b_expr operator (IS [NOT] DISTINCT FROM, IS [NOT] DOCUMENT), so the error is at the token after IS.
- **T-14-036** · accept · `SELECT * FROM generate_series(1,2) over (x)` · *review R-14-XT-6*  
  func_expr_windowless takes no OVER suffix. 'over' is an unreserved ColId used as a table alias with the column alias list (x).
- **T-14-037** · reject · `SELECT 1 = ANY (1, 2)` · *review R-14-XT-7*  
  syntax error at or near "," (pos 18). After sub_type, only '(' a_expr ')' or select_with_parens is allowed. The c_expr implicit-row paren rule must not be reused here.
- **T-14-038** · reject · `SELECT 1 = ANY (ARRAY[1,2])[1]` · *review R-14-XT-8*  
  syntax error at or near "[" (pos 28). The subquery a_expr is reduced in consistent state 5335, and neither it nor '(' a_expr ')' takes indirection.
- **T-14-039** · reject · `CREATE VIEW v AS SELECT '{}' IS NOT JSON WITH CHECK OPTION` · *review R-14-XT-9*  
  syntax error at or near "CHECK" (pos 47). State 4229 (IS NOT JSON, see PREC-14-07) shifts WITH into json_key_uniqueness_constraint_opt by %prec UNBOUNDED, so WITH CHECK OPTION is unreachable. *(corrected by R-14-OC-1)*
- **T-14-040** · accept · `SELECT xmlexists(operator(1) PASSING x)` · *review R-14-XT-10*  
  This is a c_expr-only position with no qual_Op item, so OPERATOR reduces to type_function_name and operator(1) is an ordinary function call. The OPERATOR '(' shift preference applies only in a_expr/b_expr starts (state 1342) and def_arg (state 4583).

## Notes

- **N-14-01:** Evidence: claims about the automaton were checked with Bison 3.8.2 on REL_19 gram.y (bison --report=state,lookaheads,solved, 6574 states). In this chunk, only these states have precedence-resolved conflicts: 4251 (window name), 6098 (UNBOUNDED), 6096 (frame BETWEEN), 1342 and 4583 (OPERATOR '('), and 3409, 3420, 4229, 4768, 4769 (IS [NOT] JSON; 4229 is a_expr IS NOT json_predicate_type_constraint . json_key_uniqueness_constraint_opt, resolved as shift against WITH/WITHOUT like 3420 for IS JSON). Everything else in 16549-17749 is conflict-free LALR(1). The cited state numbers come from that run. The tests have not been run against a server. The adversarial review had no PostgreSQL 19 build either: it checked every accept/reject and error-token claim with a table-driven LALR simulation of the REL_19 automaton (bison 3.8.2 --report=state,lookaheads,solved, with default reductions and the parser.c token filter). All 30 spec tests, every cited state number and the FOLLOW_T set of state 1384 checked out. *(corrected by R-14-OC-1, R-14-OC-8)*
- **N-14-02:** Action timing: frame_extent (states 6101/6434), json_format_clause with ENCODING (5597), the typmod typed literal in AexprConst (5347) and a_expr 'row OVERLAPS row' (3448) are reduced in consistent states without fetching a lookahead. Their ereports therefore fire before any later token is examined, and a later syntax error never wins. This holds for parser errors. But when the last token of a checked construct is UIDENT or USCONST (FORMAT JSON ENCODING U&"x", or a typmod literal f(x := 1) U&'lit'), base_yylex lexes the following token while fetching it, to look for UESCAPE. A lexer error in that following token, such as an unterminated literal, is then raised before the grammar action's ereport. The frame_extent and OVERLAPS checks are unaffected because their last token (FOLLOWING, PRECEDING, ROW, ')') is not a filtered token. columnref, func_name and qualified_name with indirection are reduced only after the following token has been fetched (states 2624, 1057, 1434, 4312), so their parser_yyerror reports that token. *(corrected by R-14-OC-7)*
- **N-14-03:** parser_yyerror text is '\<msg> at or near "\<raw source text of the token>"' or '\<msg> at end of input', with SQLSTATE 42601. The cursor is the 1-based character position of that token. The quoted text is the raw lexeme: string literals keep their quotes and identifiers keep their original case and quotes. check_qualified_name and check_func_name use the message 'syntax error', which looks the same as an ordinary grammar error.
- **N-14-04:** Locations: YYLLOC_DEFAULT (gram.y 72) takes the first RHS symbol whose location is >= 0. So @n is the first token of symbol n, and empty optional clauses have no location (-1). For frame bounds, @ is the first token of the bound's a_expr, for example '(' or '-'.
- **N-14-05:** FOLLOW_T for bare labels after a target a_expr (state 1384 lookahead set): EOF, ',', ')', ';', FROM, INTO, WHERE, GROUP_P, HAVING, WINDOW, UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, ON, RETURNING, WITH, CREATE, GRANT, FORMAT_LA. If LA2 is in neither this set nor the operator continuation, Bison reports the error at LA2 under either interpretation. NOT, NULL, ESCAPE, FORMAT, JSON, VALUE, ROW, SELECT and TABLE are plain bare labels after a target. For example, 'SELECT 1 null' labels the column 'null', and 'SELECT 1 NOT NULL' fails at NULL.
- **N-14-06:** Keywords that are not bare labels make the optional suffixes LL(1): WITHIN, FILTER, IGNORE, RESPECT and OVER after calls; YEAR through SECOND in opt_interval; VARYING; PRECISION; WITH; WITHOUT; ARRAY. They can never become labels, so 'SELECT f() over' is a syntax error at end of input.
- **N-14-07:** Special forms introduced by a col_name keyword followed by '(' (SUBSTRING, OVERLAY, TRIM, POSITION, EXTRACT, NORMALIZE, XML\*, JSON\*, COALESCE, ...) are func_expr_common_subexpr. They take no WITHIN GROUP, FILTER, IGNORE NULLS or OVER: 'SELECT substring('a', 1) OVER ()' fails at OVER. Their plain-call fallbacks allow no VARIADIC, ALL, DISTINCT, ORDER BY or '\*'. A schema-qualified name gives an ordinary call.
- **N-14-08:** Subquery comparisons: 'a op ANY(...)' is a finished a_expr. 'x = ANY(arr)::text' parses as '(x = ANY(arr))::text', and 'a = ANY(b) = c' as '(a = ANY(b)) = c'. 'a = b = ANY(c)' fails at the second '=' because nonassoc is decided at the operator token. 'x = ANY((SELECT ...))' with doubled parentheses is still the subquery form.
- **N-14-09:** Interplay with the token filter: FORMAT before JSON is FORMAT_LA everywhere, so 'SELECT 1 format json' fails while 'SELECT 1 format' labels the column. 'IGNORE NULLS FIRST' fails at NULLS (NULLS_LA). NOT before BETWEEN, IN, LIKE, ILIKE or SIMILAR is NOT_LA, which is never a bare label and is an explicit error right after the frame BETWEEN. Plain WITH/WITHOUT start the JSON wrapper and uniqueness clauses, because a Typename only absorbs WITH_LA/WITHOUT_LA before TIME.
- **N-14-10:** OVERLAPS (gram.y 15432, other chunk) raises 42601 'wrong number of parameters on left side of OVERLAPS expression' or '... right side ...' at @1/@3, the first token of the offending row. It fires right after the right row: SELECT (1,2) OVERLAPS ROW(3) fails at ROW. Rows take no indirection: '(1,2).x' and 'ROW(1).x' fail at '.'.
- **N-14-11:** AexprConst: a generic typed literal 'name 'lit'' accepts any type_function_name or ColId-indirection name, including unreserved and type_func_name keywords. 'left 'x'' parses as a literal, and so does JSON_OBJECT(KEY 'a' VALUE 1), whose key is a literal of type key; the KEY c_expr VALUE syntax at 17462 is commented out. col_name keywords form typed literals only through their ConstTypename productions. INTERVAL '(' p ')' 'lit' takes no trailing interval fields.
- **N-14-12:** Lists: a ',' after a list element always continues the list, except in '(' expr_list ',' a_expr ')' (row/implicit_row) and 'func_arg_list ',' VARIADIC', where the comma is shared with the parent (Bison states 3388, 4795, 4865, 3057).
- **N-14-13:** ColId versus ColLabel: window names, existing-window references, columnref heads, qualified_name heads, the head of a dotted func_name, and name all use ColId, so reserved and type_func_name keywords are rejected there. An unqualified func_name is type_function_name, not ColId. It accepts type_func_name keywords (left(...), is(...), similar 'x' as a typed literal) and rejects col_name keywords. Only the head of a dotted func_name is ColId, which is why left.x fails at '.'. attr_name after '.', labels after AS, and json_argument labels accept every keyword. func_arg_expr parameter names use type_function_name, so col_name keywords are not allowed there. *(corrected by R-14-OC-5)*
- **N-14-14:** frameOptions encoding (parsenodes.h 610-639): START_x \<\< 1 equals END_x. The BETWEEN checks run in this order: start UNBOUNDED FOLLOWING; end UNBOUNDED PRECEDING; CURRENT ROW start with a PRECEDING end; FOLLOWING start with a PRECEDING or CURRENT ROW end.
- **N-14-15:** These chunk constructs are new in 19: WaitStmt and null_treatment. The func_expr checks tied to within_group_clause (cannot use multiple ORDER BY clauses / DISTINCT / VARIADIC with WITHIN GROUP, gram.y 16029-16045) are raw-parser errors, but they belong to the func_expr chunk.
- **N-14-16:** There are no WARNING or NOTICE ereports in 16549-17749, and the makefuncs helpers called here (makeJsonFormat, makeJsonBehavior, makeJsonKeyValue, makeJsonValueExpr, makeTypeNameFromNameList) raise no errors.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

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

## Review items

Every item of the adversarial review ([verify 14](../planning/workflows/gram19-rd-spec/agents/29-verify-14-xml-root-version.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is largely reliable: all 30 tests, the full action-check inventory (positions, SQLSTATEs, timing), FOLLOW_T and the cited Bison states match a simulation of the REL_19 automaton. However, the substr_list SIMILAR procedure misses the %nonassoc error at SIMILAR, the position_list error-position rule is wrong for IS-forms, func_expr_windowless callers are missing from the suffix rule, and a few explanatory claims (state 4229, ESCAPE %prec, unqualified operator(), reserved-keyword parameter names, col_name '(' forms) are over-generalized.

### Refuted decision procedures

#### R-14-REF-1 · substr_list

- **Why:** After 'a' LIKE 'b', the lookahead SIMILAR could either reduce the level-841 %nonassoc rule a_expr LIKE a_expr or be shifted into that rule's right operand. Bison resolves this conflict as an explicit error (states 3421, 4849, 4240, 3403, 4234, 5326 and their siblings), so the substring SIMILAR item is never reached. The spec says the outermost loop 'stops at SIMILAR when LA2 is not TO'. Taken literally, that returns 'a' LIKE 'b' as the first argument and accepts the SIMILAR form. Its rule that nested loops 'treat SIMILAR as SIMILAR TO and fail at LA2' reports the error at 'c' instead of SIMILAR. The ESCAPE variants are declared %prec LIKE/ILIKE/SIMILAR, so they produce the same error. This was checked by simulating the REL_19 Bison 3.8.2 tables.
- **Counterexample:** SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd'). Bison: syntax error at or near "SIMILAR" (pos 31). Related cases: SELECT substring(NOT 'a' LIKE 'b' SIMILAR 'c' ESCAPE 'd') fails at SIMILAR (pos 35), not at 'c'. SELECT substring('a' LIKE 'b' ESCAPE 'x' SIMILAR 'c' ESCAPE 'd') fails at SIMILAR (pos 42). SELECT substring('a' NOT BETWEEN 'b' AND 'c' SIMILAR 'd' ESCAPE 'e') fails at SIMILAR.
- **Fixed procedure:** In every operator loop of the first argument, outermost included, apply the %nonassoc check first when cur==SIMILAR. The check fires if the left operand was just completed by a level-841 rule that ends in an a_expr: [NOT] LIKE, [NOT] ILIKE or [NOT] SIMILAR TO (with or without ESCAPE), or [NOT] BETWEEN [SYMMETRIC] b_expr AND a_expr. In that case report 'syntax error at or near "SIMILAR"', whatever LA2 is. The check does not fire after [NOT] IN (...), after the subquery forms (x LIKE ANY (...)), or after postfix IS/ISNULL/NOTNULL forms. For example, substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd') is accepted. Only after the check passes: in the outermost loop, stop at SIMILAR when LA2 != TO and parse 'SIMILAR a_expr ESCAPE a_expr'. In a nested loop where SIMILAR binds tighter than the pending operator (under NOT, AND, '=', '\<', IS DISTINCT FROM, ...), consume SIMILAR as SIMILAR TO and report the error at LA2 if it is not TO.
- **Applied:** DP-14-19 (also DP-13-12 in chunk 13, which states the same SIMILAR rule). The %nonassoc check at SIMILAR now runs first in every loop of the first argument, the outermost-loop stop and the nested-loop SIMILAR TO rule apply only after it passes, and the counterexample is added as an example.

#### R-14-REF-2 · position_list

- **Why:** b_expr has the rules b_expr IS [NOT] DISTINCT FROM b_expr and b_expr IS [NOT] DOCUMENT_P, so IS and IS NOT are shifted inside POSITION's b_expr. The syntax error only shows up at the token after IS or IS NOT. The spec's rule 'An a_expr-only operator in either operand is a syntax error at that operator' therefore gives the wrong cursor for every IS-based a_expr predicate.
- **Counterexample:** SELECT position('a' IS NULL IN 'b'). Bison: syntax error at or near "NULL" (pos 24), not at IS. Likewise IS NOT NULL fails at NULL, IS TRUE at TRUE, IS JSON at JSON and IS NORMALIZED at NORMALIZED. position('a' IS DOCUMENT IN 'b') and position('a' IS NOT DISTINCT FROM 'b' IN 'c') are accepted.
- **Fixed procedure:** After POSITION '(', parse b_expr, then IN_P, then b_expr, then ')'. Inside b_expr, IS starts an operator. After IS [NOT], only DISTINCT FROM b_expr or DOCUMENT_P is valid, so any other IS form fails at the token after IS or IS NOT. Operators that b_expr lacks entirely fail at the operator token itself: AND, OR, prefix NOT, NOT_LA, LIKE, ILIKE, SIMILAR, BETWEEN, a second IN, ISNULL, NOTNULL, COLLATE, AT, and row OVERLAPS.
- **Applied:** DP-14-20 (also N-13-06 in chunk 13). IS forms other than IS [NOT] DISTINCT FROM and IS [NOT] DOCUMENT now fail at the token after IS or IS NOT, operators that b_expr lacks fail at the operator itself, and the counterexamples are added as examples.

### Missing decision procedures

- **R-14-MDP-1:** added verbatim as DP-14-41.

### Missing action checks

None.


### Extra tests

R-14-XT-1 … R-14-XT-10 are added verbatim as T-14-031 … T-14-040.

### Other corrections

#### R-14-OC-1

> Notes/evidence and precedenceUses 17450: the list of precedence-resolved conflict states omits state 4229. That state is a_expr IS NOT json_predicate_type_constraint . json_key_uniqueness_constraint_opt, where rule 2436 against WITH/WITHOUT is resolved as shift, the same as state 3420 for IS JSON. Both IS JSON and IS NOT JSON therefore swallow a following WITH/WITHOUT: SELECT x IS NOT JSON WITH DATA fails at DATA.

- **Applied:** N-14-01, PREC-14-07, DP-14-32, T-14-039 (also PREC-13-25 in chunk 13). State 4229 is added to the conflict-state lists, and IS NOT JSON is stated to swallow a following WITH/WITHOUT like IS JSON.

#### R-14-OC-2

> precedenceUses 15298 is incomplete. The ESCAPE variants (a_expr [NOT_LA] LIKE|ILIKE a_expr ESCAPE a_expr, SIMILAR TO ... ESCAPE) are declared %prec LIKE/ILIKE/SIMILAR, so a completed 'a LIKE b ESCAPE c' is still at the nonassoc level 841: SELECT 1 LIKE 'a' ESCAPE 'b' LIKE 'c' fails at the second LIKE. In the other direction, Bison reports nonassoc errors only when the pending level-841 rule ends in an a_expr. SELECT 1 IN (1) IN (true), SELECT 1 IN (1) LIKE 'x', SELECT 'a' LIKE ANY (ARRAY['x']) LIKE 'y' and SELECT 1 in (1) in are all accepted. The precedence-climbing loop has to model this exactly.

- **Applied:** PREC-14-08. The entry now says that the ESCAPE variants keep the nonassoc level 841 and that nonassoc errors arise only after level-841 rules ending in an a_expr, with the review's examples.

#### R-14-OC-3

> precedenceUses 16956 overstates the case with 'A function named operator cannot be called unqualified'. That holds only where qual_Op or qual_all_Op can start, which is a_expr/b_expr primaries and def_arg. In c_expr-only and func_expr_windowless positions, operator(...) is an ordinary call: SELECT xmlexists(operator(1) PASSING x), SELECT \* FROM operator(1) and CREATE INDEX ON t (operator(x)) are all accepted.

- **Applied:** PREC-14-04, DP-14-25, T-14-022 (also DP-13-15, PREC-13-23 and T-13-024 in chunk 13). The OPERATOR '(' shift is now limited to positions where qual_Op or qual_all_Op can start, and operator(...) is an ordinary call in c_expr-only and func_expr_windowless positions.

#### R-14-OC-4

> func_arg_expr decision: the sentence 'col_name and reserved keywords ... become columnrefs, and the arrow is then a syntax error' is wrong for reserved keywords, which never become columnrefs. SELECT f(from => 1) and SELECT f(select := 1) fail at the keyword itself (pos 10). Only reserved words that start an expression (NULL, TRUE, USER, CURRENT_DATE, DEFAULT, ...) and VARIADIC reach the arrow, as in f(null => 1) and f(variadic => 1). The procedure itself ('otherwise parse an a_expr') still gives the right result.

- **Applied:** DP-14-14. Reserved keywords no longer "become columnrefs": they fail at the keyword itself unless they start an expression (or are VARIADIC), and f(from => 1) is added as an example.

#### R-14-OC-5

> Notes, 'ColId versus ColLabel': an unqualified func_name is type_function_name, not ColId. It accepts type_func_name keywords (left(...), is(...), similar 'x' as a typed literal) and rejects col_name keywords. Only the head of a dotted func_name is ColId, which is why left.x fails at '.'.

- **Applied:** N-14-13. An unqualified func_name is now described as type_function_name (type_func_name keywords allowed, col_name keywords rejected), with only the head of a dotted func_name being ColId.

#### R-14-OC-6

> c_expr-start decision ('col_name keyword: if LA2=='(', its special form'): many col_name keywords have no expression-level '(' form and are not type continuations. These are BETWEEN, BIGINT, BOOLEAN_P, INOUT, INT_P, INTEGER, NATIONAL, NONE, OUT_P, PRECISION, REAL, SETOF, SMALLINT, VALUES, XMLATTRIBUTES (outside XMLELEMENT), XMLNAMESPACES, XMLTABLE and JSON_TABLE. With LA2 '(' they are a syntax error at '(': SELECT int(1), SELECT values(1), SELECT xmltable(1), SELECT between(1) and SELECT inout(1) all fail at '('.

- **Applied:** DP-14-25. The col_name keyword branch now lists the keywords without an expression-level '(' form or type continuation, which fail at '('.

#### R-14-OC-7

> Action-timing note ('a later syntax error never wins'): this holds for parser errors. But when the last token of a checked construct is UIDENT or USCONST (FORMAT JSON ENCODING U&"x", or a typmod literal f(x := 1) U&'lit'), base_yylex lexes the following token while fetching it, to look for UESCAPE. A lexer error in that following token, such as an unterminated literal, is then raised before the grammar action's ereport. The frame_extent and OVERLAPS checks are unaffected because their last token (FOLLOWING, PRECEDING, ROW, ')') is not a filtered token.

- **Applied:** N-14-02, CHK-14-07, CHK-14-08. The "a later syntax error never wins" claim is limited to parser errors, with the UIDENT/USCONST exception for lexer errors in the following token.

#### R-14-OC-8

> Verification method, for the reader: no PostgreSQL 19 build was available in this read-only session. Every accept/reject and error-token claim above was checked with a table-driven LALR simulation of the REL_19 automaton (bison 3.8.2 --report=state,lookaheads,solved, with default reductions and the parser.c token filter). All 30 spec tests and every cited state number (4251, 6096, 6098, 6101, 6434, 1342, 4583, 3409, 3420, 4768, 4769, 2601, 2624, 3057, 3331, 3349, 4186, 4243, 5335, 4877, 5347, 5597, 5603, 5308, 5320, 4824-4826, 5313, 5315, 4183, 4838, 3388, 4795, 4865, 1434, 4312, 1057) and the FOLLOW_T set of state 1384 checked out.

- **Applied:** N-14-01. The review's verification method and result are recorded next to the spec's own evidence note.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
