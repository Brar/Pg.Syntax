# gram19-rd-spec / verify 4: opt_no_inherit…

> Verbatim rendering of agent `abef04312b37eac8a` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`19-verify-4-opt-no-inherit.json`](19-verify-4-opt-no-inherit.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**:

part_elem / stats_param / index_elem (in ExclusionConstraintElem): head classification (DP at line 4707), final sentence 'No WITHIN GROUP/FILTER/OVER/'::'/subscript may follow a function head.'

**counterexample**:

(1) CREATE TABLE p (a int) PARTITION BY RANGE (f(a) OVER ()): PostgreSQL reports 'syntax error at or near "("' at position 54, not at OVER (49). (2) PARTITION BY RANGE (f(a) WITHIN GROUP (ORDER BY a)) fails at "GROUP" (56). (3) PARTITION BY RANGE (f(a) FILTER (WHERE a > 0)) fails at "(" (56). (4) CREATE TABLE t (a int, EXCLUDE (f(a) OVER (w) WITH =)) is ACCEPTED. (5) EXCLUDE (f(a) OVER () WITH =) fails at ")" (44). (6) EXCLUDE (f(a) FILTER (WHERE true) WITH =) fails at "true" (52). Verified by simulating the REL_19 Bison tables.

**why**:

FILTER, OVER, WITHIN, IGNORE and RESPECT are UNRESERVED keywords (kwlist.h), so they are ColId tokens. In part_elem, the suffix 'opt_collate opt_qualified_name' takes any ColId after the head as the operator-class name. In index_elem, index_elem_options takes it as the opclass any_name, which may be followed by '(' reloption_list ')'. Reloption names are ColLabels, so even WHERE is accepted. Bison therefore shifts these words as an opclass and fails at a later token, or accepts the input. Only stats_param has no opclass suffix and rejects them at once (CREATE STATISTICS s ON f(a) OVER () FROM t fails at OVER, 29). An RD that applies the stated rule reports the error too early in part_elem and index_elem, and rejects valid index_elem input.

**fixedProcedure**:

Drop the WITHIN/FILTER/OVER special case. After any head (ColId, function, or '(' a_expr ')'): stats_param: the next token must be ',' or FROM, otherwise syntax error at that token (WITHIN, FILTER, OVER, '::', '[' and COLLATE all fail here). part_elem: [COLLATE any_name]; then, if the next token is a ColIdTok (IDENT, unreserved or col_name keyword, including FILTER, OVER, WITHIN, IGNORE, RESPECT, and NULLS when not followed by FIRST/LAST), parse it as the opclass any_name; then require ',' or ')'. index_elem: [COLLATE any_name]; optional opclass any_name (same ColIdTok rule), optionally followed by '(' reloption_list ')' with ColLabel names; [ASC|DESC]; [NULLS_LA FIRST|LAST]; then plain WITH. Directly after a head, only tokens that are neither a ColIdTok nor a suffix keyword fail immediately ('::', '[', GROUP, other reserved words).


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: ExclusionConstraintElem: suffix between the index_elem head and WITH (index_elem_options, 8410)

**line**: 4554

**problem**:

The spec only says 'index_elem -> index_elem_options then WITH'. Before WITH: any ColId token after the head is the opclass, even FILTER, OVER, WITHIN, or NULLS when not followed by FIRST/LAST. '(' after an opclass starts opclass reloptions, whose option names are ColLabels. NULLS before FIRST/LAST is the NULLS_LA ordering. ASC/DESC must follow the opclass, never precede it.

**procedure**:

After the head: [COLLATE any_name]; if ColIdTok, parse the opclass any_name, then if '(' parse reloptions '(' reloption_list ')' (ColLabel ['=' def_arg] | ColLabel '.' ColLabel ['=' def_arg]); then [ASC|DESC]; then [NULLS_LA (FIRST|LAST)]; then require plain WITH (WITH_LA is a syntax error at WITH). Simulated against the REL_19 tables:
- EXCLUDE (c nulls WITH =): accepted, opclass 'nulls'.
- EXCLUDE (c NULLS FIRST WITH =): accepted.
- EXCLUDE (c COLLATE "C" text_ops (p = 1) ASC WITH =): accepted.
- EXCLUDE (c over WITH =): accepted.
- CREATE TABLE t (c int, EXCLUDE (c ASC text_ops WITH =)): syntax error at "text_ops" (39).


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: CREATE TABLE p (a int) PARTITION BY RANGE (f(a) OVER ())

**expect**: reject

**reason**:

syntax error at or near "(" at position 54. OVER is unreserved and becomes the opclass name after the function head, so the error is not at OVER.

#### extraTests [2]

**sql**: CREATE TABLE t (a int, EXCLUDE (f(a) OVER (w) WITH =))

**expect**: accept

**reason**: In index_elem, OVER is the opclass any_name and (w) is its reloption list, so raw_parser accepts the statement.

#### extraTests [3]

**sql**: CREATE TABLE t (a int, EXCLUDE (f(a) FILTER (WHERE true) WITH =))

**expect**: reject

**reason**:

syntax error at or near "true" at position 52. FILTER is the opclass, '(' starts the opclass reloptions, and WHERE is accepted as a ColLabel option name.

#### extraTests [4]

**sql**: CREATE EXTENSION foo FROM nulls 'abc

**expect**: reject

**reason**:

ERROR 42601 'unterminated quoted string at or near "'abc"' at position 33. The filter lexes the token after NULLS before the FROM item is reduced, so this lexer error comes before the 0A000.

#### extraTests [5]

**sql**: CREATE EXTENSION foo FROM U&'x' UESCAPE '!' 'abc

**expect**: reject

**reason**:

ERROR 0A000 'CREATE EXTENSION ... FROM is no longer supported' at position 22. With UESCAPE, parser.c consumes three tokens and clears its lookahead, so 'abc has not been lexed when the item reduces in a consistent state.

#### extraTests [6]

**sql**: CREATE TABLE p (a int) PARTITION BY RANGE (a.*(b))

**expect**: reject

**reason**:

check_func_name raises 'syntax error at or near "("' at position 47 when func_name (ColId with '.*' indirection) is reduced on lookahead '('. Bison's tables alone would accept this input.

#### extraTests [7]

**sql**: ALTER EXTENSION e ADD OPERATOR + (int4) 'abc

**expect**: reject

**reason**:

ERROR 42601 'missing argument' (HINT 'Use NONE to denote the missing argument of a unary operator.') at position 39, the ')'. oper_argtypes reduces in a consistent state, so this comes before the lexer error.

#### extraTests [8]

**sql**: CREATE SEQUENCE s AS float(0)

**expect**: reject

**reason**:

ERROR 22023 'precision for type float must be at least 1 bit' at position 28, the Iconst. This is the opt_float action, reached through SeqOptElem AS SimpleTypename.

#### extraTests [9]

**sql**: ALTER STATISTICS s SET STATISTICS -2147483648

**expect**: reject

**reason**:

syntax error at or near "2147483648" at position 36. 2147483648 overflows int32, so the lexer returns FCONST, and SignedIconst has no '-' FCONST alternative.

#### extraTests [10]

**sql**: CREATE TABLE t (a int, PRIMARY KEY USING INDEX TABLESPACE ts)

**expect**: reject

**reason**:

syntax error at or near "ts" at position 59. Directly after PRIMARY KEY, USING INDEX is ExistingIndex, and TABLESPACE is taken as the index name.


### otherCorrections (6)

- Notes, 'Element heads' item: the example ''f(a) OVER ()' is a syntax error at OVER' holds only for stats_param. In part_elem, OVER, FILTER and WITHIN (all unreserved) become the opclass, so PARTITION BY RANGE (f(a) OVER ()) fails at '(' (54). In index_elem the opclass may carry '(' reloptions: EXCLUDE (f(a) OVER () WITH =) fails at ')' (44), and EXCLUDE (f(a) OVER (w) WITH =) is accepted. 'a::text' and 'f(a)[1]' are correct in all three contexts.
- Notes, action-error timing exception: the UIDENT/USCONST case holds only without UESCAPE. With U&'..' UESCAPE 'c', parser.c consumes all three tokens and sets have_lookahead = false, so the token after the escape string has not been lexed and the FROM 0A000 wins (CREATE EXTENSION foo FROM U&'x' UESCAPE '!' 'abc gives 0A000 at 22). Errors raised while the U& argument itself is filtered always come first: 'UESCAPE must be followed by a simple string literal', 'invalid Unicode escape character', and str_udeescape errors.
- Notes, 'Cross-chunk errors reachable from this chunk' is incomplete. Checks in shared sub-rules that this chunk's statements reach directly:
  (a) oper_argtypes (9234), via ALTER EXTENSION ... ADD/DROP OPERATOR op (type): 42601 'missing argument' with HINT 'Use NONE to denote the missing argument of a unary operator.' at @3, the ')'. It reduces in a consistent state, so it fires before the next token is lexed.
  (b) aggr_arg (8768), via ... AGGREGATE agg(OUT int): 0A000 'aggregates cannot have output arguments' at @1. It is raised after the following ',' / ')' / ORDER has been read.
  (c) makeOrderedSetArgs (19292), via AGGREGATE agg(VARIADIC t ORDER BY ...) with a non-matching ordered argument: 0A000 'an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type' at the first ordered argument's location.
  (d) opt_float (14902), via SeqOptElem AS SimpleTypename and every Typename in AlterExtensionContentsStmt (DOMAIN, TYPE, CAST, TRANSFORM FOR): 22023 'precision for type float must be at least 1 bit' or '... must be less than 54 bits' at @2, the Iconst. It reduces in a consistent state.
  (e) function_with_argtypes' own 'ColId indirection' alternative (8614) calls check_func_name for FUNCTION/PROCEDURE/ROUTINE members. Example: ALTER EXTENSION e ADD FUNCTION a.* gives 'syntax error at end of input'.
- proposedSyntax for part_elem and stats_param: a key typed as FunctionCallExpressionSyntax is too narrow. func_expr_windowless also covers func_expr_common_subexpr: CAST, COALESCE, EXTRACT, TRIM, NULLIF, GREATEST/LEAST, POSITION, SUBSTRING, OVERLAY, NORMALIZE, TREAT, XML*, JSON*, MERGE_ACTION, the CURRENT_*/USER value functions, COLLATION FOR and CURRENT_SCHEMA. It also covers json_aggregate_func: JSON_OBJECTAGG and JSON_ARRAYAGG. Type the key as the shared ExpressionSyntax hierarchy, restricted at parse time to the func_expr_windowless subset, the same way index_elem does.
- Callers note is incomplete:
  - ConstraintElem FOREIGN KEY (4399-4400) also uses key_match and key_actions.
  - CreateForeignTableStmt uses OptInherit (5754, 5775).
  - IndexStmt uses OptTableSpace (8331, 8363).
  - alter_table_cmd ALTER COLUMN ... ADD GENERATED ... AS IDENTITY uses OptParenthesizedSeqOptList (2620).
  - CREATE [OR REPLACE] RECURSIVE VIEW uses columnList (11554, 11573).
  - PublicationObjSpec uses opt_column_list followed by OptWhereClause in four forms (10819-10879).
  - NumericOnly is also used by utility_option_arg (1190), var_value (1888), zone_value (1952), copy_generic_opt_arg (3661), def_arg (6645), COST/ROWS (8915/8919), operator_def_arg (10504), createdb_opt_item (11646) and the LARGE OBJECT forms (7402/7515/10596). In def_arg and operator_def_arg a leading '+'/'-' competes with qual_all_Op/all_Op, so the NumericOnly entry must not assume that a sign always starts a number.
- PartitionSpec message detail: identifiers longer than NAMEDATALEN-1 (63 bytes), quoted or not, are truncated by the lexer before parsePartitionStrategy runs. The lexer first emits NOTICE 42622 'identifier "..." will be truncated to "..."', and the 22023 message then shows the truncated value. So 'quoted ones verbatim' holds only for names of up to 63 bytes. For multibyte encodings, unquoted downcasing affects ASCII letters only.

### verdict

The spec is highly reliable. I simulated the REL_19 Bison 3.8.2 tables with the parser.c token filter and lazy lexing, and they reproduce all 30 tests, every decision-point example, all four in-chunk action checks (including their consistent-state timing) and the precedence claims. The one real error is the rule that WITHIN, FILTER and OVER cannot follow a function head: it holds only for stats_param, not for part_elem or index_elem. The notes on the UESCAPE timing exception, cross-chunk errors, callers and the element-key node type are incomplete.
