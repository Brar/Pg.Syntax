# gram19-rd-spec / spec 6: opclass_item_list…

> Verbatim rendering of agent `a1bb7e1890f3ea10d` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`06-spec-6-opclass-item-list.json`](06-spec-6-opclass-item-list.json). Review fixes from later agents are NOT applied here.

### nonterminals (41)

#### nonterminals [1]

**name**: opclass_item_list

**line**: 6795

**role**: list

**summary**:

Non-empty comma list of opclass_item. Body of CREATE OPERATOR CLASS ... AS and ALTER OPERATOR FAMILY ... ADD; runs to the end of the statement.

**proposedSyntax**: SeparatedSyntaxList<OperatorClassItemSyntax>

**first**: OPERATOR | FUNCTION | STORAGE

#### nonterminals [2]

**name**: opclass_item

**line**: 6800

**role**: clause

**summary**: OPERATOR n op [(argtypes)] [FOR SEARCH | FOR ORDER BY any_name]; FUNCTION n [(type_list)] func; STORAGE Typename.

**proposedSyntax**:

OperatorClassItemSyntax (closed): OperatorClassOperatorItemSyntax {OPERATOR, ICONST, OperatorNameSyntax, OperatorArgTypesSyntax?, OperatorPurposeSyntax?}, OperatorClassFunctionItemSyntax {FUNCTION, ICONST, ParenthesizedTypeListSyntax?, FunctionWithArgTypesSyntax}, OperatorClassStorageItemSyntax {STORAGE, TypeNameSyntax}

**first**: OPERATOR | FUNCTION | STORAGE (unreserved, but always keywords here). The number must be a bare ICONST with no sign.

#### nonterminals [3]

**name**: opt_default

**line**: 6853

**role**: option

**summary**: Optional DEFAULT between the opclass name and FOR TYPE in CREATE OPERATOR CLASS.

**proposedSyntax**: token (optional DefaultKeyword in CreateOperatorClassStatementSyntax)

**first**: DEFAULT (reserved) | empty (the next token is FOR)

#### nonterminals [4]

**name**: opt_opfamily

**line**: 6857

**role**: option

**summary**: Optional FAMILY any_name between USING name and AS in CREATE OPERATOR CLASS.

**proposedSyntax**: inline in CreateOperatorClassStatementSyntax (FamilyKeyword? + AnyNameSyntax? FamilyName)

**first**: FAMILY | empty (the next token is AS)

#### nonterminals [5]

**name**: opclass_purpose

**line**: 6861

**role**: option

**summary**: Optional FOR SEARCH or FOR ORDER BY any_name after either OPERATOR item form.

**proposedSyntax**:

OperatorPurposeSyntax (closed): SearchOperatorPurposeSyntax {FOR, SEARCH}, OrderByOperatorPurposeSyntax {FOR, ORDER, BY, AnyNameSyntax}

**first**: FOR | empty (the next token is ',' or end of statement)

#### nonterminals [6]

**name**: CreateOpFamilyStmt

**line**: 6867

**role**: statement

**summary**: CREATE OPERATOR FAMILY any_name USING name.

**proposedSyntax**: CreateOperatorFamilyStatementSyntax

**first**: CREATE OPERATOR FAMILY, where FAMILY is not followed by '.'

#### nonterminals [7]

**name**: AlterOpFamilyStmt

**line**: 6878

**role**: statement

**summary**: ALTER OPERATOR FAMILY any_name USING name, followed by ADD opclass_item_list or DROP opclass_drop_list.

**proposedSyntax**:

AlterOperatorFamilyStatementSyntax (closed): AlterOperatorFamilyAddStatementSyntax, AlterOperatorFamilyDropStatementSyntax

**first**: ALTER OPERATOR FAMILY (FAMILY not followed by '.'), then ADD_P | DROP after USING name

#### nonterminals [8]

**name**: opclass_drop_list

**line**: 6901

**role**: list

**summary**: Non-empty comma list of opclass_drop for ALTER OPERATOR FAMILY ... DROP.

**proposedSyntax**: SeparatedSyntaxList<OperatorFamilyDropItemSyntax>

**first**: OPERATOR | FUNCTION

#### nonterminals [9]

**name**: opclass_drop

**line**: 6906

**role**: clause

**summary**:

OPERATOR n (type_list) or FUNCTION n (type_list). There is no member name, and any number of types is accepted, including one.

**proposedSyntax**: OperatorFamilyDropItemSyntax {OPERATOR|FUNCTION, ICONST, '(', SeparatedSyntaxList<TypeNameSyntax>, ')'}

**first**: OPERATOR | FUNCTION

#### nonterminals [10]

**name**: DropOpClassStmt

**line**: 6928

**role**: statement

**summary**: DROP OPERATOR CLASS [IF EXISTS] any_name USING name [CASCADE|RESTRICT].

**proposedSyntax**:

DropOperatorClassStatementSyntax {DROP, OPERATOR, CLASS, IfExistsSyntax?, AnyNameSyntax, USING, name token, behavior token?}

**first**: DROP OPERATOR CLASS, where CLASS is not followed by '.'

#### nonterminals [11]

**name**: DropOpFamilyStmt

**line**: 6953

**role**: statement

**summary**: DROP OPERATOR FAMILY [IF EXISTS] any_name USING name [CASCADE|RESTRICT].

**proposedSyntax**: DropOperatorFamilyStatementSyntax (same shape as DropOperatorClassStatementSyntax)

**first**: DROP OPERATOR FAMILY, where FAMILY is not followed by '.'

#### nonterminals [12]

**name**: DropOwnedStmt

**line**: 6987

**role**: statement

**summary**: DROP OWNED BY role_list [CASCADE|RESTRICT].

**proposedSyntax**: DropOwnedStatementSyntax {DROP, OWNED, BY, SeparatedSyntaxList<RoleSpecSyntax>, behavior token?}

**first**: DROP OWNED

#### nonterminals [13]

**name**: ReassignOwnedStmt

**line**: 6998

**role**: statement

**summary**: REASSIGN OWNED BY role_list TO RoleSpec.

**proposedSyntax**: ReassignOwnedStatementSyntax {REASSIGN, OWNED, BY, SeparatedSyntaxList<RoleSpecSyntax>, TO, RoleSpecSyntax}

**first**: REASSIGN

#### nonterminals [14]

**name**: DropStmt

**line**: 7018

**role**: statement

**summary**:

Generic DROP: object kind, [CONCURRENTLY], [IF EXISTS], a name list (any_name, name or Typename) or name ON any_name, then [CASCADE|RESTRICT].

**proposedSyntax**:

DropObjectsStatementSyntax (closed): DropAnyNameObjectsStatementSyntax {ObjectTypeSyntax, ConcurrentlyKeyword?, IfExistsSyntax?, SeparatedSyntaxList<AnyNameSyntax>, behavior?}, DropNamedObjectsStatementSyntax, DropTypeObjectsStatementSyntax (TYPE|DOMAIN), DropObjectOnTableStatementSyntax (POLICY|RULE|TRIGGER)

**first**:

DROP followed by TABLE SEQUENCE VIEW MATERIALIZED INDEX FOREIGN COLLATION CONVERSION_P STATISTICS TEXT_P ACCESS EVENT EXTENSION PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER POLICY RULE TRIGGER TYPE_P DOMAIN_P

