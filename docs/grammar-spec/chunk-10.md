# Grammar spec, chunk 10: `createdb_opt_list` … `set_clause_list`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 10](../planning/workflows/gram19-rd-spec/agents/10-spec-10-createdb-opt-list.md) and its adversarial review [verify 10](../planning/workflows/gram19-rd-spec/agents/25-verify-10-createdb-opt-list.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-10-nn`, `PREC-10-nn`, `CHK-10-nn`, `T-10-nnn`, `N-10-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **62 nonterminals** (gram.y lines 11635–12780), 29 decision procedures, 2 precedence entries, 2 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `createdb_opt_list`

gram.y 11635 · role: list

- **Summary:** Optional unseparated list of CREATE/ALTER DATABASE options; the empty alternative makes ALTER DATABASE d and ... WITH valid.
- **Node mapping:** SyntaxList\<DatabaseOptionSyntax>
- **FIRST:** IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE | empty (FOLLOW ';' EOF)

### `createdb_opt_items`

gram.y 11640 · role: list

- **Summary:** Left-recursive non-empty sequence of createdb_opt_item, no separators.
- **Node mapping:** inline (SyntaxList\<DatabaseOptionSyntax>)
- **FIRST:** IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

### `createdb_opt_item`

gram.y 11645 · role: option

- **Summary:** Option name, optional '=', then exactly one value: NumericOnly, opt_boolean_or_string, or DEFAULT.
- **Node mapping:** DatabaseOptionSyntax (Name tokens, EqualsToken?, Value)
- **FIRST:** IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

### `createdb_opt_name`

gram.y 11671 · role: name

- **Summary:** IDENT or CONNECTION LIMIT, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE; deliberately not ColId (other keywords rejected).
- **Node mapping:** inline in DatabaseOptionSyntax (NameToken + optional LimitToken)
- **FIRST:** IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

### `opt_equal`

gram.y 11685 · role: option

- **Summary:** Optional '=' between database option name and value.
- **Node mapping:** token (optional '=')
- **FIRST:** '=' | empty

### `AlterDatabaseStmt`

gram.y 11696 · role: statement

- **Summary:** ALTER DATABASE name [WITH] options | SET TABLESPACE name | REFRESH COLLATION VERSION.
- **Node mapping:** AlterDatabaseStatementSyntax (alts 11697/11705); AlterDatabaseSetTablespaceStatementSyntax (11713); AlterDatabaseRefreshCollationVersionStatementSyntax (11722)
- **FIRST:** ALTER (then DATABASE)

### `AlterDatabaseSetStmt`

gram.y 11731 · role: statement

- **Summary:** ALTER DATABASE name SetResetClause (SET set_rest | RESET reset_rest).
- **Node mapping:** AlterDatabaseSetStatementSyntax
- **FIRST:** ALTER (then DATABASE)

### `DropdbStmt`

gram.y 11750 · role: statement

- **Summary:** DROP DATABASE [IF EXISTS] name [[WITH] ( drop_option_list )].
- **Node mapping:** DropDatabaseStatementSyntax
- **FIRST:** DROP (then DATABASE)

### `drop_option_list`

gram.y 11788 · role: list

- **Summary:** Comma-separated non-empty list of drop_option.
- **Node mapping:** SeparatedSyntaxList\<DropDatabaseOptionSyntax>
- **FIRST:** FORCE

### `drop_option`

gram.y 11803 · role: option

- **Summary:** Only FORCE.
- **Node mapping:** DropDatabaseOptionSyntax (wraps FORCE token)
- **FIRST:** FORCE

### `AlterCollationStmt`

gram.y 11816 · role: statement

- **Summary:** ALTER COLLATION any_name REFRESH VERSION.
- **Node mapping:** AlterCollationRefreshVersionStatementSyntax
- **FIRST:** ALTER (then COLLATION)

### `AlterSystemStmt`

gram.y 11833 · role: statement

- **Summary:** ALTER SYSTEM SET generic_set | ALTER SYSTEM RESET generic_reset; special SET forms (TIME ZONE, SCHEMA...) not allowed.
- **Node mapping:** AlterSystemStatementSyntax
- **FIRST:** ALTER (then SYSTEM_P)

### `CreateDomainStmt`

gram.y 11857 · role: statement

- **Summary:** CREATE DOMAIN any_name [AS] Typename ColQualList; action rejects more than one COLLATE clause.
- **Node mapping:** CreateDomainStatementSyntax (Constraints: SyntaxList\<ColumnConstraintSyntax>)
- **FIRST:** CREATE (then DOMAIN_P)

### `AlterDomainStmt`

gram.y 11870 · role: statement

- **Summary:** ALTER DOMAIN any_name SET/DROP DEFAULT, SET/DROP NOT NULL, ADD constraint, DROP CONSTRAINT [IF EXISTS] name [behavior], VALIDATE CONSTRAINT name.
- **Node mapping:** AlterDomainStatementSyntax + closed AlterDomainActionSyntax subclasses
- **FIRST:** ALTER (then DOMAIN_P)

### `opt_as`

gram.y 11945 · role: option

- **Summary:** Optional noise AS (before the domain Typename; also used by COPY options and trigger REFERENCING).
- **Node mapping:** token (optional AS)
- **FIRST:** AS | empty

### `AlterTSDictionaryStmt`

gram.y 11956 · role: statement

- **Summary:** ALTER TEXT SEARCH DICTIONARY any_name ( def_list ).
- **Node mapping:** AlterTextSearchDictionaryStatementSyntax
- **FIRST:** ALTER (then TEXT_P SEARCH DICTIONARY)

### `AlterTSConfigurationStmt`

gram.y 11967 · role: statement

- **Summary:** ALTER TEXT SEARCH CONFIGURATION: ADD/ALTER MAPPING FOR list WITH dicts, ALTER MAPPING [FOR list] REPLACE a WITH b, DROP MAPPING [IF EXISTS] FOR list.
- **Node mapping:** AlterTextSearchConfigurationStatementSyntax + mapping action subclasses
- **FIRST:** ALTER (then TEXT_P SEARCH CONFIGURATION)

### `any_with`

gram.y 12039 · role: keyword-category

- **Summary:** WITH or WITH_LA, so dictionary names TIME/ORDINALITY may follow.
- **Node mapping:** token
- **FIRST:** WITH WITH_LA

### `CreateConversionStmt`

gram.y 12053 · role: statement

*Corrected by review item R-06-OC-1 (chunk 06).*

