# Grammar spec, chunk 03: `hash_partbound_elem` … `DomainConstraintElem`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 3](../planning/workflows/gram19-rd-spec/agents/03-spec-3-hash-partbound-elem.md) and its adversarial review [verify 3](../planning/workflows/gram19-rd-spec/agents/18-verify-3-hash-partbound-elem.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-03-nn`, `PREC-03-nn`, `CHK-03-nn`, `T-03-nnn`, `N-03-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **49 nonterminals** (gram.y lines 3311–4455), 29 decision procedures, 5 precedence entries, 15 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `hash_partbound_elem`

gram.y 3311 · role: option

- **Summary:** One 'name integer' pair inside FOR VALUES WITH (...), e.g. MODULUS 4. The name is any NonReservedWord and the value is an unsigned ICONST.
- **Node mapping:** HashPartitionBoundOptionSyntax (NameToken, ValueToken)
- **FIRST:** NonReservedWord: IDENT | unreserved | col_name | type_func_name keyword

### `hash_partbound`

gram.y 3318 · role: list

- **Summary:** Comma-separated hash bound options (at least one) inside PartitionBoundSpec FOR VALUES WITH ( ... ).
- **Node mapping:** SeparatedSyntaxList\<HashPartitionBoundOptionSyntax>
- **FIRST:** NonReservedWord

### `AlterCompositeTypeStmt`

gram.y 3336 · role: statement

- **Summary:** ALTER TYPE any_name followed by comma-separated attribute commands. The name goes through makeRangeVarFromAnyName after the whole list.
- **Node mapping:** AlterCompositeTypeStatementSyntax (AlterKeyword, TypeKeyword, AnyNameSyntax, SeparatedSyntaxList\<AlterTypeCommandSyntax>)
- **FIRST:** ALTER (then TYPE_P)

### `alter_type_cmds`

gram.y 3349 · role: list

- **Summary:** One or more alter_type_cmd separated by ','. Enum commands (ADD VALUE etc.) cannot appear.
- **Node mapping:** SeparatedSyntaxList\<AlterTypeCommandSyntax>
- **FIRST:** ADD_P | DROP | ALTER

### `alter_type_cmd`

gram.y 3354 · role: clause

- **Summary:** ADD ATTRIBUTE TableFuncElement, DROP ATTRIBUTE [IF EXISTS] ColId, or ALTER ATTRIBUTE ColId [SET DATA] TYPE Typename [COLLATE]. Each takes optional CASCADE|RESTRICT.
- **Node mapping:** AlterTypeCommandSyntax (closed): AddAttributeCommandSyntax | DropAttributeCommandSyntax | AlterAttributeTypeCommandSyntax
- **FIRST:** ADD_P | DROP | ALTER

### `ClosePortalStmt`

gram.y 3414 · role: statement

- **Summary:** CLOSE cursor_name or CLOSE ALL.
- **Node mapping:** CloseStatementSyntax (CloseKeyword, NameOrAllToken)
- **FIRST:** CLOSE

### `CopyStmt`

gram.y 3456 · role: statement

- **Summary:** COPY [BINARY] table [(cols)] FROM|TO [PROGRAM] file [delims] [WITH] options [WHERE], or COPY (query) TO [PROGRAM] file [WITH] options.
- **Node mapping:** CopyStatementSyntax (closed): CopyRelationStatementSyntax | CopyQueryStatementSyntax
- **FIRST:** COPY

### `copy_from`

gram.y 3515 · role: option

- **Summary:** Direction keyword: FROM (is_from) or TO.
- **Node mapping:** token
- **FIRST:** FROM | TO

### `opt_program`

gram.y 3520 · role: option

- **Summary:** Optional PROGRAM keyword: the file string is a shell command.
- **Node mapping:** token (optional)
- **FIRST:** PROGRAM | EMPTY

### `copy_file_name`

gram.y 3530 · role: option

- **Summary:** A string literal, or STDIN/STDOUT. Either keyword means client stdio whatever the direction.
- **Node mapping:** token
- **FIRST:** SCONST | STDIN | STDOUT

### `copy_options`

gram.y 3536 · role: clause

- **Summary:** Either legacy unseparated option keywords (possibly none) or a parenthesized generic option list.
- **Node mapping:** CopyOptionsSyntax (closed): CopyLegacyOptionListSyntax | CopyGenericOptionListSyntax
- **FIRST:** '(' | legacy option keyword | EMPTY

### `copy_opt_list`

gram.y 3541 · role: list

- **Summary:** Zero or more legacy (pre-9.0) COPY options with no separators.
- **Node mapping:** SyntaxList\<CopyLegacyOptionSyntax>
- **FIRST:** BINARY FREEZE DELIMITER NULL_P CSV JSON HEADER_P QUOTE ESCAPE FORCE ENCODING | EMPTY

### `copy_opt_item`

gram.y 3546 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** Legacy option: BINARY, FREEZE, CSV, JSON, HEADER, DELIMITER|NULL|QUOTE|ESCAPE [AS] str, ENCODING str, or FORCE QUOTE|NOT NULL|NULL with cols or \*.
- **Node mapping:** CopyLegacyOptionSyntax (closed): CopyLegacyFlagOptionSyntax | CopyLegacyStringOptionSyntax | CopyLegacyForceOptionSyntax
- **FIRST:** BINARY FREEZE DELIMITER NULL_P CSV JSON HEADER_P QUOTE ESCAPE FORCE ENCODING

### `opt_binary`

gram.y 3615 · role: option

- **Summary:** Pre-7.3 BINARY keyword between COPY and the table name (means format binary).
- **Node mapping:** token (optional)
- **FIRST:** BINARY | EMPTY

### `copy_delimiter`

gram.y 3623 · role: clause

- **Summary:** Ancient [USING] DELIMITERS 'c' clause after the file name. Table form only.
- **Node mapping:** CopyDelimitersClauseSyntax (UsingKeyword?, DelimitersKeyword, StringToken)
- **FIRST:** USING | DELIMITERS | EMPTY

### `opt_using`

gram.y 3631 · role: option

- **Summary:** Optional noise keyword USING before DELIMITERS.
- **Node mapping:** token (optional)
- **FIRST:** USING | EMPTY

### `copy_generic_opt_list`

gram.y 3637 · role: list

- **Summary:** Comma-separated generic options (at least one) inside parentheses.
- **Node mapping:** SeparatedSyntaxList\<CopyGenericOptionSyntax> inside CopyGenericOptionListSyntax('(' ... ')')
- **FIRST:** ColLabel | FORMAT_LA

### `copy_generic_opt_elem`

gram.y 3648 · role: option

- **Summary:** Option name plus optional argument. The name is any ColLabel, or FORMAT_LA (FORMAT before JSON), which also means 'format'.
- **Node mapping:** CopyGenericOptionSyntax (NameToken, CopyOptionArgumentSyntax?)
- **FIRST:** IDENT | any keyword token | FORMAT_LA

### `copy_generic_opt_arg`

gram.y 3659 · role: option