#### nonterminals [15]

**name**: object_type_any_name

**line**: 7153

**role**: keyword-category

**summary**:

Kinds addressed by any_name: TABLE, SEQUENCE, VIEW, MATERIALIZED VIEW, INDEX, FOREIGN TABLE, COLLATION, CONVERSION, STATISTICS, TEXT SEARCH PARSER/DICTIONARY/TEMPLATE/CONFIGURATION.

**proposedSyntax**: ObjectTypeSyntax {SyntaxList<SyntaxToken> Keywords (1-3 tokens), ObjectKind}

**first**: TABLE SEQUENCE VIEW MATERIALIZED INDEX FOREIGN(+TABLE) COLLATION CONVERSION_P STATISTICS TEXT_P(+SEARCH)

#### nonterminals [16]

**name**: object_type_name

**line**: 7175

**role**: keyword-category

**summary**:

The drop_type_name kinds plus DATABASE, ROLE, SUBSCRIPTION, TABLESPACE. Objects named by a single name in COMMENT, SECURITY LABEL and ALTER EXTENSION.

**proposedSyntax**: ObjectTypeSyntax

**first**:

ACCESS EVENT EXTENSION FOREIGN(+DATA) PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER DATABASE ROLE SUBSCRIPTION TABLESPACE

#### nonterminals [17]

**name**: drop_type_name

**line**: 7183

**role**: keyword-category

**summary**: ACCESS METHOD, EVENT TRIGGER, EXTENSION, FOREIGN DATA WRAPPER, [PROCEDURAL] LANGUAGE, PUBLICATION, SCHEMA, SERVER.

**proposedSyntax**: ObjectTypeSyntax

**first**: ACCESS EVENT EXTENSION FOREIGN PROCEDURAL LANGUAGE PUBLICATION SCHEMA SERVER

#### nonterminals [18]

**name**: object_type_name_on_any_name

**line**: 7195

**role**: keyword-category

**summary**: POLICY, RULE, TRIGGER: objects addressed as name ON table.

**proposedSyntax**: ObjectTypeSyntax (one keyword)

**first**: POLICY RULE TRIGGER

#### nonterminals [19]

**name**: any_name_list

**line**: 7201

**role**: list

**summary**: Comma list of any_name.

**proposedSyntax**: SeparatedSyntaxList<AnyNameSyntax>

**first**: ColId

#### nonterminals [20]

**name**: any_name

**line**: 7206

**role**: name

**summary**:

ColId followed by any number of '.' ColLabel parts. No length limit, no '*' and no subscripts. Used about 90 times across the grammar.

**proposedSyntax**: AnyNameSyntax {SyntaxToken Name (ColId); SyntaxList<NameSuffixSyntax> Suffixes}

**first**: ColId (IDENT | unreserved | col_name keyword)

#### nonterminals [21]

**name**: attrs

**line**: 7210

**role**: name

**summary**:

One or more '.' attr_name suffixes, where attr_name is ColLabel (IDENT or any keyword). Also used by GenericType and by func_type %TYPE.

**proposedSyntax**: inline SyntaxList<NameSuffixSyntax> (NameSuffixSyntax = '.' + ColLabel token) in AnyNameSyntax / GenericTypeNameSyntax

**first**: '.'

#### nonterminals [22]

**name**: type_name_list

**line**: 7216

**role**: list

**summary**: Comma list of full Typename, used by DROP TYPE and DROP DOMAIN.

**proposedSyntax**: SeparatedSyntaxList<TypeNameSyntax>

**first**:

FIRST(Typename): SETOF, type_function_name (IDENT|unreserved|type_func_name), BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR

#### nonterminals [23]

**name**: TruncateStmt

**line**: 7228

**role**: statement

**summary**:

TRUNCATE [TABLE] relation_expr_list [CONTINUE|RESTART IDENTITY] [CASCADE|RESTRICT]. The clauses must appear in this order.

**proposedSyntax**:

TruncateStatementSyntax {TRUNCATE, TABLE?, SeparatedSyntaxList<RelationExpressionSyntax>, IdentityActionKeyword?, IdentityKeyword?, behavior?}

**first**: TRUNCATE

#### nonterminals [24]

**name**: opt_restart_seqs

**line**: 7240

**role**: option

**summary**: CONTINUE IDENTITY | RESTART IDENTITY | empty.

**proposedSyntax**: inline in TruncateStatementSyntax (CONTINUE|RESTART token + IDENTITY token, both absent when empty)

**first**: CONTINUE_P | RESTART | empty

#### nonterminals [25]

**name**: CommentStmt

**line**: 7252

**role**: statement

**summary**:

COMMENT ON object IS text|NULL. 18 object forms, including CONSTRAINT [ON DOMAIN], TRANSFORM, OPERATOR CLASS/FAMILY, LARGE OBJECT and CAST.

**proposedSyntax**: CommentStatementSyntax {COMMENT, ON, ObjectReferenceSyntax Target, IS, SyntaxToken Text}

**first**: COMMENT ON

#### nonterminals [26]

**name**: comment_text

**line**: 7422

**role**: other

**summary**: String constant or NULL.

**proposedSyntax**: token (SCONST or NULL_P)

**first**: SCONST | NULL_P

#### nonterminals [27]

**name**: SecLabelStmt

**line**: 7437

**role**: statement

**summary**: SECURITY LABEL [FOR provider] ON object IS label|NULL. The object forms are a subset of COMMENT's.

**proposedSyntax**:

SecurityLabelStatementSyntax {SECURITY, LABEL, SecurityLabelProviderSyntax?, ON, ObjectReferenceSyntax, IS, SyntaxToken Label}

**first**: SECURITY LABEL

#### nonterminals [28]

**name**: opt_provider

**line**: 7550

**role**: option

**summary**: FOR NonReservedWord_or_Sconst | empty.

**proposedSyntax**: SecurityLabelProviderSyntax {FOR, provider token} (optional)

**first**: FOR | empty (the next token is ON)

#### nonterminals [29]

**name**: security_label

**line**: 7554

**role**: other

**summary**: String constant or NULL.

**proposedSyntax**: token (SCONST or NULL_P)

**first**: SCONST | NULL_P

#### nonterminals [30]

**name**: FetchStmt

**line**: 7565

**role**: statement

**summary**: FETCH fetch_args or MOVE fetch_args.

**proposedSyntax**: FetchStatementSyntax {FETCH|MOVE token, FetchDirectionSyntax?, FROM|IN token?, cursor name token}

**first**: FETCH (reserved) | MOVE (unreserved)

#### nonterminals [31]

**name**: fetch_args

**line**: 7581

**role**: clause

**summary**:

[direction] [FROM|IN] cursor_name. Directions: NEXT, PRIOR, FIRST, LAST, ABSOLUTE n, RELATIVE n, n, ALL, FORWARD [n|ALL], BACKWARD [n|ALL].

**proposedSyntax**: inline in FetchStatementSyntax; FetchDirectionSyntax {Keyword?, AllKeyword?, SignedIntegerSyntax? Count}

**first**:

ColId (including NEXT PRIOR FIRST_P LAST_P ABSOLUTE_P RELATIVE_P FORWARD BACKWARD) | ALL | FROM | IN_P | ICONST | '+' | '-'

