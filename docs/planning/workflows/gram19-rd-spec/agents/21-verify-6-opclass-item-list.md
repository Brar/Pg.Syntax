# gram19-rd-spec / verify 6: opclass_item_list…

> Verbatim rendering of agent `ab9194644ec8711b4` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`21-verify-6-opclass-item-list.json`](21-verify-6-opclass-item-list.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (0)


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: opt_default (shared with CreateConversionStmt, gram.y 12053-12054)

**line**: 12054

**problem**:

opt_default is also used right after CREATE in 'CREATE opt_default CONVERSION_P any_name FOR Sconst TO Sconst FROM any_name'. The spec only covers the CREATE OPERATOR CLASS use, where DEFAULT or nothing comes before FOR. Bison state 13 (after CREATE) reduces the empty opt_default only on CONVERSION_P and shifts DEFAULT.

**procedure**:

In the CREATE dispatcher: DEFAULT is reserved and never a name here, so LA1 == DEFAULT can only be the opt_default of CreateConversionStmt. Consume it and require CONVERSION_P. Any other LA2 is a syntax error at LA2 (CREATE DEFAULT x -> error at "x", position 16). LA1 == CONVERSION_P means opt_default is empty. Inside CREATE OPERATOR CLASS any_name, opt_default is DEFAULT or empty, and FOR must follow. CreateConversionStatementSyntax also needs the optional DEFAULT token.


### missingActionChecks (2)

#### missingActionChecks [1]

**nonterminal**: CreateSchemaStmt (parent; GrantStmt reached as a schema_stmt element)

**line**: 1598

**message**: CREATE SCHEMA IF NOT EXISTS cannot include schema elements (the same check is at line 1614)

**sqlstate**: 0A000

**position**:

@9 / @7 = location of OptSchemaEltList. YYLLOC_DEFAULT skips the empty inner list, so this is the first token of the first schema element, for example the GRANT keyword.

**condition**:

CREATE SCHEMA IF NOT EXISTS with at least one element; a GrantStmt counts. A complete GrantStmt is closed by default reductions once the token after it has been read, so the check fires even when that token is invalid: CREATE SCHEMA IF NOT EXISTS s GRANT SELECT ON t TO u garbage -> 0A000 at position 31. It does not fire when the GrantStmt is unfinished: ... TO u WITH garbage -> syntax error at "garbage". The RD GrantStmt must therefore return without validating the token after it.

#### missingActionChecks [2]

**nonterminal**:

columnref (17230) / makeColumnRef / check_indirection and all other a_expr actions, reached through indirection_el '[' a_expr ']' in qualified_name, func_name and function_with_argtypes, and through opt_type_modifiers '(' expr_list ')' in every Typename of this chunk

**line**: 19073

**message**:

improper use of "*" (parser_yyerror, so the text is: improper use of "*" at or near "<lookahead>"). The check_indirection copy is at line 19248.

**sqlstate**: 42601

**position**: The lookahead token after the column reference, read before columnref is reduced

**condition**:

A column reference inside the subscript or type modifier has '.*' before its last indirection element. Example: TRUNCATE a[b.*.c] -> improper use of "*" at or near "]", position 17, raised before check_qualified_name runs. DROP TYPE t(b.*.c) errors at ")". This contradicts the note that actionChecks lists every action-level diagnostic reachable from the chunk: every a_expr action check can be reached this way.


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: COMMENT ON AGGREGATE agg(x OUT int) IS 'x'

**expect**: reject

**reason**:

0A000 aggregates cannot have output arguments at position 26. That is the parameter name 'x', because @1 of func_arg in the 'param_name arg_class func_type' form is the name, not the OUT keyword.

#### extraTests [2]

**sql**: CREATE DEFAULT CONVERSION c FOR 'LATIN1' TO 'UTF8' FROM f

**expect**: accept

**reason**: opt_default from this chunk is reused by CreateConversionStmt directly after CREATE

#### extraTests [3]

**sql**: COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY VARIADIC int4) IS 'x'

**expect**: reject

**reason**:

makeOrderedSetArgs uses equal() on the raw TypeName nodes. int gives SystemTypeName [pg_catalog,int4] and int4 gives [int4], so they differ: 0A000 at firsto->location = the second VARIADIC, position 48.

#### extraTests [4]

**sql**: COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY VARIADIC integer) IS 'x'

**expect**: accept

**reason**: int and integer both build SystemTypeName("int4"), and equal() ignores location, so the VARIADIC check passes

#### extraTests [5]

**sql**: FETCH nulls first

**expect**: reject

**reason**:

The token filter turns NULLS into NULLS_LA before FIRST, and NULLS_LA is not a ColId: 42601 syntax error at or near "nulls", position 7. Without the filter the error would be at "first".

#### extraTests [6]

**sql**: GRANT SELECT ON t TO u WITH TIME ZONE

**expect**: reject

**reason**:

WITH before TIME becomes WITH_LA, which opt_grant_grant_option does not accept: syntax error at or near "WITH", position 24, not at "TIME"

#### extraTests [7]

**sql**: CREATE SCHEMA IF NOT EXISTS s GRANT SELECT ON t TO u garbage

**expect**: reject

**reason**:

The GrantStmt is closed by default reductions on 'garbage', then the CreateSchemaStmt action fires: 0A000 CREATE SCHEMA IF NOT EXISTS cannot include schema elements at position 31 (GRANT), before any syntax error

