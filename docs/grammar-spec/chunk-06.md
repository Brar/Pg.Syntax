# Grammar spec, chunk 06: `opclass_item_list` … `privilege_target`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 6](../planning/workflows/gram19-rd-spec/agents/06-spec-6-opclass-item-list.md) and its adversarial review [verify 6](../planning/workflows/gram19-rd-spec/agents/21-verify-6-opclass-item-list.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-06-nn`, `PREC-06-nn`, `CHK-06-nn`, `T-06-nnn`, `N-06-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **41 nonterminals** (gram.y lines 6795–7931), 24 decision procedures, 0 precedence entries, 11 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `opclass_item_list`

gram.y 6795 · role: list

- **Summary:** Non-empty comma list of opclass_item. Body of CREATE OPERATOR CLASS ... AS and ALTER OPERATOR FAMILY ... ADD; runs to the end of the statement.
- **Node mapping:** SeparatedSyntaxList\<OperatorClassItemSyntax>
- **FIRST:** OPERATOR | FUNCTION | STORAGE

### `opclass_item`

gram.y 6800 · role: clause

- **Summary:** OPERATOR n op [(argtypes)] [FOR SEARCH | FOR ORDER BY any_name]; FUNCTION n [(type_list)] func; STORAGE Typename.
- **Node mapping:** OperatorClassItemSyntax (closed): OperatorClassOperatorItemSyntax {OPERATOR, ICONST, OperatorNameSyntax, OperatorArgTypesSyntax?, OperatorPurposeSyntax?}, OperatorClassFunctionItemSyntax {FUNCTION, ICONST, ParenthesizedTypeListSyntax?, FunctionWithArgTypesSyntax}, OperatorClassStorageItemSyntax {STORAGE, TypeNameSyntax}
- **FIRST:** OPERATOR | FUNCTION | STORAGE (unreserved, but always keywords here). The number must be a bare ICONST with no sign.

### `opt_default`

gram.y 6853 · role: option

*Corrected by review item R-06-OC-1.*

- **Summary:** Optional DEFAULT between the opclass name and FOR TYPE in CREATE OPERATOR CLASS, and directly after CREATE in CreateConversionStmt (gram.y 12053: CREATE [DEFAULT] CONVERSION).
- **Node mapping:** token (optional DefaultKeyword in CreateOperatorClassStatementSyntax and in CreateConversionStatementSyntax)
- **FIRST:** DEFAULT (reserved) | empty (the next token is FOR in CREATE OPERATOR CLASS, CONVERSION_P in CreateConversionStmt)

### `opt_opfamily`

gram.y 6857 · role: option

- **Summary:** Optional FAMILY any_name between USING name and AS in CREATE OPERATOR CLASS.
- **Node mapping:** inline in CreateOperatorClassStatementSyntax (FamilyKeyword? + AnyNameSyntax? FamilyName)
- **FIRST:** FAMILY | empty (the next token is AS)

### `opclass_purpose`

gram.y 6861 · role: option

- **Summary:** Optional FOR SEARCH or FOR ORDER BY any_name after either OPERATOR item form.
- **Node mapping:** OperatorPurposeSyntax (closed): SearchOperatorPurposeSyntax {FOR, SEARCH}, OrderByOperatorPurposeSyntax {FOR, ORDER, BY, AnyNameSyntax}
- **FIRST:** FOR | empty (the next token is ',' or end of statement)

### `CreateOpFamilyStmt`

gram.y 6867 · role: statement

- **Summary:** CREATE OPERATOR FAMILY any_name USING name.
- **Node mapping:** CreateOperatorFamilyStatementSyntax
- **FIRST:** CREATE OPERATOR FAMILY, where FAMILY is not followed by '.'

### `AlterOpFamilyStmt`

gram.y 6878 · role: statement

- **Summary:** ALTER OPERATOR FAMILY any_name USING name, followed by ADD opclass_item_list or DROP opclass_drop_list.
- **Node mapping:** AlterOperatorFamilyStatementSyntax (closed): AlterOperatorFamilyAddStatementSyntax, AlterOperatorFamilyDropStatementSyntax
- **FIRST:** ALTER OPERATOR FAMILY (FAMILY not followed by '.'), then ADD_P | DROP after USING name

### `opclass_drop_list`

gram.y 6901 · role: list

- **Summary:** Non-empty comma list of opclass_drop for ALTER OPERATOR FAMILY ... DROP.
- **Node mapping:** SeparatedSyntaxList\<OperatorFamilyDropItemSyntax>
- **FIRST:** OPERATOR | FUNCTION

### `opclass_drop`

gram.y 6906 · role: clause

- **Summary:** OPERATOR n (type_list) or FUNCTION n (type_list). There is no member name, and any number of types is accepted, including one.
- **Node mapping:** OperatorFamilyDropItemSyntax {OPERATOR|FUNCTION, ICONST, '(', SeparatedSyntaxList\<TypeNameSyntax>, ')'}
- **FIRST:** OPERATOR | FUNCTION

### `DropOpClassStmt`

gram.y 6928 · role: statement

- **Summary:** DROP OPERATOR CLASS [IF EXISTS] any_name USING name [CASCADE|RESTRICT].
- **Node mapping:** DropOperatorClassStatementSyntax {DROP, OPERATOR, CLASS, IfExistsSyntax?, AnyNameSyntax, USING, name token, behavior token?}
- **FIRST:** DROP OPERATOR CLASS, where CLASS is not followed by '.'

### `DropOpFamilyStmt`

gram.y 6953 · role: statement

- **Summary:** DROP OPERATOR FAMILY [IF EXISTS] any_name USING name [CASCADE|RESTRICT].
- **Node mapping:** DropOperatorFamilyStatementSyntax (same shape as DropOperatorClassStatementSyntax)
- **FIRST:** DROP OPERATOR FAMILY, where FAMILY is not followed by '.'

### `DropOwnedStmt`

gram.y 6987 · role: statement

- **Summary:** DROP OWNED BY role_list [CASCADE|RESTRICT].
- **Node mapping:** DropOwnedStatementSyntax {DROP, OWNED, BY, SeparatedSyntaxList\<RoleSpecSyntax>, behavior token?}
- **FIRST:** DROP OWNED

### `ReassignOwnedStmt`

gram.y 6998 · role: statement

- **Summary:** REASSIGN OWNED BY role_list TO RoleSpec.
- **Node mapping:** ReassignOwnedStatementSyntax {REASSIGN, OWNED, BY, SeparatedSyntaxList\<RoleSpecSyntax>, TO, RoleSpecSyntax}
- **FIRST:** REASSIGN

### `DropStmt`

gram.y 7018 · role: statement

- **Summary:** Generic DROP: object kind, [CONCURRENTLY], [IF EXISTS], a name list (any_name, name or Typename) or name ON any_name, then [CASCADE|RESTRICT].
- **Node mapping:** DropObjectsStatementSyntax (closed): DropAnyNameObjectsStatementSyntax {ObjectTypeSyntax, ConcurrentlyKeyword?, IfExistsSyntax?, SeparatedSyntaxList\<AnyNameSyntax>, behavior?}, DropNamedObjectsStatementSyntax, DropTypeObjectsStatementSyntax (TYPE|DOMAIN), DropObjectOnTableStatementSyntax (POLICY|RULE|TRIGGER)
- **FIRST:** DROP followed by TABLE SEQUENCE VIEW MATERIALIZED INDEX FOREIGN COLLATION CONVERSION_P STATISTICS TEXT_P ACCESS EVENT EXTENSION PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER POLICY RULE TRIGGER TYPE_P DOMAIN_P

### `object_type_any_name`

gram.y 7153 · role: keyword-category

- **Summary:** Kinds addressed by any_name: TABLE, SEQUENCE, VIEW, MATERIALIZED VIEW, INDEX, FOREIGN TABLE, COLLATION, CONVERSION, STATISTICS, TEXT SEARCH PARSER/DICTIONARY/TEMPLATE/CONFIGURATION.
- **Node mapping:** ObjectTypeSyntax {SyntaxList\<SyntaxToken> Keywords (1-3 tokens), ObjectKind}
- **FIRST:** TABLE SEQUENCE VIEW MATERIALIZED INDEX FOREIGN(+TABLE) COLLATION CONVERSION_P STATISTICS TEXT_P(+SEARCH)

### `object_type_name`

gram.y 7175 · role: keyword-category

- **Summary:** The drop_type_name kinds plus DATABASE, ROLE, SUBSCRIPTION, TABLESPACE. Objects named by a single name in COMMENT, SECURITY LABEL and ALTER EXTENSION.
- **Node mapping:** ObjectTypeSyntax
- **FIRST:** ACCESS EVENT EXTENSION FOREIGN(+DATA) PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER DATABASE ROLE SUBSCRIPTION TABLESPACE

### `drop_type_name`

gram.y 7183 · role: keyword-category

- **Summary:** ACCESS METHOD, EVENT TRIGGER, EXTENSION, FOREIGN DATA WRAPPER, [PROCEDURAL] LANGUAGE, PUBLICATION, SCHEMA, SERVER.
- **Node mapping:** ObjectTypeSyntax
- **FIRST:** ACCESS EVENT EXTENSION FOREIGN PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER

### `object_type_name_on_any_name`

gram.y 7195 · role: keyword-category

- **Summary:** POLICY, RULE, TRIGGER: objects addressed as name ON table.
- **Node mapping:** ObjectTypeSyntax (one keyword)
- **FIRST:** POLICY RULE TRIGGER

### `any_name_list`

gram.y 7201 · role: list

- **Summary:** Comma list of any_name.
- **Node mapping:** SeparatedSyntaxList\<AnyNameSyntax>
- **FIRST:** ColId

