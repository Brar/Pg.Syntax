# gram19-rd-spec / verify 5: generic_option_elem…

> Verbatim rendering of agent `a4ea218c92b196ed8` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`20-verify-5-generic-option-elem.json`](20-verify-5-generic-option-elem.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (2)

#### refutedDecisionPoints [1]

**nonterminal**: TriggerTransitions / TriggerTransition / TransitionRelName (6220)

**counterexample**: CREATE TRIGGER t AFTER INSERT ON x REFERENCING EXECUTE FUNCTION f()

**why**:

The procedure says 'After REFERENCING, loop while cur is NEW or OLD ... Stop when cur is neither'. Here the loop runs zero times, and the RD parser then accepts FOR/WHEN/EXECUTE. In the grammar, TriggerReferencing is REFERENCING TriggerTransitions, and TriggerTransitions needs at least one TriggerTransition. Bison (REL_19 tables, simulated) reports 42601 syntax error at or near "EXECUTE", position 48. The same applies to 'REFERENCING FOR EACH ROW ...' and to a trailing 'REFERENCING' (syntax error at end of input).

**fixedProcedure**:

After REFERENCING: if cur is not NEW or OLD, report a syntax error at cur, or at end of input. Otherwise use a do-while loop: consume NEW or OLD; require TABLE or ROW; consume AS if present; consume exactly one ColId as the name (NEW and OLD are allowed). Repeat while cur is NEW or OLD.

#### refutedDecisionPoints [2]

**nonterminal**: def_arg -> func_type (8734)

**counterexample**: CREATE TYPE t (x = double, y = double.z%type, w = double precision)

**why**:

The procedure says 'If cur starts a special SimpleTypename (Numeric, ...), parse Typename'. DOUBLE_P begins the Numeric production DOUBLE_P PRECISION, but it is also an unreserved keyword, so it is a type_function_name. Bison shifts PRECISION after DOUBLE_P; on any other token it reduces DOUBLE_P to unreserved_keyword, which leads to GenericType or the %TYPE path. Bison accepts the whole statement. Read literally, the RD parser expects PRECISION and reports a syntax error at ',' (x = double) or at '.' (double.z%type). It would also reject x = double(1), which Bison accepts as a typmod.

**fixedProcedure**:

Consume an optional SETOF. If cur is DOUBLE_P and peek(1) is PRECISION, parse Numeric DOUBLE PRECISION and then the array suffix. If cur is DOUBLE_P and peek(1) is anything else, treat DOUBLE as an unreserved type_function_name and continue as for an identifier: {'.' ColLabel}, then '%' TYPE_P if at least one attr was read, else GenericType with typmods and array bounds. Only the col_name starters (INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIME TIMESTAMP INTERVAL JSON) always go to the special Typename path.


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**:

ColLabel / reserved_keyword positions (generic_option_name 5648, TriggerFuncArg 6300, event name after ON 6366, def_elem 6631, def_arg reserved_keyword/NONE 6642, attrs in any_name/handler_name)

**problem**:

The base_yylex filter produces NOT_LA, WITH_LA, WITHOUT_LA, NULLS_LA and FORMAT_LA. None of these is in ColLabel, reserved_keyword, unreserved_keyword or type_function_name. So a keyword that would be a valid ColLabel becomes a syntax error at that token when the next token triggers the rewrite. If an RD parser classifies tokens by keyword text, or maps *_LA back to the keyword, it consumes the token and reports the error one token later.

**procedure**:

In every ColLabel, keyword-value or type-name check in this chunk, test the filtered token kind. NOT_LA, WITH_LA, WITHOUT_LA, NULLS_LA and FORMAT_LA are not members. Report 'syntax error at or near "<keyword as written>"' at that token, not at the following BETWEEN/IN/LIKE/ILIKE/SIMILAR/TIME/ORDINALITY/FIRST/LAST/JSON. (In valid input these tokens can never be ColLabels here, because a ColLabel in this chunk is always followed by '=', ',', ')', SCONST, WHEN, EXECUTE, AS, '.', etc.)


### missingActionChecks (1)

#### missingActionChecks [1]

**nonterminal**:

def_arg -> func_type -> Typename -> Numeric: FLOAT_P opt_float (other chunk, opt_float at 14902). Also reached via composite-type attributes (TableFuncElement), CREATE FOREIGN TABLE column types and CREATE OPERATOR CLASS ... FOR TYPE Typename

**message**: precision for type float must be at least 1 bit / precision for type float must be less than 54 bits

**position**: @2 of opt_float = the Iconst inside FLOAT(n)

**condition**:

FLOAT(n) with n < 1 or n > 53. Raised when opt_float reduces after ')'. This is not in the chunk's own action list, and the notes' list of reachable cross-chunk checks leaves it out. Example: CREATE TYPE t (x = float(0)) gives 22023 at position 26.

**sqlstate**: 22023

**line**: 14909


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: CREATE TRIGGER t AFTER INSERT ON x REFERENCING EXECUTE FUNCTION f()

**expect**: reject

**reason**:

TriggerTransitions needs at least one transition: 42601 syntax error at or near "EXECUTE", position 48. This catches the zero-iteration REFERENCING loop.

#### extraTests [2]

**sql**: CREATE TYPE t (x = double, y = double.z%type, w = double precision)

**expect**: accept

**reason**: DOUBLE_P is unreserved. It starts Numeric only before PRECISION; otherwise it is a GenericType or %TYPE name.

#### extraTests [3]

**sql**: CREATE TYPE t (x = setof operator(1))

**expect**: accept

**reason**:

After SETOF the qual_all_Op item is absent, so '(' is a typmod. The OPERATOR < '(' shift applies only when OPERATOR is the first token of def_arg.

#### extraTests [4]

**sql**: CREATE TRIGGER t BEFORE UPDATE OR UPDATE garbage

**expect**: reject

**reason**:

State 4021 default-reduces on 'garbage', so the duplicate check runs before any syntax error: 42601 duplicate trigger events specified at or near "garbage", position 42.

#### extraTests [5]

**sql**: CREATE POLICY p ON t AS U&"foo" 'unterminated

**expect**: reject

**reason**:

base_yylex lexes the token after a UIDENT to look for UESCAPE, so the lexer error wins: 42601 unterminated quoted string at or near "'unterminated", position 33. With AS "foo" the result is instead 42601 unrecognized row security option "foo" at position 25.

#### extraTests [6]

**sql**: CREATE ASSERTION a CHECK (true) 'unterminated

**expect**: reject

**reason**:

State 5130 reads the lookahead before default-reducing, so the lexer error comes before the 0A000 error: unterminated quoted string at or near "'unterminated", position 33.

#### extraTests [7]

**sql**: CREATE POLICY p ON a.b.c.d garbage

**expect**: reject

**reason**:

qualified_name default-reduces on 'garbage', and makeRangeVarFromQualifiedName fires first: 42601 improper qualified name (too many dotted names): a.b.c.d, position 20. There is no syntax error at 'garbage'.

#### extraTests [8]

**sql**: CREATE TYPE t (x = float(0))

**expect**: reject

**reason**: Cross-chunk Typename check reached through def_arg: 22023 precision for type float must be at least 1 bit, position 26.

#### extraTests [9]

**sql**: CREATE TRIGGER t AFTER INSERT ON x EXECUTE FUNCTION f(not between)

**expect**: reject

**reason**:

NOT before BETWEEN becomes NOT_LA, which is not a ColLabel: 42601 syntax error at or near "not", position 55, not at 'between'.

#### extraTests [10]

**sql**: CREATE TRIGGER t BEFORE UPDATE OR UPDATE U&"x" UESCAPE '!' ON x EXECUTE FUNCTION f()

**expect**: reject

**reason**:

42601 duplicate trigger events specified at or near "U&"x" UESCAPE '!'", position 42. base_yylex un-truncates the UIDENT before lexing the third token, so the text reported for this one filtered IDENT covers all three source tokens. This was derived from parser.c and scan.l (yyless(0) in xqs); it was not simulated.


### otherCorrections (9)

- DP 'CREATE [OR REPLACE] dispatch' and the last note say 'ViewStmt spells OR REPLACE explicitly (1519)'. Line 1519 is a comment before CreateGroupStmt. ViewStmt is at 11526, and its OR REPLACE alternatives are at 11540 and 11573.
- DP ConstraintAttributeSpec says 'states 4951-4956 are consistent'. Only 4951 (DEFERRABLE .), 4952 (ENFORCED .) and 4956 (ConstraintAttributeSpec ConstraintAttributeElem .) are consistent. 4953 (INITIALLY .), 4954 (NO .) and 4955 (NOT .) are shift states that read the element's second token. The behaviour described is still right: checks fire before the token after an element is read, as verified for NOT DEFERRABLE, INITIALLY ... and ENFORCED followed by an unterminated literal.
- precedenceUses[0]: 'a type named operator with typmods is unreachable' is too strong. CREATE TYPE t (x = setof operator(1)) is accepted, and the same holds for reloption and operator_def_arg values. The shift-wins rule only governs OPERATOR as the first token of the value.
- notices is incomplete. ereport(WARNING, 'GLOBAL is deprecated in temporary table creation') at 13432/13440 (OptTempTableName, SQLSTATE 01000, position at GLOBAL) is raised during raw parsing. It is reached by SELECT ... INTO GLOBAL TEMP[ORARY] x inside any sublink in policy USING/WITH CHECK, trigger WHEN, CREATE ASSERTION CHECK, or foreign-table column DEFAULT/CHECK. Example: CREATE POLICY p ON t USING (EXISTS (SELECT 1 INTO GLOBAL TEMP x)) emits the WARNING and is then accepted.
- The 'next token is never read' timing claims (actionChecks 6043 and 6756, and the timing note) fail when the construct's last token is a U& literal. base_yylex has already called core_yylex for the following token to look for UESCAPE, so a lexer error there comes first. ALTER TYPE t DROP VALUE U&'x' 'y gives 'unterminated quoted string' at position 31; with 'x' it gives 0A000. The RD lexer must reproduce this extra read.
- actionChecks[6043] says the value is 'verbatim if quoted or U&', and the CST note says a quoted IDENT is 'verbatim'. Quoted identifiers (scan.l xdstop) and U& identifiers (base_yylex truncate_identifier) are also truncated to 63 bytes, with NOTICE 42622. So a quoted 64+ byte AS value appears truncated in 'unrecognized row security option'.
- The parser_yyerror note says the 'at or near' text is the last token 'taken verbatim from the source'. For a UIDENT or USCONST followed by UESCAPE 'c', the reported text is the whole span U&"x" UESCAPE '!', and the position is at U&. This applies to syntax errors and to the 6189 parser_yyerror.
- Keyword-category slips: the generic_option_name summary lists set and drop among 'reserved ones', but SET and DROP are unreserved. The def_arg DP says 'NONE and any other reserved keyword', but NONE is a col_name keyword. Behaviour is right, but the wording could seed wrong keyword-category tables.
- Rationale wording in DP generic_option_name and DP OPERATOR vs CLASS/FAMILY: states 3710 (DROP .), 3711 (SET .) and 1116 (CLASS .) default-reduce to unreserved_keyword on every token they do not shift. They do not reduce 'only when the next token is SCONST' or 'only when it is .'. The RD procedures still report errors at the same token.

### verdict

The spec is very reliable. All 30 tests and positions, every nonterminal and cross-reference line, and every cited Bison state except 4953-4955 match an independent simulation built from the REL_19 Bison 3.8.2 tables, the base_yylex filter and the chunk's action checks. Two procedures need fixing: REFERENCING must require at least one transition, and DOUBLE_P counts as Numeric only before PRECISION. The rest are factual corrections: the ViewStmt line, setof operator(n) being reachable, the GLOBAL TEMP warning, U& lookahead timing, identifier truncation, the UESCAPE error text and the missing opt_float check.