#### extraTests [8]

**sql**: TRUNCATE a[b.*.c]

**expect**: reject

**reason**:

The columnref action inside the subscript fires first: 42601 improper use of "*" at or near "]", position 17. check_qualified_name never runs.

#### extraTests [9]

**sql**: DROP OWNED BY U&"none" 'unterminated

**expect**: reject

**reason**:

The UIDENT filter lexes the next token while looking for UESCAPE, before the RoleSpec reduction: 42601 unterminated quoted string at position 24. Compare DROP OWNED BY none 'unterminated -> 42939 at position 15.

#### extraTests [10]

**sql**: COMMENT ON AGGREGATE agg(OUT int ARRAY[3] 'unterminated

**expect**: reject

**reason**:

After ARRAY[n] (and after %TYPE) every state up to the aggr_arg reduction is consistent, so 0A000 fires at position 26 without lexing the next token. With agg(OUT int[3] 'unterminated, Bison reads the lookahead first and reports unterminated quoted string at position 37.


### otherCorrections (10)

- opt_default entry: the summary ('between the opclass name and FOR TYPE'), first/follow ('empty (the next token is FOR)') and CST placement (only CreateOperatorClassStatementSyntax) are incomplete. CreateConversionStmt (gram.y 12053) also uses it, where the empty case is followed by CONVERSION_P. Add CreateConversionStmt to crossRefs.
- aggr_arg action check: the position is @1 of func_arg, which is the first token of the argument. In the 'param_name arg_class func_type' form (agg(x OUT int)) that is the parameter name, not the OUT/INOUT/IN keyword the spec names.
- makeOrderedSetArgs condition: 'same type' means equal() on the TypeName nodes as the grammar builds them. It compares the names list (including the pg_catalog qualification added by SystemTypeName), typmods, typemod, arrayBounds, setof and pct_type, and ignores locations. So int vs int4 errors; int vs integer, int vs pg_catalog.int4 and "any" vs "any" pass. The position is parser_errposition(firsto->location) at line 19313, directly, not via exprLocation.
- aggr_arg timing versus lexer errors: Bison reads the token after the argument type before reducing aggr_arg, unless the type ends in %TYPE or 'ARRAY [ Iconst ]'; those end in consistent states. So agg(OUT int 'x reports the lexer error, while agg(OUT int ARRAY[3] 'x and agg(OUT a.b%TYPE 'x report 0A000. 'Fires as soon as the argument's type is complete' needs this precision, and the RD must peek only when the Typename grammar allows a continuation.
- Token-filter effect on name positions should be stated explicitly. A ColId test must use the filtered token: NULLS before FIRST/LAST, FORMAT before JSON and WITHOUT before TIME are not ColIds. Examples: FETCH nulls first -> error at "nulls"; TRUNCATE without time -> error at "without"; COMMENT ON TABLE format json IS 'x' -> error at "format". Likewise, in the GrantStmt tail, WITH before TIME/ORDINALITY errors at WITH itself.
- attrs summary: attrs is also used by handler_name (gram.y 5221-5223: 'name attrs', in CREATE LANGUAGE HANDLER/INLINE/VALIDATOR, FDW HANDLER/VALIDATOR/CONNECTION and CREATE ACCESS METHOD HANDLER). any_name has 119 RHS occurrences in 112 rules, not about 90.
- Decision point 'list tails' (opt_drop_behavior/opt_restart_seqs): the justification 'no name is followed directly by another word' is false for type_name_list (DOUBLE PRECISION, CHARACTER VARYING, INTERVAL YEAR TO MONTH, TIME WITH TIME ZONE, int ARRAY). The conclusion still holds only because CASCADE and RESTRICT can never continue a Typename.
- Decision point 'DROP dispatch' says 'OPERATOR -> the RemoveOperStmt rule'. That contradicts the DropOpClassStmt/DropOpFamilyStmt decision point (CLASS/FAMILY not followed by '.'). USER also leads to DROP USER MAPPING (DropUserMappingStmt), not only DropRoleStmt.
- In REL_19, relation_expr (14192) is 'qualified_name | extended_relation_expr', and the '*' and ONLY forms live in extended_relation_expr (14206). The language is unchanged, but the crossRefs should list 14206.
- Verification note: I re-ran all 30 spec tests, every decision-point example and the extra tests above through an independent simulation of the bison 3.8.2 automaton built from REL_19 gram.y, with hooks for each cross-referenced action. All 30 spec tests and examples agreed. The keyword-versus-name decision states inside the chunk's rules (FETCH, ALTER SYSTEM, the FAMILY/CLASS states, IF EXISTS, privilege_target, CONSTRAINT ON DOMAIN) are each covered by a decision point. None of the 1455 precedence resolutions touches rules 910-1085. Plan mode kept this session read-only, so even with libreadline-dev and pkg-config now available no REL_19 server was built; a live run would still be the final confirmation.

### verdict

The spec is highly reliable: all 30 tests and every decision-point example reproduce under an independent bison 3.8.2 LALR simulation of REL_19, and none of the 23 decision procedures could be refuted; what remains are omissions (opt_default's reuse by CREATE [DEFAULT] CONVERSION, a_expr-level and CREATE SCHEMA IF NOT EXISTS action checks) and precision gaps (aggr_arg position and lexer timing, makeOrderedSetArgs TypeName equality, token-filter effects on name positions).