- **Summary:** Optional argument: boolean/word/string, signed number, '\*', DEFAULT, or a parenthesized list of words/strings.
- **Node mapping:** CopyOptionArgumentSyntax (closed): CopyOptionValueSyntax (one token or sign+number) | CopyOptionListArgumentSyntax; absent when empty
- **FIRST:** TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-' '\*' DEFAULT '(' | EMPTY

### `copy_generic_opt_arg_list`

gram.y 3668 · role: list

- **Summary:** One or more opt_boolean_or_string items separated by ','.
- **Node mapping:** SeparatedSyntaxList\<SyntaxToken> inside CopyOptionListArgumentSyntax
- **FIRST:** TRUE_P FALSE_P ON NonReservedWord SCONST

### `copy_generic_opt_arg_list_item`

gram.y 3680 · role: option

- **Summary:** List item: TRUE, FALSE, ON, a NonReservedWord or a string. Numbers, '\*' and DEFAULT are not allowed.
- **Node mapping:** token
- **FIRST:** TRUE_P | FALSE_P | ON | NonReservedWord | SCONST

### `CreateStmt`

gram.y 3692 · role: statement

- **Summary:** CREATE [persistence] TABLE [IF NOT EXISTS] name with (elements), OF type, or PARTITION OF parent bound, then fixed-order INHERITS/PARTITION BY/USING/WITH/ON COMMIT/TABLESPACE.
- **Node mapping:** CreateTableStatementSyntax (Persistence?, IfNotExists?, QualifiedName, Body closed: TableElementsBodySyntax | TypedTableBodySyntax | PartitionOfBodySyntax, optional clause nodes)
- **FIRST:** CREATE

### `OptTemp`

gram.y 3829 · role: option

- **Summary:** TEMP|TEMPORARY, LOCAL|GLOBAL TEMP[ORARY] (GLOBAL warns), UNLOGGED, or empty. Shared with CREATE TABLE AS, SEQUENCE and VIEW.
- **Node mapping:** TablePersistenceSyntax (ScopeKeyword?, Keyword), optional
- **FIRST:** TEMPORARY TEMP LOCAL GLOBAL UNLOGGED | EMPTY

### `OptTableElementList`

gram.y 3851 · role: list

- **Summary:** Possibly empty element list of the plain CREATE TABLE form.
- **Node mapping:** inline in TableElementsBodySyntax: '(' SeparatedSyntaxList\<TableElementSyntax> ')' (list may be empty)
- **FIRST:** ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT | EMPTY

### `OptTypedTableElementList`

gram.y 3856 · role: list

- **Summary:** Optional parenthesized, non-empty element list of the OF and PARTITION OF forms.
- **Node mapping:** TableElementListSyntax? ('(' SeparatedSyntaxList\<TableElementSyntax> ')')
- **FIRST:** '(' | EMPTY

### `TableElementList`

gram.y 3861 · role: list

- **Summary:** One or more TableElement separated by ','.
- **Node mapping:** SeparatedSyntaxList\<TableElementSyntax>
- **FIRST:** ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

### `TypedTableElementList`

gram.y 3872 · role: list

- **Summary:** One or more TypedTableElement separated by ','.
- **Node mapping:** SeparatedSyntaxList\<TableElementSyntax> (ColumnOptionsSyntax / TableConstraintSyntax only)
- **FIRST:** ColId CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

### `TableElement`

gram.y 3883 · role: clause

- **Summary:** A column definition, a LIKE clause, or a table constraint.
- **Node mapping:** TableElementSyntax (closed): ColumnDefinitionSyntax | ColumnOptionsSyntax | TableLikeClauseSyntax | TableConstraintSyntax
- **FIRST:** ColId LIKE CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

### `TypedTableElement`

gram.y 3889 · role: clause

- **Summary:** Column options without a data type, or a table constraint (typed and partition tables).
- **Node mapping:** TableElementSyntax (ColumnOptionsSyntax | TableConstraintSyntax)
- **FIRST:** ColId CONSTRAINT CHECK UNIQUE PRIMARY EXCLUDE FOREIGN NOT

### `columnDef`

gram.y 3894 · role: clause

- **Summary:** ColId Typename [STORAGE] [COMPRESSION] [OPTIONS (...)] ColQualList. SplitColQualList extracts and validates COLLATE.
- **Node mapping:** ColumnDefinitionSyntax (NameToken, TypeNameSyntax, ColumnStorageClauseSyntax?, ColumnCompressionClauseSyntax?, GenericOptionsSyntax?, SyntaxList\<ColumnQualifierSyntax>)
- **FIRST:** ColId

### `columnOptions`

gram.y 3918 · role: clause

- **Summary:** ColId [WITH OPTIONS] ColQualList, with no data type. Used for typed and partition tables.
- **Node mapping:** ColumnOptionsSyntax (NameToken, WithKeyword?, OptionsKeyword?, SyntaxList\<ColumnQualifierSyntax>)
- **FIRST:** ColId

### `column_compression`

gram.y 3958 · role: clause

- **Summary:** COMPRESSION ColId or COMPRESSION DEFAULT. Also used by ALTER COLUMN SET.
- **Node mapping:** ColumnCompressionClauseSyntax (CompressionKeyword, NameOrDefaultToken)
- **FIRST:** COMPRESSION

### `opt_column_compression`

gram.y 3963 · role: option

- **Summary:** Optional column_compression; must come after STORAGE.
- **Node mapping:** inline optional ColumnCompressionClauseSyntax in ColumnDefinitionSyntax
- **FIRST:** COMPRESSION | EMPTY

### `column_storage`

gram.y 3968 · role: clause

- **Summary:** STORAGE ColId or STORAGE DEFAULT. Also used by ALTER COLUMN SET.
- **Node mapping:** ColumnStorageClauseSyntax (StorageKeyword, NameOrDefaultToken)
- **FIRST:** STORAGE

### `opt_column_storage`

gram.y 3973 · role: option

- **Summary:** Optional column_storage; must come before COMPRESSION.
- **Node mapping:** inline optional ColumnStorageClauseSyntax in ColumnDefinitionSyntax
- **FIRST:** STORAGE | EMPTY

### `ColQualList`

gram.y 3978 · role: list

- **Summary:** Zero or more column constraints, constraint attributes and COLLATE clauses, unseparated, in any order.
- **Node mapping:** SyntaxList\<ColumnQualifierSyntax>
- **FIRST:** CONSTRAINT NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES DEFERRABLE INITIALLY ENFORCED COLLATE | EMPTY

### `ColConstraint`

gram.y 3983 · role: clause

- **Summary:** [CONSTRAINT name] ColConstraintElem, a free-standing ConstraintAttr, or COLLATE any_name.
- **Node mapping:** ColumnQualifierSyntax (closed): ColumnConstraintSyntax (ConstraintNameSyntax?, ColumnConstraintElementSyntax) | ConstraintAttributeSyntax | CollateClauseSyntax
- **FIRST:** CONSTRAINT NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES DEFERRABLE INITIALLY ENFORCED COLLATE

### `ColConstraintElem`

gram.y 4025 · role: clause

- **Summary:** NOT NULL [NO INHERIT], NULL, UNIQUE.., PRIMARY KEY.., CHECK(expr) [NO INHERIT], DEFAULT b_expr, GENERATED identity/expression, or REFERENCES.
- **Node mapping:** ColumnConstraintElementSyntax (closed): NotNull/Null/Unique/PrimaryKey/Check/Default/Identity/Generated/References + 'ColumnConstraintSyntax'
- **FIRST:** NOT NULL_P UNIQUE PRIMARY CHECK DEFAULT GENERATED REFERENCES

### `opt_unique_null_treatment`

gram.y 4150 · role: option

- **Summary:** NULLS DISTINCT, NULLS NOT DISTINCT, or empty (= distinct). Also used by CREATE INDEX and the UNIQUE predicate.
- **Node mapping:** NullsDistinctClauseSyntax? (NullsKeyword, NotKeyword?, DistinctKeyword)
- **FIRST:** NULLS_P | EMPTY

### `generated_when`

gram.y 4156 · role: option

- **Summary:** ALWAYS or BY DEFAULT. Shared with the ALTER COLUMN identity commands.
- **Node mapping:** GeneratedWhenSyntax (AlwaysKeyword | ByKeyword DefaultKeyword)
- **FIRST:** ALWAYS | BY

### `opt_virtual_or_stored`

gram.y 4161 · role: option

- **Summary:** STORED, VIRTUAL, or empty (= virtual).
- **Node mapping:** token (optional)
- **FIRST:** STORED | VIRTUAL | EMPTY

### `ConstraintAttr`

gram.y 4182 · role: option

- **Summary:** Free-standing [NOT] DEFERRABLE, INITIALLY DEFERRED|IMMEDIATE, or [NOT] ENFORCED inside ColQualList. Attached and validated later, in parse analysis.
- **Node mapping:** ConstraintAttributeSyntax (NotKeyword? / InitiallyKeyword?, Keyword), shared with ConstraintAttributeElem
- **FIRST:** DEFERRABLE NOT INITIALLY ENFORCED

### `TableLikeClause`

gram.y 4234 · role: clause

- **Summary:** LIKE qualified_name followed by INCLUDING/EXCLUDING options.
- **Node mapping:** TableLikeClauseSyntax (LikeKeyword, QualifiedNameSyntax, SyntaxList\<TableLikeOptionSyntax>)
- **FIRST:** LIKE

### `TableLikeOptionList`

gram.y 4246 · role: list

- **Summary:** Zero or more INCLUDING|EXCLUDING option pairs, in any order, repeats allowed (bitmask).
- **Node mapping:** SyntaxList\<TableLikeOptionSyntax> (IncludingOrExcludingKeyword, OptionKeyword)
- **FIRST:** INCLUDING | EXCLUDING | EMPTY

### `TableLikeOption`

gram.y 4252 · role: option

- **Summary:** COMMENTS, COMPRESSION, CONSTRAINTS, DEFAULTS, IDENTITY, GENERATED, INDEXES, STATISTICS, STORAGE or ALL.
- **Node mapping:** token
- **FIRST:** COMMENTS COMPRESSION CONSTRAINTS DEFAULTS IDENTITY_P GENERATED INDEXES STATISTICS STORAGE ALL

### `TableConstraint`

gram.y 4270 · role: clause

- **Summary:** [CONSTRAINT name] ConstraintElem. Used in CREATE TABLE element lists and in ALTER TABLE ADD.
- **Node mapping:** TableConstraintSyntax (ConstraintNameSyntax?, TableConstraintElementSyntax)
- **FIRST:** CONSTRAINT CHECK NOT UNIQUE PRIMARY EXCLUDE FOREIGN

### `ConstraintElem`

gram.y 4282 · role: clause

- **Summary:** CHECK, NOT NULL col, UNIQUE/PRIMARY KEY (cols | USING INDEX), EXCLUDE, FOREIGN KEY. Each ends with ConstraintAttributeSpec checked by processCASbits.
- **Node mapping:** TableConstraintElementSyntax (closed): CheckConstraintSyntax | NotNullConstraintSyntax | UniqueConstraintSyntax | PrimaryKeyConstraintSyntax | ExclusionConstraintSyntax | ForeignKeyConstraintSyntax
- **FIRST:** CHECK NOT UNIQUE PRIMARY EXCLUDE FOREIGN

### `DomainConstraint`

gram.y 4443 · role: clause

- **Summary:** [CONSTRAINT name] DomainConstraintElem, used only by ALTER DOMAIN ... ADD.
- **Node mapping:** TableConstraintSyntax reused (element restricted to Check / NotNull without column)
- **FIRST:** CONSTRAINT CHECK NOT

### `DomainConstraintElem`

gram.y 4455 · role: clause

- **Summary:** CHECK (expr) attrs, or NOT NULL attrs with no column name.
- **Node mapping:** CheckConstraintSyntax | NotNullConstraintSyntax (ColumnName absent)
- **FIRST:** CHECK NOT

## Decision procedures

### DP-03-01 · CreateStmt vs CreateAsStmt (4886) / ExecuteStmt CTAS (12397) · gram.y 3692

*Corrected by review item R-03-OC-2, R-03-OC-6.*

- **Problem:** All share the prefix CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name. They diverge only at the token after the name.
- **Lookahead:** k=1 after the name (k=3 counting the '(' case)
- **Procedure:** Parse OptTemp, TABLE, IF NOT EXISTS (see the IF NOT EXISTS entry) and qualified_name once; the name's own checks fire here. Then switch on cur. '(' -> see the element-list-vs-CTAS entry. OF -> typed form. PARTITION -> PARTITION OF form. AS|USING|WITH|WITHOUT|ON|TABLESPACE -> create_as_target tail, then AS followed by EXECUTE (ExecuteStmt) or a SelectStmt. Anything else -> syntax error at cur. There are three contexts: stmt allows both forms; inside CREATE SCHEMA (schema_stmt) only CreateStmt, so only '(' / OF / PARTITION are legal; inside EXPLAIN (ExplainableStmt) only CreateAsStmt/ExecuteStmt (DP-03-29).
- **Examples:**
  - CREATE TABLE t USING heap AS SELECT 1
  - CREATE TABLE t AS EXECUTE p(1)
  - CREATE SCHEMA s CREATE TABLE t AS SELECT 1  -- error at AS

### DP-03-02 · CreateStmt IF NOT EXISTS · gram.y 3712

- **Problem:** IF_P is unreserved, so it can be the table name. Bison shifts IF and decides on the next token.
- **Lookahead:** k=2
- **Procedure:** If cur==IF_P and peek==NOT: consume IF and NOT, require EXISTS (otherwise error at the token after NOT), then parse qualified_name. Otherwise parse qualified_name with IF as a ColId. EXISTS is col_name, so after IF NOT EXISTS it may itself be the name.
- **Examples:**
  - CREATE TABLE if (a int)
  - CREATE TABLE IF NOT EXISTS exists (a int)
  - CREATE TABLE if not exists (a int)  -- error at (

### DP-03-03 · OptTableElementList vs create_as_target opt_column_list · gram.y 3692

*Corrected by review item R-03-OC-2.*

- **Problem:** At top level, '(' after the name starts either CreateStmt's element list or the CTAS column list. LALR reduces columnElem only when the ColId is followed by ',' or ')'.
- **Lookahead:** k=2 after '('
- **Procedure:** Let t0=cur and t1=peek after '('. t0==')' -> CreateStmt (empty list). t0 in {LIKE, CONSTRAINT, CHECK, UNIQUE, PRIMARY, FOREIGN, NOT} -> CreateStmt. t0==EXCLUDE: t1 in {'(', USING} -> CreateStmt; t1 in {',', ')'} -> CTAS; otherwise CreateStmt with a column named exclude. t0 in ColId: t1 in {',', ')'} -> CTAS column list (later elements are bare ColIds only); otherwise CreateStmt columnDef. Any other t0 -> syntax error at t0. The decision is final. This three-way decision applies only in the stmt context: schema_stmt allows CreateStmt only, and inside EXPLAIN (ExplainableStmt) '(' starts the CTAS column list only (DP-03-29).
- **Examples:**
  - CREATE TABLE t (a, b) AS SELECT 1, 2
  - CREATE TABLE t (a, b int)  -- error at int
  - CREATE TABLE t () AS SELECT 1  -- error at AS

### DP-03-04 · OptTemp (CREATE dispatch) · gram.y 3829

*Corrected by review item R-03-REF-1.*

- **Problem:** OptTemp is a shared prefix of CreateStmt, CreateAsStmt, CreateSeqStmt (5026) and ViewStmt (11526). UNLOGGED also starts OptNoLog (4993) of CREATE MATERIALIZED VIEW. LOCAL and GLOBAL need a second token. Only ViewStmt has the form CREATE OR REPLACE OptTemp (11540, 11573).
- **Lookahead:** k=2
- **Procedure:** Record whether OR REPLACE was consumed. Without OR REPLACE: TEMP|TEMPORARY -> OptTemp. LOCAL|GLOBAL -> the next token must be TEMP|TEMPORARY (otherwise error at it); for GLOBAL, emit the WARNING right after that token. UNLOGGED -> if peek==MATERIALIZED it is OptNoLog (matview), else OptTemp. Otherwise empty. Then dispatch on TABLE|SEQUENCE|VIEW|RECURSIVE; after a non-empty OptTemp any other token is a syntax error at that token. With OR REPLACE, a non-empty OptTemp (TEMP, TEMPORARY, LOCAL/GLOBAL TEMP[ORARY] with the GLOBAL warning, or UNLOGGED, never OptNoLog) must be followed by VIEW or RECURSIVE. Any other token (TABLE, SEQUENCE, MATERIALIZED, FUNCTION, ...) is a syntax error at that token. With an empty OptTemp, the normal CREATE OR REPLACE dispatch applies.
- **Examples:**
  - CREATE LOCAL TEMPORARY TABLE t (a int)
  - CREATE UNLOGGED MATERIALIZED VIEW v AS SELECT 1
  - CREATE GLOBAL TEMP SEQUENCE s
  - `CREATE OR REPLACE TEMP TABLE t (a int)`  -- error at TABLE (@24); likewise `CREATE OR REPLACE TEMP SEQUENCE s` fails at SEQUENCE
  - `CREATE OR REPLACE UNLOGGED MATERIALIZED VIEW v AS SELECT 1`  -- error at MATERIALIZED (@28)

### DP-03-05 · TableElement / TypedTableElement · gram.y 3883

*Corrected by review item R-03-OC-3.*

- **Problem:** EXCLUDE is unreserved: it may be a column name (ColId) or the start of an exclusion ConstraintElem. Bison reduces it to ColId unless USING or '(' follows.
- **Lookahead:** k=2 for EXCLUDE, otherwise k=1
- **Procedure:** LIKE -> TableLikeClause (in TypedTableElement: syntax error at LIKE). CONSTRAINT|CHECK|UNIQUE|PRIMARY|FOREIGN|NOT -> TableConstraint. EXCLUDE: peek in {'(', USING} -> TableConstraint, otherwise a column. Other ColId -> columnDef (TableElement) or columnOptions (TypedTableElement). Anything else -> syntax error at cur. NOT_LA is not a start token (error at 'NOT'). Neither are NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA: ColId tests use the filtered kinds, so an unreserved column name followed by its lookahead partner fails at the name (`CREATE TABLE t (format json)` and `CREATE TABLE t (a int, format json)` -> error at "format"; `CREATE TABLE t (nulls first)` -> error at "nulls"; `CREATE TABLE t (a int, without time)` -> error at "without"), while `CREATE TABLE t OF typ (format WITH OPTIONS NOT NULL)` is fine. The same rule applies to CREATE FOREIGN TABLE and ALTER TABLE ADD.
- **Examples:**
  - CREATE TABLE t (exclude int, EXCLUDE USING gist (exclude WITH =))
  - CREATE TABLE t OF typ (exclude, EXCLUDE (a WITH =))
  - CREATE FOREIGN TABLE f (exclude text) SERVER s

### DP-03-06 · columnOptions · gram.y 3918

- **Problem:** ColId [WITH OPTIONS] ColQualList. WITH is reserved, so it cannot start ColQualList.
- **Lookahead:** k=1
- **Procedure:** After the ColId: if cur==WITH, consume WITH, require OPTIONS, then parse ColQualList; otherwise parse ColQualList directly. WITH_LA (WITH before TIME/ORDINALITY) is not accepted: the element ends and the caller reports the error at 'WITH'. No data type is allowed.
- **Examples:**
  - CREATE TABLE t OF typ (a WITH OPTIONS DEFAULT 1)
  - CREATE TABLE p1 PARTITION OF p (a NOT NULL) DEFAULT
  - CREATE TABLE t OF typ (a int)  -- error at int

### DP-03-07 · columnDef optional chain · gram.y 3894

- **Problem:** Four optional parts follow Typename in a fixed order. A keyword out of order ends the earlier parts.
- **Lookahead:** k=1
- **Procedure:** After Typename: STORAGE -> (DEFAULT | ColId); then COMPRESSION -> (DEFAULT | ColId); then OPTIONS -> '(' generic_option_list ')'; then the ColQualList loop. Each is a single-token test. A STORAGE, COMPRESSION or OPTIONS appearing later is a syntax error at that keyword. Run the SplitColQualList check right after the list, before looking at the follower.
- **Examples:**
  - CREATE TABLE t (a text STORAGE external COMPRESSION pglz COLLATE "C")
  - CREATE TABLE t (a text COMPRESSION lz4 STORAGE plain)  -- error at STORAGE
  - CREATE TABLE t (a text STORAGE DEFAULT COMPRESSION DEFAULT)

### DP-03-08 · ColQualList / ColConstraint · gram.y 3978

- **Problem:** The list is unseparated and ends at any non-start token. NOT starts NOT NULL, NOT DEFERRABLE or NOT ENFORCED. CONSTRAINT name restricts what may follow.
- **Lookahead:** k=1 (the k=2 NOT choice is resolved after consuming NOT)
- **Procedure:** Loop while cur is in {CONSTRAINT, NOT, NULL_P, UNIQUE, PRIMARY, CHECK, DEFAULT, GENERATED, REFERENCES, DEFERRABLE, INITIALLY, ENFORCED, COLLATE}. Commit on that first token; never peek further to decide the list has ended. NOT: consume it; NULL_P -> NOT NULL [NO INHERIT]; DEFERRABLE|ENFORCED -> ConstraintAttr; anything else -> syntax error at that token. INITIALLY -> DEFERRED|IMMEDIATE. CONSTRAINT name -> a ColConstraintElem start must follow (NOT only with NULL); DEFERRABLE, INITIALLY, ENFORCED or COLLATE there is an error at that token. NOT_LA does not start an element.
- **Examples:**
  - CREATE TABLE t (a int NOT NULL NOT DEFERRABLE)
  - CREATE TABLE t (a int CONSTRAINT c DEFERRABLE)  -- error at DEFERRABLE
  - CREATE TABLE t (a int NOT NULL NOT VALID)  -- error at VALID

### DP-03-09 · ColConstraintElem GENERATED · gram.y 4095

- **Problem:** The identity form and the generated-expression form share the prefix GENERATED generated_when AS.
- **Lookahead:** k=1 after AS
- **Procedure:** Consume GENERATED, then generated_when (ALWAYS, or BY followed by a required DEFAULT), then AS. Next token IDENTITY_P -> optional '(' SeqOptList ')'. Next token '(' -> a_expr ')' and optional STORED|VIRTUAL, then raise the BY DEFAULT check immediately. Anything else -> syntax error at cur.
- **Examples:**
  - CREATE TABLE t (a int GENERATED BY DEFAULT AS IDENTITY (START WITH 10))
  - CREATE TABLE t (a int, b int GENERATED ALWAYS AS (a \* 2) STORED)
  - CREATE TABLE t (a int GENERATED BY DEFAULT AS (1))  -- generated-column error at BY

### DP-03-10 · ColConstraintElem DEFAULT b_expr · gram.y 4085

*Corrected by review item R-03-REF-2, R-03-OC-4.*

- **Problem:** The default is a b_expr. Tokens that would continue an a_expr (AND, OR, IN, LIKE, BETWEEN, COLLATE, AT) must end it instead. IS does not end it: b_expr shifts IS, so 'DEFAULT 1 IS NULL' errors at NULL.
- **Lookahead:** k=1 (k=2 after IS)
- **Procedure:** Parse b_expr with b_expr-only precedence climbing: TYPECAST, unary +/- (UMINUS), ^, \* / %, + -, Op/qual_Op (qual_Op includes OPERATOR(...)), comparisons (%nonassoc), infix IS [NOT] DISTINCT FROM (%nonassoc IS) and postfix IS [NOT] DOCUMENT. In the b_expr climbing loop, IS [NOT] DOCUMENT is a postfix operator at IS precedence. It wraps the current left operand and clears any pending non-associativity state, and the loop then continues with any operator of sufficient precedence (IS, comparisons, + - \* / % ^, Op/qual_Op, TYPECAST). Raise non-associativity errors only in two cases. (a) The right operand of an infix comparison (\< > = \<= >= \<>/!=) is complete and the next token is another comparison: error at that token. (b) The right operand of an infix IS [NOT] DISTINCT FROM is complete and the next token is IS: error at IS. After IS [NOT], only DISTINCT or DOCUMENT is legal (error at the token otherwise). Higher-precedence operators after IS DISTINCT FROM's right operand bind into it: 'DEFAULT 1 IS DISTINCT FROM 2 = 3' is accepted. Return at the first token that does not continue the b_expr; ColQualList continues from there (a following COLLATE becomes the column collation).
- **Examples:**
  - CREATE TABLE t (a text DEFAULT 'x' COLLATE "C" NOT NULL)
  - CREATE TABLE t (b bool DEFAULT 1 IN (1, 2))  -- error at IN
  - CREATE TABLE t (a int DEFAULT 1 IS NULL)  -- error at NULL
  - `CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT)` and `CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3)`  -- both accepted
  - `CREATE TABLE t (a int DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT)`  -- error at the 2nd IS (@52); `DEFAULT 1 IS DOCUMENT IS DISTINCT FROM 2 IS DOCUMENT` errors at the 3rd IS
  - `DEFAULT 1 OPERATOR(pg_catalog.+) 2 NOT NULL` (a column's ColQualList)  -- accepted

### DP-03-11 · ColConstraintElem UNIQUE / PRIMARY KEY · gram.y 4046

- **Problem:** NULLS [NOT] DISTINCT, WITH definition and USING INDEX TABLESPACE are optional, in fixed order. There is no column-list or ExistingIndex form here.
- **Lookahead:** k=1
- **Procedure:** UNIQUE: if cur==NULLS_P, consume NULLS, optional NOT, DISTINCT. PRIMARY: KEY is required. Then WITH -> definition. Then USING -> INDEX, TABLESPACE, name ('USING INDEX name' is an error at the name). NULLS_LA ('NULLS FIRST/LAST') is not accepted: the element ends and the error is reported later at 'NULLS'.
- **Examples:**
  - CREATE TABLE t (a int UNIQUE NULLS NOT DISTINCT WITH (fillfactor=70) USING INDEX TABLESPACE ts)
  - CREATE TABLE t (a int PRIMARY KEY)
  - CREATE TABLE t (a int UNIQUE USING INDEX foo)  -- error at foo

### DP-03-12 · ColConstraintElem REFERENCES (key_match / key_actions) · gram.y 4130

- **Problem:** An optional column list, an optional MATCH and up to two ON clauses in either order. ON is shared by UPDATE and DELETE.
- **Lookahead:** k=2 (ON x)
- **Procedure:** REFERENCES qualified_name; '(' -> columnList ')'. MATCH -> FULL|PARTIAL|SIMPLE (PARTIAL raises 0A000 at MATCH, chunk 4). ON -> UPDATE|DELETE then key_action. A second ON must introduce the other kind; repeating the same kind is an error at the second UPDATE/DELETE. key_action is NO ACTION | RESTRICT | CASCADE | SET NULL|DEFAULT ['(' cols ')'].
- **Examples:**
  - CREATE TABLE t (a int REFERENCES p (id) MATCH FULL ON DELETE SET NULL (a) ON UPDATE CASCADE)
  - CREATE TABLE t (a int REFERENCES p ON UPDATE CASCADE ON UPDATE CASCADE)  -- error at 2nd UPDATE

### DP-03-13 · TableConstraint / ConstraintElem dispatch · gram.y 4270

- **Problem:** The CONSTRAINT name prefix is optional. UNIQUE and PRIMARY KEY each have a column-list form and a USING INDEX (ExistingIndex) form.
- **Lookahead:** k=1
- **Procedure:** CONSTRAINT -> name (ColId), then a ConstraintElem start is required. CHECK '(' a_expr ')'. NOT -> NULL -> ColId (the column name is mandatory). UNIQUE: NULLS_P -> null treatment, then '(' is required; '(' -> list form; USING -> INDEX name. PRIMARY KEY: '(' or USING. EXCLUDE. FOREIGN KEY '('. Anything else -> error at cur. Every form ends with ConstraintAttributeSpec followed by processCASbits.
- **Examples:**
  - CREATE TABLE t (a int, CONSTRAINT nn NOT NULL a NO INHERIT)
  - CREATE TABLE t (a int, UNIQUE USING INDEX i DEFERRABLE)
  - CREATE TABLE t (a int, UNIQUE NULLS NOT DISTINCT USING INDEX i)  -- error at USING

### DP-03-14 · columnList opt_without_overlaps (UNIQUE / PRIMARY KEY) · gram.y 4310

- **Problem:** WITHOUT is unreserved, so it is a valid column name, and it also starts WITHOUT OVERLAPS.
- **Lookahead:** k=1
- **Procedure:** Parse a ColId, then loop. ',' -> another ColId (any ColId, including WITHOUT and PERIOD). WITHOUT -> consume, require OVERLAPS, then ')'. ')' -> end. Anything else -> error. WITHOUT_LA (WITHOUT before TIME) is an error at 'WITHOUT'.
- **Examples:**
  - CREATE TABLE t (a int, p tsrange, PRIMARY KEY (a, p WITHOUT OVERLAPS))
  - CREATE TABLE t (without int UNIQUE, UNIQUE (without))
  - CREATE TABLE t (a int, UNIQUE (a, without overlaps))  -- error at overlaps

### DP-03-15 · FOREIGN KEY optionalPeriodName / opt_column_and_period_list · gram.y 4399

- **Problem:** After ',', PERIOD may be a column named period or the start of the PERIOD clause.
- **Lookahead:** k=2
- **Procedure:** In the FK '(' list and in the REFERENCES '(' list: after ',', if cur==PERIOD and peek is a ColId, consume PERIOD and the ColId, then require ')'. Otherwise parse a columnElem.
- **Examples:**
  - CREATE TABLE t (a int, b int, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))
  - CREATE TABLE t (a int, period int, FOREIGN KEY (a, period) REFERENCES p)
  - CREATE TABLE t (a int, FOREIGN KEY (a, PERIOD b, c) REFERENCES p)  -- error at ','

### DP-03-16 · ConstraintAttributeSpec (after ConstraintElem / DomainConstraintElem) · gram.y 4283

- **Problem:** An unseparated attribute list. NOT, INITIALLY and NO need a second token; any other token ends the list.
- **Lookahead:** k=1 (commit on the first token)
- **Procedure:** Loop: NOT -> DEFERRABLE|VALID|ENFORCED (otherwise error at that token); DEFERRABLE; INITIALLY -> IMMEDIATE|DEFERRED; NO -> INHERIT; ENFORCED; any other token -> stop. After each element apply the conflict checks from 6315 (42601 at that element). After the loop call processCASbits immediately, before examining the follower.
- **Examples:**
  - CREATE TABLE t (a int, CHECK (a > 0) NO INHERIT NOT VALID)
  - CREATE TABLE t (a int, CHECK (a > 0) NOT NULL)  -- error at NULL
  - ALTER DOMAIN d ADD CHECK (VALUE > 0) NOT VALID

### DP-03-17 · ConstraintElem EXCLUDE tail · gram.y 4379

- **Problem:** Several optional parts follow the element list. USING appears both as the access method (before '(') and in USING INDEX TABLESPACE (after ')').
- **Lookahead:** k=1
- **Procedure:** EXCLUDE; USING -> name (access method); '(' ExclusionConstraintList ')'; INCLUDE '(' columnList ')'; WITH definition; USING INDEX TABLESPACE name; WHERE '(' a_expr ')' (parentheses are mandatory); ConstraintAttributeSpec. Each optional part is a single-token test, in this order.
- **Examples:**
  - CREATE TABLE t (c circle, EXCLUDE USING gist (c WITH &&) INCLUDE (c) WHERE (c IS NOT NULL) DEFERRABLE)
  - CREATE TABLE t (a int, EXCLUDE (a WITH =) WHERE a > 0)  -- error at a

### DP-03-18 · TableLikeOptionList · gram.y 4246

- **Problem:** Unseparated INCLUDING/EXCLUDING pairs.
- **Lookahead:** k=1
- **Procedure:** Loop while cur is INCLUDING or EXCLUDING: consume it, then require one of COMMENTS|COMPRESSION|CONSTRAINTS|DEFAULTS|IDENTITY_P|GENERATED|INDEXES|STATISTICS|STORAGE|ALL (otherwise error at that token).
- **Examples:**
  - CREATE TABLE t (LIKE s INCLUDING ALL EXCLUDING INDEXES, c int)
  - CREATE TABLE t (LIKE s INCLUDING)  -- error at )

### DP-03-19 · CreateStmt trailing clauses / OF / PARTITION OF bodies · gram.y 3692

- **Problem:** Optional clauses come in a fixed order, and each form allows a different subset.
- **Lookahead:** k=1
- **Procedure:** Plain form: '(' list ')' [INHERITS (..)] [PARTITION BY ..] [USING name] [WITH reloptions | WITHOUT OIDS] [ON COMMIT DROP | DELETE ROWS | PRESERVE ROWS] [TABLESPACE name]. OF any_name ['(' typed list ')'], then the same clauses without INHERITS. PARTITION OF qualified_name ['(' typed list ')'], then PartitionBoundSpec (FOR VALUES ... | DEFAULT, mandatory), then the same clauses without INHERITS. Test each clause by its first token in order; an out-of-order clause is a syntax error at its keyword. WITH must be a plain WITH followed by '('; WITH_LA and WITHOUT_LA are errors at the keyword.
- **Examples:**
  - CREATE TABLE t (a int) INHERITS (p) PARTITION BY LIST (a) USING heap WITH (fillfactor=70) ON COMMIT DROP TABLESPACE ts
  - CREATE TABLE t (a int) WITH (fillfactor=70) USING heap  -- error at USING
  - CREATE TABLE p1 PARTITION OF p  -- error at end of input

### DP-03-20 · CopyStmt dispatch · gram.y 3456

- **Problem:** Table form vs query form. The BINARY prefix is a type_func_name keyword, so it is never a table name.
- **Lookahead:** k=1
- **Procedure:** After COPY: '(' -> query form: PreparableStmt ')' TO (FROM is an error at FROM) [PROGRAM] file [WITH|WITH_LA] options, then check AC4. BINARY -> opt_binary, then qualified_name. ColId -> qualified_name. Anything else -> error at cur. Table form: optional '(' columnList ')', FROM|TO, [PROGRAM], SCONST|STDIN|STDOUT, then the delimiter/WITH/options/WHERE sequence, then checks AC2 and AC3 before the end-of-statement check.
- **Examples:**
  - COPY BINARY t FROM STDIN
  - COPY (SELECT 1) TO STDOUT WITH (FORMAT csv)
  - COPY (SELECT 1) FROM STDIN  -- error at FROM

### DP-03-21 · copy_delimiter / opt_with / copy_options / where_clause · gram.y 3457

- **Problem:** Up to four optional parts follow the file name. The legacy option list is unseparated and may be empty.
- **Lookahead:** k=1
- **Procedure:** USING -> DELIMITERS is required; DELIMITERS -> SCONST. Then optional WITH or WITH_LA. Then '(' -> copy_generic_opt_list ')'; otherwise loop legacy items while cur is in {BINARY, FREEZE, DELIMITER, NULL_P, CSV, JSON, HEADER_P, QUOTE, ESCAPE, FORCE, ENCODING}. Then WHERE a_expr (table form only). The legacy and generic forms cannot be combined.
- **Examples:**
  - COPY t FROM STDIN USING DELIMITERS '|' WITH NULL AS '' CSV HEADER
  - COPY t FROM STDIN WITH WHERE a > 0
  - COPY t TO STDOUT CSV (FORMAT csv)  -- error at (

### DP-03-22 · copy_opt_item FORCE · gram.y 3583

- **Problem:** FORCE QUOTE, FORCE NOT NULL and FORCE NULL each take a column list or '\*'.
- **Lookahead:** k=2-3
- **Procedure:** FORCE, then one of: QUOTE; NOT (a plain NOT, because NULL follows) then NULL_P; or NULL_P. Then '\*' or a columnList (comma-separated ColIds; the list ends at the first token that is not ','). Any other token after FORCE or FORCE NOT is an error at that token.
- **Examples:**
  - COPY t TO STDOUT CSV FORCE QUOTE \*
  - COPY t FROM STDIN CSV FORCE NOT NULL a, b FORCE NULL c
  - COPY t TO STDOUT CSV FORCE a  -- error at a

### DP-03-23 · copy_generic_opt_elem / copy_generic_opt_arg · gram.y 3648

- **Problem:** The option name accepts every keyword (ColLabel) plus FORMAT_LA. The argument is optional and has several shapes.
- **Lookahead:** k=1 (k=2 for signed numbers)
- **Procedure:** Name: IDENT or any keyword token, or FORMAT_LA. NOT_LA, NULLS_LA, WITH_LA and WITHOUT_LA are not ColLabel (error). Argument: TRUE_P|FALSE_P|ON|NonReservedWord|SCONST -> word; ICONST|FCONST -> number; '+'|'-' -> then ICONST|FCONST is required; '\*'; DEFAULT; '(' -> one or more of TRUE_P|FALSE_P|ON|NonReservedWord|SCONST separated by ',', then ')'; ',' or ')' -> no argument; any other token -> syntax error at it.
- **Examples:**
  - COPY t TO STDOUT (FORMAT JSON)
  - COPY t FROM STDIN (format csv, null '', default 'x', force_null \*, header)
  - COPY t FROM STDIN (force_null (a, 1))  -- error at 1

### DP-03-24 · AlterCompositeTypeStmt vs other ALTER TYPE statements · gram.y 3336

*Corrected by review item R-03-OC-5.*

- **Problem:** ALTER TYPE any_name also starts AlterEnumStmt (6685), RenameStmt (10084/10094), AlterObjectSchemaStmt (10458), AlterTypeStmt (10516) and AlterOwnerStmt (10659). ADD and DROP need the second token.
- **Lookahead:** k=2
- **Procedure:** After any_name: ADD -> peek ATTRIBUTE: composite; VALUE_P: enum; otherwise error at the peeked token after consuming ADD. DROP -> ATTRIBUTE: composite; VALUE_P: enum DROP VALUE (AlterEnumStmt 6685ff, whose action always raises 0A000 'dropping an enum value is not implemented' at @4 = DROP once the Sconst is parsed, so `ALTER TYPE t DROP VALUE 'x'` is always rejected, unlike ADD VALUE); otherwise error. ALTER -> composite (ATTRIBUTE required). RENAME -> TO|ATTRIBUTE|VALUE_P. SET -> SCHEMA|'('. OWNER -> TO. Anything else -> error at cur. After ',' only ADD ATTRIBUTE, DROP ATTRIBUTE or ALTER ATTRIBUTE may follow.
- **Examples:**
  - ALTER TYPE t ADD ATTRIBUTE a int CASCADE, ALTER ATTRIBUTE b SET DATA TYPE text COLLATE "C"
  - ALTER TYPE t ADD VALUE 'x'
  - ALTER TYPE t ADD ATTRIBUTE a int, ADD VALUE 'x'  -- error at VALUE

### DP-03-25 · alter_type_cmd DROP ATTRIBUTE [IF EXISTS] · gram.y 3366

- **Problem:** IF_P is unreserved, so 'DROP ATTRIBUTE if' drops an attribute named if.
- **Lookahead:** k=2
- **Procedure:** After DROP ATTRIBUTE: if cur==IF_P and peek==EXISTS, parse IF EXISTS and then a ColId. Otherwise parse a ColId (IF allowed). Then optional CASCADE|RESTRICT.
- **Examples:**
  - ALTER TYPE t DROP ATTRIBUTE if
  - ALTER TYPE t DROP ATTRIBUTE IF EXISTS exists RESTRICT
  - ALTER TYPE t DROP ATTRIBUTE IF EXISTS  -- error at end of input

### DP-03-26 · ClosePortalStmt · gram.y 3414

- **Problem:** CLOSE ALL vs CLOSE name. ALL is reserved, so one token decides.
- **Lookahead:** k=1
- **Procedure:** After CLOSE: ALL -> CLOSE ALL; ColId -> cursor name; anything else -> syntax error at cur.
- **Examples:**
  - CLOSE ALL
  - CLOSE c
  - CLOSE ALL c  -- error at c

### DP-03-27 · DomainConstraint / DomainConstraintElem · gram.y 4443

- **Problem:** Same shape as TableConstraint, but NOT NULL takes no column name and only CHECK and NOT NULL exist.
- **Lookahead:** k=1
- **Procedure:** Optional CONSTRAINT name. Then CHECK '(' a_expr ')', or NOT followed by a required NULL_P (otherwise error). Then ConstraintAttributeSpec and processCASbits.
- **Examples:**
  - ALTER DOMAIN d ADD CONSTRAINT c CHECK (VALUE > 0) NOT VALID
  - ALTER DOMAIN d ADD NOT NULL
  - ALTER DOMAIN d ADD NOT NULL x  -- error at x

### DP-03-28 · hash_partbound · gram.y 3318

- **Problem:** No ambiguity beyond token categories.
- **Lookahead:** k=1
- **Procedure:** NonReservedWord (IDENT|unreserved|col_name|type_func_name), then ICONST (an unsigned literal that fits int32). Repeat after ','. ')' ends the list (in PartitionBoundSpec).
- **Examples:**
  - CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (MODULUS 4, REMAINDER 0)
  - CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (modulus 4, remainder -1)  -- error at -

### DP-03-29 · CreateStmt / CreateAsStmt / ExecuteStmt-CTAS inside EXPLAIN (ExplainableStmt, 12339) · gram.y 3692

*Source: added from review item R-03-MDP-1.*

- **Problem:** ExplainableStmt admits CreateAsStmt and ExecuteStmt but not CreateStmt. After EXPLAIN [options] CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name, the viable set is only '(' '.' '[' AS ON USING WITH WITHOUT TABLESPACE (no OF, no PARTITION). After '(' only a ColId is viable (IDENT, unreserved or col_name keyword). The spec's three-way '(' decision (DP 'OptTableElementList vs create_as_target') and its note 'exists only at top level' therefore give wrong error tokens in this context.
- **Procedure:** Pass a context flag (stmt | schema_stmt | explain) into the shared CREATE [OptTemp] TABLE parser. In the explain context, after the name: '(' -> CTAS column list only. The first token must be a ColId: ')', LIKE, CONSTRAINT, CHECK, UNIQUE, PRIMARY, FOREIGN, NOT or any non-ColId is an error at that token. After each ColId only ',' (then another ColId) or ')' is legal. A type name, USING, or '(' after EXCLUDE is an error at that token. Then the create_as_target tail, AS, and SelectStmt or EXECUTE. OF, PARTITION or any other token after the name is an error at that token. Examples: 'EXPLAIN CREATE TABLE t (a int) AS SELECT 1' -> error at "int"; 'EXPLAIN CREATE TABLE t () AS SELECT 1' -> error at ")"; 'EXPLAIN CREATE TABLE t (LIKE x)' -> error at "LIKE"; 'EXPLAIN CREATE TABLE t OF typ' -> error at "OF"; 'EXPLAIN CREATE TABLE t (exclude USING gist (a WITH =)) AS SELECT 1' -> error at "USING"; 'EXPLAIN CREATE TABLE IF NOT EXISTS t (a, b) AS SELECT 1, 2' -> accepted.

## Precedence

### PREC-03-01 · gram.y 4085

*Corrected by review item R-03-OC-4.*

- **Rule:** ColConstraintElem: DEFAULT b_expr
- **Precedence:** none in this rule; b_expr uses token levels 834-904 plus %prec UMINUS / Op / IS (15726ff)
- **Effect:** b_expr is used instead of a_expr to avoid NOT conflicts with NOT NULL. AND, OR, NOT, IN, LIKE, BETWEEN, COLLATE and AT end the default. IS does not end the default: b_expr shifts it, so 'DEFAULT 1 IS NULL' errors at NULL. Chained %nonassoc operators error at the second operator (DEFAULT 1 \< 2 \< 3 errors at the 2nd '\<'). '%nonassoc IS' applies only to infix IS [NOT] DISTINCT FROM, not to postfix IS [NOT] DOCUMENT (DP-03-10). qual_Op includes OPERATOR(...), so 'DEFAULT 1 OPERATOR(pg_catalog.+) 2 NOT NULL' is accepted.

### PREC-03-02 · gram.y 3458

*Corrected by review item R-03-OC-1.*

- **Rule:** CopyStmt: ... copy_options where_clause (WHERE a_expr)
- **Precedence:** a_expr levels; %nonassoc comparison, IS, and BETWEEN/IN/LIKE levels create explicit error actions
- **Effect:** Explicit nonassoc errors are detected before any default reduction, so 'WHERE a = 1 = 2' is a syntax error at the 2nd '=' and the CopyStmt checks never run. Any token Bison shifts as a continuation of the WHERE a_expr also pre-empts both CopyStmt checks once the expression then fails: AND, OR, IS, ISNULL/NOTNULL, NOT_LA, BETWEEN, IN, LIKE/ILIKE/SIMILAR, COLLATE, AT, operators, '::', '['. 'COPY t TO STDOUT WHERE a = 1 AND' -> syntax error at end of input; 'COPY t TO STDOUT WHERE a = 1 IS garbage' -> syntax error at "garbage"; 'COPY t TO PROGRAM STDOUT WHERE a = 1 AND' -> syntax error at end of input, with no PROGRAM error. The WHERE/PROGRAM checks win only when the next token cannot continue a complete a_expr ('WHERE a = 1 garbage', 'WHERE a = 1 ORDER BY a', 'WHERE a').

### PREC-03-03 · gram.y 4071

- **Rule:** CHECK / GENERATED '(' a_expr ')' (4071, 4105, 4283, 4456)
- **Precedence:** a_expr levels inside parentheses
- **Effect:** The parentheses fully isolate the expression; it never interacts with following ColQualList or ConstraintAttributeSpec tokens.

### PREC-03-04 · gram.y 3493

- **Rule:** CopyStmt: COPY '(' PreparableStmt ')' TO ...
- **Precedence:** SelectStmt: select_no_parens | select_with_parens %prec UMINUS (13088)
- **Effect:** Redundant parentheses are absorbed into select_with_parens ('COPY ((SELECT 1)) TO STDOUT' is valid). Nothing specific to this chunk.

### PREC-03-05 · gram.y 891

- **Rule:** (chunk-wide) IDENT-level tokens WITH, WITHOUT, PARTITION, SET
- **Precedence:** %nonassoc IDENT PARTITION ... SET ... WITH WITHOUT PATH
- **Effect:** Never consulted in this chunk's states. OptWith / WITHOUT OIDS, PARTITION OF / PARTITION BY, opt_set_data, WITH OPTIONS and opt_definition are conflict-free and are decided by the token alone.

## Action checks

### CHK-03-01 · AlterCompositeTypeStmt · gram.y 3342

- **Message:** `improper qualified name (too many dotted names): %s   (%s = the any_name parts joined with '.', unquoted)`
- **SQLSTATE:** `42601`
- **Position:** @3 = first token of any_name
- **Condition:** any_name has more than 3 parts (makeRangeVarFromAnyName, 19637). Raised when the statement is reduced, i.e. after the last alter_type_cmd and before the end-of-statement check, so syntax errors inside the command list come first.

### CHK-03-02 · CopyStmt (table form) · gram.y 3471

*Corrected by review item R-03-OC-1.*

- **Message:** `STDIN/STDOUT not allowed with PROGRAM`
- **SQLSTATE:** `42601`
- **Position:** @8 = copy_delimiter: the USING token if present, else DELIMITERS. NO cursor position when the clause is absent (empty-rule location -1).
- **Condition:** PROGRAM is given and copy_file_name is STDIN or STDOUT. This is the first check at CopyStmt reduction, after where_clause. Any token Bison shifts as a continuation of the WHERE a_expr pre-empts it once the expression then fails: 'COPY t TO PROGRAM STDOUT WHERE a = 1 AND' -> syntax error at end of input, with no PROGRAM error (see PREC-03-02).

### CHK-03-03 · CopyStmt (table form) · gram.y 3477

*Corrected by review item R-03-OC-1.*

- **Message:** `WHERE clause not allowed with COPY TO`
- **SQLSTATE:** `42601`
- **Position:** @11 = the WHERE token
- **Hint:** Try the COPY (SELECT ... WHERE ...) TO variant.
- **Condition:** TO with a where_clause; evaluated after the PROGRAM check passes. Fires (default reductions) when the token after the WHERE expression cannot continue a complete a_expr ('WHERE a = 1 garbage', 'WHERE a = 1 ORDER BY a', 'WHERE a'). Any token Bison shifts as a continuation of the WHERE a_expr (AND, OR, IS, ISNULL/NOTNULL, NOT_LA, BETWEEN, IN, LIKE/ILIKE/SIMILAR, COLLATE, AT, operators, '::', '[') pre-empts it once the expression then fails: 'COPY t TO STDOUT WHERE a = 1 AND' -> syntax error at end of input; 'COPY t TO STDOUT WHERE a = 1 IS garbage' -> syntax error at "garbage".

### CHK-03-04 · CopyStmt (query form) · gram.y 3506

- **Message:** `STDIN/STDOUT not allowed with PROGRAM`
- **SQLSTATE:** `42601`
- **Position:** @5 = the TO token
- **Condition:** COPY (query) TO PROGRAM STDIN|STDOUT; raised at statement reduction after copy_options.

### CHK-03-05 · columnDef · gram.y 3911

- **Message:** `multiple COLLATE clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** the second COLLATE keyword in the ColQualList (its CollateClause location)
- **Condition:** SplitColQualList (19712) finds 2 or more COLLATE items. Raised at columnDef completion, before the following ',' / ')' / junk is validated, but only if no ColQualList token (e.g. NOT) was consumed first.

### CHK-03-06 · columnOptions · gram.y 3932

- **Message:** `multiple COLLATE clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** the second COLLATE keyword
- **Condition:** Same as columnDef, for both alternatives (3932 and 3951).

### CHK-03-07 · ColConstraintElem · gram.y 4123

- **Message:** `for a generated column, GENERATED ALWAYS must be specified`
- **SQLSTATE:** `42601`
- **Position:** @2 = BY (first token of generated_when)
- **Condition:** GENERATED BY DEFAULT AS ( a_expr ) [STORED|VIRTUAL]. Raised immediately after the optional STORED/VIRTUAL, before the next token is validated.

### CHK-03-08 · ConstraintElem CHECK · gram.y 4291

- **Message:** `CHECK constraints cannot be marked DEFERRABLE`
- **SQLSTATE:** `0A000`
- **Position:** @5 = first token of ConstraintAttributeSpec (first attribute element)
- **Condition:** processCASbits (19753): DEFERRABLE or INITIALLY DEFERRED is present. NOT VALID, NO INHERIT and [NOT] ENFORCED are allowed; NOT DEFERRABLE and INITIALLY IMMEDIATE are silently ignored.

### CHK-03-09 · ConstraintElem NOT NULL · gram.y 4304

- **Message:** `NOT NULL constraints cannot be marked DEFERRABLE | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @4 = first token of ConstraintAttributeSpec
- **Condition:** The first match in processCASbits order wins: DEFERRABLE/INITIALLY DEFERRED, then NOT ENFORCED, then ENFORCED. NOT VALID and NO INHERIT are allowed.

### CHK-03-10 · ConstraintElem UNIQUE (4324 list form, 4340 USING INDEX form) · gram.y 4324

- **Message:** `UNIQUE constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @10 / @3 = first token of ConstraintAttributeSpec
- **Condition:** The first match in order NOT VALID, NO INHERIT, NOT ENFORCED, ENFORCED wins, whatever the textual order. DEFERRABLE and INITIALLY are allowed.

### CHK-03-11 · ConstraintElem PRIMARY KEY (4358, 4374) · gram.y 4358

- **Message:** `PRIMARY KEY constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @10 / @4 = first token of ConstraintAttributeSpec
- **Condition:** Same as UNIQUE.

### CHK-03-12 · ConstraintElem EXCLUDE · gram.y 4394

- **Message:** `EXCLUDE constraints cannot be marked NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @10 = first token of ConstraintAttributeSpec
- **Condition:** Same as UNIQUE.

### CHK-03-13 · ConstraintElem FOREIGN KEY · gram.y 4423

- **Message:** `FOREIGN KEY constraints cannot be marked NO INHERIT`
- **SQLSTATE:** `0A000`
- **Position:** @12 = first token of ConstraintAttributeSpec
- **Condition:** NO INHERIT is present; all other attributes are allowed.

### CHK-03-14 · DomainConstraintElem CHECK · gram.y 4464

- **Message:** `CHECK constraints cannot be marked DEFERRABLE | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @5 = first token of ConstraintAttributeSpec
- **Condition:** The first match wins: DEFERRABLE/INITIALLY DEFERRED, then NOT ENFORCED, then ENFORCED. NOT VALID and NO INHERIT are accepted by the parser.

### CHK-03-15 · DomainConstraintElem NOT NULL · gram.y 4479

- **Message:** `NOT NULL constraints cannot be marked DEFERRABLE | NOT VALID | NO INHERIT | NOT ENFORCED | ENFORCED`
- **SQLSTATE:** `0A000`
- **Position:** @3 = first token of ConstraintAttributeSpec
- **Condition:** Any attribute except NOT DEFERRABLE and INITIALLY IMMEDIATE; the first in processCASbits order is reported.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

### NW-03-01 · WARNING · gram.y 3835

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** GLOBAL is deprecated in temporary table creation. SQLSTATE 01000, position @1 = GLOBAL. Emitted when OptTemp 'GLOBAL TEMPORARY' is reduced, right after TEMPORARY and before the next token is read; parsing continues.

### NW-03-02 · WARNING · gram.y 3842

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** GLOBAL is deprecated in temporary table creation. Same as above, for the 'GLOBAL TEMP' alternative (position GLOBAL). Emitted for every OptTemp user: TABLE, TABLE AS, SEQUENCE, VIEW.

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-03-001** · accept · `CREATE TABLE t (a, b) AS SELECT 1, 2`  
  A ColId followed by ',' or ')' after '(' selects the CTAS column list.
- **T-03-002** · reject · `CREATE TABLE t (a, b int)`  
  The CTAS column list is chosen at 'a ,', and later elements must be bare names: syntax error at or near "int".
- **T-03-003** · reject · `CREATE TABLE t () AS SELECT 1`  
  An empty list selects CreateStmt, which cannot be followed by AS: syntax error at or near "AS".
- **T-03-004** · reject · `CREATE SCHEMA s CREATE TABLE t (a)`  
  schema_stmt has no CTAS alternative, so columnDef needs a Typename: syntax error at or near ")".
- **T-03-005** · accept · `CREATE TABLE t (exclude int, EXCLUDE USING gist (exclude WITH =))`  
  EXCLUDE followed by int is a column; EXCLUDE followed by USING starts an exclusion constraint.
- **T-03-006** · reject · `CREATE TABLE if not exists (a int)`  
  IF NOT EXISTS is consumed and the table name is missing: syntax error at or near "(".
- **T-03-007** · reject · `CREATE TABLE t (a int GENERATED BY DEFAULT AS (1) garbage)`  
  Default reductions run the action before 'garbage' is checked: ERROR 42601 'for a generated column, GENERATED ALWAYS must be specified' at BY.
- **T-03-008** · reject · `CREATE TABLE t (a text DEFAULT 'x' COLLATE "C" COLLATE "C")`  
  b_expr has no COLLATE, so both are ColQualList items: 42601 'multiple COLLATE clauses not allowed' at the second COLLATE.
- **T-03-009** · reject · `CREATE TABLE t (a int DEFAULT 1 IS NULL)`  
  In b_expr, IS may only be followed by [NOT] DISTINCT FROM or [NOT] DOCUMENT: syntax error at or near "NULL".
- **T-03-010** · reject · `CREATE TABLE t (a int CONSTRAINT c DEFERRABLE)`  
  CONSTRAINT name must be followed by a ColConstraintElem, not an attribute: syntax error at or near "DEFERRABLE".
- **T-03-011** · reject · `CREATE TABLE t (a int NOT NULL NOT VALID)`  
  The second NOT is shifted, and ConstraintAttr has no NOT VALID: syntax error at or near "VALID".
- **T-03-012** · reject · `CREATE TABLE t (a int NOT LIKE 'x')`  
  The filter turns NOT into NOT_LA, which does not start a ColQualList item: syntax error at or near "NOT".
- **T-03-013** · reject · `CREATE TABLE t (a int, CHECK (a > 0) INITIALLY DEFERRED)`  
  processCASbits: 0A000 'CHECK constraints cannot be marked DEFERRABLE' at INITIALLY.
- **T-03-014** · reject · `CREATE TABLE t (a int, CHECK (a > 0) NOT DEFERRABLE INITIALLY IMMEDIATE, b text COLLATE "C" COLLATE "C" NOT garbage)`  
  The CHECK attributes are silently accepted. NOT is shifted before SplitColQualList can run: syntax error at or near "garbage".
- **T-03-015** · reject · `CREATE TABLE t (a int, UNIQUE (a) NO INHERIT NOT VALID)`  
  processCASbits tests NOT VALID before NO INHERIT: 0A000 'UNIQUE constraints cannot be marked NOT VALID' at NO (start of the attribute list).
- **T-03-016** · reject · `CREATE TABLE t (a int, UNIQUE (a) DEFERRABLE NOT DEFERRABLE)`  
  The ConstraintAttributeSpec check (6315) fires per element, before processCASbits: 42601 'conflicting constraint properties' at the NOT.
- **T-03-017** · reject · `ALTER DOMAIN d ADD NOT NULL NOT VALID`  
  DomainConstraintElem NOT NULL accepts no flags: 0A000 'NOT NULL constraints cannot be marked NOT VALID' at the second NOT.
- **T-03-018** · accept · `CREATE TABLE t (a int, b int, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))`  
  PERIOD followed by a ColId after ',' is the period clause, in both column lists.
- **T-03-019** · reject · `CREATE TABLE t (a text COMPRESSION lz4 STORAGE plain)`  
  STORAGE must come before COMPRESSION: syntax error at or near "STORAGE".
- **T-03-020** · reject · `CREATE TABLE t (a int) WITH (fillfactor=70) USING heap`  
  The trailing clauses have a fixed order (USING before WITH): syntax error at or near "USING".
- **T-03-021** · accept · `CREATE TABLE t OF typ (a WITH OPTIONS NOT NULL, b, exclude, PRIMARY KEY (a))`  
  columnOptions have no types; EXCLUDE followed by ',' is a column name.
- **T-03-022** · reject · `CREATE TABLE p1 PARTITION OF p FOR VALUES WITH (modulus 4, remainder -1)`  
  hash_partbound_elem takes an unsigned ICONST only: syntax error at or near "-".
- **T-03-023** · accept · `CREATE GLOBAL TEMP TABLE t (a int)`  
  Accepted, with WARNING 'GLOBAL is deprecated in temporary table creation' at GLOBAL.
- **T-03-024** · reject · `COPY t FROM PROGRAM STDIN`  
  42601 'STDIN/STDOUT not allowed with PROGRAM' with NO cursor position (@8 is the empty copy_delimiter).
- **T-03-025** · reject · `COPY t FROM PROGRAM STDIN USING DELIMITERS ','`  
  Same error, but the position is at USING (@8): position 27.
- **T-03-026** · reject · `COPY (SELECT 1) TO PROGRAM STDOUT`  
  Same error, with the position at TO (@5): position 17.
- **T-03-027** · reject · `COPY t TO STDOUT WHERE a = 1 garbage`  
  CopyStmt is reduced by default before 'garbage' is checked: 42601 'WHERE clause not allowed with COPY TO' at WHERE, HINT 'Try the COPY (SELECT ... WHERE ...) TO variant.'
- **T-03-028** · reject · `COPY t TO STDOUT WHERE a = 1 = 2`  
  %nonassoc '=' produces an explicit error before the CopyStmt checks run: syntax error at or near "=" (the second '=').
- **T-03-029** · accept · `COPY t (a, b) FROM STDIN WITH (FORMAT JSON, HEADER match, FORCE_NOT_NULL (a, b), NULL '', DEFAULT 'x', FREEZE)`  
  Exercises the FORMAT_LA alternative, ColLabel option names including reserved NULL and DEFAULT, a list argument, and an empty argument.
- **T-03-030** · reject · `ALTER TYPE a.b.c.d ADD ATTRIBUTE x int, DROP ATTRIBUTE if, DROP ATTRIBUTE IF EXISTS exists CASCADE`  
  The whole command list parses ('if' as a ColId, then IF EXISTS exists). The name check then fails: 42601 'improper qualified name (too many dotted names): a.b.c.d' at 'a'.
- **T-03-031** · reject · `EXPLAIN CREATE TABLE t (a int) AS SELECT 1` · *review R-03-XT-1*  
  ExplainableStmt has CreateAsStmt but not CreateStmt, so after '(' only the CTAS column list is viable: syntax error at or near "int" (@27).
- **T-03-032** · reject · `CREATE OR REPLACE TEMP TABLE t (a int)` · *review R-03-XT-2*  
  Only ViewStmt has OR REPLACE OptTemp, and the viable tokens are VIEW|RECURSIVE: syntax error at or near "TABLE" (@24).
- **T-03-033** · accept · `CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT)` · *review R-03-XT-3*  
  Postfix b_expr IS DOCUMENT is reduced in a consistent state, and the next IS is shifted with no nonassoc conflict.
- **T-03-034** · reject · `CREATE TABLE t (a int DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT)` · *review R-03-XT-4*  
  Infix IS DISTINCT FROM is %nonassoc IS, so the following IS is an explicit error: syntax error at or near "IS" (@52).
- **T-03-035** · accept · `CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3)` · *review R-03-XT-5*  
  (1 = 2) IS DOCUMENT is a fresh operand, so the second '=' is shifted without a nonassoc error. This catches climbing loops that keep the nonassoc flag across a postfix operator.
- **T-03-036** · reject · `COPY t TO STDOUT WHERE a = 1 AND` · *review R-03-XT-6*  
  AND is shifted as an a_expr continuation, so CopyStmt is never reduced: syntax error at end of input, not 'WHERE clause not allowed with COPY TO'.
- **T-03-037** · reject · `CREATE TABLE t (format json)` · *review R-03-XT-7*  
  base_yylex turns FORMAT before JSON into FORMAT_LA, which is not a ColId: syntax error at or near "format" (@17). 'CREATE TABLE t (format jsonb)' is accepted.
- **T-03-038** · reject · `ALTER TYPE a.b.c.d ADD ATTRIBUTE x int COLLATE "C" COLLATE "C"` · *review R-03-XT-8*  
  On the 2nd COLLATE, opt_drop_behavior, alter_type_cmd and AlterCompositeTypeStmt are default-reduced: 42601 'improper qualified name (too many dotted names): a.b.c.d' at 'a' (@12), not a syntax error at the second COLLATE.
- **T-03-039** · reject · `CREATE TABLE t (a int, UNIQUE (a) NO INHERIT DEFERRABLE NOT DEFERRABLE)` · *review R-03-XT-9*  
  The per-element ConstraintAttributeSpec check fires before processCASbits: 42601 'conflicting constraint properties' at NOT (@57), not 'UNIQUE constraints cannot be marked NO INHERIT'.
- **T-03-040** · reject · `CREATE TABLE t (LIKE s[1] INCLUDING ALL)` · *review R-03-XT-10*  
  check_qualified_name's parser_yyerror reports at the lookahead read to reduce qualified_name: syntax error at or near "INCLUDING" (@27).

## Notes

- **N-03-01:** This chunk (3311-4486) has no %prec and no conflicts resolved by token precedence (%expect 0). Every decision is an LL(k\<=3) test on base_yylex-filtered token kinds plus keyword categories. No speculation or backtracking is needed; precedence matters only inside embedded a_expr, b_expr and SelectStmt (other chunks).
- **N-03-02:** Error ordering. Bison uses default reductions (LALR, 'most'). Once a production's last symbol is parsed and the current token cannot extend it, Bison reduces the production and runs its action without checking that the token is legal afterwards. So every action check here (CopyStmt, GENERATED, SplitColQualList, processCASbits, makeRangeVarFromAnyName) fires before a syntax error on the following token. RD rule: run checks as soon as the production completes, before the caller validates the follower. Conversely, commit on the first token of an optional or list element whenever Bison would shift it (NOT, INITIALLY or NO in attribute lists; NOT in ColQualList; USING in copy_delimiter); never use extra lookahead to decide that a list has ended. A following token pre-empts these checks in two cases: a %nonassoc explicit-error token inside an expression (detected before any default reduction), and any token Bison shifts as a continuation of an embedded a_expr, which pre-empts the enclosing checks once the expression then fails. For COPY ... WHERE the continuation tokens are AND, OR, IS, ISNULL/NOTNULL, NOT_LA, BETWEEN, IN, LIKE/ILIKE/SIMILAR, COLLATE, AT, operators, '::', '[': 'COPY t TO STDOUT WHERE a = 1 AND' -> syntax error at end of input, and 'COPY t TO PROGRAM STDOUT WHERE a = 1 AND' -> syntax error at end of input, with no PROGRAM error. The CopyStmt checks win only when the next token cannot continue a complete a_expr ('WHERE a = 1 garbage', 'WHERE a = 1 ORDER BY a', 'WHERE a'). *(corrected by R-03-OC-1)*
- **N-03-03:** Locations: @n is the first token of the first non-empty RHS symbol (YYLLOC_DEFAULT, line 72). A symbol with an empty derivation has location -1, and parser_errposition(-1) reports no cursor at all. Cursor positions are 1-based character offsets (pg_mbstrlen_with_len + 1). Syntax errors quote the lookahead token's text, or say 'syntax error at end of input' at EOF.
- **N-03-04:** Filtered tokens: NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA are not ColId, ColLabel or NonReservedWord. They also do not start ColQualList, ConstraintAttributeSpec, opt_unique_null_treatment, OptWith, opt_without_overlaps or columnOptions' WITH OPTIONS. Such input errors at the keyword: 'a int NOT LIKE', 'UNIQUE NULLS FIRST', '(nulls first)' in COPY options. The realistic failures are unreserved column names followed by their lookahead partner. 'CREATE TABLE t (format json)', 'CREATE TABLE t (a int, format json)' and 'ALTER TYPE t ADD ATTRIBUTE format json' -> syntax error at "format". 'CREATE TABLE t (nulls first)' -> error at "nulls". 'CREATE TABLE t (a int, without time)' -> error at "without". These are fine: 'CREATE TABLE t (format) AS SELECT 1', 'CREATE TABLE t OF typ (format WITH OPTIONS NOT NULL)' and 'ALTER TYPE t ALTER ATTRIBUTE format TYPE json'. ColId, type_function_name and NonReservedWord tests must use the filtered kinds. In this chunk only opt_with (WITH_LA) and copy_generic_opt_elem (FORMAT_LA) accept \*_LA tokens; '(FORMAT JSON)' must go through the FORMAT_LA alternative. *(corrected by R-03-OC-3)*
- **N-03-05:** The CTAS-vs-CreateStmt decision after '(' exists only at top level (stmt). There are three contexts: stmt allows both forms, schema_stmt (CREATE SCHEMA ... CREATE TABLE) allows CreateStmt only, and ExplainableStmt (EXPLAIN) allows only CreateAsStmt/ExecuteStmt (DP-03-29). Parse the shared prefix (persistence, TABLE, IF NOT EXISTS, qualified_name) into nodes that both CreateTableStatementSyntax and CreateTableAsStatementSyntax can reuse. *(corrected by R-03-OC-2)*
- **N-03-06:** ColQualList is flat. ConstraintAttr items and COLLATE clauses are independent elements in any order and number, so the raw parser accepts e.g. 'a int DEFERRABLE', 'a int NOT ENFORCED NOT NULL' and 'a int NULL NOT NULL'; parse analysis validates them. After 'CONSTRAINT name' only a ColConstraintElem may follow. NOT VALID is never a ColQualList item, and NO INHERIT is allowed only directly after NOT NULL or CHECK (...).
- **N-03-07:** DEFAULT takes a b_expr, so AND, OR, NOT, IS NULL/TRUE, ISNULL, NOTNULL, IN, LIKE, ILIKE, SIMILAR, BETWEEN, COLLATE and AT TIME ZONE cannot appear unparenthesized. IS itself does not end the default: b_expr shifts it, so 'DEFAULT 1 IS NULL' errors at NULL. A COLLATE that follows becomes the column's collation and counts for SplitColQualList. *(corrected by R-03-OC-4)*
- **N-03-08:** Column names must be ColId, so type_func_name keywords such as BINARY, FREEZE and LIKE are not allowed. The data type, however, may be any type_function_name, including type_func_name keywords: 'a like' is column a of type like. Unreserved IF, OF, PARTITION, EXCLUDE, WITHOUT, PERIOD and STORAGE are valid names wherever a ColId is expected, except where base_yylex turns the name into a \*_LA token because its lookahead partner follows: 'CREATE TABLE t (a int, without time)' errors at "without" (N-03-04). *(corrected by R-03-OC-3)*
- **N-03-09:** processCASbits never rejects NOT DEFERRABLE or INITIALLY IMMEDIATE; they are silently dropped for CHECK, NOT NULL and domain constraints. Its test order is DEFERRABLE|INITIALLY DEFERRED, INITIALLY DEFERRED, NOT VALID, NO INHERIT, NOT ENFORCED, ENFORCED; the first failure wins regardless of textual order, and INITIALLY DEFERRED reports '... cannot be marked DEFERRABLE'. ConstraintAttributeSpec (6315) raises 'conflicting constraint properties' and 'constraint declared INITIALLY DEFERRED must be DEFERRABLE' (42601, at the offending element) earlier, per element.
- **N-03-10:** CreateStmt forms. Plain: '(' list ')' INHERITS? PARTITION BY? USING? (WITH reloptions | WITHOUT OIDS)? ON COMMIT? TABLESPACE?. OF any_name: no INHERITS, and the optional element list must be non-empty. PARTITION OF parent: an optional non-empty list, then a mandatory PartitionBoundSpec before PARTITION BY. 'CREATE TABLE t ()' is valid but 'OF typ ()' is not. 'WITH OIDS' errors at OIDS (regression test create_table.out).
- **N-03-11:** hash_partbound: names are NonReservedWord and are case-folded, so quoted "MODULUS" keeps its case and is then unrecognized. Values must be an unsigned ICONST (hex, octal, binary and underscored forms included); a '-' sign, or a literal that overflows int32 and is lexed as FCONST, is a syntax error. The semantic checks live in PartitionBoundSpec's action (3216ff, chunk 2): 'modulus|remainder for hash partition provided more than once' (42710, at the duplicate name), 'unrecognized hash partition bound specification "%s"' (42601, at the name), and 'modulus|remainder for hash partition must be specified' (42601, at WITH).
- **N-03-12:** COPY. Generic option names are ColLabel, so any keyword is allowed, including reserved NULL, DEFAULT and WITH. Arguments cannot be reserved words except TRUE, FALSE, ON and DEFAULT, and list arguments take only words and strings. Legacy and generic option syntaxes cannot be mixed, and WITH may stand alone ('COPY t FROM STDIN WITH WHERE x' is valid). The query form allows only TO, with no WHERE and no DELIMITERS. The grammar accepts a BINARY prefix together with a BINARY option, and STDOUT with FROM. copy_file_name must be an SCONST (including E'', dollar-quoted and filtered U& strings), not a bit-string literal.
- **N-03-13:** ALTER TYPE: decide the statement kind from the 2 tokens after any_name. Only composite-type commands may follow ','. ADD ATTRIBUTE uses TableFuncElement, so no constraints and at most one COLLATE; ALTER ATTRIBUTE has no USING clause; SET must be followed by DATA. The name check (makeRangeVarFromAnyName) runs only after the whole command list.
- **N-03-14:** qualified_name (17607) is parsed with indirection and checked when it is reduced, with the token after the name as lookahead. check_qualified_name's parser_yyerror('syntax error') therefore reports at that token: 'CREATE TABLE t[1] (a int)' gives syntax error at or near "(". A name with more than 3 parts gives 'improper qualified name (too many dotted names): ...' at the first name token. The same applies to the names in COPY, LIKE, REFERENCES and PARTITION OF.
- **N-03-15:** The GLOBAL warning is emitted when OptTemp is reduced. The state after TEMP/TEMPORARY is consistent, so this happens before the next token is even lexed, and the warning precedes any later error in the statement.
- **N-03-16:** NOT NULL has three syntaxes. As a column constraint: 'NOT NULL [NO INHERIT]', with no attributes. As a table constraint: 'NOT NULL colname attrs', where the column is mandatory. As a domain constraint: 'NOT NULL attrs', with no column; processCASbits rejects every attribute except NOT DEFERRABLE and INITIALLY IMMEDIATE.
- **N-03-17:** CST suggestions: share ConstraintAttributeSyntax between ConstraintAttr and ConstraintAttributeElem; share NotNullConstraintSyntax (optional column name) between ConstraintElem and DomainConstraintElem; represent each duplicated IF NOT EXISTS rule once, with an optional IfNotExistsSyntax; use TableElementSyntax as the single closed base for both TableElement and TypedTableElement.
- **N-03-18:** Verification status: the expected outcomes come from reading REL_19 gram.y, parser.c and scan.l, cross-checked against regression outputs: copy2.out (WHERE error at WHERE), generated_stored.out and generated_virtual.out (error at BY), domain.out (ENFORCED / NOT ENFORCED positions), constraints.out (DEFAULT 1 IN error at IN), create_table.out (WITH OIDS error at OIDS). Nothing was executed against a live PostgreSQL 19, because this session was read-only.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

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
- AlterEnumStmt DROP VALUE (6685ff): shares the ALTER TYPE dispatch; its action always raises 0A000 'dropping an enum value is not implemented' at @4 = DROP once the Sconst is parsed, so ALTER TYPE t DROP VALUE 'x' is always rejected, unlike ADD VALUE (review R-03-OC-5)
- ExplainableStmt (12339): CreateAsStmt / ExecuteStmt CTAS only, no CreateStmt (DP-03-29, review R-03-OC-2)
- CreateSeqStmt (5026), ViewStmt (11526), OptNoLog (4993): share OptTemp / UNLOGGED

## Review items

Every item of the adversarial review ([verify 3](../planning/workflows/gram19-rd-spec/agents/18-verify-3-hash-partbound-elem.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable but needs a small set of fixes. All 49 nonterminals are present, every action check, SQLSTATE and position rule is correct, and all 30 tests plus every decision-point example match a Bison-table LALR(1) simulation of REL_19 gram.y (default reductions, YYLLOC_DEFAULT, base_yylex filter and the chunk's actions). The defects are: two over-broad procedures (OptTemp after OR REPLACE, and IS DOCUMENT non-associativity in DEFAULT b_expr), the missing EXPLAIN (CTAS-only) context, and a few imprecise notes (COPY WHERE error ordering, FORMAT_LA missing from the non-ColId filtered tokens, one cross-ref line number).

### Refuted decision procedures

#### R-03-REF-1 · OptTemp (CREATE dispatch)

- **Why:** Only ViewStmt has the form CREATE OR REPLACE OptTemp (11540, 11573). After CREATE OR REPLACE \<OptTemp>, the only viable tokens are VIEW and RECURSIVE (checked against the LALR viable set). Bison reports: syntax error at or near "TABLE" @24, at "SEQUENCE", and at "MATERIALIZED" @28. The procedure says 'After CREATE [OR REPLACE] ... dispatch on TABLE|SEQUENCE|VIEW|RECURSIVE', so it accepts TABLE and SEQUENCE after OR REPLACE TEMP. It also treats UNLOGGED+MATERIALIZED as OptNoLog regardless of OR REPLACE.
- **Counterexample:** CREATE OR REPLACE TEMP TABLE t (a int)   (also: CREATE OR REPLACE TEMP SEQUENCE s; CREATE OR REPLACE UNLOGGED MATERIALIZED VIEW v AS SELECT 1)
- **Fixed procedure:** Record whether OR REPLACE was consumed. Without OR REPLACE, keep the spec's procedure: TEMP|TEMPORARY, LOCAL/GLOBAL + TEMP|TEMPORARY (WARNING right after it for GLOBAL), or UNLOGGED (OptNoLog if peek==MATERIALIZED); then TABLE|SEQUENCE|VIEW|RECURSIVE, else error at that token. With OR REPLACE, a non-empty OptTemp (TEMP, TEMPORARY, LOCAL/GLOBAL TEMP[ORARY] with the GLOBAL warning, or UNLOGGED, never OptNoLog) must be followed by VIEW or RECURSIVE. Any other token (TABLE, SEQUENCE, MATERIALIZED, FUNCTION, ...) is a syntax error at that token. With an empty OptTemp, the normal CREATE OR REPLACE dispatch applies.
- **Applied:** DP-03-04. The procedure now records whether OR REPLACE was consumed: with it, a non-empty OptTemp (never OptNoLog) must be followed by VIEW or RECURSIVE; the problem cites the ViewStmt-only OR REPLACE OptTemp form, and the counterexamples are added as examples.

#### R-03-REF-2 · ColConstraintElem DEFAULT b_expr

- **Why:** The procedure lists 'IS [NOT] DISTINCT FROM / IS [NOT] DOCUMENT (%nonassoc IS)'. b_expr IS [NOT] DOCUMENT_P is postfix. Its final state is consistent, so Bison reduces it without consulting the lookahead. A following IS, '=' or other operator is then shifted onto a fresh b_expr, and no nonassoc conflict ever arises. The explicit nonassoc error occurs only in the state 'b_expr IS [NOT] DISTINCT FROM b_expr .' with lookahead IS: 'DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT' errors at the 2nd IS (@52), and 'DEFAULT 1 IS DOCUMENT IS DISTINCT FROM 2 IS DOCUMENT' errors at the 3rd IS. Two implementations get this wrong: a climbing loop that treats every IS form as one non-associative level, and one that keeps the 'previous operator was =' flag across a postfix IS DOCUMENT. Both reject the accepted inputs.
- **Counterexample:** CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT)  and  CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3)  -> both ACCEPTED by Bison
- **Fixed procedure:** In the b_expr climbing loop, IS [NOT] DOCUMENT is a postfix operator at IS precedence. It wraps the current left operand and clears any pending non-associativity state, and the loop then continues with any operator of sufficient precedence (IS, comparisons, + - \* / % ^, Op/qual_Op, TYPECAST). Raise non-associativity errors only in two cases. (a) The right operand of an infix comparison (\< > = \<= >= \<>/!=) is complete and the next token is another comparison: error at that token. (b) The right operand of an infix IS [NOT] DISTINCT FROM is complete and the next token is IS: error at IS. After IS [NOT], only DISTINCT or DOCUMENT is legal (error at the token otherwise). Higher-precedence operators after IS DISTINCT FROM's right operand bind into it: 'DEFAULT 1 IS DISTINCT FROM 2 = 3' is accepted.
- **Applied:** DP-03-10. IS [NOT] DOCUMENT is now a postfix operator at IS precedence that clears the non-associativity state, non-associativity errors are raised only for chained infix comparisons and for IS after infix IS [NOT] DISTINCT FROM, and the counterexamples are added as examples; the part about the b_expr climbing loop itself belongs to chunk 13 (DP-13-13) and is reported for it.

### Missing decision procedures

- **R-03-MDP-1:** added verbatim as DP-03-29.

### Missing action checks

None.


### Extra tests

R-03-XT-1 … R-03-XT-10 are added verbatim as T-03-031 … T-03-040.

### Other corrections

#### R-03-OC-1

> COPY WHERE error ordering is overstated in three places: precedenceUses for line 3458 ('Any other trailing junk lets CopyStmt reduce first, so its WHERE/PROGRAM errors win'), actionChecks 3477 ('Fires even if junk follows the WHERE expression'), and notes ('Only %nonassoc explicit-error tokens inside expressions pre-empt these checks'). Any token Bison shifts as a continuation of the WHERE a_expr pre-empts both CopyStmt checks once the expression then fails: AND, OR, IS, ISNULL/NOTNULL, NOT_LA, BETWEEN, IN, LIKE/ILIKE/SIMILAR, COLLATE, AT, operators, '::', '['. 'COPY t TO STDOUT WHERE a = 1 AND' -> syntax error at end of input; 'COPY t TO STDOUT WHERE a = 1 IS garbage' -> syntax error at "garbage"; 'COPY t TO PROGRAM STDOUT WHERE a = 1 AND' -> syntax error at end of input, with no PROGRAM error. The checks win only when the next token cannot continue a complete a_expr ('WHERE a = 1 garbage', 'WHERE a = 1 ORDER BY a', 'WHERE a').

- **Applied:** PREC-03-02, CHK-03-02, CHK-03-03, N-03-02. The overstated 'trailing junk lets CopyStmt reduce first' claims now say that any token Bison shifts as a continuation of the WHERE a_expr pre-empts both CopyStmt checks, which win only when the next token cannot continue a complete a_expr.

#### R-03-OC-2

> The note 'The CTAS-vs-CreateStmt decision after '(' exists only at top level (stmt)' is incomplete. There are three contexts: stmt allows both forms, schema_stmt allows CreateStmt only, and ExplainableStmt (EXPLAIN) allows only CreateAsStmt/ExecuteStmt. See the missing decision point.

- **Applied:** DP-03-01, DP-03-03, N-03-05, cross-references. They now name the three contexts (stmt: both forms; schema_stmt: CreateStmt only; ExplainableStmt: CreateAsStmt/ExecuteStmt only, see DP-03-29).

#### R-03-OC-3

> The filtered-token note says 'NOT_LA, NULLS_LA, WITH_LA and WITHOUT_LA are not ColId, ColLabel or NonReservedWord' but omits FORMAT_LA, and DP 'TableElement / TypedTableElement' mentions only NOT_LA. The realistic failures are unreserved column names followed by their lookahead partner. 'CREATE TABLE t (format json)', 'CREATE TABLE t (a int, format json)' and 'ALTER TYPE t ADD ATTRIBUTE format json' -> syntax error at "format". 'CREATE TABLE t (nulls first)' -> error at "nulls". 'CREATE TABLE t (a int, without time)' -> error at "without". These are fine: 'CREATE TABLE t (format) AS SELECT 1', 'CREATE TABLE t OF typ (format WITH OPTIONS NOT NULL)' and 'ALTER TYPE t ALTER ATTRIBUTE format TYPE json'. ColId, type_function_name and NonReservedWord tests must use the filtered kinds.

- **Applied:** N-03-04, DP-03-05, N-03-08. FORMAT_LA is added to the filtered tokens that are never names, with the review's failing and accepted examples of unreserved column names followed by their lookahead partner.

#### R-03-OC-4

> precedenceUses for 4085 says 'AND, OR, NOT, IS NULL, IN, LIKE, BETWEEN, COLLATE and AT end the default'. IS does not end the default: b_expr shifts it, so 'DEFAULT 1 IS NULL' errors at NULL, as the spec's own test says. '%nonassoc IS' applies only to infix IS [NOT] DISTINCT FROM, not to postfix IS [NOT] DOCUMENT (see the refuted decision point). Also note that qual_Op includes OPERATOR(...), so 'DEFAULT 1 OPERATOR(pg_catalog.+) 2 NOT NULL' is accepted.

- **Applied:** PREC-03-01, DP-03-10, N-03-07. IS no longer ends the default (b_expr shifts it), '%nonassoc IS' is limited to infix IS [NOT] DISTINCT FROM, and the qual_Op OPERATOR(...) example is added.

#### R-03-OC-5

> ALTER TYPE dispatch: the 'DROP VALUE_P: enum DROP VALUE' branch is AlterEnumStmt (6685ff), and its action always raises 0A000 'dropping an enum value is not implemented' at @4 = DROP once the Sconst is parsed. 'ALTER TYPE t DROP VALUE 'x'' is therefore always rejected, unlike ADD VALUE. It is outside this chunk but shares this dispatch, so a cross-ref is worth adding.

- **Applied:** DP-03-24, cross-references. The DROP VALUE_P branch now names AlterEnumStmt and its always-raised 0A000 'dropping an enum value is not implemented' at DROP, and a cross-reference is added.

#### R-03-OC-6

> The cross-ref 'ExecuteStmt CTAS (12396)' should be 12397; line 12396 is the closing brace of the preceding alternative. All other line numbers checked out against REL_19 gram.y: nonterminals 3311-4455, action checks 3342/3471/3477/3506/3911/3932/3951/4123/4291-4479, notices 3835/3842, YYLLOC_DEFAULT 72, and every other cross-ref.

- **Applied:** DP-03-01. The heading's ExecuteStmt CTAS line is corrected from 12396 to 12397.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