### `any_name`

gram.y 7206 · role: name

*Corrected by review item R-06-OC-6.*

- **Summary:** ColId followed by any number of '.' ColLabel parts. No length limit, no '\*' and no subscripts. any_name has 119 RHS occurrences in 112 rules.
- **Node mapping:** AnyNameSyntax {SyntaxToken Name (ColId); SyntaxList\<NameSuffixSyntax> Suffixes}
- **FIRST:** ColId (IDENT | unreserved | col_name keyword)

### `attrs`

gram.y 7210 · role: name

*Corrected by review item R-06-OC-6.*

- **Summary:** One or more '.' attr_name suffixes, where attr_name is ColLabel (IDENT or any keyword). Also used by GenericType, by func_type %TYPE and by handler_name (gram.y 5221-5223: 'name attrs', in CREATE LANGUAGE HANDLER/INLINE/VALIDATOR, FDW HANDLER/VALIDATOR/CONNECTION and CREATE ACCESS METHOD HANDLER).
- **Node mapping:** inline SyntaxList\<NameSuffixSyntax> (NameSuffixSyntax = '.' + ColLabel token) in AnyNameSyntax / GenericTypeNameSyntax / the handler_name QualifiedNameSyntax (chunk 04)
- **FIRST:** '.'

### `type_name_list`

gram.y 7216 · role: list

- **Summary:** Comma list of full Typename, used by DROP TYPE and DROP DOMAIN.
- **Node mapping:** SeparatedSyntaxList\<TypeNameSyntax>
- **FIRST:** FIRST(Typename): SETOF, type_function_name (IDENT|unreserved|type_func_name), BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR

### `TruncateStmt`

gram.y 7228 · role: statement

- **Summary:** TRUNCATE [TABLE] relation_expr_list [CONTINUE|RESTART IDENTITY] [CASCADE|RESTRICT]. The clauses must appear in this order.
- **Node mapping:** TruncateStatementSyntax {TRUNCATE, TABLE?, SeparatedSyntaxList\<RelationExpressionSyntax>, IdentityActionKeyword?, IdentityKeyword?, behavior?}
- **FIRST:** TRUNCATE

### `opt_restart_seqs`

gram.y 7240 · role: option

- **Summary:** CONTINUE IDENTITY | RESTART IDENTITY | empty.
- **Node mapping:** inline in TruncateStatementSyntax (CONTINUE|RESTART token + IDENTITY token, both absent when empty)
- **FIRST:** CONTINUE_P | RESTART | empty

### `CommentStmt`

gram.y 7252 · role: statement

- **Summary:** COMMENT ON object IS text|NULL. 18 object forms, including CONSTRAINT [ON DOMAIN], TRANSFORM, OPERATOR CLASS/FAMILY, LARGE OBJECT and CAST.
- **Node mapping:** CommentStatementSyntax {COMMENT, ON, ObjectReferenceSyntax Target, IS, SyntaxToken Text}
- **FIRST:** COMMENT ON

### `comment_text`

gram.y 7422 · role: other

- **Summary:** String constant or NULL.
- **Node mapping:** token (SCONST or NULL_P)
- **FIRST:** SCONST | NULL_P

### `SecLabelStmt`

gram.y 7437 · role: statement

- **Summary:** SECURITY LABEL [FOR provider] ON object IS label|NULL. The object forms are a subset of COMMENT's.
- **Node mapping:** SecurityLabelStatementSyntax {SECURITY, LABEL, SecurityLabelProviderSyntax?, ON, ObjectReferenceSyntax, IS, SyntaxToken Label}
- **FIRST:** SECURITY LABEL

### `opt_provider`

gram.y 7550 · role: option

- **Summary:** FOR NonReservedWord_or_Sconst | empty.
- **Node mapping:** SecurityLabelProviderSyntax {FOR, provider token} (optional)
- **FIRST:** FOR | empty (the next token is ON)

### `security_label`

gram.y 7554 · role: other

- **Summary:** String constant or NULL.
- **Node mapping:** token (SCONST or NULL_P)
- **FIRST:** SCONST | NULL_P

### `FetchStmt`

gram.y 7565 · role: statement

- **Summary:** FETCH fetch_args or MOVE fetch_args.
- **Node mapping:** FetchStatementSyntax {FETCH|MOVE token, FetchDirectionSyntax?, FROM|IN token?, cursor name token}
- **FIRST:** FETCH (reserved) | MOVE (unreserved)

### `fetch_args`

gram.y 7581 · role: clause

- **Summary:** [direction] [FROM|IN] cursor_name. Directions: NEXT, PRIOR, FIRST, LAST, ABSOLUTE n, RELATIVE n, n, ALL, FORWARD [n|ALL], BACKWARD [n|ALL].
- **Node mapping:** inline in FetchStatementSyntax; FetchDirectionSyntax {Keyword?, AllKeyword?, SignedIntegerSyntax? Count}
- **FIRST:** ColId (including NEXT PRIOR FIRST_P LAST_P ABSOLUTE_P RELATIVE_P FORWARD BACKWARD) | ALL | FROM | IN_P | ICONST | '+' | '-'

### `from_in`

gram.y 7759 · role: keyword-category

- **Summary:** FROM or IN.
- **Node mapping:** token
- **FIRST:** FROM | IN_P

### `opt_from_in`

gram.y 7763 · role: option

- **Summary:** Optional FROM or IN before the cursor name.
- **Node mapping:** token (optional)
- **FIRST:** FROM | IN_P | empty

### `GrantStmt`

gram.y 7774 · role: statement

- **Summary:** GRANT privileges ON privilege_target TO grantee_list [WITH GRANT OPTION] [GRANTED BY RoleSpec]. Also allowed as a CREATE SCHEMA element.
- **Node mapping:** GrantStatementSyntax {GRANT, PrivilegesSyntax, ON, PrivilegeTargetSyntax, TO, SeparatedSyntaxList\<GranteeSyntax>, WithGrantOptionSyntax?, GrantedBySyntax?}
- **FIRST:** GRANT (the prefix is shared with GrantRoleStmt)

### `RevokeStmt`

gram.y 7791 · role: statement

- **Summary:** REVOKE [GRANT OPTION FOR] privileges ON privilege_target FROM grantee_list [GRANTED BY r] [CASCADE|RESTRICT].
- **Node mapping:** RevokeStatementSyntax {REVOKE, GrantOptionForSyntax?, PrivilegesSyntax, ON, PrivilegeTargetSyntax, FROM, SeparatedSyntaxList\<GranteeSyntax>, GrantedBySyntax?, behavior?}
- **FIRST:** REVOKE (the prefix is shared with RevokeRoleStmt)

### `privileges`

gram.y 7836 · role: clause

- **Summary:** ALL [PRIVILEGES] [(columnList)] or privilege_list.
- **Node mapping:** PrivilegesSyntax (closed): AllPrivilegesSyntax {ALL, PRIVILEGES?, ColumnListSyntax?}, PrivilegeListSyntax {SeparatedSyntaxList\<PrivilegeSyntax>}
- **FIRST:** ALL | SELECT | REFERENCES | CREATE | ColId (including ALTER)

### `privilege_list`

gram.y 7860 · role: list

- **Summary:** Comma list of privilege. Also serves as the granted-role list of GrantRoleStmt and RevokeRoleStmt.
- **Node mapping:** SeparatedSyntaxList\<PrivilegeSyntax>
- **FIRST:** SELECT | REFERENCES | CREATE | ColId

### `privilege`

gram.y 7864 · role: clause

- **Summary:** SELECT, REFERENCES, CREATE or ColId with optional (columns), or ALTER SYSTEM. The parser does not validate privilege names.
- **Node mapping:** PrivilegeSyntax {SyntaxToken Name, SyntaxToken? SystemKeyword, ColumnListSyntax?}
- **FIRST:** SELECT REFERENCES CREATE (reserved) | ColId (ALTER followed by SYSTEM_P is ALTER SYSTEM)

### `parameter_name_list`

gram.y 7905 · role: list

- **Summary:** Comma list of parameter_name for GRANT/REVOKE ... ON PARAMETER.
- **Node mapping:** SeparatedSyntaxList\<ParameterNameSyntax>
- **FIRST:** ColId

### `parameter_name`

gram.y 7916 · role: name

- **Summary:** ColId ('.' ColId)\*, folded into one dotted string. Parts after '.' are ColId, not ColLabel.
- **Node mapping:** ParameterNameSyntax {SeparatedSyntaxList\<SyntaxToken> Parts ('.' separators)}
- **FIRST:** ColId

### `privilege_target`

gram.y 7931 · role: clause

- **Summary:** GRANT/REVOKE object list: tables (bare or TABLE), SEQUENCE, FOREIGN DATA WRAPPER/SERVER, FUNCTION/PROCEDURE/ROUTINE, DATABASE, DOMAIN, LANGUAGE, LARGE OBJECT, PARAMETER, SCHEMA, TABLESPACE, TYPE, ALL x IN SCHEMA.
- **Node mapping:** PrivilegeTargetSyntax (closed): RelationPrivilegeTargetSyntax (TABLE?|SEQUENCE + qualified names), NamePrivilegeTargetSyntax, AnyNamePrivilegeTargetSyntax, RoutinePrivilegeTargetSyntax, LargeObjectPrivilegeTargetSyntax, ParameterPrivilegeTargetSyntax, AllInSchemaPrivilegeTargetSyntax
- **FIRST:** TABLE FOREIGN ALL (reserved) | SEQUENCE FUNCTION PROCEDURE ROUTINE DATABASE DOMAIN_P LANGUAGE LARGE_P PARAMETER SCHEMA TABLESPACE TYPE_P (keyword or table name, decided by LA(2)) | any other ColId (a table)