- **Summary:** CREATE [DEFAULT] CONVERSION any_name FOR Sconst TO Sconst FROM any_name.
- **Node mapping:** CreateConversionStatementSyntax, with an optional DEFAULT keyword token (opt_default, shared with CREATE OPERATOR CLASS; see chunk 06's opt_default entry and DP-06-24)
- **FIRST:** CREATE (then DEFAULT | CONVERSION_P)

### `RepackStmt`

gram.y 12080 · role: statement

- **Summary:** REPACK [(opts)] [qualified_name [(cols)]] [USING INDEX [name]] (name needs relation); legacy CLUSTER [(opts)|VERBOSE] forms incl. CLUSTER idx ON tbl.
- **Node mapping:** RepackStatementSyntax (REPACK alts); ClusterStatementSyntax (CLUSTER alts)
- **FIRST:** REPACK CLUSTER

### `cluster_index_specification`

gram.y 12179 · role: clause

- **Summary:** Optional USING index_name after CLUSTER's table.
- **Node mapping:** ClusterUsingClauseSyntax (optional)
- **FIRST:** USING | empty

### `VacuumStmt`

gram.y 12193 · role: statement

- **Summary:** VACUUM [FULL] [FREEZE] [VERBOSE] [ANALYZE] [relations] or VACUUM (options) [relations].
- **Node mapping:** VacuumStatementSyntax
- **FIRST:** VACUUM

### `AnalyzeStmt`

gram.y 12225 · role: statement

- **Summary:** ANALYZE|ANALYSE [(options) | VERBOSE] [relations].
- **Node mapping:** AnalyzeStatementSyntax
- **FIRST:** ANALYZE ANALYSE

### `analyze_keyword`

gram.y 12245 · role: keyword-category

- **Summary:** ANALYZE or British ANALYSE (both reserved).
- **Node mapping:** token
- **FIRST:** ANALYZE ANALYSE

### `opt_analyze`

gram.y 12250 · role: option

- **Summary:** Optional analyze_keyword in legacy VACUUM.
- **Node mapping:** token (optional)
- **FIRST:** ANALYZE ANALYSE | empty

### `opt_verbose`

gram.y 12255 · role: option

- **Summary:** Optional VERBOSE (legacy VACUUM, EXPLAIN ANALYZE, CLUSTER).
- **Node mapping:** token (optional)
- **FIRST:** VERBOSE | empty

### `opt_full`

gram.y 12260 · role: option

- **Summary:** Optional FULL in legacy VACUUM.
- **Node mapping:** token (optional)
- **FIRST:** FULL | empty

### `opt_freeze`

gram.y 12264 · role: option

- **Summary:** Optional FREEZE in legacy VACUUM.
- **Node mapping:** token (optional)
- **FIRST:** FREEZE | empty

### `opt_name_list`

gram.y 12268 · role: list

- **Summary:** Optional parenthesized non-empty name_list (column list); also used by CTE and CREATE STATISTICS.
- **Node mapping:** ParenthesizedNameListSyntax (optional)
- **FIRST:** '(' | empty

### `vacuum_relation`

gram.y 12273 · role: clause

- **Summary:** relation_expr followed by optional parenthesized column list.
- **Node mapping:** VacuumRelationSyntax
- **FIRST:** ColId ONLY

### `vacuum_relation_list`

gram.y 12280 · role: list

- **Summary:** Comma-separated list of vacuum_relation.
- **Node mapping:** SeparatedSyntaxList\<VacuumRelationSyntax>
- **FIRST:** ColId ONLY

### `opt_vacuum_relation_list`

gram.y 12287 · role: list

- **Summary:** Optional vacuum_relation_list.
- **Node mapping:** SeparatedSyntaxList\<VacuumRelationSyntax> (may be empty)
- **FIRST:** ColId ONLY | empty

### `ExplainStmt`

gram.y 12301 · role: statement

- **Summary:** EXPLAIN [ANALYZE [VERBOSE] | VERBOSE | (options)] ExplainableStmt.
- **Node mapping:** ExplainStatementSyntax
- **FIRST:** EXPLAIN

### `ExplainableStmt`

gram.y 12339 · role: other

- **Summary:** SELECT, INSERT, UPDATE, DELETE, MERGE, DECLARE CURSOR, CTAS, CREATE MATERIALIZED VIEW, REFRESH, EXECUTE (incl. CTAS ... AS EXECUTE).
- **Node mapping:** inline in ExplainStatementSyntax (Statement: StatementSyntax)
- **FIRST:** SELECT VALUES TABLE '(' WITH WITH_LA INSERT UPDATE DELETE_P MERGE DECLARE CREATE REFRESH EXECUTE

### `PrepareStmt`

gram.y 12359 · role: statement

- **Summary:** PREPARE name [( type_list )] AS PreparableStmt.
- **Node mapping:** PrepareStatementSyntax
- **FIRST:** PREPARE

### `prep_type_clause`

gram.y 12370 · role: clause

- **Summary:** Optional parenthesized non-empty parameter type list.
- **Node mapping:** ParenthesizedTypeListSyntax (optional)
- **FIRST:** '(' | empty

### `PreparableStmt`

gram.y 12374 · role: other

- **Summary:** SELECT, INSERT, UPDATE, DELETE or MERGE (also used by COPY (...) and CTE bodies).
- **Node mapping:** inline (StatementSyntax)
- **FIRST:** SELECT VALUES TABLE '(' WITH WITH_LA INSERT UPDATE DELETE_P MERGE

### `ExecuteStmt`

gram.y 12389 · role: statement

- **Summary:** EXECUTE name [(args)]; also CREATE [temp] TABLE [IF NOT EXISTS] target AS EXECUTE name [(args)] [WITH [NO] DATA].
- **Node mapping:** ExecuteStatementSyntax; alts 12397/12415: CreateTableAsStatementSyntax whose Query is ExecuteStatementSyntax
- **FIRST:** EXECUTE CREATE

### `execute_param_clause`

gram.y 12435 · role: clause

- **Summary:** Optional parenthesized non-empty expr_list of EXECUTE arguments.
- **Node mapping:** ExecuteArgumentListSyntax (optional; SeparatedSyntaxList\<ExpressionSyntax> in parens)
- **FIRST:** '(' | empty

### `DeallocateStmt`

gram.y 12446 · role: statement

- **Summary:** DEALLOCATE [PREPARE] {name | ALL}; PREPARE itself may be the name.
- **Node mapping:** DeallocateStatementSyntax
- **FIRST:** DEALLOCATE

### `InsertStmt`

gram.y 12491 · role: statement

- **Summary:** [WITH ...] INSERT INTO insert_target insert_rest [ON CONFLICT ...] [RETURNING ...].
- **Node mapping:** InsertStatementSyntax
- **FIRST:** WITH WITH_LA INSERT

### `insert_target`

gram.y 12509 · role: clause

- **Summary:** qualified_name with optional alias that requires AS.
- **Node mapping:** InsertTargetSyntax (Name, AsKeyword?, Alias?)
- **FIRST:** ColId

### `insert_rest`

gram.y 12521 · role: clause

- **Summary:** [ (columns) ] [OVERRIDING USER|SYSTEM VALUE] SelectStmt | DEFAULT VALUES.
- **Node mapping:** inline in InsertStatementSyntax (Columns?, OverridingClauseSyntax?, Source: SelectStatementSyntax | DefaultValuesSyntax)
- **FIRST:** SELECT VALUES TABLE '(' WITH WITH_LA OVERRIDING DEFAULT

### `override_kind`

gram.y 12556 · role: option

*Corrected by review item R-10-OC-7.*

- **Summary:** USER or SYSTEM in OVERRIDING ... VALUE. Also reused by MERGE's merge_insert (12982), so the shared routine must not assume an INSERT context.
- **Node mapping:** token
- **FIRST:** USER SYSTEM_P

### `insert_column_list`

gram.y 12561 · role: list

*Corrected by review item R-10-OC-7.*

- **Summary:** Comma-separated list of insert_column_item. Also reused by MERGE's merge_insert (12973, 12982), so the shared routine must not assume an INSERT context.
- **Node mapping:** SeparatedSyntaxList\<InsertColumnSyntax>
- **FIRST:** ColId

### `insert_column_item`

gram.y 12568 · role: name

- **Summary:** ColId with optional indirection (subfields/subscripts); check_indirection rejects a non-final .\*.
- **Node mapping:** InsertColumnSyntax (Name token, SyntaxList\<IndirectionSyntax>)
- **FIRST:** ColId

### `opt_on_conflict`

gram.y 12579 · role: clause

- **Summary:** ON CONFLICT [target] DO SELECT [lock strength] [WHERE] | DO UPDATE SET list [WHERE] | DO NOTHING; or empty.
- **Node mapping:** OnConflictClauseSyntax (optional) with OnConflictDoSelect/DoUpdate/DoNothing action subclasses
- **FIRST:** ON | empty

### `opt_conf_expr`

gram.y 12618 · role: clause

- **Summary:** Conflict target: ( index_params ) [WHERE pred] | ON CONSTRAINT name | empty.
- **Node mapping:** ConflictTargetSyntax (closed: ConflictIndexTargetSyntax, ConflictConstraintTargetSyntax; optional)
- **FIRST:** '(' ON | empty

### `returning_clause`

gram.y 12642 · role: clause

*Corrected by review item R-10-OC-7.*

- **Summary:** RETURNING [WITH ( OLD|NEW AS alias, ... )] target_list, or empty. Also reused by MergeStmt (12843), so the shared routine must not assume an INSERT or UPDATE context.
- **Node mapping:** ReturningClauseSyntax (optional)
- **FIRST:** RETURNING | empty

### `returning_with_clause`

gram.y 12657 · role: clause

- **Summary:** Optional WITH ( returning_options ) after RETURNING.
- **Node mapping:** ReturningWithClauseSyntax (optional)
- **FIRST:** WITH | empty

### `returning_options`

gram.y 12662 · role: list

- **Summary:** Comma-separated list of returning_option.
- **Node mapping:** SeparatedSyntaxList\<ReturningOptionSyntax>
- **FIRST:** OLD NEW

### `returning_option`

gram.y 12667 · role: option

- **Summary:** OLD|NEW AS ColId (AS mandatory).
- **Node mapping:** ReturningOptionSyntax
- **FIRST:** OLD NEW

### `returning_option_kind`

gram.y 12679 · role: keyword-category

- **Summary:** OLD or NEW (unreserved keywords).
- **Node mapping:** token
- **FIRST:** OLD NEW

### `DeleteStmt`

gram.y 12692 · role: statement

- **Summary:** [WITH ...] DELETE FROM relation [alias] [USING from_list] [WHERE expr | WHERE CURRENT OF c] [RETURNING ...].
- **Node mapping:** DeleteStatementSyntax
- **FIRST:** WITH WITH_LA DELETE_P

### `using_clause`

gram.y 12706 · role: clause

- **Summary:** Optional USING from_list in DELETE.
- **Node mapping:** DeleteUsingClauseSyntax (optional; SeparatedSyntaxList\<TableReferenceSyntax>)
- **FIRST:** USING | empty

### `LockStmt`

gram.y 12719 · role: statement

- **Summary:** LOCK [TABLE] relation_expr_list [IN lock_type MODE] [NOWAIT].
- **Node mapping:** LockStatementSyntax
- **FIRST:** LOCK_P

### `opt_lock`

gram.y 12730 · role: clause

- **Summary:** Optional IN lock_type MODE.
- **Node mapping:** LockModeClauseSyntax (optional)
- **FIRST:** IN_P | empty

### `lock_type`

gram.y 12734 · role: option

- **Summary:** One of eight lock-mode keyword sequences (1-3 tokens).
- **Node mapping:** inline in LockModeClauseSyntax (mode tokens)
- **FIRST:** ACCESS ROW SHARE EXCLUSIVE

### `opt_nowait`

gram.y 12744 · role: option

*Corrected by review item R-10-OC-7.*

- **Summary:** Optional NOWAIT (LockStmt). Also used by ALTER TABLE/INDEX/MATERIALIZED VIEW ALL IN TABLESPACE ... SET TABLESPACE name opt_nowait (2206-2356).
- **Node mapping:** token (optional)
- **FIRST:** NOWAIT | empty

### `opt_nowait_or_skip`

gram.y 12748 · role: option

- **Summary:** NOWAIT | SKIP LOCKED | empty; used by for_locking_item.
- **Node mapping:** inline in LockingClauseSyntax (wait-policy tokens)
- **FIRST:** NOWAIT SKIP | empty

### `UpdateStmt`

gram.y 12762 · role: statement

- **Summary:** [WITH ...] UPDATE relation [alias] SET list [FROM ...] [WHERE expr | WHERE CURRENT OF c] [RETURNING ...].
- **Node mapping:** UpdateStatementSyntax
- **FIRST:** WITH WITH_LA UPDATE

### `set_clause_list`

gram.y 12780 · role: list

*Corrected by review item R-10-OC-7.*

- **Summary:** Comma-separated set_clause list (single-column or parenthesized multi-column assignments). Also reused by MERGE's merge_update (12929), so the shared routine must not assume an UPDATE context.
- **Node mapping:** SeparatedSyntaxList\<SetClauseSyntax>
- **FIRST:** ColId '('

## Decision procedures

### DP-10-01 · AlterDatabaseStmt/AlterDatabaseSetStmt · gram.y 11696

- **Problem:** After ALTER DATABASE name Bison chooses among alts 11697/11705/11713/11722, AlterDatabaseSetStmt 11732, RenameStmt 9551, AlterOwnerStmt 10560. OWNER and SET TABLESPACE are shared prefixes, and an empty createdb_opt_list is the default reduction (state 968).
- **Lookahead:** LL(3) for SET TABLESPACE \<ColId>; LL(2) for OWNER TO
- **Procedure:** switch(cur): WITH -> alt 11697, then parse createdb_opt_list, which may be empty. SET -> if Peek1==TABLESPACE && IsColId(Peek2) then alt 11713 (SET TABLESPACE name); otherwise AlterDatabaseSetStmt (SET set_rest), where TABLESPACE is a var_name followed by TO, '=', '.' or FROM. RESET -> AlterDatabaseSetStmt. REFRESH -> expect COLLATION VERSION_P. RENAME -> RenameStmt. OWNER -> AlterOwnerStmt if Peek1==TO, else alt 11705. IDENT|CONNECTION|ENCODING|LOCATION|TABLESPACE|TEMPLATE -> alt 11705. Any other token (WITH_LA, ';', EOF, ...) -> alt 11705 with an empty list; the statement ends and the caller reports any error at that token.
- **Examples:**
  - ALTER DATABASE d SET TABLESPACE ts
  - ALTER DATABASE d SET TABLESPACE = 'x'
  - ALTER DATABASE d OWNER bob

### DP-10-02 · createdb_opt_items/createdb_opt_item/createdb_opt_name/opt_equal · gram.y 11640

- **Problem:** The option list has no separators. Names are a closed token set (IDENT plus 6 keywords, not ColId), and values may be keywords. Item boundaries are safe only because each value is a single token (two for a signed number).
- **Lookahead:** LL(1)
- **Procedure:** while cur in {IDENT, CONNECTION, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE}: read the name; CONNECTION must be followed by LIMIT (else error at that token). TryConsume('='). Value: '+'|'-' followed by ICONST|FCONST, or ICONST|FCONST -> NumericOnly; DEFAULT -> default; TRUE_P|FALSE_P|ON|SCONST|NonReservedWord -> string; anything else -> error at cur. Any other keyword (OIDS, SCHEMA, ...) ends the list.
- **Examples:**
  - CREATE DATABASE d OWNER = template TEMPLATE template0
  - ALTER DATABASE d oids 1  -- error at oids
  - ALTER DATABASE d CONNECTION 5  -- error at 5

### DP-10-03 · DropdbStmt · gram.y 11750

- **Problem:** IF_P is unreserved, so it can be the database name. opt_with (1228) accepts both WITH and WITH_LA.
- **Lookahead:** LL(2)
- **Procedure:** After DROP DATABASE: if cur==IF_P && Peek1==EXISTS, consume both; then name (ColId). Then: WITH|WITH_LA -> consume and require '('; '(' -> '(' FORCE (',' FORCE)\* ')'; anything else -> end.
- **Examples:**
  - DROP DATABASE if
  - DROP DATABASE IF EXISTS if WITH (FORCE, FORCE)
  - DROP DATABASE d WITH ORDINALITY  -- error at ORDINALITY

### DP-10-04 · AlterDomainStmt · gram.y 11870

- **Problem:** After ALTER DOMAIN any_name, SET and DROP each start several alternatives (alter_column_default, NOT NULL, CONSTRAINT, SET SCHEMA from AlterObjectSchemaStmt 10228). In DROP CONSTRAINT, IF can be a constraint name. RENAME (9561/9571) and OWNER TO (10569) share the prefix.
- **Lookahead:** LL(2)
- **Procedure:** SET -> Peek1: DEFAULT -> SET DEFAULT a_expr; NOT -> SET NOT NULL_P; SCHEMA -> AlterObjectSchemaStmt; else error at Peek1. DROP -> Peek1: DEFAULT -> DROP DEFAULT; NOT -> DROP NOT NULL_P; CONSTRAINT -> consume, then IF EXISTS only if cur==IF_P && Peek1==EXISTS, then name, then CASCADE|RESTRICT|empty. ADD_P -> DomainConstraint. VALIDATE -> CONSTRAINT name. RENAME/OWNER -> the other statements. NOT before IN/LIKE/... is NOT_LA, which is an error here.
- **Examples:**
  - ALTER DOMAIN d DROP CONSTRAINT if
  - ALTER DOMAIN d DROP CONSTRAINT if exists  -- error at end of input
  - ALTER DOMAIN d SET SCHEMA s

### DP-10-05 · AlterCollationStmt/AlterTSDictionaryStmt/AlterSystemStmt · gram.y 11816

- **Problem:** ALTER COLLATION any_name and ALTER TEXT SEARCH DICTIONARY any_name share their prefix with RenameStmt, AlterObjectSchemaStmt and AlterOwnerStmt. ALTER SYSTEM only allows generic_set and generic_reset.
- **Lookahead:** LL(1)
- **Procedure:** Parse any_name (ColId ('.' ColLabel)\*), then dispatch on one token. COLLATION: REFRESH -> VERSION_P; RENAME/SET/OWNER -> other statements. DICTIONARY: '(' -> definition; RENAME/SET/OWNER -> other statements. SYSTEM: SET -> var_name ('.' ColId)\* then TO|'=' then var_list|DEFAULT|NULL_P; RESET -> var_name | ALL.
- **Examples:**
  - ALTER COLLATION c REFRESH VERSION
  - ALTER SYSTEM SET TIME ZONE 'UTC'  -- error at ZONE
  - ALTER SYSTEM SET transaction TO x

### DP-10-06 · AlterTSConfigurationStmt · gram.y 11967

- **Problem:** Six alternatives share the prefix ALTER TEXT SEARCH CONFIGURATION any_name. After ALTER MAPPING FOR name_list, either any_with or REPLACE follows.
- **Lookahead:** LL(1)
- **Procedure:** ADD_P -> MAPPING FOR name_list any_with any_name_list. ALTER -> MAPPING, then REPLACE -> any_name any_with any_name, or FOR -> name_list then (WITH|WITH_LA -> any_name_list | REPLACE -> any_name any_with any_name | else error). DROP -> MAPPING, then (IF_P EXISTS FOR | FOR) name_list. RENAME/SET/OWNER -> other statements. name_list continues only on ',', so REPLACE right after a name is always the keyword.
- **Examples:**
  - ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR replace REPLACE a WITH b
  - ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR word WITH ordinality
  - ALTER TEXT SEARCH CONFIGURATION c DROP MAPPING IF EXISTS FOR a, b

### DP-10-07 · CreateDomainStmt · gram.y 11857

*Corrected by review item R-10-OC-3.*

- **Problem:** ColQualList is a loop with no terminator. Bison reduces CreateDomainStmt by default reduction on any token that cannot start a ColConstraint (state 3917), so SplitColQualList runs before the next token is checked. The check runs only after that token has been lexed, though, so a lexical error in that token comes first. So does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST.
- **Lookahead:** LL(1)
- **Procedure:** CREATE DOMAIN any_name, TryConsume(AS), Typename. Loop while cur in {CONSTRAINT, NOT, NULL_P, UNIQUE, PRIMARY, CHECK, DEFAULT, GENERATED, REFERENCES, DEFERRABLE, INITIALLY, ENFORCED, COLLATE}; NOT_LA ends the loop. Right after the loop, run the SplitColQualList check (a second COLLATE is an error); only then may the caller validate the end of the statement. Lexical errors in the token that ended the loop, and in base_yylex's extra token after it, still come first (N-10-02).
- **Examples:**
  - CREATE DOMAIN d AS int COLLATE "C" COLLATE "POSIX" garbage  -- COLLATE error first
  - CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops  -- unterminated quoted string first (T-10-039)
  - CREATE DOMAIN d int NOT IN  -- syntax error at NOT
  - CREATE DOMAIN d AS int PRIMARY KEY

### DP-10-08 · CreateConversionStmt · gram.y 12053

- **Problem:** In the CREATE dispatch, DEFAULT can only start CREATE DEFAULT CONVERSION.
- **Lookahead:** LL(1) after CREATE
- **Procedure:** At CREATE: DEFAULT -> consume, expect CONVERSION_P; CONVERSION_P -> conversion. Then any_name FOR SCONST TO SCONST FROM any_name. SCONST includes filtered USCONST.
- **Examples:**
  - CREATE DEFAULT CONVERSION c FOR 'LATIN1' TO 'UTF8' FROM f
  - CREATE CONVERSION c FOR 'a' TO 'b' FROM f

### DP-10-09 · RepackStmt (REPACK alts) · gram.y 12081

- **Problem:** Alts 12081/12092/12103 share the prefix REPACK opt_utility_option_list. USING INDEX may take an index name, but only when a relation was given.
- **Lookahead:** LL(1)
- **Procedure:** REPACK; if cur=='(', parse '(' utility_option_list ')'. If IsColId(cur): qualified_name; if cur=='(', parse '(' name_list ')'; if cur==USING: expect INDEX, then parse name if IsColId(cur). Else if cur==USING: expect INDEX with no name (alt 12103). End.
- **Examples:**
  - REPACK USING INDEX idx  -- error at idx
  - REPACK (ANALYZE) t (a) USING INDEX
  - REPACK VERBOSE t  -- error at VERBOSE

### DP-10-10 · RepackStmt (CLUSTER alts) · gram.y 12114

*Corrected by review item R-10-OC-1.*

- **Problem:** CLUSTER '(' starts either alt 12114 or alt 12126. In state 9 the empty opt_verbose (the default reduction) competes with the empty opt_utility_option_list of alt 12126, which is reduced only on ';' and $end. After VERBOSE (state 674), 'CLUSTER VERBOSE .' (12152) is reduced on ';' and $end and 'opt_verbose: VERBOSE .' otherwise. After a ColId, the choice is name ON (12164) versus qualified_name (12138).
- **Lookahead:** LL(2)
- **Procedure:** CLUSTER; if cur=='(': parse '(' utility_option_list ')'; if IsColId(cur), parse qualified_name [USING name], else end. Otherwise v=TryConsume(VERBOSE) (VERBOSE is type_func_name, never ColId). If !IsColId(cur): end. Else if Peek1==ON: name ON qualified_name. Else: qualified_name [USING name].
- **Examples:**
  - CLUSTER VERBOSE idx ON t
  - CLUSTER (VERBOSE) idx ON t  -- error at ON
  - CLUSTER t.x ON y  -- error at ON

### DP-10-11 · VacuumStmt · gram.y 12193

- **Problem:** Parenthesized options versus legacy keywords. Legacy keywords are type_func_name or reserved (never ColId) and must appear in a fixed order.
- **Lookahead:** LL(1)
- **Procedure:** VACUUM; if cur=='(': options, then relations. Otherwise TryConsume FULL, FREEZE, VERBOSE, then ANALYZE|ANALYSE, in that order; then relations if IsColId(cur) || cur==ONLY. A keyword out of order is an error at that keyword.
- **Examples:**
  - VACUUM VERBOSE FULL t  -- error at FULL
  - VACUUM FULL (VERBOSE)  -- error at (
  - VACUUM t \* (a)

### DP-10-12 · AnalyzeStmt · gram.y 12225

- **Problem:** After the keyword, '(' options, VERBOSE, a relation list and the empty case compete; options and VERBOSE are mutually exclusive.
- **Lookahead:** LL(1)
- **Procedure:** analyze_keyword; if cur=='(', parse options; else if cur==VERBOSE, consume it. Then relations if IsColId(cur) || cur==ONLY.
- **Examples:**
  - ANALYZE VERBOSE (a)  -- error at (
  - ANALYZE (VERBOSE) VERBOSE t  -- error at 2nd VERBOSE
  - ANALYZE (VERBOSE) t (a)

### DP-10-13 · opt_vacuum_relation_list/vacuum_relation/opt_name_list · gram.y 12273

- **Problem:** Optional list followed by the end of the statement; each relation may carry a column list.
- **Lookahead:** LL(1)
- **Procedure:** If IsColId(cur) || cur==ONLY: repeat { relation_expr (qualified_name ['\*'] | ONLY qualified_name | ONLY '(' qualified_name ')'); if cur=='(', parse '(' name_list ')' } while TryConsume(',').
- **Examples:**
  - VACUUM FULL FREEZE VERBOSE ANALYZE ONLY t (a), u
  - ANALYZE ONLY t

### DP-10-14 · ExplainStmt · gram.y 12301

- **Problem:** '(' after EXPLAIN opens either utility options (12329) or a parenthesized SelectStmt (12302). VALUES is both a NonReservedWord option name and the start of a VALUES clause.
- **Lookahead:** LL(3)
- **Procedure:** ANALYZE|ANALYSE -> consume, TryConsume(VERBOSE), ExplainableStmt. VERBOSE -> consume, ExplainableStmt. '(' -> let t1=Peek1: if t1 in {SELECT, TABLE, WITH, WITH_LA, '('} or (t1==VALUES && Peek2=='('), parse ExplainableStmt with the full SelectStmt parser starting at '('; otherwise '(' utility_option_list ')' ExplainableStmt (any other t1 errors at t1 on either path). Otherwise ExplainableStmt. A '(' after legacy ANALYZE/VERBOSE is always a select.
- **Examples:**
  - EXPLAIN (VALUES (1))
  - EXPLAIN (values, costs off) SELECT 1
  - EXPLAIN ANALYZE (FORMAT JSON) SELECT 1  -- error at FORMAT

### DP-10-15 · ExplainableStmt/PreparableStmt (+ InsertStmt/UpdateStmt/DeleteStmt opt_with_clause) · gram.y 12339

- **Problem:** A leading WITH/WITH_LA with_clause is shared by SELECT, INSERT, UPDATE, DELETE and MERGE; Bison decides only after the with_clause.
- **Lookahead:** LL(1) after with_clause
- **Procedure:** If cur in {WITH, WITH_LA}: parse with_clause, then INSERT|UPDATE|DELETE_P|MERGE -> that DML with the with_clause attached; SELECT|VALUES|TABLE|'(' -> continue SelectStmt (with_clause select_clause ...); else error at cur. Without WITH: SELECT|VALUES|TABLE|'(' -> SelectStmt; INSERT/UPDATE/DELETE_P/MERGE -> DML. ExplainableStmt only: DECLARE, CREATE (see the CTAS decision point), REFRESH, EXECUTE.
- **Examples:**
  - EXPLAIN WITH time AS (SELECT 1) SELECT 1
  - EXPLAIN WITH x AS (SELECT 1) CREATE TABLE t AS SELECT 1  -- error at CREATE
  - PREPARE p AS EXECUTE q  -- error at EXECUTE

### DP-10-16 · ExecuteStmt (CTAS alts) / ExplainableStmt CREATE · gram.y 12397

*Corrected by review item R-10-REF-1, R-03-REF-1 (chunk 03).*

- **Problem:** CREATE ... TABLE ... AS EXECUTE shares its whole prefix with CreateAsStmt (4886). Inside ExplainableStmt, only TABLE (CTAS or AS EXECUTE) or MATERIALIZED may follow CREATE OptTemp. At top level, the CREATE OptTemp prefix is shared with more statements. CreateSeqStmt has CREATE OptTemp SEQUENCE (5027/5038). ViewStmt has CREATE OptTemp [RECURSIVE] VIEW (11526/11554, plus the OR REPLACE forms 11540/11573). After TABLE qualified_name, CreateStmt also continues with OF any_name and PARTITION OF (3732-3795) and with '(' OptTableElementList ')'. The GLOBAL WARNING is emitted on all these paths too. UNLOGGED can be OptTemp or OptNoLog, and IF can be the table name.
- **Lookahead:** LL(2); in Context B, the '(' after the table name is decided by the CreateStmt/CreateAsStmt rule (DP-03-03, DP-04-01).
- **Procedure:** The procedure depends on the context.
  - Context A, inside ExplainableStmt: consume the OptTemp tokens (TEMPORARY|TEMP|LOCAL (TEMPORARY|TEMP)|GLOBAL (TEMPORARY|TEMP)|UNLOGGED) and emit the GLOBAL WARNING right after TEMP/TEMPORARY is consumed, before the next token is fetched. If cur==MATERIALIZED and the prefix is none or UNLOGGED, parse CreateMatViewStmt. Otherwise expect TABLE, then [IF_P NOT EXISTS when cur==IF_P && Peek1==NOT], create_as_target, AS, then (EXECUTE name execute_param_clause | SelectStmt) and opt_with_data. Any other token is a syntax error at that token.
  - Context B, top-level CREATE (without OR REPLACE): consume the OptTemp tokens the same way (emit the WARNING at GLOBAL with SQLSTATE 01000, before fetching the next token). Then switch(cur). SEQUENCE: CreateSeqStmt. VIEW or RECURSIVE: ViewStmt, which accepts every OptTemp form including UNLOGGED. MATERIALIZED: CreateMatViewStmt only if the prefix is none or UNLOGGED, else a syntax error at MATERIALIZED. TABLE: [IF NOT EXISTS], qualified_name, then OF goes to the typed-table CreateStmt and PARTITION to the partition CreateStmt. '(' must be decided between the CreateStmt element list and the CTAS column list (rule from the CreateStmt/CreateAsStmt chunk, DP-03-03 and DP-04-01: a ColId followed by ',' or ')' means CTAS). Any other token continues create_as_target ... AS, then EXECUTE gives the ExecuteStmt CTAS and anything else gives SelectStmt (CreateAsStmt). After a non-empty prefix, any other token is a syntax error at that token. With an empty prefix, fall through to the remaining CREATE statements.
  - After CREATE OR REPLACE (DP-03-04): only ViewStmt has the form CREATE OR REPLACE OptTemp (11540, 11573). A non-empty OptTemp (TEMP, TEMPORARY, LOCAL/GLOBAL TEMP[ORARY] with the GLOBAL warning, or UNLOGGED, never OptNoLog) must be followed by VIEW or RECURSIVE. Any other token (TABLE, SEQUENCE, MATERIALIZED, FUNCTION, ...) is a syntax error at that token. With an empty OptTemp, the normal CREATE OR REPLACE dispatch applies.
- **Examples:**
  - CREATE TABLE if AS EXECUTE p (1) WITH NO DATA
  - EXPLAIN CREATE TEMP MATERIALIZED VIEW mv AS SELECT 1  -- error at MATERIALIZED
  - EXPLAIN CREATE TABLE t (a int)  -- error at int
  - CREATE TEMP VIEW v AS SELECT 1  (top level: ViewStmt)
  - CREATE GLOBAL TEMP SEQUENCE s  (top level: CreateSeqStmt, with the GLOBAL WARNING)
  - CREATE UNLOGGED VIEW v AS SELECT 1  (accepted by the raw parser)

### DP-10-17 · ExecuteStmt alt 12389 / execute_param_clause · gram.y 12435

- **Problem:** The argument list is optional and non-empty when present; opt_with_data exists only in the CTAS forms.
- **Lookahead:** LL(1)
- **Procedure:** EXECUTE name; if cur=='(', parse '(' a_expr (',' a_expr)\* ')'. Stop there; a WITH after a plain EXECUTE is an error.
- **Examples:**
  - EXECUTE p ()  -- error at )
  - EXECUTE p(1) WITH NO DATA  -- error at WITH

### DP-10-18 · PrepareStmt · gram.y 12359

- **Problem:** TRANSACTION is unreserved: PREPARE TRANSACTION 'gid' (TransactionStmt 11421) competes with a prepared statement named transaction.
- **Lookahead:** LL(2)
- **Procedure:** After PREPARE: if cur==TRANSACTION && Peek1==SCONST -> TransactionStmt. Else name (ColId), optional '(' type_list ')', expect AS, then PreparableStmt.
- **Examples:**
  - PREPARE transaction AS SELECT 1
  - PREPARE TRANSACTION 'gid'
  - PREPARE p (int, text) AS INSERT INTO t VALUES ($1, $2)

### DP-10-19 · DeallocateStmt · gram.y 12446

- **Problem:** PREPARE is unreserved, so it is either the noise keyword or the statement name.
- **Lookahead:** LL(2)
- **Procedure:** After DEALLOCATE: if cur==PREPARE && (IsColId(Peek1) || Peek1==ALL), consume PREPARE as the keyword. Then ALL -> isall; else name (ColId, which may be PREPARE itself).
- **Examples:**
  - DEALLOCATE PREPARE
  - DEALLOCATE PREPARE prepare
  - DEALLOCATE PREPARE 1  -- error at 1

### DP-10-20 · insert_target · gram.y 12509

- **Problem:** An alias requires AS; a bare alias would conflict with VALUES.
- **Lookahead:** LL(1)
- **Procedure:** qualified_name; if cur==AS, consume it and read a ColId alias. A bare identifier after the table is not an alias, so insert_rest fails at it.
- **Examples:**
  - INSERT INTO t x VALUES (1)  -- error at x
  - INSERT INTO t AS values VALUES (1)

### DP-10-21 · insert_rest · gram.y 12535

- **Problem:** '(' after insert_target starts either the column list or a parenthesized SelectStmt. VALUES is a col_name_keyword (so a ColId) and also starts a VALUES clause.
- **Lookahead:** LL(3)
- **Procedure:** Let t1=Peek1 after '('. If t1 in {SELECT, TABLE, WITH, WITH_LA, '('} or (t1==VALUES && Peek2=='('): parse SelectStmt with the full parser starting at '(' (UNION/ORDER BY may follow). Else if IsColId(t1): '(' insert_column_list ')', then an OVERRIDING clause or SelectStmt. Else error at t1.
- **Examples:**
  - INSERT INTO t (values) VALUES (1)
  - INSERT INTO t (VALUES (1))
  - INSERT INTO t (SELECT 1) UNION (SELECT 2)

### DP-10-22 · insert_rest (tails) · gram.y 12521

- **Problem:** DEFAULT VALUES is allowed only directly after the target; OVERRIDING must be followed by a SelectStmt.
- **Lookahead:** LL(1)
- **Procedure:** After insert_target: DEFAULT -> expect VALUES; OVERRIDING -> USER|SYSTEM_P, VALUE_P, SelectStmt; '(' -> the column-list-or-select decision above; SELECT|VALUES|TABLE|WITH|WITH_LA -> SelectStmt; else error. After a column list: OVERRIDING ... SelectStmt, or SelectStmt (DEFAULT here is an error).
- **Examples:**
  - INSERT INTO t (a) DEFAULT VALUES  -- error at DEFAULT
  - INSERT INTO t OVERRIDING SYSTEM VALUE DEFAULT VALUES  -- error at DEFAULT
  - INSERT INTO t (a) OVERRIDING USER VALUE SELECT 1

### DP-10-23 · insert_column_item · gram.y 12568

*Corrected by review item R-10-OC-3.*

- **Problem:** The opt_indirection loop ends by default reduction on any token other than '.' or '[' (state 4927); check_indirection runs at that point, before ',' or ')' is validated. It runs only after that token has been lexed, though: a lexical error in it, or a lexical or UESCAPE error in the extra token that base_yylex lexes when it is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST, comes first (N-10-02).
- **Lookahead:** LL(1)
- **Procedure:** ColId; while cur in {'.', '['}: indirection_el ('.' attr_name | '.' '\*' | '[' a_expr ']' | slice). Then, immediately: if an A_Star is not the last element, report improper use of "\*" at cur. Then expect ',' or ')'.
- **Examples:**
  - INSERT INTO t (a.\*.b) VALUES (1)
  - INSERT INTO t (a.\*.b garbage
  - INSERT INTO t (a[1].b, c) SELECT 1, 2

### DP-10-24 · opt_on_conflict/opt_conf_expr · gram.y 12579

- **Problem:** There are three conflict-target forms and three DO actions. DO SELECT takes only for_locking_strength: no OF, NOWAIT or SKIP LOCKED.
- **Lookahead:** LL(1)
- **Procedure:** If cur==ON: expect CONFLICT. Target: '(' -> index_params ')' [WHERE a_expr]; ON -> CONSTRAINT name; DO -> no target; else error. Expect DO, then: SELECT -> [FOR (UPDATE | NO KEY UPDATE | SHARE | KEY SHARE)] [WHERE a_expr]; UPDATE -> SET set_clause_list [WHERE a_expr]; NOTHING; else error.
- **Examples:**
  - INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR UPDATE NOWAIT RETURNING \*  -- error at NOWAIT
  - INSERT INTO t VALUES (1) ON CONFLICT ON CONSTRAINT c WHERE x DO NOTHING  -- error at WHERE
  - INSERT INTO t VALUES (1) ON CONFLICT DO SELECT

### DP-10-25 · returning_clause/returning_with_clause · gram.y 12642

- **Problem:** WITH directly after RETURNING starts the options block; target_list can never start with WITH or WITH_LA.
- **Lookahead:** LL(1)
- **Procedure:** If cur==RETURNING: consume. If cur==WITH: '(' (OLD|NEW) AS ColId (',' ...)\* ')'. Then target_list. WITH_LA (WITH before TIME/ORDINALITY) -> error at the WITH token.
- **Examples:**
  - INSERT INTO t VALUES (1) RETURNING WITH (OLD AS o, NEW AS n) o.\*, n.\*
  - INSERT INTO t VALUES (1) RETURNING WITH (old o) \*  -- error at o
  - INSERT INTO t VALUES (1) RETURNING WITH time  -- error at WITH

### DP-10-26 · DeleteStmt/UpdateStmt (relation_expr_opt_alias 14246) · gram.y 12692

- **Problem:** A bare alias after the target relation competes with the following keyword. %prec UMINUS makes SET never a bare alias, and LALR state 1514 is shared by UPDATE, DELETE and MERGE.
- **Lookahead:** LL(1)
- **Procedure:** After relation_expr: if cur==AS, consume it and read a ColId alias; else if IsColId(cur) && cur!=SET, it is the alias; otherwise there is no alias. UPDATE then requires SET; DELETE continues with [USING from_list] [WHERE ...] [RETURNING ...].
- **Examples:**
  - DELETE FROM t set  -- error at set
  - UPDATE t set set = 1
  - UPDATE t set SET x = 1  -- error at x

### DP-10-27 · LockStmt/opt_lock/lock_type/opt_nowait · gram.y 12719

- **Problem:** The lock_type alternatives share the prefixes ACCESS, ROW and SHARE.
- **Lookahead:** LL(1)
- **Procedure:** LOCK [TABLE] relation_expr (',' relation_expr)\*. If cur==IN_P: ACCESS -> SHARE|EXCLUSIVE; ROW -> SHARE|EXCLUSIVE; SHARE -> UPDATE EXCLUSIVE | ROW EXCLUSIVE | nothing; EXCLUSIVE. Then expect MODE. Then TryConsume(NOWAIT).
- **Examples:**
  - LOCK t IN SHARE UPDATE MODE  -- error at MODE
  - LOCK TABLE ONLY t, u IN SHARE ROW EXCLUSIVE MODE NOWAIT
  - LOCK t IN ROW MODE  -- error at MODE

### DP-10-28 · opt_nowait_or_skip · gram.y 12748

- **Problem:** SKIP must be followed by LOCKED; the following tokens never overlap with this clause.
- **Lookahead:** LL(1)
- **Procedure:** NOWAIT -> consume; SKIP -> consume, expect LOCKED; otherwise empty.
- **Examples:**
  - SELECT 1 FOR UPDATE SKIP LOCKED
  - SELECT 1 FOR UPDATE SKIP  -- error at end of input

### DP-10-29 · UpdateStmt/set_clause_list (+ DeleteStmt tails) · gram.y 12762

- **Problem:** Clauses come in a fixed order and the list is ','-separated. WHERE CURRENT OF competes with an expression on a column named current.
- **Lookahead:** LL(1); LL(2) for WHERE CURRENT OF
- **Procedure:** UPDATE relation_expr_opt_alias SET set_clause (',' set_clause)\*, [FROM from_list], [WHERE: CURRENT_P OF cursor_name if cur==CURRENT_P && Peek1==OF, else a_expr], [RETURNING ...]. DELETE uses the same WHERE and RETURNING handling after using_clause.
- **Examples:**
  - UPDATE t \* SET a = 1 FROM u WHERE t.id = u.id RETURNING \*
  - UPDATE t SET (a, b) = (1, 2), c = DEFAULT
  - UPDATE t set = 1  -- error at =

## Precedence

### PREC-10-01 · gram.y 14246

- **Rule:** relation_expr_opt_alias: relation_expr %prec UMINUS (crossRef), effect in UpdateStmt 12762
- **Precedence:** rule UMINUS > token SET (IDENT level): resolved as reduce
- **Effect:** LALR state 1514 resolves reduce (no alias) vs shifting SET as a ColId alias in favour of reduce. After UPDATE t, a following SET is always the SET keyword; an alias named set needs AS. UPDATE t set set = 1 parses; UPDATE t set SET x = 1 errors at x.

### PREC-10-02 · gram.y 14246

*Corrected by review item R-10-OC-4.*

- **Rule:** same rule, effect in DeleteStmt 12692 (and MergeStmt) via the shared LALR state 1514
- **Precedence:** SET \< UMINUS
- **Effect:** State 1514 is merged across UPDATE, DELETE and MERGE (lookaheads $end RETURNING SET USING WHERE ')' ';'), so the shift of SET as an alias is removed everywhere. DELETE FROM t set and MERGE INTO t set USING ... give a syntax error at "set"; DELETE FROM t foo is fine. The RD alias test must be IsColId(cur) && cur != SET. No %prec occurs in 11635-12784, and no chunk rule other than 1905 (this rule, relation_expr_opt_alias: relation_expr %prec UMINUS) has a precedence-resolved conflict (verified against all 1455 resolutions). Two crossRef resolutions are still reachable from this chunk and the crossRef parsers must honour them. (a) In def_arg state 4583, rule 2707 unreserved_keyword: OPERATOR loses to '(', reached through AlterTSDictionaryStmt's definition (T-10-037). (b) At a_expr starts (state 1342), 'operator(' always begins qual_Op, so EXECUTE p (operator(1)) and UPDATE t SET a = operator(1) are rejected at '1'.

## Action checks

### CHK-10-01 · CreateDomainStmt · gram.y 11864

*Corrected by review item R-10-OC-3.*

- **Message:** `multiple COLLATE clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** parser_errposition(c->location): start of the COLLATE keyword of the second COLLATE clause in ColQualList (ColConstraint 'COLLATE any_name' at gram.y 3994, location @1 at 4005)
- **Condition:** ColQualList contains two or more COLLATE any_name items. SplitColQualList runs when CreateDomainStmt is reduced, which is a default reduction on any token after ColQualList (state 3917), so it fires before any syntax error at that token. The check runs only after the lookahead has been lexed, so a lexical error in that token comes first. So does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST (T-10-039). Its elog(ERROR, unexpected node type) is unreachable.

### CHK-10-02 · insert_column_item · gram.y 12573

*Corrected by review item R-10-OC-3.*

- **Message:** `improper use of "*" (parser_yyerror: 'improper use of "*" at or near "<lookahead text>"', or 'improper use of "*" at end of input')`
- **SQLSTATE:** `42601`
- **Position:** current lookahead token: the first token after the item's indirection, usually ')' or ','. State 4927 has shifts on '.' and '[', so the lookahead has already been read.
- **Condition:** opt_indirection contains '.' '\*' (A_Star) followed by another indirection element (e.g. a.\*.b, a.\*[1], a.\*.\*). check_indirection runs at the default reduction on any token other than '.' or '['. It runs only after that lookahead has been lexed, so a lexical error in it comes first, and so does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST (N-10-02).

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

The spec's notices entry is restored, with review item R-10-OC-8's correction (SQLSTATE 01000), as note N-10-13.

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-10-001** · accept · `ALTER DATABASE d`  
  Alt 11705 with an empty createdb_opt_list (default reduction in state 968).
- **T-10-002** · reject · `ALTER DATABASE d WITH ORDINALITY`  
  WITH becomes WITH_LA, and AlterDatabaseStmt accepts only plain WITH: syntax error at or near "WITH".
- **T-10-003** · accept · `ALTER DATABASE d SET TABLESPACE = 'x'`  
  The token after TABLESPACE is '=', so this is AlterDatabaseSetStmt (generic_set on var tablespace), not alt 11713.
- **T-10-004** · reject · `ALTER DATABASE d CONNECTION LIMIT 5 OWNER TO bob`  
  OWNER TO is only valid directly after the name (AlterOwnerStmt); here OWNER is an option name: syntax error at or near "TO".
- **T-10-005** · accept · `DROP DATABASE if`  
  IF_P is not followed by EXISTS, so it is the database name.
- **T-10-006** · reject · `DROP DATABASE d WITH ORDINALITY`  
  opt_with accepts WITH_LA, then '(' is required: syntax error at or near "ORDINALITY".
- **T-10-007** · reject · `CREATE DOMAIN d AS int COLLATE "C" COLLATE "POSIX" garbage`  
  CreateDomainStmt is reduced by default before 'garbage' is checked: ERROR 42601 'multiple COLLATE clauses not allowed', cursor at the second COLLATE (character 36).
- **T-10-008** · accept · `CREATE DOMAIN d AS int PRIMARY KEY`  
  ColQualList accepts any column constraint; DefineDomain rejects it only after parsing.
- **T-10-009** · accept · `ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR word WITH ordinality`  
  any_with accepts WITH_LA, and ordinality is a ColId dictionary name.
- **T-10-010** · reject · `ALTER SYSTEM SET TIME ZONE 'UTC'`  
  ALTER SYSTEM uses generic_set only: TIME is a var_name, then TO or '=' is required: syntax error at or near "ZONE".
- **T-10-011** · reject · `REPACK USING INDEX idx`  
  An index name is allowed only after a relation (alt 12081); alt 12103 ends after USING INDEX: syntax error at or near "idx".
- **T-10-012** · accept · `CLUSTER VERBOSE idx ON t`  
  Pre-8.3 form (alt 12164): a name followed by ON.
- **T-10-013** · reject · `CLUSTER (VERBOSE) idx ON t`  
  After parenthesized options only qualified_name [USING name] is allowed (alt 12114): syntax error at or near "ON".
- **T-10-014** · reject · `VACUUM VERBOSE FULL t`  
  Legacy keyword order is fixed and FULL is not a ColId: syntax error at or near "FULL".
- **T-10-015** · accept · `EXPLAIN (VALUES (1))`  
  '(' VALUES '(' takes the parenthesized-SelectStmt path (12302), not options.
- **T-10-016** · accept · `EXPLAIN (values, costs off) SELECT 1`  
  VALUES not followed by '(' is an option name (NonReservedWord); the raw parser accepts it and the unknown option is rejected at execution.
- **T-10-017** · reject · `EXPLAIN ANALYZE (FORMAT JSON) SELECT 1`  
  After legacy ANALYZE, '(' must start a select; FORMAT is FORMAT_LA here: syntax error at or near "FORMAT".
- **T-10-018** · accept · `EXPLAIN (WITH ordinality AS (SELECT 1) SELECT 1)`  
  with_clause accepts WITH_LA, so '(' WITH_LA takes the select path.
- **T-10-019** · accept · `PREPARE transaction AS SELECT 1`  
  TRANSACTION is not followed by SCONST, so it is the statement name.
- **T-10-020** · accept · `DEALLOCATE PREPARE`  
  PREPARE followed by end of input is the statement name.
- **T-10-021** · accept · `CREATE TABLE if AS EXECUTE p (1) WITH NO DATA`  
  IF is not followed by NOT, so it is the table name; AS EXECUTE selects ExecuteStmt alt 12397.
- **T-10-022** · accept · `INSERT INTO t (values) VALUES (1)`  
  '(' VALUES ')' is a column named values.
- **T-10-023** · reject · `INSERT INTO t (a) DEFAULT VALUES`  
  DEFAULT VALUES is not allowed after a column list: syntax error at or near "DEFAULT".
- **T-10-024** · reject · `INSERT INTO t (a.*.b) VALUES (1)`  
  check_indirection at the insert_column_item reduction: ERROR 42601 improper use of "\*" at or near ")" (cursor at character 21).
- **T-10-025** · reject · `INSERT INTO t.* VALUES (1)`  
  Valid per the grammar, but the qualified_name action check_qualified_name rejects A_Star at the lookahead: syntax error at or near "VALUES".
- **T-10-026** · accept · `INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR KEY SHARE WHERE true RETURNING *`  
  PG19 DO SELECT with opt_for_locking_strength and where_clause.
- **T-10-027** · reject · `INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR UPDATE NOWAIT RETURNING *`  
  DO SELECT takes only for_locking_strength (no NOWAIT, SKIP LOCKED or OF): syntax error at or near "NOWAIT".
- **T-10-028** · accept · `INSERT INTO t VALUES (1) RETURNING WITH (OLD AS o, NEW AS n) o.*, n.*`  
  returning_with_clause with OLD/NEW AS ColId options.
- **T-10-029** · reject · `DELETE FROM t set`  
  LALR state 1514 is shared with UPDATE, and SET \< UMINUS removes the alias shift: syntax error at or near "set".
- **T-10-030** · accept · `UPDATE t set set = 1`  
  By precedence the first set is the SET keyword; the second is a column named set.
- **T-10-031** · accept · `CREATE TEMP VIEW v AS SELECT 1` · *review R-10-XT-1*  
  At top level, CREATE OptTemp is shared with ViewStmt (11526). DP-10-16's Context B sends VIEW to ViewStmt; Context A's 'otherwise expect TABLE', applied at top level, would wrongly reject at VIEW. *(corrected by R-10-REF-1)*
- **T-10-032** · reject · `EXPLAIN CREATE TEMP VIEW v AS SELECT 1` · *review R-10-XT-2*  
  Inside ExplainableStmt, only TABLE (CTAS or AS EXECUTE) or MATERIALIZED may follow CREATE OptTemp: syntax error at or near "VIEW" (char 21).
- **T-10-033** · reject · `CREATE DATABASE d OWNER nulls first` · *review R-10-XT-3*  
  NULLS before FIRST is filtered to NULLS_LA, which is not a NonReservedWord value: syntax error at or near "nulls" (char 25), not at "first". The value check must use filtered token kinds.
- **T-10-034** · reject · `INSERT INTO t (a.*.b, c) VALUES (1, 2)` · *review R-10-XT-4*  
  check_indirection runs when insert_column_item is reduced with lookahead ',': ERROR 42601 improper use of "\*" at or near "," (char 21).
- **T-10-035** · reject · `ALTER DOMAIN d ADD NOT NULL NOT VALID garbage` · *review R-10-XT-5*  
  DomainConstraintElem is reduced by default with lookahead 'garbage'. processCASbits then raises 0A000 'NOT NULL constraints cannot be marked NOT VALID' at the second NOT (char 29), before the syntax error at 'garbage'.
- **T-10-036** · reject · `CLUSTER VERBOSE a.b.c.d ON t` · *review R-10-XT-6*  
  Peek1 is '.', so this takes the qualified_name path. qualified_name is reduced with lookahead ON, and makeRangeVarFromQualifiedName raises 42601 'improper qualified name (too many dotted names): a.b.c.d' at char 17 instead of a syntax error at ON.
- **T-10-037** · reject · `ALTER TEXT SEARCH DICTIONARY d (x = operator(1))` · *review R-10-XT-7*  
  In def_arg (state 4583), '(' after OPERATOR is shifted as qual_all_Op because OPERATOR \< '(', so operator(1) is not read as a type with a typmod: syntax error at or near "1" (char 46). ALTER TEXT SEARCH DICTIONARY d (x = operator) is accepted.
- **T-10-038** · reject · `CREATE DOMAIN d int COLLATE a COLLATE b NOT garbage` · *review R-10-XT-8*  
  NOT is shifted as the start of another ColConstraint, so the syntax error at "garbage" (char 45) comes first and SplitColQualList never runs.
- **T-10-039** · reject · `CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops` · *review R-10-XT-9*  
  To classify the lookahead WITH, base_yylex lexes the next token. That raises 42601 'unterminated quoted string at or near "'oops"' (char 46) before CreateDomainStmt is reduced. With an IDENT x in place of WITH, 'multiple COLLATE clauses not allowed' (char 31) comes first.
- **T-10-040** · reject · `MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE` · *review R-10-XT-10*  
  relation_expr_opt_alias state 1514 is shared with MERGE, and SET \< UMINUS removes the alias shift: syntax error at or near "set" (char 14).

## Notes

- **N-10-01:** Verification: every test outcome and error token was checked by simulating the REL_19 LALR tables (bison 3.8.2 report) on hand-tokenized input with the parser.c filter applied. Action-check timing was confirmed from the observed reductions: CreateDomainStmt with lookahead garbage, insert_column_item with lookahead ')', qualified_name with lookahead VALUES.
- **N-10-02:** Default reductions: an action check runs when its rule is reduced, which happens on any lookahead that cannot extend the construct. So 'multiple COLLATE clauses' and 'improper use of "\*"' fire before a syntax error at the next token. The RD must run these checks as soon as the construct ends, before validating the next token. Caveat: the check runs only after the lookahead has been lexed, so a lexical error in that token comes first. So does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST. Example: CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops reports the unterminated string first (T-10-039). The RD must mirror base_yylex's lazy one-token lookahead in its error order (plan: RaiseIndex = horizon(k) = k + extra(k)). *(corrected by R-10-OC-3)*
- **N-10-03:** parser_yyerror-style checks (check_indirection here; check_qualified_name in crossRef qualified_name) report at the token after the construct. They can blame a valid token (INSERT INTO t.\* VALUES (1) gives a syntax error at "VALUES"); at EOF the message ends with 'at end of input'.
- **N-10-04:** Inputs the raw parser accepts that may be unexpected: ALTER DATABASE d; ALTER/CREATE DATABASE d WITH; ALTER DATABASE d OWNER bob and TABLESPACE x (as options); ALTER DATABASE d SET TABLESPACE = 'x' (a GUC); CREATE DOMAIN with PRIMARY KEY, REFERENCES or GENERATED; ON CONFLICT DO SELECT without RETURNING (rejected later in analysis); unknown EXPLAIN/VACUUM option names; DROP DATABASE d (FORCE, FORCE).
- **N-10-05:** Inputs it rejects that may be unexpected: a bare alias named set in DELETE/MERGE/UPDATE; INSERT INTO t x (alias needs AS); OVERRIDING ... DEFAULT VALUES; (cols) DEFAULT VALUES; REPACK USING INDEX idx; CLUSTER (opts) idx ON t; EXPLAIN ANALYZE (opts) ...; ALTER SYSTEM SET TIME ZONE/SCHEMA/NAMES; createdb option names that are keywords other than the six (e.g. OIDS); DO SELECT ... NOWAIT/SKIP LOCKED/OF.
- **N-10-06:** Lookahead filter: opt_with (DROP/CREATE DATABASE) and any_with accept WITH_LA, so the error moves to the next token. AlterDatabaseStmt's WITH, returning_with_clause and opt_with_data do not, so the error is at the WITH token. with_clause accepts WITH_LA, so a leading WITH_LA or '(' WITH_LA starts a select or DML. FORMAT_LA is a valid utility option name. NOT_LA cannot start a ColConstraint (CREATE DOMAIN d int NOT IN errors at NOT). USCONST becomes SCONST and UIDENT becomes IDENT before these rules see them.
- **N-10-07:** When the '(' decision in EXPLAIN or INSERT picks the select path, call the full SelectStmt parser at '(' rather than select_with_parens: UNION, ORDER BY, LIMIT or FOR may follow the ')' (EXPLAIN (SELECT 1) UNION SELECT 2; INSERT INTO t (SELECT 1) UNION (SELECT 2)).
- **N-10-08:** Legacy keywords come in a fixed order and cannot be combined with parenthesized options: VACUUM FULL FREEZE VERBOSE ANALYZE; EXPLAIN ANALYZE VERBOSE; ANALYZE VERBOSE; CLUSTER VERBOSE. VERBOSE, FULL and FREEZE are type_func_name keywords and ANALYZE/ANALYSE are reserved, so none of them is ever a ColId relation or index name.
- **N-10-09:** Order of action errors inside CREATE DOMAIN: ColConstraintElem action errors fire at their own reduction, before SplitColQualList. Example: GENERATED BY DEFAULT AS (expr) gives 'for a generated column, GENERATED ALWAYS must be specified' (42601, at BY).
- **N-10-10:** Action errors from other chunks that this chunk can trigger: ALTER DATABASE d SET CATALOG 'x' gives 'current database cannot be changed' (0A000, at the string). ALTER DOMAIN ADD ... runs processCASbits ('%s constraints cannot be marked NOT VALID/DEFERRABLE/NO INHERIT/...', 0A000). ConstraintAttributeSpec's own checks are also reachable there: 'constraint declared INITIALLY DEFERRED must be DEFERRABLE' and 'conflicting constraint properties' (42601, at the offending ConstraintAttributeElem). They fire at the ConstraintAttributeSpec reduction, without reading a lookahead, before processCASbits. The cursor for processCASbits is the first attribute keyword: YYLLOC_DEFAULT skips the -1 location of the empty leading ConstraintAttributeSpec. qualified_name gives 'improper qualified name (too many dotted names): a.b.c.d' (42601, at the first name) for INSERT, REPACK, CLUSTER and LOCK targets, VACUUM/ANALYZE relations and UPDATE/DELETE targets. It is raised when qualified_name is reduced, after the lookahead has been read, so it can pre-empt a syntax error (CLUSTER VERBOSE a.b.c.d ON t, T-10-036). *(corrected by R-10-OC-5, R-10-OC-6)*
- **N-10-11:** CST modelling: PG turns ExecuteStmt alts 12397/12415 into CreateTableAsStmt; model them as CreateTableAsStatementSyntax (shared with CreateAsStmt) whose query is ExecuteStatementSyntax. Keep the REPACK and CLUSTER forms as separate node classes. AlterDatabaseSetStmt and AlterDatabaseStmt alts 11713/11722 are distinct statements.
- **N-10-12:** Statements from other chunks that share prefixes and must be included in the dispatchers: RenameStmt, AlterObjectSchemaStmt and AlterOwnerStmt (ALTER DATABASE/COLLATION/DOMAIN/TEXT SEARCH ...); TransactionStmt (PREPARE TRANSACTION Sconst); CreateStmt, CreateAsStmt and CreateMatViewStmt (CREATE [temp] TABLE / MATERIALIZED VIEW); for CREATE OptTemp also CreateSeqStmt (5027/5038), ViewStmt (11526/11554 and the OR REPLACE forms 11540/11573), and CreateStmt's OF and PARTITION OF forms (3732-3795), see DP-10-16; CreatedbStmt (uses createdb_opt_list and opt_with, including WITH_LA). The GLOBAL WARNING is reachable through all the CREATE OptTemp statements, not only through ExecuteStmt and EXPLAIN (N-10-13). *(corrected by R-10-OC-2)*
- **N-10-13:** WARNING 'GLOBAL is deprecated in temporary table creation' (spec notice entry, gram.y 3835) comes from OptTemp (crossRef, 3833-3846), not from this chunk. It comes from ereport(WARNING) with no errcode, so its SQLSTATE is 01000 (ERRCODE_WARNING). The cursor is at GLOBAL (@1). It is reachable via ExecuteStmt 12397/12415 (CREATE GLOBAL TEMP[ORARY] TABLE ... AS EXECUTE) and the EXPLAIN CREATE path, and also through every other statement that shares the CREATE OptTemp prefix: CreateStmt (including its OF and PARTITION OF forms, 3732-3795), CreateAsStmt, CreateSeqStmt (5027/5038) and ViewStmt (11526/11554, 11540/11573). States 1110/1111 reduce without reading a lookahead, so the warning is emitted before any error at the next token. Lines 11635-12784 themselves contain no WARNING or NOTICE. *(source: the spec's notices entry, which the baseline render omitted; corrected by R-10-OC-2, R-10-OC-8)*
- **N-10-14:** Usage completeness: opt_nowait is also used by ALTER TABLE/INDEX/MATERIALIZED VIEW ALL IN TABLESPACE ... SET TABLESPACE name opt_nowait (2206-2356). insert_column_list, override_kind, set_clause_list and returning_clause are reused by MergeStmt and its merge_insert and merge_update actions (12843, 12929, 12973, 12982). Shared RD routines must not assume an INSERT or UPDATE context. *(source: review item R-10-OC-7)*

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- NumericOnly
- opt_boolean_or_string
- name
- SetResetClause
- opt_with
- any_name
- generic_set
- generic_reset
- Typename
- ColQualList
- alter_column_default
- DomainConstraint
- opt_drop_behavior
- definition
- name_list
- any_name_list
- opt_default
- Sconst
- opt_utility_option_list
- utility_option_list
- qualified_name
- opt_usingindex
- relation_expr
- SelectStmt
- MergeStmt
- DeclareCursorStmt
- CreateAsStmt
- CreateMatViewStmt
- RefreshMatViewStmt
- type_list
- OptTemp
- create_as_target
- opt_with_data
- expr_list
- opt_with_clause
- ColId
- opt_indirection
- opt_for_locking_strength
- where_clause
- index_params
- target_list
- relation_expr_opt_alias
- where_or_current_clause
- from_list
- from_clause
- opt_table
- relation_expr_list
- set_clause

## Review items

Every item of the adversarial review ([verify 10](../planning/workflows/gram19-rd-spec/agents/25-verify-10-createdb-opt-list.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable but has one real defect: the CTAS/EXECUTE CREATE procedure is correct only inside ExplainableStmt and does not cover the top-level CREATE OptTemp dispatch (ViewStmt, CreateSeqStmt, and CreateStmt's OF/PARTITION forms). Everything else checks out against the bison 3.8.2 automaton built from origin/REL_19_STABLE (4a80214): all 63 nonterminals with correct line numbers, all 30 tests, every decision-point example, the cited states 968/3917/4927/1514/9/1110/1111 with the lookahead set of 1514, and both in-chunk action checks. The remaining corrections are minor wording issues and lexer-timing caveats.

### Refuted decision procedures

#### R-10-REF-1 · ExecuteStmt (CTAS alts) / ExplainableStmt CREATE (line 12397)

- **Why:** The procedure is correct inside ExplainableStmt, where EXPLAIN CREATE TEMP VIEW ... is rejected at VIEW (char 21). But the problem statement applies it to the top level too ("at top level with CreateStmt up to qualified_name"), and ExecuteStmt alts 12397/12415 are top-level statements. At top level, the CREATE OptTemp prefix is shared with more statements. CreateSeqStmt has CREATE OptTemp SEQUENCE (5027/5038). ViewStmt has CREATE OptTemp [RECURSIVE] VIEW (11526/11554, plus the OR REPLACE forms 11540/11573). After TABLE qualified_name, CreateStmt also continues with OF any_name and PARTITION OF (3732-3795) and with '(' OptTableElementList ')'. Read literally, 'Else expect TABLE ... parse create_as_target; expect AS' rejects at VIEW, SEQUENCE, RECURSIVE or OF, but Bison accepts all the counterexamples (checked on the REL_19 automaton). The GLOBAL WARNING is emitted on all these paths too.
- **Counterexample:** CREATE TEMP VIEW v AS SELECT 1   (also: CREATE UNLOGGED SEQUENCE s; CREATE GLOBAL TEMP SEQUENCE s; CREATE TEMP RECURSIVE VIEW v (a) AS SELECT 1; the raw parser even accepts CREATE UNLOGGED VIEW v AS SELECT 1)
- **Fixed procedure:** Context A, inside ExplainableStmt: keep the procedure as written. Consume the OptTemp tokens and emit the GLOBAL WARNING right after TEMP/TEMPORARY is consumed, before the next token is fetched. If cur==MATERIALIZED and the prefix is none or UNLOGGED, parse CreateMatViewStmt. Otherwise expect TABLE, then [IF_P NOT EXISTS when cur==IF_P && Peek1==NOT], create_as_target, AS, then (EXECUTE name execute_param_clause | SelectStmt) and opt_with_data. Any other token is a syntax error at that token. Context B, top-level CREATE: consume the OptTemp tokens the same way (emit the WARNING at GLOBAL with SQLSTATE 01000, before fetching the next token). Then switch(cur). SEQUENCE: CreateSeqStmt. VIEW or RECURSIVE: ViewStmt, which accepts every OptTemp form including UNLOGGED. MATERIALIZED: CreateMatViewStmt only if the prefix is none or UNLOGGED, else a syntax error at MATERIALIZED. TABLE: [IF NOT EXISTS], qualified_name, then OF goes to the typed-table CreateStmt and PARTITION to the partition CreateStmt. '(' must be decided between the CreateStmt element list and the CTAS column list (rule from the CreateStmt/CreateAsStmt chunk: ')' or ColId followed by ',' or ')' means CTAS). Any other token continues create_as_target ... AS, then EXECUTE gives the ExecuteStmt CTAS and anything else gives SelectStmt (CreateAsStmt). After a non-empty prefix, any other token is a syntax error at that token. With an empty prefix, fall through to the remaining CREATE statements.
- **Applied:** DP-10-16, T-10-031. DP-10-16's problem, lookahead, procedure and examples now give the review's two contexts (A inside ExplainableStmt, B at top level with the SEQUENCE, VIEW/RECURSIVE, MATERIALIZED and TABLE ... OF/PARTITION/'(' dispatch), and T-10-031's reason refers to the corrected procedure; the review's parenthetical "')' or ColId followed by ',' or ')' means CTAS" conflicts with DP-03-03 and DP-04-01 (where ')' means the CreateStmt element list), so only "a ColId followed by ',' or ')' means CTAS" was applied and the conflict is reported. Context B was then aligned with chunk 03's DP-03-04 for CREATE OR REPLACE (cross-chunk item R-03-REF-1: a non-empty OptTemp after OR REPLACE allows only VIEW or RECURSIVE).

### Missing decision procedures

None.


### Missing action checks

None.


### Extra tests

R-10-XT-1 … R-10-XT-10 are added verbatim as T-10-031 … T-10-040.

### Other corrections

#### R-10-OC-1

> RepackStmt (CLUSTER alts) problem text: 'opt_verbose being empty competes with VERBOSE alone (12152)' is inaccurate. In state 9 the empty opt_verbose (the default reduction) competes with the empty opt_utility_option_list of alt 12126, which is reduced only on ';' and $end. After VERBOSE (state 674), 'CLUSTER VERBOSE .' (12152) is reduced on ';' and $end and 'opt_verbose: VERBOSE .' otherwise. The procedure itself is unaffected.

- **Applied:** DP-10-10. The problem text now says that in state 9 the empty opt_verbose competes with the empty opt_utility_option_list of alt 12126, and gives the reductions after VERBOSE (state 674).

#### R-10-OC-2

> The notes list of statements that share prefixes is incomplete for CREATE OptTemp. It also covers CreateSeqStmt (5027/5038), ViewStmt (11526/11554 and the OR REPLACE forms 11540/11573), and CreateStmt's OF and PARTITION OF forms (3732-3795). The GLOBAL WARNING is reachable through all of them, not only through ExecuteStmt and EXPLAIN.

- **Applied:** N-10-12, N-10-13 (added). N-10-12 now lists CreateSeqStmt, ViewStmt and CreateStmt's OF and PARTITION OF forms for CREATE OptTemp, and N-10-13 (the spec's notice entry, which the render had dropped) says the GLOBAL WARNING is reachable through all of them.

#### R-10-OC-3

> The action-check timing claims ('fires before any syntax error at that token', 'before the next token is checked') need a caveat. The check runs only after the lookahead has been lexed, so a lexical error in that token comes first. So does a lexical or UESCAPE error in the extra token that base_yylex lexes when the lookahead is WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST. Example: CREATE DOMAIN d int COLLATE a COLLATE b WITH 'oops reports the unterminated string first. The RD token source must mirror base_yylex's lazy one-token lookahead.

- **Applied:** DP-10-07, DP-10-23, CHK-10-01, CHK-10-02, N-10-02. Each timing claim now says that a lexical error in the lookahead, or a lexical or UESCAPE error in base_yylex's extra token after WITH, NOT, NULLS, WITHOUT, FORMAT, UIDENT or USCONST, comes first; the RD rule is worded as mirroring base_yylex's lazy lookahead in the error order (plan: horizon(k)) because the plan lexes eagerly, which is reported.

#### R-10-OC-4

> precedenceUses: no chunk rule other than 1905 has a precedence-resolved conflict (verified against all 1455 resolutions). Two crossRef resolutions are still reachable from this chunk and the crossRef parsers must honour them. (a) In def_arg state 4583, rule 2707 unreserved_keyword: OPERATOR loses to '(', reached through AlterTSDictionaryStmt's definition. (b) At a_expr starts (state 1342), 'operator(' always begins qual_Op, so EXECUTE p (operator(1)) and UPDATE t SET a = operator(1) are rejected at '1'.

- **Applied:** PREC-10-02. Its last sentence now says that only rule 1905 has a precedence-resolved conflict in this chunk and names the two crossRef resolutions reachable from it; the part about honouring them in def_arg (state 4583) and at a_expr starts (state 1342) belongs to chunks 05, 13 and 14 and is reported for them (PREC-05-01, PREC-13-23, DP-14-13 and PREC-14-03 already state both resolutions).

#### R-10-OC-5

> The crossRef action-error note for ALTER DOMAIN ... ADD is incomplete. ConstraintAttributeSpec's own checks are also reachable: 'constraint declared INITIALLY DEFERRED must be DEFERRABLE' and 'conflicting constraint properties' (42601, at the offending ConstraintAttributeElem). They fire at the ConstraintAttributeSpec reduction, without reading a lookahead, before processCASbits. The cursor for processCASbits is the first attribute keyword: YYLLOC_DEFAULT skips the -1 location of the empty leading ConstraintAttributeSpec.

- **Applied:** N-10-10. The note now adds ConstraintAttributeSpec's two reachable checks, their timing (at the ConstraintAttributeSpec reduction, before processCASbits) and the processCASbits cursor rule.

#### R-10-OC-6

> The 'improper qualified name (too many dotted names)' note lists only INSERT, REPACK, CLUSTER and LOCK. It also applies to VACUUM/ANALYZE relations and to UPDATE/DELETE targets. It is raised when qualified_name is reduced, after the lookahead has been read, so it can pre-empt a syntax error (CLUSTER VERBOSE a.b.c.d ON t).

- **Applied:** N-10-10. The qualified_name sentence now also covers VACUUM/ANALYZE relations and UPDATE/DELETE targets, and says the error is raised after the lookahead has been read, so it can pre-empt a syntax error.

#### R-10-OC-7

> Usage completeness: opt_nowait is also used by ALTER TABLE/INDEX/MATERIALIZED VIEW ALL IN TABLESPACE ... SET TABLESPACE name opt_nowait (2206-2356). insert_column_list, override_kind, set_clause_list and returning_clause are reused by MergeStmt and its merge_insert and merge_update actions (12843, 12929, 12973, 12982). Shared RD routines must not assume an INSERT or UPDATE context.

- **Applied:** opt_nowait, override_kind, insert_column_list, set_clause_list, returning_clause (summaries), N-10-14 (added). The summaries name the other users (ALTER ... ALL IN TABLESPACE, MergeStmt, merge_insert, merge_update), and N-10-14 says shared RD routines must not assume an INSERT or UPDATE context.

#### R-10-OC-8

> Notice entry: the GLOBAL warning comes from ereport(WARNING) with no errcode, so its SQLSTATE is 01000 (ERRCODE_WARNING). The cursor is at GLOBAL.

- **Applied:** N-10-13 (added). The spec's notice entry, which the baseline render had dropped, is restored as a note with SQLSTATE 01000 (ereport(WARNING) without errcode) and the cursor at GLOBAL; DP-10-16's procedure also gives 01000.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