#### nonterminals [32]

**name**: from_in

**line**: 7759

**role**: keyword-category

**summary**: FROM or IN.

**proposedSyntax**: token

**first**: FROM | IN_P

#### nonterminals [33]

**name**: opt_from_in

**line**: 7763

**role**: option

**summary**: Optional FROM or IN before the cursor name.

**proposedSyntax**: token (optional)

**first**: FROM | IN_P | empty

#### nonterminals [34]

**name**: GrantStmt

**line**: 7774

**role**: statement

**summary**:

GRANT privileges ON privilege_target TO grantee_list [WITH GRANT OPTION] [GRANTED BY RoleSpec]. Also allowed as a CREATE SCHEMA element.

**proposedSyntax**:

GrantStatementSyntax {GRANT, PrivilegesSyntax, ON, PrivilegeTargetSyntax, TO, SeparatedSyntaxList<GranteeSyntax>, WithGrantOptionSyntax?, GrantedBySyntax?}

**first**: GRANT (the prefix is shared with GrantRoleStmt)

#### nonterminals [35]

**name**: RevokeStmt

**line**: 7791

**role**: statement

**summary**: REVOKE [GRANT OPTION FOR] privileges ON privilege_target FROM grantee_list [GRANTED BY r] [CASCADE|RESTRICT].

**proposedSyntax**:

RevokeStatementSyntax {REVOKE, GrantOptionForSyntax?, PrivilegesSyntax, ON, PrivilegeTargetSyntax, FROM, SeparatedSyntaxList<GranteeSyntax>, GrantedBySyntax?, behavior?}

**first**: REVOKE (the prefix is shared with RevokeRoleStmt)

#### nonterminals [36]

**name**: privileges

**line**: 7836

**role**: clause

**summary**: ALL [PRIVILEGES] [(columnList)] or privilege_list.

**proposedSyntax**:

PrivilegesSyntax (closed): AllPrivilegesSyntax {ALL, PRIVILEGES?, ColumnListSyntax?}, PrivilegeListSyntax {SeparatedSyntaxList<PrivilegeSyntax>}

**first**: ALL | SELECT | REFERENCES | CREATE | ColId (including ALTER)

#### nonterminals [37]

**name**: privilege_list

**line**: 7860

**role**: list

**summary**: Comma list of privilege. Also serves as the granted-role list of GrantRoleStmt and RevokeRoleStmt.

**proposedSyntax**: SeparatedSyntaxList<PrivilegeSyntax>

**first**: SELECT | REFERENCES | CREATE | ColId

#### nonterminals [38]

**name**: privilege

**line**: 7864

**role**: clause

**summary**:

SELECT, REFERENCES, CREATE or ColId with optional (columns), or ALTER SYSTEM. The parser does not validate privilege names.

**proposedSyntax**: PrivilegeSyntax {SyntaxToken Name, SyntaxToken? SystemKeyword, ColumnListSyntax?}

**first**: SELECT REFERENCES CREATE (reserved) | ColId (ALTER followed by SYSTEM_P is ALTER SYSTEM)

#### nonterminals [39]

**name**: parameter_name_list

**line**: 7905

**role**: list

**summary**: Comma list of parameter_name for GRANT/REVOKE ... ON PARAMETER.

**proposedSyntax**: SeparatedSyntaxList<ParameterNameSyntax>

**first**: ColId

#### nonterminals [40]

**name**: parameter_name

**line**: 7916

**role**: name

**summary**: ColId ('.' ColId)*, folded into one dotted string. Parts after '.' are ColId, not ColLabel.

**proposedSyntax**: ParameterNameSyntax {SeparatedSyntaxList<SyntaxToken> Parts ('.' separators)}

**first**: ColId

#### nonterminals [41]

**name**: privilege_target

**line**: 7931

**role**: clause

**summary**:

GRANT/REVOKE object list: tables (bare or TABLE), SEQUENCE, FOREIGN DATA WRAPPER/SERVER, FUNCTION/PROCEDURE/ROUTINE, DATABASE, DOMAIN, LANGUAGE, LARGE OBJECT, PARAMETER, SCHEMA, TABLESPACE, TYPE, ALL x IN SCHEMA.

**proposedSyntax**:

PrivilegeTargetSyntax (closed): RelationPrivilegeTargetSyntax (TABLE?|SEQUENCE + qualified names), NamePrivilegeTargetSyntax, AnyNamePrivilegeTargetSyntax, RoutinePrivilegeTargetSyntax, LargeObjectPrivilegeTargetSyntax, ParameterPrivilegeTargetSyntax, AllInSchemaPrivilegeTargetSyntax

**first**:

TABLE FOREIGN ALL (reserved) | SEQUENCE FUNCTION PROCEDURE ROUTINE DATABASE DOMAIN_P LANGUAGE LARGE_P PARAMETER SCHEMA TABLESPACE TYPE_P (keyword or table name, decided by LA(2)) | any other ColId (a table)


### decisionPoints (23)

#### decisionPoints [1]

**nonterminal**: CreateOpFamilyStmt (+ CreateOpClassStmt 6779 vs DefineStmt 6481)

**line**: 6867

**problem**:

After CREATE OPERATOR, the unreserved word FAMILY or CLASS either starts the opfamily/opclass statement or is the schema ColId of any_operator, as in CREATE OPERATOR family.+ (...).

**procedure**:

If LA1 is FAMILY or CLASS and LA2 != '.', commit to CreateOpFamilyStmt/CreateOpClassStmt. Otherwise parse any_operator ((ColId '.')* all_Op) for DefineStmt. In the state after FAMILY, Bison reduces FAMILY to ColId only on '.' and default-reduces otherwise, so both parsers report any other bad LA2 at LA2.

**lookahead**: LL(2)

##### examples (3)

- CREATE OPERATOR FAMILY family USING btree
- CREATE OPERATOR family.+ (leftarg = int4, rightarg = int4)
- CREATE OPERATOR FAMILY f USING s.btree -> error at "."

#### decisionPoints [2]

**nonterminal**: AlterOpFamilyStmt

**line**: 6878

**problem**:

The prefix ALTER OPERATOR FAMILY any_name USING name is shared with RenameStmt (9631), AlterObjectSchemaStmt (10278) and AlterOwnerStmt (10623). FAMILY can also be an operator schema, as in ALTER OPERATOR family.+ (...).

**procedure**:

After ALTER OPERATOR, if FAMILY is followed by LA2 != '.', parse any_name, USING and exactly one ColId. Then branch on the next token: ADD_P -> opclass_item_list; DROP -> opclass_drop_list; RENAME/OWNER/SET -> the other statements; anything else -> syntax error at that token. If FAMILY is followed by '.', parse the operator_with_argtypes statements instead.

**lookahead**: LL(2), then LL(1) after the prefix

##### examples (3)

- ALTER OPERATOR FAMILY f USING btree ADD OPERATOR 1 < (int4, int4), FUNCTION 1 (int4, int4) btint4cmp(int4, int4)
- ALTER OPERATOR FAMILY f USING btree DROP STORAGE int4 -> error at "STORAGE"
- ALTER OPERATOR family.+ (int4, int4) OWNER TO u

#### decisionPoints [3]