## Decision procedures

### DP-06-01 · CreateOpFamilyStmt (+ CreateOpClassStmt 6779 vs DefineStmt 6481) · gram.y 6867

*Corrected by review item R-05-OC-9.*

- **Problem:** After CREATE OPERATOR, the unreserved word FAMILY or CLASS either starts the opfamily/opclass statement or is the schema ColId of any_operator, as in CREATE OPERATOR family.+ (...).
- **Lookahead:** LL(2)
- **Procedure:** If LA1 is FAMILY or CLASS and LA2 != '.', commit to CreateOpFamilyStmt/CreateOpClassStmt. Otherwise parse any_operator ((ColId '.')\* all_Op) for DefineStmt. In the state after FAMILY (as in state 1116 after CLASS), Bison default-reduces the keyword to unreserved_keyword on every token it does not shift, not only on '.', so both parsers report any other bad LA2 at LA2.
- **Examples:**
  - CREATE OPERATOR FAMILY family USING btree
  - CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4)
  - CREATE OPERATOR FAMILY f USING s.btree -> error at "."

### DP-06-02 · AlterOpFamilyStmt · gram.y 6878

- **Problem:** The prefix ALTER OPERATOR FAMILY any_name USING name is shared with RenameStmt (9631), AlterObjectSchemaStmt (10278) and AlterOwnerStmt (10623). FAMILY can also be an operator schema, as in ALTER OPERATOR family.+ (...).
- **Lookahead:** LL(2), then LL(1) after the prefix
- **Procedure:** After ALTER OPERATOR, if FAMILY is followed by LA2 != '.', parse any_name, USING and exactly one ColId. Then branch on the next token: ADD_P -> opclass_item_list; DROP -> opclass_drop_list; RENAME/OWNER/SET -> the other statements; anything else -> syntax error at that token. If FAMILY is followed by '.', parse the operator_with_argtypes statements instead.
- **Examples:**
  - ALTER OPERATOR FAMILY f USING btree ADD OPERATOR 1 \< (int4, int4), FUNCTION 1 (int4, int4) btint4cmp(int4, int4)
  - ALTER OPERATOR FAMILY f USING btree DROP STORAGE int4 -> error at "STORAGE"
  - ALTER OPERATOR family.+ (int4, int4) OWNER TO u

### DP-06-03 · DropOpClassStmt / DropOpFamilyStmt vs RemoveOperStmt (9209) · gram.y 6928

- **Problem:** After DROP OPERATOR, the unreserved words CLASS, FAMILY and IF can each start an operator name (class.+, if.+).
- **Lookahead:** LL(2)
- **Procedure:** If LA1 is CLASS or FAMILY and LA2 != '.', parse DropOpClassStmt/DropOpFamilyStmt: the IF EXISTS rule, any_name, USING, one ColId, then optional CASCADE|RESTRICT. If LA1 == IF_P and LA2 == EXISTS, parse RemoveOperStmt with IF EXISTS. Otherwise parse RemoveOperStmt operator_with_argtypes_list.
- **Examples:**
  - DROP OPERATOR class.+ (int4, int4)
  - DROP OPERATOR CLASS if USING btree
  - DROP OPERATOR FAMILY f -> error at end of input

### DP-06-04 · CommentStmt (OPERATOR forms 7316/7384/7393) · gram.y 7384

- **Problem:** COMMENT ON OPERATOR CLASS|FAMILY any_name USING name competes with COMMENT ON OPERATOR operator_with_argtypes, whose any_operator may start with the ColId class or family.
- **Lookahead:** LL(2)
- **Procedure:** If LA1 is CLASS or FAMILY and LA2 != '.', parse the opclass/opfamily form. Otherwise parse operator_with_argtypes: any_operator followed by the mandatory oper_argtypes.
- **Examples:**
  - COMMENT ON OPERATOR class.+ (int, int) IS 'x'
  - COMMENT ON OPERATOR FAMILY f USING btree IS NULL
  - COMMENT ON OPERATOR + IS 'x' -> error at "IS"

### DP-06-05 · opclass_item (OPERATOR forms) · gram.y 6801

- **Problem:** OPERATOR Iconst any_operator opclass_purpose and OPERATOR Iconst operator_with_argtypes opclass_purpose share everything up to the end of any_operator.
- **Lookahead:** LL(1); LL(2) inside any_operator
- **Procedure:** Consume OPERATOR, then require ICONST; a sign or an FCONST is an error at that token. Parse any_operator: while LA1 is a ColId, consume it and require '.'; then require all_Op (Op | + - \* / % ^ \< > = | LESS_EQUALS GREATER_EQUALS NOT_EQUALS). EQUALS_GREATER and the OPERATOR(...) form are errors. If LA1 == '(', parse oper_argtypes: '(' NONE ',' Typename ')' | '(' Typename ',' (Typename|NONE) ')' | '(' Typename ')'. The single-type form raises 'missing argument' as soon as ')' is consumed. Then parse opclass_purpose.
- **Examples:**
  - CREATE OPERATOR CLASS c FOR TYPE int4 USING btree AS OPERATOR 1 pg_catalog.=
  - ... AS OPERATOR 2 \<= (int4, int4) FOR SEARCH
  - ... AS OPERATOR 1 = (int4) -> 42601 missing argument at ')'

### DP-06-06 · opclass_item (FUNCTION forms) · gram.y 6824

