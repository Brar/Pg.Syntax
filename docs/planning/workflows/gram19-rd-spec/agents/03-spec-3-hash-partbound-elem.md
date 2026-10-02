# gram19-rd-spec / spec 3: hash_partbound_elem…

> Verbatim rendering of agent `a0e3d7f49165c7a73` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`03-spec-3-hash-partbound-elem.json`](03-spec-3-hash-partbound-elem.json). Review fixes from later agents are NOT applied here.

### nonterminals (49)

#### nonterminals [1]

**name**: hash_partbound_elem

**line**: 3311

**role**: option

**summary**:

One 'name integer' pair inside FOR VALUES WITH (...), e.g. MODULUS 4. The name is any NonReservedWord and the value is an unsigned ICONST.

**proposedSyntax**: HashPartitionBoundOptionSyntax (NameToken, ValueToken)

**first**: NonReservedWord: IDENT | unreserved | col_name | type_func_name keyword

#### nonterminals [2]

**name**: hash_partbound

**line**: 3318

**role**: list

**summary**: Comma-separated hash bound options (at least one) inside PartitionBoundSpec FOR VALUES WITH ( ... ).

**proposedSyntax**: SeparatedSyntaxList<HashPartitionBoundOptionSyntax>

**first**: NonReservedWord

#### nonterminals [3]

**name**: AlterCompositeTypeStmt

**line**: 3336

**role**: statement

**summary**:

ALTER TYPE any_name followed by comma-separated attribute commands. The name goes through makeRangeVarFromAnyName after the whole list.

**proposedSyntax**:

AlterCompositeTypeStatementSyntax (AlterKeyword, TypeKeyword, AnyNameSyntax, SeparatedSyntaxList<AlterTypeCommandSyntax>)

**first**: ALTER (then TYPE_P)

#### nonterminals [4]

**name**: alter_type_cmds

**line**: 3349

**role**: list

**summary**: One or more alter_type_cmd separated by ','. Enum commands (ADD VALUE etc.) cannot appear.

**proposedSyntax**: SeparatedSyntaxList<AlterTypeCommandSyntax>

**first**: ADD_P | DROP | ALTER

#### nonterminals [5]

**name**: alter_type_cmd

**line**: 3354

**role**: clause

**summary**:

ADD ATTRIBUTE TableFuncElement, DROP ATTRIBUTE [IF EXISTS] ColId, or ALTER ATTRIBUTE ColId [SET DATA] TYPE Typename [COLLATE]. Each takes optional CASCADE|RESTRICT.

**proposedSyntax**:

AlterTypeCommandSyntax (closed): AddAttributeCommandSyntax | DropAttributeCommandSyntax | AlterAttributeTypeCommandSyntax

**first**: ADD_P | DROP | ALTER

#### nonterminals [6]

**name**: ClosePortalStmt

**line**: 3414

**role**: statement

**summary**: CLOSE cursor_name or CLOSE ALL.

**proposedSyntax**: CloseStatementSyntax (CloseKeyword, NameOrAllToken)

**first**: CLOSE

#### nonterminals [7]

**name**: CopyStmt

**line**: 3456

**role**: statement

**summary**:

COPY [BINARY] table [(cols)] FROM|TO [PROGRAM] file [delims] [WITH] options [WHERE], or COPY (query) TO [PROGRAM] file [WITH] options.

**proposedSyntax**: CopyStatementSyntax (closed): CopyRelationStatementSyntax | CopyQueryStatementSyntax

**first**: COPY

#### nonterminals [8]

**name**: copy_from

**line**: 3515

**role**: option

**summary**: Direction keyword: FROM (is_from) or TO.

**proposedSyntax**: token

**first**: FROM | TO

#### nonterminals [9]

**name**: opt_program

**line**: 3520

**role**: option

**summary**: Optional PROGRAM keyword: the file string is a shell command.

**proposedSyntax**: token (optional)

**first**: PROGRAM | EMPTY

#### nonterminals [10]

**name**: copy_file_name

**line**: 3530

**role**: option

**summary**: A string literal, or STDIN/STDOUT. Either keyword means client stdio whatever the direction.

**proposedSyntax**: token

**first**: SCONST | STDIN | STDOUT

#### nonterminals [11]

**name**: copy_options

**line**: 3536

**role**: clause

**summary**: Either legacy unseparated option keywords (possibly none) or a parenthesized generic option list.

**proposedSyntax**: CopyOptionsSyntax (closed): CopyLegacyOptionListSyntax | CopyGenericOptionListSyntax

**first**: '(' | legacy option keyword | EMPTY

#### nonterminals [12]

**name**: copy_opt_list

**line**: 3541

**role**: list

**summary**: Zero or more legacy (pre-9.0) COPY options with no separators.

**proposedSyntax**: SyntaxList<CopyLegacyOptionSyntax>

**first**: BINARY FREEZE DELIMITER NULL_P CSV JSON HEADER_P QUOTE ESCAPE FORCE ENCODING | EMPTY

#### nonterminals [13]

**name**: copy_opt_item

**line**: 3546

**role**: option

**summary**:

Legacy option: BINARY, FREEZE, CSV, JSON, HEADER, DELIMITER|NULL|QUOTE|ESCAPE [AS] str, ENCODING str, or FORCE QUOTE|NOT NULL|NULL with cols or *.

**proposedSyntax**: CopyLegacyOptionSyntax (closed): CopyLegacyFlagOptionSyntax | CopyLegacyStringOptionSyntax | CopyLegacyForceOptionSyntax

**first**: BINARY FREEZE DELIMITER NULL_P CSV JSON HEADER_P QUOTE ESCAPE FORCE ENCODING

#### nonterminals [14]

**name**: opt_binary

**line**: 3615

**role**: option

**summary**: Pre-7.3 BINARY keyword between COPY and the table name (means format binary).

**proposedSyntax**: token (optional)

**first**: BINARY | EMPTY

#### nonterminals [15]

**name**: copy_delimiter

**line**: 3623

**role**: clause

**summary**: Ancient [USING] DELIMITERS 'c' clause after the file name. Table form only.

**proposedSyntax**: CopyDelimitersClauseSyntax (UsingKeyword?, DelimitersKeyword, StringToken)

**first**: USING | DELIMITERS | EMPTY

#### nonterminals [16]

**name**: opt_using

**line**: 3631

**role**: option

**summary**: Optional noise keyword USING before DELIMITERS.

**proposedSyntax**: token (optional)

**first**: USING | EMPTY

#### nonterminals [17]

**name**: copy_generic_opt_list

**line**: 3637

**role**: list

**summary**: Comma-separated generic options (at least one) inside parentheses.

**proposedSyntax**: SeparatedSyntaxList<CopyGenericOptionSyntax> inside CopyGenericOptionListSyntax('(' ... ')')

**first**: ColLabel | FORMAT_LA

#### nonterminals [18]

**name**: copy_generic_opt_elem

**line**: 3648

**role**: option

**summary**:

Option name plus optional argument. The name is any ColLabel, or FORMAT_LA (FORMAT before JSON), which also means 'format'.

**proposedSyntax**: CopyGenericOptionSyntax (NameToken, CopyOptionArgumentSyntax?)

**first**: IDENT | any keyword token | FORMAT_LA

#### nonterminals [19]

**name**: copy_generic_opt_arg

**line**: 3659

**role**: option

**summary**: Optional argument: boolean/word/string, signed number, '*', DEFAULT, or a parenthesized list of words/strings.

**proposedSyntax**:

CopyOptionArgumentSyntax (closed): CopyOptionValueSyntax (one token or sign+number) | CopyOptionListArgumentSyntax; absent when empty