**nonterminal**: DropOpClassStmt / DropOpFamilyStmt vs RemoveOperStmt (9209)

**line**: 6928

**problem**: After DROP OPERATOR, the unreserved words CLASS, FAMILY and IF can each start an operator name (class.+, if.+).

**procedure**:

If LA1 is CLASS or FAMILY and LA2 != '.', parse DropOpClassStmt/DropOpFamilyStmt: the IF EXISTS rule, any_name, USING, one ColId, then optional CASCADE|RESTRICT. If LA1 == IF_P and LA2 == EXISTS, parse RemoveOperStmt with IF EXISTS. Otherwise parse RemoveOperStmt operator_with_argtypes_list.

**lookahead**: LL(2)

##### examples (3)

- DROP OPERATOR class.+ (int4, int4)
- DROP OPERATOR CLASS if USING btree
- DROP OPERATOR FAMILY f -> error at end of input

#### decisionPoints [4]

**nonterminal**: CommentStmt (OPERATOR forms 7316/7384/7393)

**line**: 7384

**problem**:

COMMENT ON OPERATOR CLASS|FAMILY any_name USING name competes with COMMENT ON OPERATOR operator_with_argtypes, whose any_operator may start with the ColId class or family.

**procedure**:

If LA1 is CLASS or FAMILY and LA2 != '.', parse the opclass/opfamily form. Otherwise parse operator_with_argtypes: any_operator followed by the mandatory oper_argtypes.

**lookahead**: LL(2)

##### examples (3)

- COMMENT ON OPERATOR class.+ (int, int) IS 'x'
- COMMENT ON OPERATOR FAMILY f USING btree IS NULL
- COMMENT ON OPERATOR + IS 'x' -> error at "IS"

#### decisionPoints [5]

**nonterminal**: opclass_item (OPERATOR forms)

**line**: 6801

**problem**:

OPERATOR Iconst any_operator opclass_purpose and OPERATOR Iconst operator_with_argtypes opclass_purpose share everything up to the end of any_operator.

**procedure**:

Consume OPERATOR, then require ICONST; a sign or an FCONST is an error at that token. Parse any_operator: while LA1 is a ColId, consume it and require '.'; then require all_Op (Op | + - * / % ^ < > = | LESS_EQUALS GREATER_EQUALS NOT_EQUALS). EQUALS_GREATER and the OPERATOR(...) form are errors. If LA1 == '(', parse oper_argtypes: '(' NONE ',' Typename ')' | '(' Typename ',' (Typename|NONE) ')' | '(' Typename ')'. The single-type form raises 'missing argument' as soon as ')' is consumed. Then parse opclass_purpose.

**lookahead**: LL(1); LL(2) inside any_operator

##### examples (3)

- CREATE OPERATOR CLASS c FOR TYPE int4 USING btree AS OPERATOR 1 pg_catalog.=
- ... AS OPERATOR 2 <= (int4, int4) FOR SEARCH
- ... AS OPERATOR 1 = (int4) -> 42601 missing argument at ')'

#### decisionPoints [6]

**nonterminal**: opclass_item (FUNCTION forms)

**line**: 6824

**problem**: FUNCTION Iconst function_with_argtypes competes with FUNCTION Iconst '(' type_list ')' function_with_argtypes.

**procedure**:

After FUNCTION ICONST: if LA1 == '(', parse '(' type_list ')' and then function_with_argtypes; otherwise parse function_with_argtypes, which never starts with '('. function_with_argtypes (8579) decides by token category and LA2. IDENT or unreserved followed by '(' -> func_name func_args; followed by '.' or '[' -> ColId indirection [func_args]; otherwise a bare name. A type_func_name keyword followed by '(' -> func_name func_args, otherwise a bare name. A col_name keyword can only be a bare name or ColId indirection, so coalesce( is an error at '('. FUNCTION items take no opclass_purpose.

**lookahead**: LL(2)

##### examples (3)

- ... AS FUNCTION 2 (int4, int4) f2(internal)
- ... AS FUNCTION 2 coalesce -> accept
- ... AS FUNCTION 1 FOR SEARCH -> error at "FOR"

#### decisionPoints [7]

**nonterminal**: opclass_purpose / opt_opfamily

**line**: 6857

**problem**:

Two optional clauses. FOR (reserved) may follow an operator. FAMILY (unreserved) may follow USING name, and the access method may itself be named family.

**procedure**:

opclass_purpose: if LA1 == FOR, consume it; SEARCH ends the clause, ORDER requires BY any_name, and anything else is an error at that token. Otherwise the clause is empty. opt_opfamily: after USING, consume exactly one ColId as the access method, even if it is FAMILY. Then FAMILY introduces any_name, and AS is required after that.

**lookahead**: LL(1)

##### examples (2)

- CREATE OPERATOR CLASS c FOR TYPE int4 USING family FAMILY family AS OPERATOR 1 <-> FOR ORDER BY float_ops
- ... AS OPERATOR 1 = FOR ORDER x -> error at "x"

#### decisionPoints [8]

**nonterminal**: DropStmt / DropOpClassStmt / DropOpFamilyStmt (IF EXISTS: 7018 7040 7073 7095 7117 7139 6940 6965)

**line**: 7018

**problem**: IF_P is unreserved, so it can be the first ColId or type name of the following list instead of the start of IF EXISTS.

**procedure**:

Treat IF as IF EXISTS exactly when LA1 == IF_P and LA2 == EXISTS; otherwise IF is a name. EXISTS (a col_name keyword) can never follow a first name in these rules, so the test is exact. After IF EXISTS the name list is mandatory, so a missing name errors at the next token, often end of input.

**lookahead**: LL(2)

##### examples (3)

- DROP TABLE if, exists -> accept
- DROP TABLE if exists -> error at end of input
- DROP RULE IF EXISTS ON t -> error at "ON"

#### decisionPoints [9]

**nonterminal**: DropStmt (DROP dispatch)

**line**: 7018

**problem**:

DROP starts DropStmt, DropOpClassStmt, DropOpFamilyStmt, DropOwnedStmt and 10 statements from other chunks; several object kinds span more than one keyword.

**procedure**:

Branch on LA1; every test is a keyword test. TABLE, SEQUENCE, VIEW, COLLATION, CONVERSION_P, STATISTICS, MATERIALIZED VIEW, FOREIGN TABLE and TEXT SEARCH {PARSER|DICTIONARY|TEMPLATE|CONFIGURATION} -> any_name kind. INDEX -> check LA2 for CONCURRENTLY, which is a type_func_name keyword and never a name. ACCESS METHOD, EVENT TRIGGER, EXTENSION, FOREIGN DATA WRAPPER, [PROCEDURAL] LANGUAGE, PUBLICATION, SCHEMA, SERVER -> name kind. POLICY, RULE, TRIGGER -> name ON any_name. TYPE_P, DOMAIN_P -> type_name_list. OWNED -> DropOwnedStmt. OPERATOR -> the RemoveOperStmt rule. FUNCTION, PROCEDURE, ROUTINE, AGGREGATE, CAST, TRANSFORM, ROLE, USER, GROUP, DATABASE, TABLESPACE, SUBSCRIPTION -> other chunks. A wrong follow-up keyword is an error at that token.

**lookahead**: LL(1) to LL(3), keyword tests only

##### examples (3)

- DROP FOREIGN DATA WRAPPER w
- DROP INDEX IF EXISTS CONCURRENTLY i -> error at "CONCURRENTLY"
- DROP DATABASE d CASCADE -> error at "CASCADE"

#### decisionPoints [10]

**nonterminal**: DropStmt (name list shape)

**line**: 7029

**problem**: The object kind decides which name production follows; misuse is an error at the first illegal token.

**procedure**:

any_name kinds -> any_name_list: ColId ('.' ColLabel)*, unlimited parts. drop_type_name kinds -> name_list: one ColId per element, so a '.' is a syntax error. POLICY/RULE/TRIGGER -> exactly one name, ON, any_name; no list. TYPE/DOMAIN -> type_name_list of full Typename, with arrays, SETOF and modifiers allowed.

**lookahead**: LL(1)

##### examples (3)

- DROP TABLE s.select, a.b.c.d.e CASCADE -> accept
- DROP SCHEMA a.b -> error at "."
- DROP TRIGGER t1, t2 ON tab -> error at ","

#### decisionPoints [11]

**nonterminal**: DropStmt / DropOwnedStmt / TruncateStmt list tails (opt_drop_behavior 1153, opt_restart_seqs 7240)

**line**: 7240

**problem**: The words that end these lists (CASCADE, RESTRICT, CONTINUE, RESTART) are unreserved and can also be names.

**procedure**:

Always parse the first element as a name. After a complete element only ',' continues the list, because no name is followed directly by another word. A following CASCADE, RESTRICT, CONTINUE or RESTART is therefore the clause. In TRUNCATE the identity clause must come before the behavior clause.

**lookahead**: LL(1)

##### examples (3)

- DROP OWNED BY cascade cascade
- TRUNCATE continue continue identity cascade
- TRUNCATE t CASCADE RESTART IDENTITY -> error at "RESTART"

#### decisionPoints [12]

**nonterminal**: TruncateStmt (relation_expr 14192)

**line**: 7228

**problem**: relation_expr has four forms: qualified_name, qualified_name '*', ONLY qualified_name, and ONLY '(' qualified_name ')'.

**procedure**:

TABLE (reserved) is optional. For each element: after ONLY, if LA1 == '(' parse '(' qualified_name ')', otherwise parse qualified_name; the ONLY forms take no '*'. Without ONLY, parse qualified_name followed by an optional '*'. Validate qualified_name as described in the qualified_name entry.

**lookahead**: LL(1)

##### examples (3)

- TRUNCATE ONLY (t), u *, ONLY v
- TRUNCATE ONLY t * -> error at "*"
- TRUNCATE restart identity -> error at "identity"

#### decisionPoints [13]

**nonterminal**: qualified_name (17607) as used by privilege_target and relation_expr

**line**: 7931

**problem**:

Bison accepts ColId indirection, including '.*' and subscripts, and rejects bad forms in makeRangeVarFromQualifiedName after it has already read the following token.

**procedure**:

Parse ColId, then zero or more indirection_el: '.' ColLabel | '.' '*' | '[' a_expr ']' | '[' [a_expr] ':' [a_expr] ']'. Then peek the next token. If any element is '*' or a subscript, report 42601 'syntax error at or near <next>' (or 'at end of input') at that next token. Otherwise, if there are more than 3 names, report 42601 'improper qualified name (too many dotted names): a.b.c.d' at the first name.

**lookahead**: LL(1) plus a post-check at LA1

##### examples (3)

- GRANT SELECT ON a[1] TO u -> syntax error at "TO"
- TRUNCATE a.* -> syntax error at end of input
- TRUNCATE a.b.c.d -> improper qualified name at 'a'

#### decisionPoints [14]

**nonterminal**: CommentStmt (CONSTRAINT name ON [DOMAIN] any_name)

**line**: 7334

**problem**: DOMAIN_P is unreserved, so after ON it is either the DOMAIN keyword or the first ColId of the table's any_name.

**procedure**:

If LA1 == DOMAIN_P: when LA2 is IS or '.', DOMAIN is the table name; when LA2 is a ColId token, DOMAIN is the keyword and any_name follows; any other LA2 is a syntax error at LA2, which both readings agree on.

**lookahead**: LL(2)

##### examples (3)

- COMMENT ON CONSTRAINT c ON DOMAIN d IS 'x'
- COMMENT ON CONSTRAINT c ON domain IS 'x' -> accept (table named domain)
- COMMENT ON CONSTRAINT c ON domain.t IS 'x'

#### decisionPoints [15]

**nonterminal**: CommentStmt / SecLabelStmt object dispatch

**line**: 7252

**problem**: There are many object forms, some spanning several keywords, and SECURITY LABEL supports only a subset.

**procedure**:

After ON (for SECURITY LABEL, after the optional FOR NonReservedWord_or_Sconst and then ON), branch on keywords. object_type_any_name or COLUMN -> any_name. object_type_name -> one ColId. TYPE/DOMAIN -> Typename. AGGREGATE -> func_name aggr_args, with '(' mandatory. FUNCTION/PROCEDURE/ROUTINE -> function_with_argtypes. LARGE OBJECT -> NumericOnly. COMMENT only: the OPERATOR forms, CONSTRAINT, POLICY/RULE/TRIGGER name ON any_name, TRANSFORM FOR Typename LANGUAGE name, and CAST '(' Typename AS Typename ')'. Then IS, then SCONST or NULL_P.

**lookahead**: LL(1) to LL(3)

##### examples (3)

- SECURITY LABEL ON TRIGGER t ON tab IS 'x' -> error at "TRIGGER"
- COMMENT ON AGGREGATE agg IS 'x' -> error at "IS"
- COMMENT ON TABLE s. IS 'x' -> error at "'x'" (IS is consumed as attr_name)

#### decisionPoints [16]

**nonterminal**: fetch_args

**line**: 7581

**problem**:

NEXT, PRIOR, FIRST_P, LAST_P, ABSOLUTE_P, RELATIVE_P, FORWARD and BACKWARD are unreserved, so each can itself be the cursor name.

**procedure**:

Let END mean LA2 is ';' or EOF; FetchStmt only appears at top level. NEXT/PRIOR/FIRST_P/LAST_P: END -> the word is the cursor name; otherwise it is a direction, followed by optional FROM|IN and cursor_name. ABSOLUTE_P/RELATIVE_P: if LA2 is ICONST, '+' or '-', it is a direction followed by SignedIconst; otherwise it is the cursor name, so any LA2 other than END is an error at LA2. FORWARD/BACKWARD: END -> cursor name; otherwise a direction, then an optional count (ICONST, '+', '-') or ALL, then opt_from_in and cursor_name. ALL, FROM, IN_P, ICONST, '+' and '-' lead their own forms. Any other ColId is the cursor name.

**lookahead**: LL(2)

##### examples (3)

- FETCH next -> cursor named next
- FETCH NEXT 5 -> error at "5"
- FETCH ABSOLUTE FROM c -> error at "FROM"

#### decisionPoints [17]

**nonterminal**: privileges / privilege

**line**: 7836

**problem**:

ALL forms compete with privilege_list, and ALTER is unreserved: ALTER SYSTEM is a privilege, but alter alone is a privilege named alter.

**procedure**:

If LA1 == ALL, parse ALL [PRIVILEGES] ['(' columnList ')'] and stop; a following ',' is an error. Otherwise parse privilege_list. Each privilege is ALTER SYSTEM when ALTER is followed by SYSTEM_P (no column list allowed); otherwise it is SELECT, REFERENCES, CREATE or a ColId, followed by an optional non-empty '(' columnList ')'.

**lookahead**: LL(2)

##### examples (3)

- GRANT ALL PRIVILEGES (a, b) ON t TO u
- GRANT ALL, SELECT ON t TO u -> error at ","
- GRANT SELECT (a), UPDATE (b, c), alter ON t TO u -> accept

#### decisionPoints [18]

**nonterminal**: GrantStmt vs GrantRoleStmt (8145)

**line**: 7774

**problem**: GRANT privilege_list is a common prefix; Bison only decides at ON versus TO.

**procedure**:

Parse privileges first; the PrivilegeSyntax nodes can be built before committing. If LA1 == ON, it is GrantStmt. If LA1 == TO, privileges is a list, and the statement is top-level, it is GrantRoleStmt (role_list, no GROUP). Otherwise report a syntax error at LA1. CREATE SCHEMA elements (schema_stmt 1637) and ALTER DEFAULT PRIVILEGES (DefACLAction 8263) only have the ON form, so TO is an error there.

**lookahead**: LL(1) after the shared prefix

##### examples (3)

- GRANT r TO u -> GrantRoleStmt
- CREATE SCHEMA s GRANT r TO u -> error at "TO"
- GRANT ALL TO u -> error at "TO"

#### decisionPoints [19]

**nonterminal**: RevokeStmt vs RevokeRoleStmt (8170)

**line**: 7791

**problem**:

Three forms share the REVOKE prefix: REVOKE GRANT OPTION FOR (GRANT is reserved), REVOKE ColId OPTION FOR (a role option), and the plain privilege_list form.

**procedure**:

After REVOKE: GRANT -> OPTION FOR privileges ON ..., which exists only in RevokeStmt, so FROM in place of ON is an error. A ColId followed by OPTION -> the RevokeRoleStmt option form. Otherwise parse privileges; then ON -> RevokeStmt (grantees may use GROUP), or FROM (list form only) -> RevokeRoleStmt (role_list, where GROUP is an error).

**lookahead**: LL(2)

##### examples (3)

- REVOKE GRANT OPTION FOR r FROM u -> error at "FROM"
- REVOKE alter OPTION FOR r FROM u -> accept
- REVOKE r FROM GROUP u -> error at "GROUP"

#### decisionPoints [20]

**nonterminal**: privilege_target

**line**: 7931

**problem**:

The unreserved kind words SEQUENCE FUNCTION PROCEDURE ROUTINE DATABASE DOMAIN_P LANGUAGE LARGE_P PARAMETER SCHEMA TABLESPACE TYPE_P can also be the first ColId of the bare qualified_name_list (tables).

**procedure**:

For these words in LA1, use the keyword form exactly when LA2 can start its list: a ColId, plus type_func_name keywords for FUNCTION/PROCEDURE/ROUTINE, and only OBJECT_P for LARGE_P. Otherwise LA1 is a table name. Bison reduces it on '.', '[', ',', TO, FROM and by default, so any other LA2 is an error at LA2. TABLE, FOREIGN (DATA WRAPPER | SERVER) and ALL (TABLES|SEQUENCES|FUNCTIONS|PROCEDURES|ROUTINES IN SCHEMA) start with reserved words. Any other ColId starts a table list.

**lookahead**: LL(2)

##### examples (3)

- GRANT SELECT ON sequence TO u -> table named sequence
- GRANT SELECT ON large object TO u -> error at "TO"
- GRANT EXECUTE ON function TO u -> table named function

#### decisionPoints [21]

**nonterminal**: parameter_name

**line**: 7916

**problem**: A left-recursive dotted name whose parts are ColId, not ColLabel.

**procedure**:

Parse a ColId, then while LA1 == '.', consume it and require another ColId. Unlike any_name, a reserved or type_func_name keyword after '.' is a syntax error at that keyword.

**lookahead**: LL(1)

##### examples (2)

- GRANT SET ON PARAMETER plpgsql.extra_warnings, work_mem TO u
- GRANT SET ON PARAMETER a.select TO u -> error at "select"

#### decisionPoints [22]

**nonterminal**: any_name / attrs

**line**: 7206

**problem**: Where the dotted name ends.

**procedure**:

Parse a ColId, then greedily, while LA1 == '.', consume '.' and require a ColLabel (any keyword, including reserved words and IS). This is exact: no rule lets '.' follow any_name, and no precedence resolution involves rules 980-983.

**lookahead**: LL(1)

##### examples (3)

- DROP TABLE s.select
- COMMENT ON TABLE s.is IS NULL
- DROP TABLE select.a -> error at "select"

#### decisionPoints [23]

**nonterminal**: GrantStmt / RevokeStmt tails (grantee_list 8123, opt_grant_grant_option 8134, opt_granted_by 8218)

**line**: 7774

**problem**: grantee_list is followed by optional WITH GRANT OPTION, GRANTED BY and CASCADE|RESTRICT, and GRANTED is unreserved.

**procedure**:

Parse grantee as [GROUP] RoleSpec. After each grantee: ',' continues the list. WITH starts WITH GRANT OPTION (GRANT only); the token filter leaves it as WITH because the next token is GRANT. GRANTED starts GRANTED BY RoleSpec. REVOKE then allows optional CASCADE|RESTRICT. Inside CREATE SCHEMA, the next element (CREATE or GRANT) may follow.

**lookahead**: LL(1)

##### examples (2)

- GRANT SELECT ON t TO granted GRANTED BY granted
- GRANT SELECT ON t TO GROUP u, PUBLIC WITH GRANT OPTION GRANTED BY CURRENT_USER


### precedenceUses (0)


### actionChecks (9)

#### actionChecks [1]

**line**: 9237

**nonterminal**: oper_argtypes (cross-ref; reached via opclass_item 6814 and CommentStmt 7316)

**message**: missing argument

**sqlstate**: 42601

**position**:

@3, the ')' token. Raised on the reduction right after ')' is shifted; no lookahead is read, so it wins over any later error.

**condition**: The operator argument list has exactly one Typename: '(' Typename ')'

**hint**: Use NONE to denote the missing argument of a unary operator.

#### actionChecks [2]

**line**: 17815

**nonterminal**:

RoleSpec (cross-ref; role_list in DropOwnedStmt/ReassignOwnedStmt, the TO RoleSpec of ReassignOwnedStmt, grantee, GRANTED BY)

**message**: role name "none" is reserved

**sqlstate**: 42939

**position**: @1, the role token. Raised through consistent states before the next token is read.

**condition**:

A NonReservedWord whose value is none: the col_name keyword NONE in any case, or the quoted identifier "none". public is not an error.

#### actionChecks [3]

**line**: 19211

**nonterminal**:

qualified_name -> makeRangeVarFromQualifiedName -> check_qualified_name (cross-ref 17614; table lists in privilege_target, relation_expr in TruncateStmt)

**message**: syntax error at or near "<lookahead token>" | syntax error at end of input (parser_yyerror)

**sqlstate**: 42601

**position**: The lookahead token after the qualified name. Bison must read it to reduce.

**condition**: The indirection contains '.*' or a subscript [..] / [a:b]

#### actionChecks [4]

**line**: 19699

**nonterminal**: qualified_name -> makeRangeVarFromQualifiedName (cross-ref 17614)

**message**: improper qualified name (too many dotted names): %s

**sqlstate**: 42601

**position**: @1 of qualified_name, the first ColId

**condition**: More than 3 dotted parts and no '*' or subscript. %s is the parts joined by '.' without quoting, for example a.b.c.d.

#### actionChecks [5]

**line**: 19228

**nonterminal**:

check_func_name via function_with_argtypes 8614 / func_name 17643 (cross-ref; opclass_item FUNCTION, COMMENT/SECURITY LABEL ON FUNCTION/PROCEDURE/ROUTINE/AGGREGATE, privilege_target FUNCTION/PROCEDURE/ROUTINE)

**message**: syntax error at or near "<lookahead token>" (parser_yyerror)

**sqlstate**: 42601

**position**: The lookahead after the dotted name: '(' when it reduced as func_name, otherwise IS, TO, FROM, ',' or end of input.

**condition**: ColId indirection containing '.*' or a subscript

#### actionChecks [6]

**line**: 8773

**nonterminal**: aggr_arg (cross-ref; aggregate_with_argtypes in COMMENT ON AGGREGATE 7298 and SECURITY LABEL ON AGGREGATE 7493)

**message**: aggregates cannot have output arguments

**sqlstate**: 0A000

**position**: @1 of the argument, its OUT, INOUT or IN keyword

**condition**:

Argument mode OUT, INOUT or IN OUT. Fires as soon as the argument's type is complete, through default reductions, before the following token is checked.

#### actionChecks [7]

**line**: 19310

**nonterminal**: makeOrderedSetArgs via aggr_args 8825 (cross-ref; COMMENT/SECURITY LABEL ON AGGREGATE)

**message**:

an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type

**sqlstate**: 0A000

**position**: The location of the first ORDER BY argument (FunctionParameter.location = @1 of that func_arg)

**condition**:

For '(' direct ORDER BY ordered ')': the last direct argument is VARIADIC and the ordered list is not exactly one VARIADIC argument of the same type. Fires right after ')'.

#### actionChecks [8]

**line**: 14909

**nonterminal**: opt_float via Typename (cross-ref; STORAGE, type_list, TYPE/DOMAIN/CAST/TRANSFORM targets, DROP TYPE/DOMAIN)

**message**: precision for type float must be at least 1 bit

**sqlstate**: 22023

**position**: @2, the Iconst inside FLOAT(...)

**condition**: FLOAT(p) with p < 1

#### actionChecks [9]

**line**: 14918

**nonterminal**: opt_float via Typename (cross-ref)

**message**: precision for type float must be less than 54 bits

**sqlstate**: 22023

**position**: @2, the Iconst

**condition**: FLOAT(p) with p > 53


### notices (0)


### crossRefs (60)

- CreateOpClassStmt (6779): parent of opclass_item_list, opt_default, opt_opfamily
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

### tests (30)

#### tests [1]

**sql**: FETCH next

**expect**: accept

**reason**: NEXT followed by end of input reduces to the cursor name "next"

#### tests [2]

**sql**: FETCH NEXT 5

**expect**: reject

**reason**: NEXT is a direction here, so a cursor_name is expected: 42601 syntax error at or near "5", position 12

#### tests [3]

**sql**: FETCH -2147483648 FROM c

**expect**: reject

**reason**:

2147483648 does not fit int32 and lexes as FCONST; SignedIconst needs ICONST: syntax error at or near "2147483648", position 8

#### tests [4]

**sql**: DROP TABLE if exists

**expect**: reject

**reason**: IF followed by EXISTS is IF EXISTS, so the list is missing: syntax error at end of input, position 21

#### tests [5]

**sql**: DROP TABLE s.select, a.b.c.d.e CASCADE

**expect**: accept

**reason**: any_name allows a ColLabel after '.' and has no part limit in raw_parser

#### tests [6]

**sql**: DROP SCHEMA a.b

**expect**: reject

**reason**: drop_type_name kinds take name_list (a single ColId each): syntax error at or near ".", position 14

#### tests [7]

**sql**: DROP INDEX IF EXISTS CONCURRENTLY i

**expect**: reject

**reason**: CONCURRENTLY must come before IF EXISTS and is not a ColId: syntax error at or near "CONCURRENTLY", position 22

#### tests [8]

**sql**: DROP OPERATOR CLASS IF EXISTS USING btree

**expect**: reject

**reason**: IF EXISTS is taken, then any_name is missing: syntax error at or near "USING", position 31

#### tests [9]

**sql**: DROP OWNED BY none

**expect**: reject

**reason**: RoleSpec action: 42939 role name "none" is reserved, position 15

#### tests [10]

**sql**: TRUNCATE restart identity

**expect**: reject

**reason**:

The first element is always a relation ("restart"); IDENTITY cannot follow it: syntax error at or near "identity", position 18

#### tests [11]

**sql**: TRUNCATE a.*

**expect**: reject

**reason**: check_qualified_name calls parser_yyerror at the lookahead: 42601 syntax error at end of input, position 13

#### tests [12]

**sql**: TRUNCATE a.b.c.d

**expect**: reject

**reason**: makeRangeVarFromQualifiedName: 42601 improper qualified name (too many dotted names): a.b.c.d, position 10

#### tests [13]

**sql**: COMMENT ON TABLE s. IS 'x'

**expect**: reject

**reason**: IS is consumed as the attr_name (ColLabel) after '.', so IS is expected next: syntax error at or near "'x'", position 24

#### tests [14]

**sql**: COMMENT ON CONSTRAINT c ON domain IS 'x'

**expect**: accept

**reason**: DOMAIN followed by IS is the ColId start of the table any_name (a table named domain)

#### tests [15]

**sql**: COMMENT ON OPERATOR + (int) IS 'x'

**expect**: reject

**reason**:

oper_argtypes: 42601 missing argument, HINT Use NONE to denote the missing argument of a unary operator., position 27 (the ')')

#### tests [16]

**sql**: COMMENT ON FUNCTION int(integer) IS 'x'

**expect**: reject

**reason**:

INT is a col_name keyword, which is ColId but not type_function_name, so it cannot take func_args: syntax error at or near "(", position 24

#### tests [17]

**sql**: COMMENT ON FUNCTION a.* IS 'x'

**expect**: reject

**reason**: check_func_name calls parser_yyerror at the lookahead: syntax error at or near "IS", position 25

#### tests [18]

**sql**: COMMENT ON AGGREGATE agg(OUT int garbage) IS 'x'

**expect**: reject

**reason**:

The aggr_arg action fires through default reductions before the syntax error: 0A000 aggregates cannot have output arguments, position 26

#### tests [19]

**sql**: COMMENT ON AGGREGATE agg(VARIADIC int ORDER BY int) IS 'x'

**expect**: reject

**reason**:

makeOrderedSetArgs: 0A000 an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type, position 48

#### tests [20]

**sql**: SECURITY LABEL ON TRIGGER t ON tab IS 'x'

**expect**: reject

**reason**: SECURITY LABEL has no object_type_name_on_any_name form: syntax error at or near "TRIGGER", position 19

#### tests [21]

**sql**:

CREATE OPERATOR CLASS c DEFAULT FOR TYPE int4 USING btree FAMILY f AS OPERATOR 1 <, OPERATOR 2 <= (int4, int4) FOR SEARCH, FUNCTION 1 btint4cmp(int4, int4), FUNCTION 2 (int4, int4) f2(internal), STORAGE int4

**expect**: accept

**reason**: Exercises every opclass_item form, opt_default, opt_opfamily and opclass_purpose

#### tests [22]

**sql**: CREATE OPERATOR FAMILY family USING btree

**expect**: accept

**reason**: FAMILY not followed by '.' means CreateOpFamilyStmt; the second family is the any_name

#### tests [23]

**sql**: ALTER OPERATOR FAMILY f USING btree DROP OPERATOR 1 (int4)

**expect**: accept

**reason**: opclass_drop uses type_list, so a single type raises no missing-argument check

#### tests [24]

**sql**: GRANT SELECT ON sequence TO u

**expect**: accept

**reason**: SEQUENCE followed by TO reduces to a ColId, giving a table named sequence (raw parse only)

#### tests [25]

**sql**: GRANT SELECT ON large object TO u

**expect**: reject

**reason**:

LARGE followed by OBJECT is the large-object form, which needs NumericOnly_list: syntax error at or near "TO", position 30

#### tests [26]

**sql**: GRANT SET ON PARAMETER a.select TO u

**expect**: reject

**reason**: parameter_name parts after '.' are ColId: syntax error at or near "select", position 26

#### tests [27]

**sql**: GRANT SELECT ON a[1] TO u

**expect**: reject

**reason**:

A subscript in qualified_name makes check_qualified_name call parser_yyerror at the lookahead: syntax error at or near "TO", position 22

#### tests [28]

**sql**: REVOKE GRANT OPTION FOR r FROM u

**expect**: reject

**reason**: GRANT OPTION FOR exists only in RevokeStmt, which requires ON: syntax error at or near "FROM", position 27

#### tests [29]

**sql**: REVOKE alter OPTION FOR r FROM u

**expect**: accept

**reason**: ColId followed by OPTION is the RevokeRoleStmt option form; the option name is not checked by the parser

#### tests [30]

**sql**: CREATE SCHEMA s GRANT r TO u

**expect**: reject

**reason**: schema_stmt allows only GrantStmt, not GrantRoleStmt: syntax error at or near "TO", position 25


### notes (14)

- No action in lines 6795-8122 contains an ereport, a parser_yyerror call or an error-raising helper; the actions only build nodes. Every action-level first diagnostic reachable from this chunk comes from cross-referenced rules, which actionChecks lists with their own line numbers. makeTypeNameFromNameList (7344) cannot fail.
- This chunk has no %prec and no precedence-resolved conflict. bison 3.8.2 --report=solved on REL_19 gram.y reports no resolution involving rules 910-1085 (this chunk). The one resolution that touches an unreserved word used here (unreserved_keyword: OPERATOR vs '(', resolved as shift) belongs to the qual_Op/qual_all_Op expression states.
- Timing of action errors versus syntax errors: Bison never shifts an erroneous token, but it performs default reductions, and their actions run first. RoleSpec "none", the '(' Typename ')' form of oper_argtypes, and makeOrderedSetArgs fire without reading the next token. aggr_arg fires once the argument type is complete, even if the next token is invalid. check_qualified_name and check_func_name fire after the next token is read and report it, even when that token is valid (TO, IS, '(' or end of input). The RD parser should run these checks at exactly these points.
- Lexer errors must be raised lazily, in the order tokens are consumed. For example, a RoleSpec "none" error comes before an unterminated literal later in the text.
- Integer literals: Iconst and SignedIconst accept ICONST only. A literal above 2^31-1 lexes as FCONST, so it is a syntax error in FETCH counts and opclass strategy or support numbers. NumericOnly (LARGE OBJECT) does accept FCONST and signed FCONST. 0x/0o/0b literals and '_' digit separators are ICONST. The sign is a separate token, so '- 5' is valid.
- Operators in any_operator: '!=' lexes as NOT_EQUALS (stored as <>), so the CST must keep the original text. EQUALS_GREATER (=>), COLON_EQUALS and TYPECAST are never operator names. The OPERATOR(schema.op) syntax is not allowed here; OPERATOR is taken as a ColId and the error is at '('.
- Name shapes differ and must not be unified. any_name: ColId ('.' ColLabel)*, unlimited parts. name: a single ColId. qualified_name: ColId indirection, validated, at most 3 parts. parameter_name: ColId ('.' ColId)*. function_with_argtypes/func_name: a col_name keyword cannot take '(' directly.
- Lookahead filter: WITH in WITH GRANT OPTION stays WITH, because only TIME and ORDINALITY trigger WITH_LA. Inside Typename, WITH/WITHOUT TIME ZONE become WITH_LA/WITHOUT_LA. U&'...' [UESCAPE '..'] becomes SCONST and is valid for comment_text, security_label and the provider. U&"..." becomes IDENT.
- Statement contexts: FetchStmt, TruncateStmt, CommentStmt, SecLabelStmt, DropStmt and the other statements here are top-level only, so they are followed by ';' or EOF. GrantStmt is also a CREATE SCHEMA element and may be followed by CREATE or GRANT. privileges is reused by ALTER DEFAULT PRIVILEGES. In both of those contexts, TO after privileges is an error.
- COMMENT, SECURITY, TRUNCATE, MOVE, REASSIGN, REVOKE and DROP are unreserved. First-token dispatch is still safe because no statement starts with a ColId. FETCH and GRANT are reserved.
- raw_parser accepts many forms that fail later, and the RD parser must not reject them: STORAGE in ALTER OPERATOR FAMILY ADD, single-type opclass_drop, an unqualified COMMENT ON COLUMN c, arbitrary privilege names (GRANT foo ON t), column lists on role grants (GRANT r(a) TO u), REVOKE foo OPTION FOR, DROP TABLE a.b.c.d.e, DROP TYPE SETOF int, LARGE OBJECT -1.5, and cursor or table names such as next and sequence.
- Plan the CST so that ObjectTypeSyntax and ObjectReferenceSyntax are shared by COMMENT, SECURITY LABEL and ALTER EXTENSION ADD/DROP. Enforce the allowed kinds for each statement in the parser, not through node types. Build PrivilegeSyntax nodes before deciding between GrantStmt and GrantRoleStmt, and between RevokeStmt and RevokeRoleStmt.
- Positions are 1-based character offsets; end of input is length + 1. Messages are 'syntax error at or near "<token text>"', where the text of a string token includes its quotes and prefix (e.g. 'b', B'101'), or 'syntax error at end of input'.
- How the test expectations were checked: an LALR simulation of the bison 3.8.2 automaton built from REL_19 gram.y, with hand-written hooks for the cross-referenced action checks. They were not run against a live server. The makeOrderedSetArgs outcome was derived by hand from its source. Since libreadline-dev and pkg-config are now available, a REL_19 build could confirm these tests; I did not build one because this task is read-only.