- **Problem:** FUNCTION Iconst function_with_argtypes competes with FUNCTION Iconst '(' type_list ')' function_with_argtypes.
- **Lookahead:** LL(2)
- **Procedure:** After FUNCTION ICONST: if LA1 == '(', parse '(' type_list ')' and then function_with_argtypes; otherwise parse function_with_argtypes, which never starts with '('. function_with_argtypes (8579) decides by token category and LA2. IDENT or unreserved followed by '(' -> func_name func_args; followed by '.' or '[' -> ColId indirection [func_args]; otherwise a bare name. A type_func_name keyword followed by '(' -> func_name func_args, otherwise a bare name. A col_name keyword can only be a bare name or ColId indirection, so coalesce( is an error at '('. FUNCTION items take no opclass_purpose.
- **Examples:**
  - ... AS FUNCTION 2 (int4, int4) f2(internal)
  - ... AS FUNCTION 2 coalesce -> accept
  - ... AS FUNCTION 1 FOR SEARCH -> error at "FOR"

### DP-06-07 · opclass_purpose / opt_opfamily · gram.y 6857

- **Problem:** Two optional clauses. FOR (reserved) may follow an operator. FAMILY (unreserved) may follow USING name, and the access method may itself be named family.
- **Lookahead:** LL(1)
- **Procedure:** opclass_purpose: if LA1 == FOR, consume it; SEARCH ends the clause, ORDER requires BY any_name, and anything else is an error at that token. Otherwise the clause is empty. opt_opfamily: after USING, consume exactly one ColId as the access method, even if it is FAMILY. Then FAMILY introduces any_name, and AS is required after that.
- **Examples:**
  - CREATE OPERATOR CLASS c FOR TYPE int4 USING family FAMILY family AS OPERATOR 1 \<-> FOR ORDER BY float_ops
  - ... AS OPERATOR 1 = FOR ORDER x -> error at "x"

### DP-06-08 · DropStmt / DropOpClassStmt / DropOpFamilyStmt (IF EXISTS: 7018 7040 7073 7095 7117 7139 6940 6965) · gram.y 7018

- **Problem:** IF_P is unreserved, so it can be the first ColId or type name of the following list instead of the start of IF EXISTS.
- **Lookahead:** LL(2)
- **Procedure:** Treat IF as IF EXISTS exactly when LA1 == IF_P and LA2 == EXISTS; otherwise IF is a name. EXISTS (a col_name keyword) can never follow a first name in these rules, so the test is exact. After IF EXISTS the name list is mandatory, so a missing name errors at the next token, often end of input.
- **Examples:**
  - DROP TABLE if, exists -> accept
  - DROP TABLE if exists -> error at end of input
  - DROP RULE IF EXISTS ON t -> error at "ON"

### DP-06-09 · DropStmt (DROP dispatch) · gram.y 7018

*Corrected by review item R-06-OC-8.*

- **Problem:** DROP starts DropStmt, DropOpClassStmt, DropOpFamilyStmt, DropOwnedStmt and 10 statements from other chunks; several object kinds span more than one keyword.
- **Lookahead:** LL(1) to LL(3), keyword tests only
- **Procedure:** Branch on LA1; every test is a keyword test. TABLE, SEQUENCE, VIEW, COLLATION, CONVERSION_P, STATISTICS, MATERIALIZED VIEW, FOREIGN TABLE and TEXT SEARCH {PARSER|DICTIONARY|TEMPLATE|CONFIGURATION} -> any_name kind. INDEX -> check LA2 for CONCURRENTLY, which is a type_func_name keyword and never a name. ACCESS METHOD, EVENT TRIGGER, EXTENSION, FOREIGN DATA WRAPPER, [PROCEDURAL] LANGUAGE, PUBLICATION, SCHEMA, SERVER -> name kind. POLICY, RULE, TRIGGER -> name ON any_name. TYPE_P, DOMAIN_P -> type_name_list. OWNED -> DropOwnedStmt. OPERATOR -> DropOpClassStmt/DropOpFamilyStmt when it is followed by CLASS or FAMILY not followed by '.', otherwise the RemoveOperStmt rule (DP-06-03). USER -> DropUserMappingStmt (chunk 05, DP-05-05) when MAPPING is followed by FOR or IF_P, otherwise DropRoleStmt (other chunk). FUNCTION, PROCEDURE, ROUTINE, AGGREGATE, CAST, TRANSFORM, ROLE, GROUP, DATABASE, TABLESPACE, SUBSCRIPTION -> other chunks. A wrong follow-up keyword is an error at that token.
- **Examples:**
  - DROP FOREIGN DATA WRAPPER w
  - DROP INDEX IF EXISTS CONCURRENTLY i -> error at "CONCURRENTLY"
  - DROP DATABASE d CASCADE -> error at "CASCADE"

### DP-06-10 · DropStmt (name list shape) · gram.y 7029

- **Problem:** The object kind decides which name production follows; misuse is an error at the first illegal token.
- **Lookahead:** LL(1)
- **Procedure:** any_name kinds -> any_name_list: ColId ('.' ColLabel)\*, unlimited parts. drop_type_name kinds -> name_list: one ColId per element, so a '.' is a syntax error. POLICY/RULE/TRIGGER -> exactly one name, ON, any_name; no list. TYPE/DOMAIN -> type_name_list of full Typename, with arrays, SETOF and modifiers allowed.
- **Examples:**
  - DROP TABLE s.select, a.b.c.d.e CASCADE -> accept
  - DROP SCHEMA a.b -> error at "."
  - DROP TRIGGER t1, t2 ON tab -> error at ","

### DP-06-11 · DropStmt / DropOwnedStmt / TruncateStmt list tails (opt_drop_behavior 1153, opt_restart_seqs 7240) · gram.y 7240

*Corrected by review item R-06-OC-7.*

- **Problem:** The words that end these lists (CASCADE, RESTRICT, CONTINUE, RESTART) are unreserved and can also be names.
- **Lookahead:** LL(1)
- **Procedure:** Always parse the first element as a name. After a complete element only ',' continues the list. A name is followed directly by another word only within a Typename of type_name_list (DOUBLE PRECISION, CHARACTER VARYING, INTERVAL YEAR TO MONTH, TIME WITH TIME ZONE, int ARRAY), and CASCADE and RESTRICT can never continue a Typename. A following CASCADE, RESTRICT, CONTINUE or RESTART is therefore the clause. In TRUNCATE the identity clause must come before the behavior clause.
- **Examples:**
  - DROP OWNED BY cascade cascade
  - TRUNCATE continue continue identity cascade
  - TRUNCATE t CASCADE RESTART IDENTITY -> error at "RESTART"

### DP-06-12 · TruncateStmt (relation_expr 14192) · gram.y 7228

*Corrected by review item R-06-OC-9.*

- **Problem:** relation_expr has four forms: qualified_name, qualified_name '\*', ONLY qualified_name, and ONLY '(' qualified_name ')'. In REL_19, relation_expr (14192) is 'qualified_name | extended_relation_expr', and the '\*' and ONLY forms live in extended_relation_expr (14206); the language is unchanged.
- **Lookahead:** LL(1)
- **Procedure:** TABLE (reserved) is optional. For each element: after ONLY, if LA1 == '(' parse '(' qualified_name ')', otherwise parse qualified_name; the ONLY forms take no '\*'. Without ONLY, parse qualified_name followed by an optional '\*'. Validate qualified_name as described in the qualified_name entry.
- **Examples:**
  - TRUNCATE ONLY (t), u \*, ONLY v
  - TRUNCATE ONLY t \* -> error at "\*"
  - TRUNCATE restart identity -> error at "identity"

### DP-06-13 · qualified_name (17607) as used by privilege_target and relation_expr · gram.y 7931

- **Problem:** Bison accepts ColId indirection, including '.\*' and subscripts, and rejects bad forms in makeRangeVarFromQualifiedName after it has already read the following token.
- **Lookahead:** LL(1) plus a post-check at LA1
- **Procedure:** Parse ColId, then zero or more indirection_el: '.' ColLabel | '.' '\*' | '[' a_expr ']' | '[' [a_expr] ':' [a_expr] ']'. Then peek the next token. If any element is '\*' or a subscript, report 42601 'syntax error at or near \<next>' (or 'at end of input') at that next token. Otherwise, if there are more than 3 names, report 42601 'improper qualified name (too many dotted names): a.b.c.d' at the first name.
- **Examples:**
  - GRANT SELECT ON a[1] TO u -> syntax error at "TO"
  - TRUNCATE a.\* -> syntax error at end of input
  - TRUNCATE a.b.c.d -> improper qualified name at 'a'

### DP-06-14 · CommentStmt (CONSTRAINT name ON [DOMAIN] any_name) · gram.y 7334

- **Problem:** DOMAIN_P is unreserved, so after ON it is either the DOMAIN keyword or the first ColId of the table's any_name.
- **Lookahead:** LL(2)
- **Procedure:** If LA1 == DOMAIN_P: when LA2 is IS or '.', DOMAIN is the table name; when LA2 is a ColId token, DOMAIN is the keyword and any_name follows; any other LA2 is a syntax error at LA2, which both readings agree on.
- **Examples:**
  - COMMENT ON CONSTRAINT c ON DOMAIN d IS 'x'
  - COMMENT ON CONSTRAINT c ON domain IS 'x' -> accept (table named domain)
  - COMMENT ON CONSTRAINT c ON domain.t IS 'x'

### DP-06-15 · CommentStmt / SecLabelStmt object dispatch · gram.y 7252

- **Problem:** There are many object forms, some spanning several keywords, and SECURITY LABEL supports only a subset.
- **Lookahead:** LL(1) to LL(3)
- **Procedure:** After ON (for SECURITY LABEL, after the optional FOR NonReservedWord_or_Sconst and then ON), branch on keywords. object_type_any_name or COLUMN -> any_name. object_type_name -> one ColId. TYPE/DOMAIN -> Typename. AGGREGATE -> func_name aggr_args, with '(' mandatory. FUNCTION/PROCEDURE/ROUTINE -> function_with_argtypes. LARGE OBJECT -> NumericOnly. COMMENT only: the OPERATOR forms, CONSTRAINT, POLICY/RULE/TRIGGER name ON any_name, TRANSFORM FOR Typename LANGUAGE name, and CAST '(' Typename AS Typename ')'. Then IS, then SCONST or NULL_P.
- **Examples:**
  - SECURITY LABEL ON TRIGGER t ON tab IS 'x' -> error at "TRIGGER"
  - COMMENT ON AGGREGATE agg IS 'x' -> error at "IS"
  - COMMENT ON TABLE s. IS 'x' -> error at "'x'" (IS is consumed as attr_name)

### DP-06-16 · fetch_args · gram.y 7581

*Corrected by review item R-06-OC-5.*

- **Problem:** NEXT, PRIOR, FIRST_P, LAST_P, ABSOLUTE_P, RELATIVE_P, FORWARD and BACKWARD are unreserved, so each can itself be the cursor name.
- **Lookahead:** LL(2)
- **Procedure:** Let END mean LA2 is ';' or EOF; FetchStmt only appears at top level. NEXT/PRIOR/FIRST_P/LAST_P: END -> the word is the cursor name; otherwise it is a direction, followed by optional FROM|IN and cursor_name. ABSOLUTE_P/RELATIVE_P: if LA2 is ICONST, '+' or '-', it is a direction followed by SignedIconst; otherwise it is the cursor name, so any LA2 other than END is an error at LA2. FORWARD/BACKWARD: END -> cursor name; otherwise a direction, then an optional count (ICONST, '+', '-') or ALL, then opt_from_in and cursor_name. ALL, FROM, IN_P, ICONST, '+' and '-' lead their own forms. Any other ColId is the cursor name; the test uses the filtered token, so NULLS_LA (`FETCH nulls first`) is not a ColId and errors at "nulls" (T-06-035).
- **Examples:**
  - FETCH next -> cursor named next
  - FETCH NEXT 5 -> error at "5"
  - FETCH ABSOLUTE FROM c -> error at "FROM"

### DP-06-17 · privileges / privilege · gram.y 7836

- **Problem:** ALL forms compete with privilege_list, and ALTER is unreserved: ALTER SYSTEM is a privilege, but alter alone is a privilege named alter.
- **Lookahead:** LL(2)
- **Procedure:** If LA1 == ALL, parse ALL [PRIVILEGES] ['(' columnList ')'] and stop; a following ',' is an error. Otherwise parse privilege_list. Each privilege is ALTER SYSTEM when ALTER is followed by SYSTEM_P (no column list allowed); otherwise it is SELECT, REFERENCES, CREATE or a ColId, followed by an optional non-empty '(' columnList ')'.
- **Examples:**
  - GRANT ALL PRIVILEGES (a, b) ON t TO u
  - GRANT ALL, SELECT ON t TO u -> error at ","
  - GRANT SELECT (a), UPDATE (b, c), alter ON t TO u -> accept

### DP-06-18 · GrantStmt vs GrantRoleStmt (8145) · gram.y 7774

- **Problem:** GRANT privilege_list is a common prefix; Bison only decides at ON versus TO.
- **Lookahead:** LL(1) after the shared prefix
- **Procedure:** Parse privileges first; the PrivilegeSyntax nodes can be built before committing. If LA1 == ON, it is GrantStmt. If LA1 == TO, privileges is a list, and the statement is top-level, it is GrantRoleStmt (role_list, no GROUP). Otherwise report a syntax error at LA1. CREATE SCHEMA elements (schema_stmt 1637) and ALTER DEFAULT PRIVILEGES (DefACLAction 8263) only have the ON form, so TO is an error there.
- **Examples:**
  - GRANT r TO u -> GrantRoleStmt
  - CREATE SCHEMA s GRANT r TO u -> error at "TO"
  - GRANT ALL TO u -> error at "TO"

### DP-06-19 · RevokeStmt vs RevokeRoleStmt (8170) · gram.y 7791

- **Problem:** Three forms share the REVOKE prefix: REVOKE GRANT OPTION FOR (GRANT is reserved), REVOKE ColId OPTION FOR (a role option), and the plain privilege_list form.
- **Lookahead:** LL(2)
- **Procedure:** After REVOKE: GRANT -> OPTION FOR privileges ON ..., which exists only in RevokeStmt, so FROM in place of ON is an error. A ColId followed by OPTION -> the RevokeRoleStmt option form. Otherwise parse privileges; then ON -> RevokeStmt (grantees may use GROUP), or FROM (list form only) -> RevokeRoleStmt (role_list, where GROUP is an error).
- **Examples:**
  - REVOKE GRANT OPTION FOR r FROM u -> error at "FROM"
  - REVOKE alter OPTION FOR r FROM u -> accept
  - REVOKE r FROM GROUP u -> error at "GROUP"

### DP-06-20 · privilege_target · gram.y 7931

- **Problem:** The unreserved kind words SEQUENCE FUNCTION PROCEDURE ROUTINE DATABASE DOMAIN_P LANGUAGE LARGE_P PARAMETER SCHEMA TABLESPACE TYPE_P can also be the first ColId of the bare qualified_name_list (tables).
- **Lookahead:** LL(2)
- **Procedure:** For these words in LA1, use the keyword form exactly when LA2 can start its list: a ColId, plus type_func_name keywords for FUNCTION/PROCEDURE/ROUTINE, and only OBJECT_P for LARGE_P. Otherwise LA1 is a table name. Bison reduces it on '.', '[', ',', TO, FROM and by default, so any other LA2 is an error at LA2. TABLE, FOREIGN (DATA WRAPPER | SERVER) and ALL (TABLES|SEQUENCES|FUNCTIONS|PROCEDURES|ROUTINES IN SCHEMA) start with reserved words. Any other ColId starts a table list.
- **Examples:**
  - GRANT SELECT ON sequence TO u -> table named sequence
  - GRANT SELECT ON large object TO u -> error at "TO"
  - GRANT EXECUTE ON function TO u -> table named function

### DP-06-21 · parameter_name · gram.y 7916

- **Problem:** A left-recursive dotted name whose parts are ColId, not ColLabel.
- **Lookahead:** LL(1)
- **Procedure:** Parse a ColId, then while LA1 == '.', consume it and require another ColId. Unlike any_name, a reserved or type_func_name keyword after '.' is a syntax error at that keyword.
- **Examples:**
  - GRANT SET ON PARAMETER plpgsql.extra_warnings, work_mem TO u
  - GRANT SET ON PARAMETER a.select TO u -> error at "select"

### DP-06-22 · any_name / attrs · gram.y 7206

- **Problem:** Where the dotted name ends.
- **Lookahead:** LL(1)
- **Procedure:** Parse a ColId, then greedily, while LA1 == '.', consume '.' and require a ColLabel (any keyword, including reserved words and IS). This is exact: no rule lets '.' follow any_name, and no precedence resolution involves rules 980-983.
- **Examples:**
  - DROP TABLE s.select
  - COMMENT ON TABLE s.is IS NULL
  - DROP TABLE select.a -> error at "select"

### DP-06-23 · GrantStmt / RevokeStmt tails (grantee_list 8123, opt_grant_grant_option 8134, opt_granted_by 8218) · gram.y 7774

*Corrected by review item R-06-OC-5.*

- **Problem:** grantee_list is followed by optional WITH GRANT OPTION, GRANTED BY and CASCADE|RESTRICT, and GRANTED is unreserved.
- **Lookahead:** LL(1)
- **Procedure:** Parse grantee as [GROUP] RoleSpec. After each grantee: ',' continues the list. WITH starts WITH GRANT OPTION (GRANT only); the token filter leaves it as WITH because the next token is GRANT. WITH before TIME/ORDINALITY becomes WITH_LA and errors at WITH itself (T-06-036). GRANTED starts GRANTED BY RoleSpec. REVOKE then allows optional CASCADE|RESTRICT. Inside CREATE SCHEMA, the next element (CREATE or GRANT) may follow.
- **Examples:**
  - GRANT SELECT ON t TO granted GRANTED BY granted
  - GRANT SELECT ON t TO GROUP u, PUBLIC WITH GRANT OPTION GRANTED BY CURRENT_USER

### DP-06-24 · opt_default (shared with CreateConversionStmt, gram.y 12053-12054) · gram.y 12054

*Source: added from review item R-06-MDP-1.*

- **Problem:** opt_default is also used right after CREATE in 'CREATE opt_default CONVERSION_P any_name FOR Sconst TO Sconst FROM any_name'. The spec only covers the CREATE OPERATOR CLASS use, where DEFAULT or nothing comes before FOR. Bison state 13 (after CREATE) reduces the empty opt_default only on CONVERSION_P and shifts DEFAULT.
- **Procedure:** In the CREATE dispatcher: DEFAULT is reserved and never a name here, so LA1 == DEFAULT can only be the opt_default of CreateConversionStmt. Consume it and require CONVERSION_P. Any other LA2 is a syntax error at LA2 (CREATE DEFAULT x -> error at "x", position 16). LA1 == CONVERSION_P means opt_default is empty. Inside CREATE OPERATOR CLASS any_name, opt_default is DEFAULT or empty, and FOR must follow. CreateConversionStatementSyntax also needs the optional DEFAULT token.

## Precedence

None in this chunk.

## Action checks

### CHK-06-01 · oper_argtypes (cross-ref; reached via opclass_item 6814 and CommentStmt 7316) · gram.y 9237

- **Message:** `missing argument`
- **SQLSTATE:** `42601`
- **Position:** @3, the ')' token. Raised on the reduction right after ')' is shifted; no lookahead is read, so it wins over any later error.
- **Hint:** Use NONE to denote the missing argument of a unary operator.
- **Condition:** The operator argument list has exactly one Typename: '(' Typename ')'

### CHK-06-02 · RoleSpec (cross-ref; role_list in DropOwnedStmt/ReassignOwnedStmt, the TO RoleSpec of ReassignOwnedStmt, grantee, GRANTED BY) · gram.y 17815

*Corrected by review item R-06-XT-9.*

- **Message:** `role name "none" is reserved`
- **SQLSTATE:** `42939`
- **Position:** @1, the role token. Raised through consistent states before Bison reads the next token. For a U& identifier (`U&"none"`) without UESCAPE, the parser.c filter has already lexed the next token while looking for UESCAPE, so a lexer error there comes first (T-06-039).
- **Condition:** A NonReservedWord whose value is none: the col_name keyword NONE in any case, or the quoted identifier "none". public is not an error.

### CHK-06-03 · qualified_name -> makeRangeVarFromQualifiedName -> check_qualified_name (cross-ref 17614; table lists in privilege_target, relation_expr in TruncateStmt) · gram.y 19211

- **Message:** `syntax error at or near "<lookahead token>" | syntax error at end of input (parser_yyerror)`
- **SQLSTATE:** `42601`
- **Position:** The lookahead token after the qualified name. Bison must read it to reduce.
- **Condition:** The indirection contains '.\*' or a subscript [..] / [a:b]

### CHK-06-04 · qualified_name -> makeRangeVarFromQualifiedName (cross-ref 17614) · gram.y 19699

- **Message:** `improper qualified name (too many dotted names): %s`
- **SQLSTATE:** `42601`
- **Position:** @1 of qualified_name, the first ColId
- **Condition:** More than 3 dotted parts and no '\*' or subscript. %s is the parts joined by '.' without quoting, for example a.b.c.d.

### CHK-06-05 · check_func_name via function_with_argtypes 8614 / func_name 17643 (cross-ref; opclass_item FUNCTION, COMMENT/SECURITY LABEL ON FUNCTION/PROCEDURE/ROUTINE/AGGREGATE, privilege_target FUNCTION/PROCEDURE/ROUTINE) · gram.y 19228

- **Message:** `syntax error at or near "<lookahead token>" (parser_yyerror)`
- **SQLSTATE:** `42601`
- **Position:** The lookahead after the dotted name: '(' when it reduced as func_name, otherwise IS, TO, FROM, ',' or end of input.
- **Condition:** ColId indirection containing '.\*' or a subscript

### CHK-06-06 · aggr_arg (cross-ref; aggregate_with_argtypes in COMMENT ON AGGREGATE 7298 and SECURITY LABEL ON AGGREGATE 7493) · gram.y 8773

*Corrected by review item R-06-OC-2, R-06-OC-4.*

- **Message:** `aggregates cannot have output arguments`
- **SQLSTATE:** `0A000`
- **Position:** @1 of func_arg, the first token of the argument: its OUT, INOUT or IN keyword when the mode comes first, but the parameter name in the 'param_name arg_class func_type' form (`agg(x OUT int)`, T-06-031)
- **Condition:** Argument mode OUT, INOUT or IN OUT. Fires once the argument's type is complete, through default reductions, before the following token is checked syntactically. Bison reads the token after the argument type before reducing aggr_arg, unless the type ends in %TYPE or 'ARRAY [ Iconst ]'; those end in consistent states. So `agg(OUT int 'x` reports the lexer error, while `agg(OUT int ARRAY[3] 'x` and `agg(OUT a.b%TYPE 'x` report 0A000 (T-06-040). The RD must peek only when the Typename grammar allows a continuation.

### CHK-06-07 · makeOrderedSetArgs via aggr_args 8825 (cross-ref; COMMENT/SECURITY LABEL ON AGGREGATE) · gram.y 19310

*Corrected by review item R-06-OC-3.*

- **Message:** `an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type`
- **SQLSTATE:** `0A000`
- **Position:** The location of the first ORDER BY argument (FunctionParameter.location = @1 of that func_arg), given as parser_errposition(firsto->location) at line 19313, directly, not via exprLocation
- **Condition:** For '(' direct ORDER BY ordered ')': the last direct argument is VARIADIC and the ordered list is not exactly one VARIADIC argument of the same type. 'Same type' means equal() on the TypeName nodes as the grammar builds them: it compares the names list (including the pg_catalog qualification added by SystemTypeName), typmods, typemod, arrayBounds, setof and pct_type, and ignores locations. So int vs int4 errors; int vs integer, int vs pg_catalog.int4 and "any" vs "any" pass (T-06-033, T-06-034). Fires right after ')'.

### CHK-06-08 · opt_float via Typename (cross-ref; STORAGE, type_list, TYPE/DOMAIN/CAST/TRANSFORM targets, DROP TYPE/DOMAIN) · gram.y 14909

- **Message:** `precision for type float must be at least 1 bit`
- **SQLSTATE:** `22023`
- **Position:** @2, the Iconst inside FLOAT(...)
- **Condition:** FLOAT(p) with p \< 1

### CHK-06-09 · opt_float via Typename (cross-ref) · gram.y 14918

- **Message:** `precision for type float must be less than 54 bits`
- **SQLSTATE:** `22023`
- **Position:** @2, the Iconst
- **Condition:** FLOAT(p) with p > 53

### CHK-06-10 · CreateSchemaStmt (parent; GrantStmt reached as a schema_stmt element) · gram.y 1598

*Source: added from review item R-06-MCHK-1.*

- **Message:** `CREATE SCHEMA IF NOT EXISTS cannot include schema elements (the same check is at line 1614)`
- **SQLSTATE:** `0A000`
- **Position:** @9 / @7 = location of OptSchemaEltList. YYLLOC_DEFAULT skips the empty inner list, so this is the first token of the first schema element, for example the GRANT keyword.
- **Condition:** CREATE SCHEMA IF NOT EXISTS with at least one element; a GrantStmt counts. A complete GrantStmt is closed by default reductions once the token after it has been read, so the check fires even when that token is invalid: CREATE SCHEMA IF NOT EXISTS s GRANT SELECT ON t TO u garbage -> 0A000 at position 31. It does not fire when the GrantStmt is unfinished: ... TO u WITH garbage -> syntax error at "garbage". The RD GrantStmt must therefore return without validating the token after it.

### CHK-06-11 · columnref (17230) / makeColumnRef / check_indirection and all other a_expr actions, reached through indirection_el '[' a_expr ']' in qualified_name, func_name and function_with_argtypes, and through opt_type_modifiers '(' expr_list ')' in every Typename of this chunk · gram.y 19073

*Source: added from review item R-06-MCHK-2.*

*Corrected by review item R-06-MCHK-2.*

- **Message:** `improper use of "*" (parser_yyerror, so the text is: improper use of "*" at or near "<lookahead>"). The check_indirection copy is at line 19248.`
- **SQLSTATE:** `42601`
- **Position:** The lookahead token after the column reference, read before columnref is reduced
- **Condition:** A column reference inside the subscript or type modifier has '.\*' before its last indirection element. Example: TRUNCATE a[b.\*.c] -> improper use of "\*" at or near "]", position 17, raised before check_qualified_name runs. DROP TYPE t(b.\*.c) errors at ")". This contradicted the spec's note (N-06-01, now corrected) that actionChecks lists every action-level diagnostic reachable from the chunk: every a_expr action check can be reached this way.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-06-001** · accept · `FETCH next`  
  NEXT followed by end of input reduces to the cursor name "next"
- **T-06-002** · reject · `FETCH NEXT 5`  
  NEXT is a direction here, so a cursor_name is expected: 42601 syntax error at or near "5", position 12
- **T-06-003** · reject · `FETCH -2147483648 FROM c`  
  2147483648 does not fit int32 and lexes as FCONST; SignedIconst needs ICONST: syntax error at or near "2147483648", position 8
- **T-06-004** · reject · `DROP TABLE if exists`  
  IF followed by EXISTS is IF EXISTS, so the list is missing: syntax error at end of input, position 21
- **T-06-005** · accept · `DROP TABLE s.select, a.b.c.d.e CASCADE`  
  any_name allows a ColLabel after '.' and has no part limit in raw_parser
- **T-06-006** · reject · `DROP SCHEMA a.b`  
  drop_type_name kinds take name_list (a single ColId each): syntax error at or near ".", position 14
- **T-06-007** · reject · `DROP INDEX IF EXISTS CONCURRENTLY i`  
  CONCURRENTLY must come before IF EXISTS and is not a ColId: syntax error at or near "CONCURRENTLY", position 22
- **T-06-008** · reject · `DROP OPERATOR CLASS IF EXISTS USING btree`  
  IF EXISTS is taken, then any_name is missing: syntax error at or near "USING", position 31
- **T-06-009** · reject · `DROP OWNED BY none`  
  RoleSpec action: 42939 role name "none" is reserved, position 15
- **T-06-010** · reject · `TRUNCATE restart identity`  
  The first element is always a relation ("restart"); IDENTITY cannot follow it: syntax error at or near "identity", position 18
- **T-06-011** · reject · `TRUNCATE a.*`  
  check_qualified_name calls parser_yyerror at the lookahead: 42601 syntax error at end of input, position 13
- **T-06-012** · reject · `TRUNCATE a.b.c.d`  
  makeRangeVarFromQualifiedName: 42601 improper qualified name (too many dotted names): a.b.c.d, position 10
- **T-06-013** · reject · `COMMENT ON TABLE s. IS 'x'`  
  IS is consumed as the attr_name (ColLabel) after '.', so IS is expected next: syntax error at or near "'x'", position 24
- **T-06-014** · accept · `COMMENT ON CONSTRAINT c ON domain IS 'x'`  
  DOMAIN followed by IS is the ColId start of the table any_name (a table named domain)
- **T-06-015** · reject · `COMMENT ON OPERATOR + (int) IS 'x'`  
  oper_argtypes: 42601 missing argument, HINT Use NONE to denote the missing argument of a unary operator., position 27 (the ')')
- **T-06-016** · reject · `COMMENT ON FUNCTION int(integer) IS 'x'`  
  INT is a col_name keyword, which is ColId but not type_function_name, so it cannot take func_args: syntax error at or near "(", position 24
- **T-06-017** · reject · `COMMENT ON FUNCTION a.* IS 'x'`  
  check_func_name calls parser_yyerror at the lookahead: syntax error at or near "IS", position 25
- **T-06-018** · reject · `COMMENT ON AGGREGATE agg(OUT int garbage) IS 'x'`  
  The aggr_arg action fires through default reductions before the syntax error: 0A000 aggregates cannot have output arguments, position 26
- **T-06-019** · reject · `COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY int) IS 'x'`  
  makeOrderedSetArgs: 0A000 an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type, position 48
- **T-06-020** · reject · `SECURITY LABEL ON TRIGGER t ON tab IS 'x'`  
  SECURITY LABEL has no object_type_name_on_any_name form: syntax error at or near "TRIGGER", position 19
- **T-06-021** · accept · `CREATE OPERATOR CLASS c DEFAULT FOR TYPE int4 USING btree FAMILY f AS OPERATOR 1 <, OPERATOR 2 <= (int4, int4) FOR SEARCH, FUNCTION 1 btint4cmp(int4, int4), FUNCTION 2 (int4, int4) f2(internal), STORAGE int4`  
  Exercises every opclass_item form, opt_default, opt_opfamily and opclass_purpose
- **T-06-022** · accept · `CREATE OPERATOR FAMILY family USING btree`  
  FAMILY not followed by '.' means CreateOpFamilyStmt; the second family is the any_name
- **T-06-023** · accept · `ALTER OPERATOR FAMILY f USING btree DROP OPERATOR 1 (int4)`  
  opclass_drop uses type_list, so a single type raises no missing-argument check
- **T-06-024** · accept · `GRANT SELECT ON sequence TO u`  
  SEQUENCE followed by TO reduces to a ColId, giving a table named sequence (raw parse only)
- **T-06-025** · reject · `GRANT SELECT ON large object TO u`  
  LARGE followed by OBJECT is the large-object form, which needs NumericOnly_list: syntax error at or near "TO", position 30
- **T-06-026** · reject · `GRANT SET ON PARAMETER a.select TO u`  
  parameter_name parts after '.' are ColId: syntax error at or near "select", position 26
- **T-06-027** · reject · `GRANT SELECT ON a[1] TO u`  
  A subscript in qualified_name makes check_qualified_name call parser_yyerror at the lookahead: syntax error at or near "TO", position 22
- **T-06-028** · reject · `REVOKE GRANT OPTION FOR r FROM u`  
  GRANT OPTION FOR exists only in RevokeStmt, which requires ON: syntax error at or near "FROM", position 27
- **T-06-029** · accept · `REVOKE alter OPTION FOR r FROM u`  
  ColId followed by OPTION is the RevokeRoleStmt option form; the option name is not checked by the parser
- **T-06-030** · reject · `CREATE SCHEMA s GRANT r TO u`  
  schema_stmt allows only GrantStmt, not GrantRoleStmt: syntax error at or near "TO", position 25
- **T-06-031** · reject · `COMMENT ON AGGREGATE agg(x OUT int) IS 'x'` · *review R-06-XT-1*  
  0A000 aggregates cannot have output arguments at position 26. That is the parameter name 'x', because @1 of func_arg in the 'param_name arg_class func_type' form is the name, not the OUT keyword.
- **T-06-032** · accept · `CREATE DEFAULT CONVERSION c FOR 'LATIN1' TO 'UTF8' FROM f` · *review R-06-XT-2*  
  opt_default from this chunk is reused by CreateConversionStmt directly after CREATE
- **T-06-033** · reject · `COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY VARIADIC int4) IS 'x'` · *review R-06-XT-3*  
  makeOrderedSetArgs uses equal() on the raw TypeName nodes. int gives SystemTypeName [pg_catalog,int4] and int4 gives [int4], so they differ: 0A000 at firsto->location = the second VARIADIC, position 48.
- **T-06-034** · accept · `COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY VARIADIC integer) IS 'x'` · *review R-06-XT-4*  
  int and integer both build SystemTypeName("int4"), and equal() ignores location, so the VARIADIC check passes
- **T-06-035** · reject · `FETCH nulls first` · *review R-06-XT-5*  
  The token filter turns NULLS into NULLS_LA before FIRST, and NULLS_LA is not a ColId: 42601 syntax error at or near "nulls", position 7. Without the filter the error would be at "first".
- **T-06-036** · reject · `GRANT SELECT ON t TO u WITH TIME ZONE` · *review R-06-XT-6*  
  WITH before TIME becomes WITH_LA, which opt_grant_grant_option does not accept: syntax error at or near "WITH", position 24, not at "TIME"
- **T-06-037** · reject · `CREATE SCHEMA IF NOT EXISTS s GRANT SELECT ON t TO u garbage` · *review R-06-XT-7*  
  The GrantStmt is closed by default reductions on 'garbage', then the CreateSchemaStmt action fires: 0A000 CREATE SCHEMA IF NOT EXISTS cannot include schema elements at position 31 (GRANT), before any syntax error
- **T-06-038** · reject · `TRUNCATE a[b.*.c]` · *review R-06-XT-8*  
  The columnref action inside the subscript fires first: 42601 improper use of "\*" at or near "]", position 17. check_qualified_name never runs.
- **T-06-039** · reject · `DROP OWNED BY U&"none" 'unterminated` · *review R-06-XT-9*  
  The UIDENT filter lexes the next token while looking for UESCAPE, before the RoleSpec reduction: 42601 unterminated quoted string at position 24. Compare DROP OWNED BY none 'unterminated -> 42939 at position 15.