**first**: TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-' '*' DEFAULT '(' | EMPTY

#### nonterminals [20]

**name**: copy_generic_opt_arg_list

**line**: 3668

**role**: list

**summary**: One or more opt_boolean_or_string items separated by ','.

**proposedSyntax**: SeparatedSyntaxList<SyntaxToken> inside CopyOptionListArgumentSyntax

**first**: TRUE_P FALSE_P ON NonReservedWord SCONST

#### nonterminals [21]

**name**: copy_generic_opt_arg_list_item

**line**: 3680

**role**: option

**summary**: List item: TRUE, FALSE, ON, a NonReservedWord or a string. Numbers, '*' and DEFAULT are not allowed.

**proposedSyntax**: token

**first**: TRUE_P | FALSE_P | ON | NonReservedWord | SCONST

#### nonterminals [22]

**name**: CreateStmt

**line**: 3692

**role**: statement

**summary**:

CREATE [persistence] TABLE [IF NOT EXISTS] name with (elements), OF type, or PARTITION OF parent bound, then fixed-order INHERITS/PARTITION BY/USING/WITH/ON COMMIT/TABLESPACE.

**proposedSyntax**:

CreateTableStatementSyntax (Persistence?, IfNotExists?, QualifiedName, Body closed: TableElementsBodySyntax | TypedTableBodySyntax | PartitionOfBodySyntax, optional clause nodes)

**first**: CREATE

#### nonterminals [23]

**name**: OptTemp

**line**: 3829

**role**: option

**summary**:

TEMP|TEMPORARY, LOCAL|GLOBAL TEMP[ORARY] (GLOBAL warns), UNLOGGED, or empty. Shared with CREATE TABLE AS, SEQUENCE and VIEW.

**proposedSyntax**: TablePersistenceSyntax (ScopeKeyword?, Keyword), optional

**first**: TEMPORARY TEMP LOCAL GLOBAL UNLOGGED | EMPTY

#### nonterminals [24]

**name**: OptTableElementList

**line**: 3851

**role**: list

**summary**: Possibly empty element list of the plain CREATE TABLE form.

**proposedSyntax**: inline in TableElementsBodySyntax: '(' SeparatedSyntaxList<TableElementSyntax> ')' (list may be empty)

**first**: ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT | EMPTY

#### nonterminals [25]

**name**: OptTypedTableElementList

**line**: 3856

**role**: list

**summary**: Optional parenthesized, non-empty element list of the OF and PARTITION OF forms.

**proposedSyntax**: TableElementListSyntax? ('(' SeparatedSyntaxList<TableElementSyntax> ')')

**first**: '(' | EMPTY

#### nonterminals [26]

**name**: TableElementList

**line**: 3861

**role**: list

**summary**: One or more TableElement separated by ','.

**proposedSyntax**: SeparatedSyntaxList<TableElementSyntax>

**first**: ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

#### nonterminals [27]

**name**: TypedTableElementList

**line**: 3872

**role**: list

**summary**: One or more TypedTableElement separated by ','.

**proposedSyntax**: SeparatedSyntaxList<TableElementSyntax> (ColumnOptionsSyntax / TableConstraintSyntax only)

**first**: ColId CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

#### nonterminals [28]

**name**: TableElement

**line**: 3883

**role**: clause

**summary**: A column definition, a LIKE clause, or a table constraint.

**proposedSyntax**:

TableElementSyntax (closed): ColumnDefinitionSyntax | ColumnOptionsSyntax | TableLikeClauseSyntax | TableConstraintSyntax

**first**: ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

#### nonterminals [29]

**name**: TypedTableElement

**line**: 3889

**role**: clause

**summary**: Column options without a data type, or a table constraint (typed and partition tables).

**proposedSyntax**: TableElementSyntax (ColumnOptionsSyntax | TableConstraintSyntax)

**first**: ColId CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

#### nonterminals [30]

**name**: columnDef

**line**: 3894

**role**: clause

**summary**: ColId Typename [STORAGE] [COMPRESSION] [OPTIONS (...)] ColQualList. SplitColQualList extracts and validates COLLATE.

**proposedSyntax**:

ColumnDefinitionSyntax (NameToken, TypeNameSyntax, ColumnStorageClauseSyntax?, ColumnCompressionClauseSyntax?, GenericOptionsSyntax?, SyntaxList<ColumnQualifierSyntax>)

**first**: ColId

#### nonterminals [31]

**name**: columnOptions

**line**: 3918

**role**: clause

**summary**: ColId [WITH OPTIONS] ColQualList, with no data type. Used for typed and partition tables.

**proposedSyntax**: ColumnOptionsSyntax (NameToken, WithKeyword?, OptionsKeyword?, SyntaxList<ColumnQualifierSyntax>)

**first**: ColId

#### nonterminals [32]

**name**: column_compression

**line**: 3958

**role**: clause

**summary**: COMPRESSION ColId or COMPRESSION DEFAULT. Also used by ALTER COLUMN SET.

**proposedSyntax**: ColumnCompressionClauseSyntax (CompressionKeyword, NameOrDefaultToken)

**first**: COMPRESSION

#### nonterminals [33]

**name**: opt_column_compression

**line**: 3963

**role**: option

**summary**: Optional column_compression; must come after STORAGE.

**proposedSyntax**: inline optional ColumnCompressionClauseSyntax in ColumnDefinitionSyntax

**first**: COMPRESSION | EMPTY

#### nonterminals [34]

**name**: column_storage

**line**: 3968

**role**: clause

**summary**: STORAGE ColId or STORAGE DEFAULT. Also used by ALTER COLUMN SET.

**proposedSyntax**: ColumnStorageClauseSyntax (StorageKeyword, NameOrDefaultToken)

**first**: STORAGE

#### nonterminals [35]

**name**: opt_column_storage

**line**: 3973

**role**: option

**summary**: Optional column_storage; must come before COMPRESSION.

**proposedSyntax**: inline optional ColumnStorageClauseSyntax in ColumnDefinitionSyntax

**first**: STORAGE | EMPTY

#### nonterminals [36]

**name**: ColQualList

**line**: 3978

**role**: list

**summary**: Zero or more column constraints, constraint attributes and COLLATE clauses, unseparated, in any order.

**proposedSyntax**: SyntaxList<ColumnQualifierSyntax>

**first**: CONSTRAINT NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES DEFERRABLE INITIALLY ENFORCED COLLATE | EMPTY

#### nonterminals [37]

**name**: ColConstraint

**line**: 3983

**role**: clause

**summary**: [CONSTRAINT name] ColConstraintElem, a free-standing ConstraintAttr, or COLLATE any_name.

**proposedSyntax**:

ColumnQualifierSyntax (closed): ColumnConstraintSyntax (ConstraintNameSyntax?, ColumnConstraintElementSyntax) | ConstraintAttributeSyntax | CollateClauseSyntax

**first**: CONSTRAINT NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES DEFERRABLE INITIALLY ENFORCED COLLATE

#### nonterminals [38]

**name**: ColConstraintElem

**line**: 4025

**role**: clause

**summary**:

NOT NULL [NO INHERIT], NULL, UNIQUE.., PRIMARY KEY.., CHECK(expr) [NO INHERIT], DEFAULT b_expr, GENERATED identity/expression, or REFERENCES.

**proposedSyntax**:

ColumnConstraintElementSyntax (closed): NotNull/Null/Unique/PrimaryKey/Check/Default/Identity/Generated/References + 'ColumnConstraintSyntax'

**first**: NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES

#### nonterminals [39]

**name**: opt_unique_null_treatment

**line**: 4150

**role**: option

**summary**: NULLS DISTINCT, NULLS NOT DISTINCT, or empty (= distinct). Also used by CREATE INDEX and the UNIQUE predicate.

**proposedSyntax**: NullsDistinctClauseSyntax? (NullsKeyword, NotKeyword?, DistinctKeyword)

**first**: NULLS_P | EMPTY

#### nonterminals [40]

**name**: generated_when

**line**: 4156

**role**: option

**summary**: ALWAYS or BY DEFAULT. Shared with the ALTER COLUMN identity commands.

**proposedSyntax**: GeneratedWhenSyntax (AlwaysKeyword | ByKeyword DefaultKeyword)

**first**: ALWAYS | BY

#### nonterminals [41]

**name**: opt_virtual_or_stored

**line**: 4161

**role**: option

**summary**: STORED, VIRTUAL, or empty (= virtual).

**proposedSyntax**: token (optional)

**first**: STORED | VIRTUAL | EMPTY

#### nonterminals [42]

**name**: ConstraintAttr

**line**: 4182

**role**: option

**summary**:

Free-standing [NOT] DEFERRABLE, INITIALLY DEFERRED|IMMEDIATE, or [NOT] ENFORCED inside ColQualList. Attached and validated later, in parse analysis.

**proposedSyntax**: ConstraintAttributeSyntax (NotKeyword? / InitiallyKeyword?, Keyword), shared with ConstraintAttributeElem

**first**: DEFERRABLE NOT INITIALLY ENFORCED

#### nonterminals [43]

**name**: TableLikeClause

**line**: 4234

**role**: clause

**summary**: LIKE qualified_name followed by INCLUDING/EXCLUDING options.

**proposedSyntax**: TableLikeClauseSyntax (LikeKeyword, QualifiedNameSyntax, SyntaxList<TableLikeOptionSyntax>)

**first**: LIKE

#### nonterminals [44]

**name**: TableLikeOptionList

**line**: 4246

**role**: list

**summary**: Zero or more INCLUDING|EXCLUDING option pairs, in any order, repeats allowed (bitmask).

**proposedSyntax**: SyntaxList<TableLikeOptionSyntax> (IncludingOrExcludingKeyword, OptionKeyword)

**first**: INCLUDING | EXCLUDING | EMPTY

#### nonterminals [45]

**name**: TableLikeOption

**line**: 4252

**role**: option

**summary**: COMMENTS, COMPRESSION, CONSTRAINTS, DEFAULTS, IDENTITY, GENERATED, INDEXES, STATISTICS, STORAGE or ALL.

**proposedSyntax**: token

**first**: COMMENTS COMPRESSION CONSTRAINTS DEFAULTS IDENTITY_P GENERATED INDEXES STATISTICS STORAGE ALL

#### nonterminals [46]

**name**: TableConstraint

**line**: 4270

**role**: clause

**summary**: [CONSTRAINT name] ConstraintElem. Used in CREATE TABLE element lists and in ALTER TABLE ADD.

**proposedSyntax**: TableConstraintSyntax (ConstraintNameSyntax?, TableConstraintElementSyntax)

**first**: CONSTRAINT CHECK NOT UNIQUE PRIMARY EXCLUDE FOREIGN

#### nonterminals [47]

**name**: ConstraintElem

**line**: 4282

**role**: clause

**summary**:

CHECK, NOT NULL col, UNIQUE/PRIMARY KEY (cols | USING INDEX), EXCLUDE, FOREIGN KEY. Each ends with ConstraintAttributeSpec checked by processCASbits.

**proposedSyntax**:

TableConstraintElementSyntax (closed): CheckConstraintSyntax | NotNullConstraintSyntax | UniqueConstraintSyntax | PrimaryKeyConstraintSyntax | ExclusionConstraintSyntax | ForeignKeyConstraintSyntax

**first**: CHECK NOT UNIQUE PRIMARY EXCLUDE FOREIGN

#### nonterminals [48]

**name**: DomainConstraint

**line**: 4443

**role**: clause

**summary**: [CONSTRAINT name] DomainConstraintElem, used only by ALTER DOMAIN ... ADD.

**proposedSyntax**: TableConstraintSyntax reused (element restricted to Check / NotNull without column)

**first**: CONSTRAINT CHECK NOT

#### nonterminals [49]

**name**: DomainConstraintElem

**line**: 4455

**role**: clause

**summary**: CHECK (expr) attrs, or NOT NULL attrs with no column name.

**proposedSyntax**: CheckConstraintSyntax | NotNullConstraintSyntax (ColumnName absent)

**first**: CHECK NOT


### decisionPoints (28)

#### decisionPoints [1]

**nonterminal**: CreateStmt vs CreateAsStmt (4886) / ExecuteStmt CTAS (12396)

**line**: 3692

**problem**: All share the prefix CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name. They diverge only at the token after the name.

**procedure**:

Parse OptTemp, TABLE, IF NOT EXISTS (see the IF NOT EXISTS entry) and qualified_name once; the name's own checks fire here. Then switch on cur. '(' -> see the element-list-vs-CTAS entry. OF -> typed form. PARTITION -> PARTITION OF form. AS|USING|WITH|WITHOUT|ON|TABLESPACE -> create_as_target tail, then AS followed by EXECUTE (ExecuteStmt) or a SelectStmt. Anything else -> syntax error at cur. Inside CREATE SCHEMA (schema_stmt) only '(' / OF / PARTITION are legal.

**lookahead**: k=1 after the name (k=3 counting the '(' case)

##### examples (3)

- CREATE TABLE t USING heap AS SELECT 1
- CREATE TABLE t AS EXECUTE p(1)
- CREATE SCHEMA s CREATE TABLE t AS SELECT 1  -- error at AS

#### decisionPoints [2]

**nonterminal**: CreateStmt IF NOT EXISTS

**line**: 3712

**problem**: IF_P is unreserved, so it can be the table name. Bison shifts IF and decides on the next token.

**procedure**:

If cur==IF_P and peek==NOT: consume IF and NOT, require EXISTS (otherwise error at the token after NOT), then parse qualified_name. Otherwise parse qualified_name with IF as a ColId. EXISTS is col_name, so after IF NOT EXISTS it may itself be the name.

**lookahead**: k=2

##### examples (3)

- CREATE TABLE if (a int)
- CREATE TABLE IF NOT EXISTS exists (a int)
- CREATE TABLE if not exists (a int)  -- error at (

#### decisionPoints [3]

**nonterminal**: OptTableElementList vs create_as_target opt_column_list

**line**: 3692

**problem**:

At top level, '(' after the name starts either CreateStmt's element list or the CTAS column list. LALR reduces columnElem only when the ColId is followed by ',' or ')'.

**procedure**:

Let t0=cur and t1=peek after '('. t0==')' -> CreateStmt (empty list). t0 in {LIKE, CONSTRAINT, CHECK, UNIQUE, PRIMARY, FOREIGN, NOT} -> CreateStmt. t0==EXCLUDE: t1 in {'(', USING} -> CreateStmt; t1 in {',', ')'} -> CTAS; otherwise CreateStmt with a column named exclude. t0 in ColId: t1 in {',', ')'} -> CTAS column list (later elements are bare ColIds only); otherwise CreateStmt columnDef. Any other t0 -> syntax error at t0. The decision is final.

**lookahead**: k=2 after '('

##### examples (3)

- CREATE TABLE t (a, b) AS SELECT 1, 2
- CREATE TABLE t (a, b int)  -- error at int
- CREATE TABLE t () AS SELECT 1  -- error at AS

#### decisionPoints [4]

**nonterminal**: OptTemp (CREATE dispatch)

**line**: 3829

**problem**:

OptTemp is a shared prefix of CreateStmt, CreateAsStmt, CreateSeqStmt (5026) and ViewStmt (11526). UNLOGGED also starts OptNoLog (4993) of CREATE MATERIALIZED VIEW. LOCAL and GLOBAL need a second token.

**procedure**:

After CREATE [OR REPLACE]: TEMP|TEMPORARY -> OptTemp. LOCAL|GLOBAL -> the next token must be TEMP|TEMPORARY (otherwise error at it); for GLOBAL, emit the WARNING right after that token. UNLOGGED -> if peek==MATERIALIZED it is OptNoLog (matview), else OptTemp. Otherwise empty. Then dispatch on TABLE|SEQUENCE|VIEW|RECURSIVE; after a non-empty OptTemp any other token is a syntax error at that token.

**lookahead**: k=2

##### examples (3)

- CREATE LOCAL TEMPORARY TABLE t (a int)
- CREATE UNLOGGED MATERIALIZED VIEW v AS SELECT 1
- CREATE GLOBAL TEMP SEQUENCE s

#### decisionPoints [5]

**nonterminal**: TableElement / TypedTableElement

**line**: 3883

**problem**:

EXCLUDE is unreserved: it may be a column name (ColId) or the start of an exclusion ConstraintElem. Bison reduces it to ColId unless USING or '(' follows.

**procedure**:

LIKE -> TableLikeClause (in TypedTableElement: syntax error at LIKE). CONSTRAINT|CHECK|UNIQUE|PRIMARY|FOREIGN|NOT -> TableConstraint. EXCLUDE: peek in {'(', USING} -> TableConstraint, otherwise a column. Other ColId -> columnDef (TableElement) or columnOptions (TypedTableElement). Anything else -> syntax error at cur. NOT_LA is not a start token (error at 'NOT'). The same rule applies to CREATE FOREIGN TABLE and ALTER TABLE ADD.

**lookahead**: k=2 for EXCLUDE, otherwise k=1

##### examples (3)

- CREATE TABLE t (exclude int, EXCLUDE USING gist (exclude WITH =))
- CREATE TABLE t OF typ (exclude, EXCLUDE (a WITH =))
- CREATE FOREIGN TABLE f (exclude text) SERVER s

#### decisionPoints [6]

**nonterminal**: columnOptions

**line**: 3918

**problem**: ColId [WITH OPTIONS] ColQualList. WITH is reserved, so it cannot start ColQualList.

**procedure**:

After the ColId: if cur==WITH, consume WITH, require OPTIONS, then parse ColQualList; otherwise parse ColQualList directly. WITH_LA (WITH before TIME/ORDINALITY) is not accepted: the element ends and the caller reports the error at 'WITH'. No data type is allowed.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t OF typ (a WITH OPTIONS DEFAULT 1)
- CREATE TABLE p1 PARTITION OF p (a NOT NULL) DEFAULT
- CREATE TABLE t OF typ (a int)  -- error at int

#### decisionPoints [7]

**nonterminal**: columnDef optional chain

**line**: 3894

**problem**: Four optional parts follow Typename in a fixed order. A keyword out of order ends the earlier parts.

**procedure**:

After Typename: STORAGE -> (DEFAULT | ColId); then COMPRESSION -> (DEFAULT | ColId); then OPTIONS -> '(' generic_option_list ')'; then the ColQualList loop. Each is a single-token test. A STORAGE, COMPRESSION or OPTIONS appearing later is a syntax error at that keyword. Run the SplitColQualList check right after the list, before looking at the follower.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t (a text STORAGE external COMPRESSION pglz COLLATE "C")
- CREATE TABLE t (a text COMPRESSION lz4 STORAGE plain)  -- error at STORAGE
- CREATE TABLE t (a text STORAGE DEFAULT COMPRESSION DEFAULT)

#### decisionPoints [8]

**nonterminal**: ColQualList / ColConstraint

**line**: 3978

**problem**:

The list is unseparated and ends at any non-start token. NOT starts NOT NULL, NOT DEFERRABLE or NOT ENFORCED. CONSTRAINT name restricts what may follow.

**procedure**:

Loop while cur is in {CONSTRAINT, NOT, NULL_P, UNIQUE, PRIMARY, CHECK, DEFAULT, GENERATED, REFERENCES, DEFERRABLE, INITIALLY, ENFORCED, COLLATE}. Commit on that first token; never peek further to decide the list has ended. NOT: consume it; NULL_P -> NOT NULL [NO INHERIT]; DEFERRABLE|ENFORCED -> ConstraintAttr; anything else -> syntax error at that token. INITIALLY -> DEFERRED|IMMEDIATE. CONSTRAINT name -> a ColConstraintElem start must follow (NOT only with NULL); DEFERRABLE, INITIALLY, ENFORCED or COLLATE there is an error at that token. NOT_LA does not start an element.

**lookahead**: k=1 (the k=2 NOT choice is resolved after consuming NOT)

##### examples (3)

- CREATE TABLE t (a int NOT NULL NOT DEFERRABLE)
- CREATE TABLE t (a int CONSTRAINT c DEFERRABLE)  -- error at DEFERRABLE
- CREATE TABLE t (a int NOT NULL NOT VALID)  -- error at VALID

#### decisionPoints [9]

**nonterminal**: ColConstraintElem GENERATED

**line**: 4095

**problem**: The identity form and the generated-expression form share the prefix GENERATED generated_when AS.

**procedure**:

Consume GENERATED, then generated_when (ALWAYS, or BY followed by a required DEFAULT), then AS. Next token IDENTITY_P -> optional '(' SeqOptList ')'. Next token '(' -> a_expr ')' and optional STORED|VIRTUAL, then raise the BY DEFAULT check immediately. Anything else -> syntax error at cur.

**lookahead**: k=1 after AS

##### examples (3)

- CREATE TABLE t (a int GENERATED BY DEFAULT AS IDENTITY (START WITH 10))
- CREATE TABLE t (a int, b int GENERATED ALWAYS AS (a * 2) STORED)
- CREATE TABLE t (a int GENERATED BY DEFAULT AS (1))  -- generated-column error at BY

#### decisionPoints [10]

**nonterminal**: ColConstraintElem DEFAULT b_expr

**line**: 4085

**problem**:

The default is a b_expr. Tokens that would continue an a_expr (AND, OR, IS NULL, IN, LIKE, BETWEEN, COLLATE, AT) must end it instead.

**procedure**:

Parse b_expr with b_expr-only precedence climbing: TYPECAST, unary +/- (UMINUS), ^, * / %, + -, Op/qual_Op, comparisons (%nonassoc), and IS [NOT] DISTINCT FROM / IS [NOT] DOCUMENT (%nonassoc IS). IS commits: after IS [NOT] only DISTINCT or DOCUMENT is legal, otherwise error at that token. Return at the first token that does not continue the b_expr; ColQualList continues from there (a following COLLATE becomes the column collation).

**lookahead**: k=1 (k=2 after IS)

##### examples (3)

- CREATE TABLE t (a text DEFAULT 'x' COLLATE "C" NOT NULL)
- CREATE TABLE t (b bool DEFAULT 1 IN (1, 2))  -- error at IN
- CREATE TABLE t (a int DEFAULT 1 IS NULL)  -- error at NULL

#### decisionPoints [11]

**nonterminal**: ColConstraintElem UNIQUE / PRIMARY KEY

**line**: 4046

**problem**:

NULLS [NOT] DISTINCT, WITH definition and USING INDEX TABLESPACE are optional, in fixed order. There is no column-list or ExistingIndex form here.

**procedure**:

UNIQUE: if cur==NULLS_P, consume NULLS, optional NOT, DISTINCT. PRIMARY: KEY is required. Then WITH -> definition. Then USING -> INDEX, TABLESPACE, name ('USING INDEX name' is an error at the name). NULLS_LA ('NULLS FIRST/LAST') is not accepted: the element ends and the error is reported later at 'NULLS'.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t (a int UNIQUE NULLS NOT DISTINCT WITH (fillfactor=70) USING INDEX TABLESPACE ts)
- CREATE TABLE t (a int PRIMARY KEY)
- CREATE TABLE t (a int UNIQUE USING INDEX foo)  -- error at foo

#### decisionPoints [12]

**nonterminal**: ColConstraintElem REFERENCES (key_match / key_actions)

**line**: 4130

**problem**: An optional column list, an optional MATCH and up to two ON clauses in either order. ON is shared by UPDATE and DELETE.

**procedure**:

REFERENCES qualified_name; '(' -> columnList ')'. MATCH -> FULL|PARTIAL|SIMPLE (PARTIAL raises 0A000 at MATCH, chunk 4). ON -> UPDATE|DELETE then key_action. A second ON must introduce the other kind; repeating the same kind is an error at the second UPDATE/DELETE. key_action is NO ACTION | RESTRICT | CASCADE | SET NULL|DEFAULT ['(' cols ')'].

**lookahead**: k=2 (ON x)

##### examples (2)

- CREATE TABLE t (a int REFERENCES p (id) MATCH FULL ON DELETE SET NULL (a) ON UPDATE CASCADE)
- CREATE TABLE t (a int REFERENCES p ON UPDATE CASCADE ON UPDATE CASCADE)  -- error at 2nd UPDATE

#### decisionPoints [13]

**nonterminal**: TableConstraint / ConstraintElem dispatch

**line**: 4270

**problem**:

The CONSTRAINT name prefix is optional. UNIQUE and PRIMARY KEY each have a column-list form and a USING INDEX (ExistingIndex) form.

**procedure**:

CONSTRAINT -> name (ColId), then a ConstraintElem start is required. CHECK '(' a_expr ')'. NOT -> NULL -> ColId (the column name is mandatory). UNIQUE: NULLS_P -> null treatment, then '(' is required; '(' -> list form; USING -> INDEX name. PRIMARY KEY: '(' or USING. EXCLUDE. FOREIGN KEY '('. Anything else -> error at cur. Every form ends with ConstraintAttributeSpec followed by processCASbits.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t (a int, CONSTRAINT nn NOT NULL a NO INHERIT)
- CREATE TABLE t (a int, UNIQUE USING INDEX i DEFERRABLE)
- CREATE TABLE t (a int, UNIQUE NULLS NOT DISTINCT USING INDEX i)  -- error at USING

#### decisionPoints [14]

**nonterminal**: columnList opt_without_overlaps (UNIQUE / PRIMARY KEY)

**line**: 4310

**problem**: WITHOUT is unreserved, so it is a valid column name, and it also starts WITHOUT OVERLAPS.

**procedure**:

Parse a ColId, then loop. ',' -> another ColId (any ColId, including WITHOUT and PERIOD). WITHOUT -> consume, require OVERLAPS, then ')'. ')' -> end. Anything else -> error. WITHOUT_LA (WITHOUT before TIME) is an error at 'WITHOUT'.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t (a int, p tsrange, PRIMARY KEY (a, p WITHOUT OVERLAPS))
- CREATE TABLE t (without int UNIQUE, UNIQUE (without))
- CREATE TABLE t (a int, UNIQUE (a, without overlaps))  -- error at overlaps

#### decisionPoints [15]

**nonterminal**: FOREIGN KEY optionalPeriodName / opt_column_and_period_list

**line**: 4399

**problem**: After ',', PERIOD may be a column named period or the start of the PERIOD clause.

**procedure**:

In the FK '(' list and in the REFERENCES '(' list: after ',', if cur==PERIOD and peek is a ColId, consume PERIOD and the ColId, then require ')'. Otherwise parse a columnElem.

**lookahead**: k=2

##### examples (3)

- CREATE TABLE t (a int, b int, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))
- CREATE TABLE t (a int, period int, FOREIGN KEY (a, period) REFERENCES p)
- CREATE TABLE t (a int, FOREIGN KEY (a, PERIOD b, c) REFERENCES p)  -- error at ','

#### decisionPoints [16]

**nonterminal**: ConstraintAttributeSpec (after ConstraintElem / DomainConstraintElem)

**line**: 4283

**problem**: An unseparated attribute list. NOT, INITIALLY and NO need a second token; any other token ends the list.

**procedure**:

Loop: NOT -> DEFERRABLE|VALID|ENFORCED (otherwise error at that token); DEFERRABLE; INITIALLY -> IMMEDIATE|DEFERRED; NO -> INHERIT; ENFORCED; any other token -> stop. After each element apply the conflict checks from 6315 (42601 at that element). After the loop call processCASbits immediately, before examining the follower.

**lookahead**: k=1 (commit on the first token)

##### examples (3)

- CREATE TABLE t (a int, CHECK (a > 0) NO INHERIT NOT VALID)
- CREATE TABLE t (a int, CHECK (a > 0) NOT NULL)  -- error at NULL
- ALTER DOMAIN d ADD CHECK (VALUE > 0) NOT VALID

#### decisionPoints [17]

**nonterminal**: ConstraintElem EXCLUDE tail

**line**: 4379

**problem**:

Several optional parts follow the element list. USING appears both as the access method (before '(') and in USING INDEX TABLESPACE (after ')').

**procedure**:

EXCLUDE; USING -> name (access method); '(' ExclusionConstraintList ')'; INCLUDE '(' columnList ')'; WITH definition; USING INDEX TABLESPACE name; WHERE '(' a_expr ')' (parentheses are mandatory); ConstraintAttributeSpec. Each optional part is a single-token test, in this order.

**lookahead**: k=1

##### examples (2)

- CREATE TABLE t (c circle, EXCLUDE USING gist (c WITH &&) INCLUDE (c) WHERE (c IS NOT NULL) DEFERRABLE)
- CREATE TABLE t (a int, EXCLUDE (a WITH =) WHERE a > 0)  -- error at a

#### decisionPoints [18]

**nonterminal**: TableLikeOptionList

**line**: 4246

**problem**: Unseparated INCLUDING/EXCLUDING pairs.

**procedure**:

Loop while cur is INCLUDING or EXCLUDING: consume it, then require one of COMMENTS|COMPRESSION|CONSTRAINTS|DEFAULTS|IDENTITY_P|GENERATED|INDEXES|STATISTICS|STORAGE|ALL (otherwise error at that token).

**lookahead**: k=1

##### examples (2)

- CREATE TABLE t (LIKE s INCLUDING ALL EXCLUDING INDEXES, c int)
- CREATE TABLE t (LIKE s INCLUDING)  -- error at )

#### decisionPoints [19]

**nonterminal**: CreateStmt trailing clauses / OF / PARTITION OF bodies

**line**: 3692

**problem**: Optional clauses come in a fixed order, and each form allows a different subset.

**procedure**:

Plain form: '(' list ')' [INHERITS (..)] [PARTITION BY ..] [USING name] [WITH reloptions | WITHOUT OIDS] [ON COMMIT DROP | DELETE ROWS | PRESERVE ROWS] [TABLESPACE name]. OF any_name ['(' typed list ')'], then the same clauses without INHERITS. PARTITION OF qualified_name ['(' typed list ')'], then PartitionBoundSpec (FOR VALUES ... | DEFAULT, mandatory), then the same clauses without INHERITS. Test each clause by its first token in order; an out-of-order clause is a syntax error at its keyword. WITH must be a plain WITH followed by '('; WITH_LA and WITHOUT_LA are errors at the keyword.

**lookahead**: k=1

##### examples (3)

- CREATE TABLE t (a int) INHERITS (p) PARTITION BY LIST (a) USING heap WITH (fillfactor=70) ON COMMIT DROP TABLESPACE ts
- CREATE TABLE t (a int) WITH (fillfactor=70) USING heap  -- error at USING
- CREATE TABLE p1 PARTITION OF p  -- error at end of input

#### decisionPoints [20]

**nonterminal**: CopyStmt dispatch

**line**: 3456

**problem**: Table form vs query form. The BINARY prefix is a type_func_name keyword, so it is never a table name.

**procedure**:

After COPY: '(' -> query form: PreparableStmt ')' TO (FROM is an error at FROM) [PROGRAM] file [WITH|WITH_LA] options, then check AC4. BINARY -> opt_binary, then qualified_name. ColId -> qualified_name. Anything else -> error at cur. Table form: optional '(' columnList ')', FROM|TO, [PROGRAM], SCONST|STDIN|STDOUT, then the delimiter/WITH/options/WHERE sequence, then checks AC2 and AC3 before the end-of-statement check.

**lookahead**: k=1

##### examples (3)

- COPY BINARY t FROM STDIN
- COPY (SELECT 1) TO STDOUT WITH (FORMAT csv)
- COPY (SELECT 1) FROM STDIN  -- error at FROM

#### decisionPoints [21]

**nonterminal**: copy_delimiter / opt_with / copy_options / where_clause

**line**: 3457

**problem**: Up to four optional parts follow the file name. The legacy option list is unseparated and may be empty.

**procedure**:

USING -> DELIMITERS is required; DELIMITERS -> SCONST. Then optional WITH or WITH_LA. Then '(' -> copy_generic_opt_list ')'; otherwise loop legacy items while cur is in {BINARY, FREEZE, DELIMITER, NULL_P, CSV, JSON, HEADER_P, QUOTE, ESCAPE, FORCE, ENCODING}. Then WHERE a_expr (table form only). The legacy and generic forms cannot be combined.

**lookahead**: k=1

##### examples (3)

- COPY t FROM STDIN USING DELIMITERS '|' WITH NULL AS '' CSV HEADER
- COPY t FROM STDIN WITH WHERE a > 0
- COPY t TO STDOUT CSV (FORMAT csv)  -- error at (

#### decisionPoints [22]

**nonterminal**: copy_opt_item FORCE

**line**: 3583

**problem**: FORCE QUOTE, FORCE NOT NULL and FORCE NULL each take a column list or '*'.

**procedure**:

FORCE, then one of: QUOTE; NOT (a plain NOT, because NULL follows) then NULL_P; or NULL_P. Then '*' or a columnList (comma-separated ColIds; the list ends at the first token that is not ','). Any other token after FORCE or FORCE NOT is an error at that token.

**lookahead**: k=2-3

##### examples (3)

- COPY t TO STDOUT CSV FORCE QUOTE *
- COPY t FROM STDIN CSV FORCE NOT NULL a, b FORCE NULL c
- COPY t TO STDOUT CSV FORCE a  -- error at a

#### decisionPoints [23]

**nonterminal**: copy_generic_opt_elem / copy_generic_opt_arg

**line**: 3648

**problem**: The option name accepts every keyword (ColLabel) plus FORMAT_LA. The argument is optional and has several shapes.

**procedure**:

Name: IDENT or any keyword token, or FORMAT_LA. NOT_LA, NULLS_LA, WITH_LA and WITHOUT_LA are not ColLabel (error). Argument: TRUE_P|FALSE_P|ON|NonReservedWord|SCONST -> word; ICONST|FCONST -> number; '+'|'-' -> then ICONST|FCONST is required; '*'; DEFAULT; '(' -> one or more of TRUE_P|FALSE_P|ON|NonReservedWord|SCONST separated by ',', then ')'; ',' or ')' -> no argument; any other token -> syntax error at it.

**lookahead**: k=1 (k=2 for signed numbers)

##### examples (3)

- COPY t TO STDOUT (FORMAT JSON)
- COPY t FROM STDIN (format csv, null '', default 'x', force_null *, header)
- COPY t FROM STDIN (force_null (a, 1))  -- error at 1

#### decisionPoints [24]

**nonterminal**: AlterCompositeTypeStmt vs other ALTER TYPE statements

**line**: 3336

**problem**:

ALTER TYPE any_name also starts AlterEnumStmt (6685), RenameStmt (10084/10094), AlterObjectSchemaStmt (10458), AlterTypeStmt (10516) and AlterOwnerStmt (10659). ADD and DROP need the second token.

**procedure**:

After any_name: ADD -> peek ATTRIBUTE: composite; VALUE_P: enum; otherwise error at the peeked token after consuming ADD. DROP -> ATTRIBUTE: composite; VALUE_P: enum DROP VALUE; otherwise error. ALTER -> composite (ATTRIBUTE required). RENAME -> TO|ATTRIBUTE|VALUE_P. SET -> SCHEMA|'('. OWNER -> TO. Anything else -> error at cur. After ',' only ADD ATTRIBUTE, DROP ATTRIBUTE or ALTER ATTRIBUTE may follow.

**lookahead**: k=2

##### examples (3)

- ALTER TYPE t ADD ATTRIBUTE a int CASCADE, ALTER ATTRIBUTE b SET DATA TYPE text COLLATE "C"
- ALTER TYPE t ADD VALUE 'x'
- ALTER TYPE t ADD ATTRIBUTE a int, ADD VALUE 'x'  -- error at VALUE

#### decisionPoints [25]

**nonterminal**: alter_type_cmd DROP ATTRIBUTE [IF EXISTS]

**line**: 3366

**problem**: IF_P is unreserved, so 'DROP ATTRIBUTE if' drops an attribute named if.

**procedure**:

After DROP ATTRIBUTE: if cur==IF_P and peek==EXISTS, parse IF EXISTS and then a ColId. Otherwise parse a ColId (IF allowed). Then optional CASCADE|RESTRICT.

**lookahead**: k=2

##### examples (3)

- ALTER TYPE t DROP ATTRIBUTE if
- ALTER TYPE t DROP ATTRIBUTE IF EXISTS exists RESTRICT
- ALTER TYPE t DROP ATTRIBUTE IF EXISTS  -- error at end of input

#### decisionPoints [26]

**nonterminal**: ClosePortalStmt

**line**: 3414

**problem**: CLOSE ALL vs CLOSE name. ALL is reserved, so one token decides.

**procedure**: After CLOSE: ALL -> CLOSE ALL; ColId -> cursor name; anything else -> syntax error at cur.

**lookahead**: k=1

##### examples (3)

- CLOSE ALL
- CLOSE c
- CLOSE ALL c  -- error at c

#### decisionPoints [27]

**nonterminal**: DomainConstraint / DomainConstraintElem

**line**: 4443

**problem**: Same shape as TableConstraint, but NOT NULL takes no column name and only CHECK and NOT NULL exist.

**procedure**:

Optional CONSTRAINT name. Then CHECK '(' a_expr ')', or NOT followed by a required NULL_P (otherwise error). Then ConstraintAttributeSpec and processCASbits.

**lookahead**: k=1

##### examples (3)

- ALTER DOMAIN d ADD CONSTRAINT c CHECK (VALUE > 0) NOT VALID
- ALTER DOMAIN d ADD NOT NULL
- ALTER DOMAIN d ADD NOT NULL x  -- error at x

#### decisionPoints [28]

**nonterminal**: hash_partbound

**line**: 3318

**problem**: No ambiguity beyond token categories.

**procedure**:

NonReservedWord (IDENT|unreserved|col_name|type_func_name), then ICONST (an unsigned literal that fits int32). Repeat after ','. ')' ends the list (in PartitionBoundSpec).

**lookahead**: k=1

##### examples (2)

- CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (MODULUS 4, REMAINDER 0)
- CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (modulus 4, remainder -1)  -- error at -


### precedenceUses (5)

#### precedenceUses [1]

**line**: 4085

**rule**: ColConstraintElem: DEFAULT b_expr

**prec**: none in this rule; b_expr uses token levels 834-904 plus %prec UMINUS / Op / IS (15726ff)

**effect**:

b_expr is used instead of a_expr to avoid NOT conflicts with NOT NULL. AND, OR, NOT, IS NULL, IN, LIKE, BETWEEN, COLLATE and AT end the default. Chained %nonassoc operators error at the second operator (DEFAULT 1 < 2 < 3 errors at the 2nd '<').

#### precedenceUses [2]

**line**: 3458

**rule**: CopyStmt: ... copy_options where_clause (WHERE a_expr)

**prec**: a_expr levels; %nonassoc comparison, IS, and BETWEEN/IN/LIKE levels create explicit error actions

**effect**:

Explicit nonassoc errors are detected before any default reduction, so 'WHERE a = 1 = 2' is a syntax error at the 2nd '=' and the CopyStmt checks never run. Any other trailing junk lets CopyStmt reduce first, so its WHERE/PROGRAM errors win.

#### precedenceUses [3]

**line**: 4071

**rule**: CHECK / GENERATED '(' a_expr ')' (4071, 4105, 4283, 4456)

**prec**: a_expr levels inside parentheses

**effect**:

The parentheses fully isolate the expression; it never interacts with following ColQualList or ConstraintAttributeSpec tokens.

#### precedenceUses [4]

**line**: 3493

**rule**: CopyStmt: COPY '(' PreparableStmt ')' TO ...

**prec**: SelectStmt: select_no_parens | select_with_parens %prec UMINUS (13088)

**effect**:

Redundant parentheses are absorbed into select_with_parens ('COPY ((SELECT 1)) TO STDOUT' is valid). Nothing specific to this chunk.

#### precedenceUses [5]

**line**: 891

**rule**: (chunk-wide) IDENT-level tokens WITH, WITHOUT, PARTITION, SET

**prec**: %nonassoc IDENT PARTITION ... SET ... WITH WITHOUT PATH

**effect**:

Never consulted in this chunk's states. OptWith / WITHOUT OIDS, PARTITION OF / PARTITION BY, opt_set_data, WITH OPTIONS and opt_definition are conflict-free and are decided by the token alone.


### actionChecks (15)

#### actionChecks [1]

**line**: 3342

**nonterminal**: AlterCompositeTypeStmt

**message**: improper qualified name (too many dotted names): %s   (%s = the any_name parts joined with '.', unquoted)

**sqlstate**: 42601

**position**: @3 = first token of any_name

**condition**:

any_name has more than 3 parts (makeRangeVarFromAnyName, 19637). Raised when the statement is reduced, i.e. after the last alter_type_cmd and before the end-of-statement check, so syntax errors inside the command list come first.

#### actionChecks [2]

**line**: 3471

**nonterminal**: CopyStmt (table form)

**message**: STDIN/STDOUT not allowed with PROGRAM

**sqlstate**: 42601

**position**:

@8 = copy_delimiter: the USING token if present, else DELIMITERS. NO cursor position when the clause is absent (empty-rule location -1).

**condition**:

PROGRAM is given and copy_file_name is STDIN or STDOUT. This is the first check at CopyStmt reduction, after where_clause.

#### actionChecks [3]

**line**: 3477

**nonterminal**: CopyStmt (table form)

**message**: WHERE clause not allowed with COPY TO

**sqlstate**: 42601

**position**: @11 = the WHERE token

**condition**:

TO with a where_clause; evaluated after the PROGRAM check passes. Fires even if junk follows the WHERE expression (default reductions).

**hint**: Try the COPY (SELECT ... WHERE ...) TO variant.

#### actionChecks [4]

**line**: 3506

**nonterminal**: CopyStmt (query form)

**message**: STDIN/STDOUT not allowed with PROGRAM

**sqlstate**: 42601

**position**: @5 = the TO token

**condition**: COPY (query) TO PROGRAM STDIN|STDOUT; raised at statement reduction after copy_options.

#### actionChecks [5]

**line**: 3911

**nonterminal**: columnDef

**message**: multiple COLLATE clauses not allowed

**sqlstate**: 42601

**position**: the second COLLATE keyword in the ColQualList (its CollateClause location)

**condition**:

SplitColQualList (19712) finds 2 or more COLLATE items. Raised at columnDef completion, before the following ',' / ')' / junk is validated, but only if no ColQualList token (e.g. NOT) was consumed first.

#### actionChecks [6]

**line**: 3932

**nonterminal**: columnOptions

**message**: multiple COLLATE clauses not allowed

**sqlstate**: 42601

**position**: the second COLLATE keyword

**condition**: Same as columnDef, for both alternatives (3932 and 3951).

#### actionChecks [7]

**line**: 4123

**nonterminal**: ColConstraintElem

**message**: for a generated column, GENERATED ALWAYS must be specified

**sqlstate**: 42601

**position**: @2 = BY (first token of generated_when)

**condition**:

GENERATED BY DEFAULT AS ( a_expr ) [STORED|VIRTUAL]. Raised immediately after the optional STORED/VIRTUAL, before the next token is validated.

#### actionChecks [8]

**line**: 4291

**nonterminal**: ConstraintElem CHECK

**message**: CHECK constraints cannot be marked DEFERRABLE

**sqlstate**: 0A000

**position**: @5 = first token of ConstraintAttributeSpec (first attribute element)

**condition**:

processCASbits (19753): DEFERRABLE or INITIALLY DEFERRED is present. NOT VALID, NO INHERIT and [NOT] ENFORCED are allowed; NOT DEFERRABLE and INITIALLY IMMEDIATE are silently ignored.

#### actionChecks [9]

**line**: 4304

**nonterminal**: ConstraintElem NOT NULL

**message**: NOT NULL constraints cannot be marked DEFERRABLE | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @4 = first token of ConstraintAttributeSpec

**condition**:

The first match in processCASbits order wins: DEFERRABLE/INITIALLY DEFERRED, then NOT ENFORCED, then ENFORCED. NOT VALID and NO INHERIT are allowed.

#### actionChecks [10]

**line**: 4324

**nonterminal**: ConstraintElem UNIQUE (4324 list form, 4340 USING INDEX form)

**message**: UNIQUE constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @10 / @3 = first token of ConstraintAttributeSpec

**condition**:

The first match in order NOT VALID, NO INHERIT, NOT ENFORCED, ENFORCED wins, whatever the textual order. DEFERRABLE and INITIALLY are allowed.

#### actionChecks [11]

**line**: 4358

**nonterminal**: ConstraintElem PRIMARY KEY (4358, 4374)

**message**: PRIMARY KEY constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @10 / @4 = first token of ConstraintAttributeSpec

**condition**: Same as UNIQUE.

#### actionChecks [12]

**line**: 4394

**nonterminal**: ConstraintElem EXCLUDE

**message**: EXCLUDE constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @10 = first token of ConstraintAttributeSpec

**condition**: Same as UNIQUE.

#### actionChecks [13]

**line**: 4423

**nonterminal**: ConstraintElem FOREIGN KEY

**message**: FOREIGN KEY constraints cannot be marked NO INHERIT

**sqlstate**: 0A000

**position**: @12 = first token of ConstraintAttributeSpec

**condition**: NO INHERIT is present; all other attributes are allowed.

#### actionChecks [14]

**line**: 4464

**nonterminal**: DomainConstraintElem CHECK

**message**: CHECK constraints cannot be marked DEFERRABLE | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @5 = first token of ConstraintAttributeSpec

**condition**:

The first match wins: DEFERRABLE/INITIALLY DEFERRED, then NOT ENFORCED, then ENFORCED. NOT VALID and NO INHERIT are accepted by the parser.

#### actionChecks [15]

**line**: 4479

**nonterminal**: DomainConstraintElem NOT NULL

**message**: NOT NULL constraints cannot be marked DEFERRABLE | NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED

**sqlstate**: 0A000

**position**: @3 = first token of ConstraintAttributeSpec

**condition**: Any attribute except NOT DEFERRABLE and INITIALLY IMMEDIATE; the first in processCASbits order is reported.


### notices (2)

#### notices [1]

**message**:

GLOBAL is deprecated in temporary table creation. SQLSTATE 01000, position @1 = GLOBAL. Emitted when OptTemp 'GLOBAL TEMPORARY' is reduced, right after TEMPORARY and before the next token is read; parsing continues.

**level**: WARNING

**line**: 3835

#### notices [2]

**message**:

GLOBAL is deprecated in temporary table creation. Same as above, for the 'GLOBAL TEMP' alternative (position GLOBAL). Emitted for every OptTemp user: TABLE, TABLE AS, SEQUENCE, VIEW.

**level**: WARNING

**line**: 3842


### crossRefs (55)

- NonReservedWord (17944)
- Iconst (17750)
- Sconst (17751)
- ColId (17930)
- ColLabel (17953)
- name (17625)
- any_name (7206) / attrs (7210)
- qualified_name (17607) - makeRangeVarFromQualifiedName/check_qualified_name
- cursor_name (13027)
- TableFuncElement (14381)
- opt_drop_behavior (1153)
- opt_set_data (10113)
- Typename (14729)
- opt_collate_clause (3086)
- opt_column_list (4496)
- columnList (4501) / columnElem (4516)
- opt_with (1228)
- where_clause (14344)
- PreparableStmt (12374)
- opt_as (11945)
- opt_boolean_or_string (1898) / NonReservedWord_or_Sconst (1963)
- NumericOnly (5155)
- OptInherit (4682)
- OptPartitionSpec (4687) / PartitionSpec - parsePartitionStrategy
- table_access_method_clause (4742)
- OptWith (4748)
- OnCommitOption (4754)
- OptTableSpace (4760)
- PartitionBoundSpec (3216) - hash bound checks
- create_generic_options (5588)
- opt_no_inherit (4487)
- opt_definition (9023) / definition (6624)
- OptConsTableSpace (4764)
- ExistingIndex (4768)
- a_expr (15215)
- b_expr (15726)
- OptParenthesizedSeqOptList (5077) / SeqOptList (5081)
- key_match (4526) - MATCH PARTIAL error
- key_actions (4570) / key_update (4621) - column-list error
- ConstraintAttributeSpec (6315) / ConstraintAttributeElem (6345)
- opt_without_overlaps (4491)
- opt_c_include (4522)
- access_method_clause (8400)
- ExclusionConstraintList (4548) / index_elem (8444) / any_operator (9251)
- OptWhereClause (4565)
- optionalPeriodName (4506)
- opt_column_and_period_list (4511)
- CreateAsStmt (4886) / create_as_target (4917) / ExecuteStmt (12389): share the CreateStmt prefix
- schema_stmt (1637): CreateStmt without CTAS
- CreateForeignTableStmt (5751): OptTableElementList, OptTypedTableElementList
- CreateDomainStmt (11857): ColQualList + SplitColQualList
- AlterDomainStmt (11870): DomainConstraint
- alter_table_cmd (2455): columnDef, TableConstraint, column_storage, column_compression, generated_when
- AlterEnumStmt (6685), RenameStmt, AlterObjectSchemaStmt, AlterTypeStmt (10516), AlterOwnerStmt: share ALTER TYPE any_name
- CreateSeqStmt (5026), ViewStmt (11526), OptNoLog (4993): share OptTemp / UNLOGGED

### tests (30)

#### tests [1]

**sql**: CREATE TABLE t (a, b) AS SELECT 1, 2

**expect**: accept

**reason**: A ColId followed by ',' or ')' after '(' selects the CTAS column list.

#### tests [2]

**sql**: CREATE TABLE t (a, b int)

**expect**: reject

**reason**: The CTAS column list is chosen at 'a ,', and later elements must be bare names: syntax error at or near "int".

#### tests [3]

**sql**: CREATE TABLE t () AS SELECT 1

**expect**: reject

**reason**: An empty list selects CreateStmt, which cannot be followed by AS: syntax error at or near "AS".

#### tests [4]

**sql**: CREATE SCHEMA s CREATE TABLE t (a)

**expect**: reject

**reason**: schema_stmt has no CTAS alternative, so columnDef needs a Typename: syntax error at or near ")".

#### tests [5]

**sql**: CREATE TABLE t (exclude int, EXCLUDE USING gist (exclude WITH =))

**expect**: accept

**reason**: EXCLUDE followed by int is a column; EXCLUDE followed by USING starts an exclusion constraint.

#### tests [6]

**sql**: CREATE TABLE if not exists (a int)

**expect**: reject

**reason**: IF NOT EXISTS is consumed and the table name is missing: syntax error at or near "(".

#### tests [7]

**sql**: CREATE TABLE t (a int GENERATED BY DEFAULT AS (1) garbage)

**expect**: reject

**reason**:

Default reductions run the action before 'garbage' is checked: ERROR 42601 'for a generated column, GENERATED ALWAYS must be specified' at BY.

#### tests [8]

**sql**: CREATE TABLE t (a text DEFAULT 'x' COLLATE "C" COLLATE "C")

**expect**: reject

**reason**:

b_expr has no COLLATE, so both are ColQualList items: 42601 'multiple COLLATE clauses not allowed' at the second COLLATE.

#### tests [9]

**sql**: CREATE TABLE t (a int DEFAULT 1 IS NULL)

**expect**: reject

**reason**: In b_expr, IS may only be followed by [NOT] DISTINCT FROM or [NOT] DOCUMENT: syntax error at or near "NULL".

#### tests [10]

**sql**: CREATE TABLE t (a int CONSTRAINT c DEFERRABLE)

**expect**: reject

**reason**: CONSTRAINT name must be followed by a ColConstraintElem, not an attribute: syntax error at or near "DEFERRABLE".

#### tests [11]

**sql**: CREATE TABLE t (a int NOT NULL NOT VALID)

**expect**: reject

**reason**: The second NOT is shifted, and ConstraintAttr has no NOT VALID: syntax error at or near "VALID".

#### tests [12]

**sql**: CREATE TABLE t (a int NOT LIKE 'x')

**expect**: reject

**reason**: The filter turns NOT into NOT_LA, which does not start a ColQualList item: syntax error at or near "NOT".

#### tests [13]

**sql**: CREATE TABLE t (a int, CHECK (a > 0) INITIALLY DEFERRED)

**expect**: reject

**reason**: processCASbits: 0A000 'CHECK constraints cannot be marked DEFERRABLE' at INITIALLY.

#### tests [14]

**sql**: CREATE TABLE t (a int, CHECK (a > 0) NOT DEFERRABLE INITIALLY IMMEDIATE, b text COLLATE "C" COLLATE "C" NOT garbage)

**expect**: reject

**reason**:

The CHECK attributes are silently accepted. NOT is shifted before SplitColQualList can run: syntax error at or near "garbage".

#### tests [15]

**sql**: CREATE TABLE t (a int, UNIQUE (a) NO INHERIT NOT VALID)

**expect**: reject

**reason**:

processCASbits tests NOT VALID before NO INHERIT: 0A000 'UNIQUE constraints cannot be marked NOT VALID' at NO (start of the attribute list).

#### tests [16]

**sql**: CREATE TABLE t (a int, UNIQUE (a) DEFERRABLE NOT DEFERRABLE)

**expect**: reject

**reason**:

The ConstraintAttributeSpec check (6315) fires per element, before processCASbits: 42601 'conflicting constraint properties' at the NOT.

#### tests [17]

**sql**: ALTER DOMAIN d ADD NOT NULL NOT VALID

**expect**: reject

**reason**:

DomainConstraintElem NOT NULL accepts no flags: 0A000 'NOT NULL constraints cannot be marked NOT VALID' at the second NOT.

#### tests [18]

**sql**: CREATE TABLE t (a int, b int, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))

**expect**: accept

**reason**: PERIOD followed by a ColId after ',' is the period clause, in both column lists.

#### tests [19]

**sql**: CREATE TABLE t (a text COMPRESSION lz4 STORAGE plain)

**expect**: reject

**reason**: STORAGE must come before COMPRESSION: syntax error at or near "STORAGE".

#### tests [20]

**sql**: CREATE TABLE t (a int) WITH (fillfactor=70) USING heap

**expect**: reject

**reason**: The trailing clauses have a fixed order (USING before WITH): syntax error at or near "USING".

#### tests [21]

**sql**: CREATE TABLE t OF typ (a WITH OPTIONS NOT NULL, b, exclude, PRIMARY KEY (a))

**expect**: accept

**reason**: columnOptions have no types; EXCLUDE followed by ',' is a column name.

#### tests [22]

**sql**: CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (modulus 4, remainder -1)

**expect**: reject

**reason**: hash_partbound_elem takes an unsigned ICONST only: syntax error at or near "-".

#### tests [23]

**sql**: CREATE GLOBAL TEMP TABLE t (a int)

**expect**: accept

**reason**: Accepted, with WARNING 'GLOBAL is deprecated in temporary table creation' at GLOBAL.

#### tests [24]

**sql**: COPY t FROM PROGRAM STDIN

**expect**: reject

**reason**: 42601 'STDIN/STDOUT not allowed with PROGRAM' with NO cursor position (@8 is the empty copy_delimiter).

#### tests [25]

**sql**: COPY t FROM PROGRAM STDIN USING DELIMITERS ','

**expect**: reject

**reason**: Same error, but the position is at USING (@8).

#### tests [26]

**sql**: COPY (SELECT 1) TO PROGRAM STDOUT

**expect**: reject

**reason**: Same error, with the position at TO (@5).

#### tests [27]

**sql**: COPY t TO STDOUT WHERE a = 1 garbage

**expect**: reject

**reason**:

CopyStmt is reduced by default before 'garbage' is checked: 42601 'WHERE clause not allowed with COPY TO' at WHERE, HINT 'Try the COPY (SELECT ... WHERE ...) TO variant.'

#### tests [28]

**sql**: COPY t TO STDOUT WHERE a = 1 = 2

**expect**: reject

**reason**: %nonassoc '=' produces an explicit error before the CopyStmt checks run: syntax error at or near "=" (the second '=').

#### tests [29]

**sql**: COPY t (a, b) FROM STDIN WITH (FORMAT JSON, HEADER match, FORCE_NOT_NULL (a, b), NULL '', DEFAULT 'x', FREEZE)

**expect**: accept

**reason**:

Exercises the FORMAT_LA alternative, ColLabel option names including reserved NULL and DEFAULT, a list argument, and an empty argument.

#### tests [30]

**sql**: ALTER TYPE a.b.c.d ADD ATTRIBUTE x int, DROP ATTRIBUTE if, DROP ATTRIBUTE IF EXISTS exists CASCADE

**expect**: reject

**reason**:

The whole command list parses ('if' as a ColId, then IF EXISTS exists). The name check then fails: 42601 'improper qualified name (too many dotted names): a.b.c.d' at 'a'.


### notes (18)

- This chunk (3311-4486) has no %prec and no conflicts resolved by token precedence (%expect 0). Every decision is an LL(k<=3) test on base_yylex-filtered token kinds plus keyword categories. No speculation or backtracking is needed; precedence matters only inside embedded a_expr, b_expr and SelectStmt (other chunks).
- Error ordering. Bison uses default reductions (LALR, 'most'). Once a production's last symbol is parsed and the current token cannot extend it, Bison reduces the production and runs its action without checking that the token is legal afterwards. So every action check here (CopyStmt, GENERATED, SplitColQualList, processCASbits, makeRangeVarFromAnyName) fires before a syntax error on the following token. RD rule: run checks as soon as the production completes, before the caller validates the follower. Conversely, commit on the first token of an optional or list element whenever Bison would shift it (NOT, INITIALLY or NO in attribute lists; NOT in ColQualList; USING in copy_delimiter); never use extra lookahead to decide that a list has ended. Only %nonassoc explicit-error tokens inside expressions pre-empt these checks.
- Locations: @n is the first token of the first non-empty RHS symbol (YYLLOC_DEFAULT, line 72). A symbol with an empty derivation has location -1, and parser_errposition(-1) reports no cursor at all. Cursor positions are 1-based character offsets (pg_mbstrlen_with_len + 1). Syntax errors quote the lookahead token's text, or say 'syntax error at end of input' at EOF.
- Filtered tokens: NOT_LA, NULLS_LA, WITH_LA and WITHOUT_LA are not ColId, ColLabel or NonReservedWord. They also do not start ColQualList, ConstraintAttributeSpec, opt_unique_null_treatment, OptWith, opt_without_overlaps or columnOptions' WITH OPTIONS. Such input errors at the keyword: 'a int NOT LIKE', 'UNIQUE NULLS FIRST', '(nulls first)' in COPY options. In this chunk only opt_with (WITH_LA) and copy_generic_opt_elem (FORMAT_LA) accept *_LA tokens; '(FORMAT JSON)' must go through the FORMAT_LA alternative.
- The CTAS-vs-CreateStmt decision after '(' exists only at top level (stmt). Inside CREATE SCHEMA ... CREATE TABLE (schema_stmt), CreateAsStmt is not an alternative. Parse the shared prefix (persistence, TABLE, IF NOT EXISTS, qualified_name) into nodes that both CreateTableStatementSyntax and CreateTableAsStatementSyntax can reuse.
- ColQualList is flat. ConstraintAttr items and COLLATE clauses are independent elements in any order and number, so the raw parser accepts e.g. 'a int DEFERRABLE', 'a int NOT ENFORCED NOT NULL' and 'a int NULL NOT NULL'; parse analysis validates them. After 'CONSTRAINT name' only a ColConstraintElem may follow. NOT VALID is never a ColQualList item, and NO INHERIT is allowed only directly after NOT NULL or CHECK (...).
- DEFAULT takes a b_expr, so AND, OR, NOT, IS NULL/TRUE, ISNULL, NOTNULL, IN, LIKE, ILIKE, SIMILAR, BETWEEN, COLLATE and AT TIME ZONE cannot appear unparenthesized. A COLLATE that follows becomes the column's collation and counts for SplitColQualList.
- Column names must be ColId, so type_func_name keywords such as BINARY, FREEZE and LIKE are not allowed. The data type, however, may be any type_function_name, including type_func_name keywords: 'a like' is column a of type like. Unreserved IF, OF, PARTITION, EXCLUDE, WITHOUT, PERIOD and STORAGE are valid names wherever a ColId is expected.
- processCASbits never rejects NOT DEFERRABLE or INITIALLY IMMEDIATE; they are silently dropped for CHECK, NOT NULL and domain constraints. Its test order is DEFERRABLE|INITIALLY DEFERRED, INITIALLY DEFERRED, NOT VALID, NO INHERIT, NOT ENFORCED, ENFORCED; the first failure wins regardless of textual order, and INITIALLY DEFERRED reports '... cannot be marked DEFERRABLE'. ConstraintAttributeSpec (6315) raises 'conflicting constraint properties' and 'constraint declared INITIALLY DEFERRED must be DEFERRABLE' (42601, at the offending element) earlier, per element.
- CreateStmt forms. Plain: '(' list ')' INHERITS? PARTITION BY? USING? (WITH reloptions | WITHOUT OIDS)? ON COMMIT? TABLESPACE?. OF any_name: no INHERITS, and the optional element list must be non-empty. PARTITION OF parent: an optional non-empty list, then a mandatory PartitionBoundSpec before PARTITION BY. 'CREATE TABLE t ()' is valid but 'OF typ ()' is not. 'WITH OIDS' errors at OIDS (regression test create_table.out).
- hash_partbound: names are NonReservedWord and are case-folded, so quoted "MODULUS" keeps its case and is then unrecognized. Values must be an unsigned ICONST (hex, octal, binary and underscored forms included); a '-' sign, or a literal that overflows int32 and is lexed as FCONST, is a syntax error. The semantic checks live in PartitionBoundSpec's action (3216ff, chunk 2): 'modulus|remainder for hash partition provided more than once' (42710, at the duplicate name), 'unrecognized hash partition bound specification "%s"' (42601, at the name), and 'modulus|remainder for hash partition must be specified' (42601, at WITH).
- COPY. Generic option names are ColLabel, so any keyword is allowed, including reserved NULL, DEFAULT and WITH. Arguments cannot be reserved words except TRUE, FALSE, ON and DEFAULT, and list arguments take only words and strings. Legacy and generic option syntaxes cannot be mixed, and WITH may stand alone ('COPY t FROM STDIN WITH WHERE x' is valid). The query form allows only TO, with no WHERE and no DELIMITERS. The grammar accepts a BINARY prefix together with a BINARY option, and STDOUT with FROM. copy_file_name must be an SCONST (including E'', dollar-quoted and filtered U& strings), not a bit-string literal.
- ALTER TYPE: decide the statement kind from the 2 tokens after any_name. Only composite-type commands may follow ','. ADD ATTRIBUTE uses TableFuncElement, so no constraints and at most one COLLATE; ALTER ATTRIBUTE has no USING clause; SET must be followed by DATA. The name check (makeRangeVarFromAnyName) runs only after the whole command list.
- qualified_name (17607) is parsed with indirection and checked when it is reduced, with the token after the name as lookahead. check_qualified_name's parser_yyerror('syntax error') therefore reports at that token: 'CREATE TABLE t[1] (a int)' gives syntax error at or near "(". A name with more than 3 parts gives 'improper qualified name (too many dotted names): ...' at the first name token. The same applies to the names in COPY, LIKE, REFERENCES and PARTITION OF.
- The GLOBAL warning is emitted when OptTemp is reduced. The state after TEMP/TEMPORARY is consistent, so this happens before the next token is even lexed, and the warning precedes any later error in the statement.
- NOT NULL has three syntaxes. As a column constraint: 'NOT NULL [NO INHERIT]', with no attributes. As a table constraint: 'NOT NULL colname attrs', where the column is mandatory. As a domain constraint: 'NOT NULL attrs', with no column; processCASbits rejects every attribute except NOT DEFERRABLE and INITIALLY IMMEDIATE.
- CST suggestions: share ConstraintAttributeSyntax between ConstraintAttr and ConstraintAttributeElem; share NotNullConstraintSyntax (optional column name) between ConstraintElem and DomainConstraintElem; represent each duplicated IF NOT EXISTS rule once, with an optional IfNotExistsSyntax; use TableElementSyntax as the single closed base for both TableElement and TypedTableElement.
- Verification status: the expected outcomes come from reading REL_19 gram.y, parser.c and scan.l, cross-checked against regression outputs: copy2.out (WHERE error at WHERE), generated_stored.out and generated_virtual.out (error at BY), domain.out (ENFORCED / NOT ENFORCED positions), constraints.out (DEFAULT 1 IN error at IN), create_table.out (WITH OIDS error at OIDS). Nothing was executed against a live PostgreSQL 19, because this session was read-only.