- **T-06-040** · reject · `COMMENT ON AGGREGATE agg(OUT int ARRAY[3] 'unterminated` · *review R-06-XT-10*  
  After ARRAY[n] (and after %TYPE) every state up to the aggr_arg reduction is consistent, so 0A000 fires at position 26 without lexing the next token. With agg(OUT int[3] 'unterminated, Bison reads the lookahead first and reports unterminated quoted string at position 37.

## Notes

- **N-06-01:** No action in lines 6795-8122 contains an ereport, a parser_yyerror call or an error-raising helper; the actions only build nodes. Every action-level first diagnostic reachable from this chunk comes from cross-referenced rules or from the parent CreateSchemaStmt (CHK-06-10). The action checks list them with their own line numbers, but not exhaustively: every a_expr action check is also reachable through indirection_el '[' a_expr ']' in qualified_name, func_name and function_with_argtypes, and through opt_type_modifiers '(' expr_list ')' in every Typename of this chunk (CHK-06-11). makeTypeNameFromNameList (7344) cannot fail. *(corrected by R-06-MCHK-1, R-06-MCHK-2)*
- **N-06-02:** This chunk has no %prec and no precedence-resolved conflict. bison 3.8.2 --report=solved on REL_19 gram.y reports no resolution involving rules 910-1085 (this chunk). The one resolution that touches an unreserved word used here (unreserved_keyword: OPERATOR vs '(', resolved as shift) belongs to the qual_Op/qual_all_Op expression states.
- **N-06-03:** Timing of action errors versus syntax errors: Bison never shifts an erroneous token, but it performs default reductions, and their actions run first. RoleSpec "none", the '(' Typename ')' form of oper_argtypes, and makeOrderedSetArgs fire without reading the next token (for a U& identifier such as `U&"none"` without UESCAPE, the parser.c filter has already lexed the next token, so a lexer error there comes first: T-06-039). aggr_arg fires once the argument type is complete, even if the next token is syntactically invalid, but Bison reads that token before reducing aggr_arg, so a lexer error in it comes first, unless the type ends in %TYPE or 'ARRAY [ Iconst ]', which end in consistent states (CHK-06-06). check_qualified_name and check_func_name fire after the next token is read and report it, even when that token is valid (TO, IS, '(' or end of input). The RD parser should run these checks at exactly these points. *(corrected by R-06-OC-4, R-06-XT-9)*
- **N-06-04:** Lexer errors must be raised lazily, in the order tokens are consumed. For example, a RoleSpec "none" error comes before an unterminated literal later in the text.
- **N-06-05:** Integer literals: Iconst and SignedIconst accept ICONST only. A literal above 2^31-1 lexes as FCONST, so it is a syntax error in FETCH counts and opclass strategy or support numbers. NumericOnly (LARGE OBJECT) does accept FCONST and signed FCONST. 0x/0o/0b literals and '_' digit separators are ICONST. The sign is a separate token, so '- 5' is valid.
- **N-06-06:** Operators in any_operator: '!=' lexes as NOT_EQUALS (stored as \<>), so the CST must keep the original text. EQUALS_GREATER (=>), COLON_EQUALS and TYPECAST are never operator names. The OPERATOR(schema.op) syntax is not allowed here; OPERATOR is taken as a ColId and the error is at '('.
- **N-06-07:** Name shapes differ and must not be unified. any_name: ColId ('.' ColLabel)\*, unlimited parts. name: a single ColId. qualified_name: ColId indirection, validated, at most 3 parts. parameter_name: ColId ('.' ColId)\*. function_with_argtypes/func_name: a col_name keyword cannot take '(' directly.
- **N-06-08:** Lookahead filter: WITH in WITH GRANT OPTION stays WITH, because only TIME and ORDINALITY trigger WITH_LA. Inside Typename, WITH/WITHOUT TIME ZONE become WITH_LA/WITHOUT_LA. U&'...' [UESCAPE '..'] becomes SCONST and is valid for comment_text, security_label and the provider. U&"..." becomes IDENT. A ColId test must use the filtered token: NULLS before FIRST/LAST, FORMAT before JSON and WITHOUT before TIME are not ColIds. Examples: `FETCH nulls first` -> error at "nulls"; `TRUNCATE without time` -> error at "without"; `COMMENT ON TABLE format json IS 'x'` -> error at "format". Likewise, in the GrantStmt tail, WITH before TIME/ORDINALITY errors at WITH itself. *(corrected by R-06-OC-5)*
- **N-06-09:** Statement contexts: FetchStmt, TruncateStmt, CommentStmt, SecLabelStmt, DropStmt and the other statements here are top-level only, so they are followed by ';' or EOF. GrantStmt is also a CREATE SCHEMA element and may be followed by CREATE or GRANT. privileges is reused by ALTER DEFAULT PRIVILEGES. In both of those contexts, TO after privileges is an error.
- **N-06-10:** COMMENT, SECURITY, TRUNCATE, MOVE, REASSIGN, REVOKE and DROP are unreserved. First-token dispatch is still safe because no statement starts with a ColId. FETCH and GRANT are reserved.
- **N-06-11:** raw_parser accepts many forms that fail later, and the RD parser must not reject them: STORAGE in ALTER OPERATOR FAMILY ADD, single-type opclass_drop, an unqualified COMMENT ON COLUMN c, arbitrary privilege names (GRANT foo ON t), column lists on role grants (GRANT r(a) TO u), REVOKE foo OPTION FOR, DROP TABLE a.b.c.d.e, DROP TYPE SETOF int, LARGE OBJECT -1.5, and cursor or table names such as next and sequence.
- **N-06-12:** Plan the CST so that ObjectTypeSyntax and ObjectReferenceSyntax are shared by COMMENT, SECURITY LABEL and ALTER EXTENSION ADD/DROP. Enforce the allowed kinds for each statement in the parser, not through node types. Build PrivilegeSyntax nodes before deciding between GrantStmt and GrantRoleStmt, and between RevokeStmt and RevokeRoleStmt.
- **N-06-13:** Positions are 1-based character offsets; end of input is length + 1. Messages are 'syntax error at or near "\<token text>"', where the text of a string token includes its quotes and prefix (e.g. 'b', B'101'), or 'syntax error at end of input'.
- **N-06-14:** How the test expectations were checked: an LALR simulation of the bison 3.8.2 automaton built from REL_19 gram.y, with hand-written hooks for the cross-referenced action checks. They were not run against a live server. The makeOrderedSetArgs outcome was derived by hand from its source. Since libreadline-dev and pkg-config are now available, a REL_19 build could confirm these tests; I did not build one because this task is read-only. The review re-ran all 30 spec tests, every decision-point example and its extra tests through an independent simulation of the bison 3.8.2 automaton built from REL_19 gram.y, with hooks for each cross-referenced action; all 30 spec tests and examples agreed. The keyword-versus-name decision states inside the chunk's rules (FETCH, ALTER SYSTEM, the FAMILY/CLASS states, IF EXISTS, privilege_target, CONSTRAINT ON DOMAIN) are each covered by a decision procedure. None of the 1455 precedence resolutions touches rules 910-1085. The review built no REL_19 server either; a live run is still the final confirmation (M0 step 6 re-records every test on the real oracle). *(corrected by R-06-OC-10)*

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- CreateOpClassStmt (6779): parent of opclass_item_list, opt_default, opt_opfamily
- CreateConversionStmt (12053): also uses opt_default, directly after CREATE *(source: review item R-06-OC-1)*
- DefineStmt (6455; CREATE OPERATOR any_operator at 6481)
- RemoveOperStmt (9209)
- RenameStmt (ALTER OPERATOR FAMILY ... RENAME at 9631)
- AlterObjectSchemaStmt (10278)
- AlterOwnerStmt (10623)
- AlterOperatorStmt (10476)
- AlterExtensionContentsStmt (5390): also uses object_type_name and object_type_any_name
- GrantRoleStmt (8145)
- RevokeRoleStmt (8170)
- DefACLAction (8263): also uses privileges
- schema_stmt (1637): GrantStmt as a CREATE SCHEMA element
- stmt (1000)
- any_operator (9251)
- operator_with_argtypes (9264)
- oper_argtypes (9234)
- all_Op (16938)
- MathOp (16942)
- function_with_argtypes (8579)
- function_with_argtypes_list (8573)
- func_name (17639)
- func_args (8564)
- aggregate_with_argtypes (8834)
- aggr_args (8810)
- aggr_arg (8768)
- type_list (17043)
- Typename (14729)
- opt_float (14902)
- Iconst (17750)
- SignedIconst (17753)
- Sconst (17751)
- NumericOnly (5155)
- NumericOnly_list (5168)
- name (17625)
- name_list (17618)
- attr_name (17627)
- ColId (17930)
- ColLabel (17953)
- NonReservedWord (17944)
- NonReservedWord_or_Sconst (1963)
- type_func_name_keyword (18407)
- unreserved_keyword (17983)
- opt_drop_behavior (1153)
- role_list (17842)
- RoleSpec (17800)
- opt_procedural (5241)
- opt_table (13463)
- relation_expr_list (14231)
- relation_expr (14192)
- extended_relation_expr (14206): the '\*' and ONLY forms of relation_expr *(source: review item R-06-OC-9)*
- qualified_name_list (17595)
- qualified_name (17607)
- indirection (17270)
- indirection_el (17236)
- cursor_name (13027)
- opt_column_list (4496)
- columnList (4501)
- grantee_list (8123)
- grantee (8128)
- opt_grant_grant_option (8134)
- opt_granted_by (8218)

## Review items

Every item of the adversarial review ([verify 6](../planning/workflows/gram19-rd-spec/agents/21-verify-6-opclass-item-list.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable: all 30 tests and every decision-point example reproduce under an independent bison 3.8.2 LALR simulation of REL_19, and none of the 23 decision procedures could be refuted; what remains are omissions (opt_default's reuse by CREATE [DEFAULT] CONVERSION, a_expr-level and CREATE SCHEMA IF NOT EXISTS action checks) and precision gaps (aggr_arg position and lexer timing, makeOrderedSetArgs TypeName equality, token-filter effects on name positions).

### Refuted decision procedures

None.

### Missing decision procedures

- **R-06-MDP-1:** added verbatim as DP-06-24.

### Missing action checks

- **R-06-MCHK-1:** added verbatim as CHK-06-10. Also applied to N-06-01, which now names the parent CreateSchemaStmt as a source of action errors.
- **R-06-MCHK-2:** added verbatim as CHK-06-11. Also applied to N-06-01, which no longer claims that the action checks are exhaustive; CHK-06-11's remark about that note is put in the past tense.

### Extra tests

R-06-XT-1 … R-06-XT-10 are added verbatim as T-06-031 … T-06-040. R-06-XT-9 (T-06-039) is also applied to CHK-06-02 and N-06-03, whose 'before the next token is read' timing for RoleSpec now states the U& exception.

### Other corrections

#### R-06-OC-1

> opt_default entry: the summary ('between the opclass name and FOR TYPE'), first/follow ('empty (the next token is FOR)') and CST placement (only CreateOperatorClassStatementSyntax) are incomplete. CreateConversionStmt (gram.y 12053) also uses it, where the empty case is followed by CONVERSION_P. Add CreateConversionStmt to crossRefs.

- **Applied:** nonterminal opt_default, Cross-references. The summary, node mapping and FIRST of opt_default now cover CreateConversionStmt (empty case followed by CONVERSION_P), and CreateConversionStmt (12053) is added to the cross-references.

#### R-06-OC-2

> aggr_arg action check: the position is @1 of func_arg, which is the first token of the argument. In the 'param_name arg_class func_type' form (agg(x OUT int)) that is the parameter name, not the OUT/INOUT/IN keyword the spec names.

- **Applied:** CHK-06-06. The position is now @1 of func_arg: the mode keyword when it comes first, the parameter name in the 'param_name arg_class func_type' form.

#### R-06-OC-3

> makeOrderedSetArgs condition: 'same type' means equal() on the TypeName nodes as the grammar builds them. It compares the names list (including the pg_catalog qualification added by SystemTypeName), typmods, typemod, arrayBounds, setof and pct_type, and ignores locations. So int vs int4 errors; int vs integer, int vs pg_catalog.int4 and "any" vs "any" pass. The position is parser_errposition(firsto->location) at line 19313, directly, not via exprLocation.

- **Applied:** CHK-06-07. The condition defines 'same type' as equal() on the TypeName nodes as built, with the review's examples, and the position cites parser_errposition(firsto->location) at 19313.

#### R-06-OC-4

> aggr_arg timing versus lexer errors: Bison reads the token after the argument type before reducing aggr_arg, unless the type ends in %TYPE or 'ARRAY [ Iconst ]'; those end in consistent states. So agg(OUT int 'x reports the lexer error, while agg(OUT int ARRAY[3] 'x and agg(OUT a.b%TYPE 'x report 0A000. 'Fires as soon as the argument's type is complete' needs this precision, and the RD must peek only when the Typename grammar allows a continuation.

- **Applied:** CHK-06-06, N-06-03. Both state that Bison reads the token after the argument type before reducing aggr_arg, except after %TYPE or ARRAY [ Iconst ], with the review's examples.

#### R-06-OC-5

> Token-filter effect on name positions should be stated explicitly. A ColId test must use the filtered token: NULLS before FIRST/LAST, FORMAT before JSON and WITHOUT before TIME are not ColIds. Examples: FETCH nulls first -> error at "nulls"; TRUNCATE without time -> error at "without"; COMMENT ON TABLE format json IS 'x' -> error at "format". Likewise, in the GrantStmt tail, WITH before TIME/ORDINALITY errors at WITH itself.

- **Applied:** N-06-08, DP-06-23, DP-06-16. N-06-08 states the filtered-token rule for ColId tests with the review's examples; DP-06-23 (WITH_LA) and DP-06-16 (NULLS_LA) apply it.

#### R-06-OC-6

> attrs summary: attrs is also used by handler_name (gram.y 5221-5223: 'name attrs', in CREATE LANGUAGE HANDLER/INLINE/VALIDATOR, FDW HANDLER/VALIDATOR/CONNECTION and CREATE ACCESS METHOD HANDLER). any_name has 119 RHS occurrences in 112 rules, not about 90.

- **Applied:** nonterminals attrs and any_name. attrs lists handler_name among its users (summary and node mapping), and any_name's 'about 90 times' is replaced by 119 RHS occurrences in 112 rules.

#### R-06-OC-7

> Decision point 'list tails' (opt_drop_behavior/opt_restart_seqs): the justification 'no name is followed directly by another word' is false for type_name_list (DOUBLE PRECISION, CHARACTER VARYING, INTERVAL YEAR TO MONTH, TIME WITH TIME ZONE, int ARRAY). The conclusion still holds only because CASCADE and RESTRICT can never continue a Typename.

- **Applied:** DP-06-11. The false justification is replaced by the type_name_list exception and the reason the conclusion still holds.

#### R-06-OC-8

> Decision point 'DROP dispatch' says 'OPERATOR -> the RemoveOperStmt rule'. That contradicts the DropOpClassStmt/DropOpFamilyStmt decision point (CLASS/FAMILY not followed by '.'). USER also leads to DROP USER MAPPING (DropUserMappingStmt), not only DropRoleStmt.

- **Applied:** DP-06-09. OPERATOR now dispatches as in DP-06-03 (CLASS/FAMILY not followed by '.'), and USER leads to DropUserMappingStmt or DropRoleStmt.

#### R-06-OC-9

> In REL_19, relation_expr (14192) is 'qualified_name | extended_relation_expr', and the '\*' and ONLY forms live in extended_relation_expr (14206). The language is unchanged, but the crossRefs should list 14206.

- **Applied:** DP-06-12, Cross-references. DP-06-12 states the REL_19 split of relation_expr, and extended_relation_expr (14206) is added to the cross-references.

#### R-06-OC-10

> Verification note: I re-ran all 30 spec tests, every decision-point example and the extra tests above through an independent simulation of the bison 3.8.2 automaton built from REL_19 gram.y, with hooks for each cross-referenced action. All 30 spec tests and examples agreed. The keyword-versus-name decision states inside the chunk's rules (FETCH, ALTER SYSTEM, the FAMILY/CLASS states, IF EXISTS, privilege_target, CONSTRAINT ON DOMAIN) are each covered by a decision point. None of the 1455 precedence resolutions touches rules 910-1085. Plan mode kept this session read-only, so even with libreadline-dev and pkg-config now available no REL_19 server was built; a live run would still be the final confirmation.

- **Applied:** N-06-14. The review's independent re-run, its coverage findings and the remaining need for a live run are added to the verification note.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
