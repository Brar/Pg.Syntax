# gram19-rd-spec / spec 10: createdb_opt_list…

> Verbatim rendering of agent `a9ba2aabadefb515f` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`10-spec-10-createdb-opt-list.json`](10-spec-10-createdb-opt-list.json). Review fixes from later agents are NOT applied here.

### nonterminals (62)

#### nonterminals [1]

**name**: createdb_opt_list

**line**: 11635

**role**: list

**summary**:

Optional unseparated list of CREATE/ALTER DATABASE options; the empty alternative makes ALTER DATABASE d and ... WITH valid.

**proposedSyntax**: SyntaxList<DatabaseOptionSyntax>

**first**: IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE | empty (FOLLOW ';' EOF)

#### nonterminals [2]

**name**: createdb_opt_items

**line**: 11640

**role**: list

**summary**: Left-recursive non-empty sequence of createdb_opt_item, no separators.

**proposedSyntax**: inline (SyntaxList<DatabaseOptionSyntax>)

**first**: IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

#### nonterminals [3]

**name**: createdb_opt_item

**line**: 11645

**role**: option

**summary**: Option name, optional '=', then exactly one value: NumericOnly, opt_boolean_or_string, or DEFAULT.

**proposedSyntax**: DatabaseOptionSyntax (Name tokens, EqualsToken?, Value)

**first**: IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

#### nonterminals [4]

**name**: createdb_opt_name

**line**: 11671

**role**: name

**summary**:

IDENT or CONNECTION LIMIT, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE; deliberately not ColId (other keywords rejected).

**proposedSyntax**: inline in DatabaseOptionSyntax (NameToken + optional LimitToken)

**first**: IDENT CONNECTION ENCODING LOCATION OWNER TABLESPACE TEMPLATE

#### nonterminals [5]

**name**: opt_equal

**line**: 11685

**role**: option

**summary**: Optional '=' between database option name and value.

**proposedSyntax**: token (optional '=')

**first**: '=' | empty

#### nonterminals [6]

**name**: AlterDatabaseStmt

**line**: 11696

**role**: statement

**summary**: ALTER DATABASE name [WITH] options | SET TABLESPACE name | REFRESH COLLATION VERSION.

**proposedSyntax**:

AlterDatabaseStatementSyntax (alts 11697/11705); AlterDatabaseSetTablespaceStatementSyntax (11713); AlterDatabaseRefreshCollationVersionStatementSyntax (11722)

**first**: ALTER (then DATABASE)

#### nonterminals [7]

**name**: AlterDatabaseSetStmt

**line**: 11731

**role**: statement

**summary**: ALTER DATABASE name SetResetClause (SET set_rest | RESET reset_rest).

**proposedSyntax**: AlterDatabaseSetStatementSyntax

**first**: ALTER (then DATABASE)

#### nonterminals [8]

**name**: DropdbStmt

**line**: 11750

**role**: statement

**summary**: DROP DATABASE [IF EXISTS] name [[WITH] ( drop_option_list )].

**proposedSyntax**: DropDatabaseStatementSyntax

**first**: DROP (then DATABASE)

#### nonterminals [9]

**name**: drop_option_list

**line**: 11788

**role**: list

**summary**: Comma-separated non-empty list of drop_option.

**proposedSyntax**: SeparatedSyntaxList<DropDatabaseOptionSyntax>

**first**: FORCE

#### nonterminals [10]

**name**: drop_option

**line**: 11803

**role**: option

**summary**: Only FORCE.

**proposedSyntax**: DropDatabaseOptionSyntax (wraps FORCE token)

**first**: FORCE

#### nonterminals [11]

**name**: AlterCollationStmt

**line**: 11816

**role**: statement

**summary**: ALTER COLLATION any_name REFRESH VERSION.

**proposedSyntax**: AlterCollationRefreshVersionStatementSyntax

**first**: ALTER (then COLLATION)

#### nonterminals [12]

**name**: AlterSystemStmt

**line**: 11833

**role**: statement

**summary**: ALTER SYSTEM SET generic_set | ALTER SYSTEM RESET generic_reset; special SET forms (TIME ZONE, SCHEMA...) not allowed.

**proposedSyntax**: AlterSystemStatementSyntax

**first**: ALTER (then SYSTEM_P)

#### nonterminals [13]

**name**: CreateDomainStmt

**line**: 11857

**role**: statement

**summary**: CREATE DOMAIN any_name [AS] Typename ColQualList; action rejects more than one COLLATE clause.

**proposedSyntax**: CreateDomainStatementSyntax (Constraints: SyntaxList<ColumnConstraintSyntax>)

**first**: CREATE (then DOMAIN_P)

#### nonterminals [14]

**name**: AlterDomainStmt

**line**: 11870

**role**: statement

**summary**:

ALTER DOMAIN any_name SET/DROP DEFAULT, SET/DROP NOT NULL, ADD constraint, DROP CONSTRAINT [IF EXISTS] name [behavior], VALIDATE CONSTRAINT name.

**proposedSyntax**: AlterDomainStatementSyntax + closed AlterDomainActionSyntax subclasses

**first**: ALTER (then DOMAIN_P)

#### nonterminals [15]

**name**: opt_as

**line**: 11945

**role**: option

**summary**: Optional noise AS (before the domain Typename; also used by COPY options and trigger REFERENCING).

**proposedSyntax**: token (optional AS)

**first**: AS | empty

#### nonterminals [16]

**name**: AlterTSDictionaryStmt

**line**: 11956

**role**: statement

**summary**: ALTER TEXT SEARCH DICTIONARY any_name ( def_list ).

**proposedSyntax**: AlterTextSearchDictionaryStatementSyntax

**first**: ALTER (then TEXT_P SEARCH DICTIONARY)

#### nonterminals [17]

**name**: AlterTSConfigurationStmt

**line**: 11967

**role**: statement

**summary**:

ALTER TEXT SEARCH CONFIGURATION: ADD/ALTER MAPPING FOR list WITH dicts, ALTER MAPPING [FOR list] REPLACE a WITH b, DROP MAPPING [IF EXISTS] FOR list.

**proposedSyntax**: AlterTextSearchConfigurationStatementSyntax + mapping action subclasses

**first**: ALTER (then TEXT_P SEARCH CONFIGURATION)

#### nonterminals [18]

**name**: any_with

**line**: 12039

**role**: keyword-category

**summary**: WITH or WITH_LA, so dictionary names TIME/ORDINALITY may follow.

**proposedSyntax**: token

**first**: WITH WITH_LA

#### nonterminals [19]

**name**: CreateConversionStmt

**line**: 12053

**role**: statement

**summary**: CREATE [DEFAULT] CONVERSION any_name FOR Sconst TO Sconst FROM any_name.

**proposedSyntax**: CreateConversionStatementSyntax

**first**: CREATE (then DEFAULT | CONVERSION_P)

#### nonterminals [20]

**name**: RepackStmt

**line**: 12080

**role**: statement

**summary**:

REPACK [(opts)] [qualified_name [(cols)]] [USING INDEX [name]] (name needs relation); legacy CLUSTER [(opts)|VERBOSE] forms incl. CLUSTER idx ON tbl.

**proposedSyntax**: RepackStatementSyntax (REPACK alts); ClusterStatementSyntax (CLUSTER alts)

**first**: REPACK CLUSTER

#### nonterminals [21]

**name**: cluster_index_specification

**line**: 12179

**role**: clause

**summary**: Optional USING index_name after CLUSTER's table.

**proposedSyntax**: ClusterUsingClauseSyntax (optional)

**first**: USING | empty

#### nonterminals [22]

**name**: VacuumStmt

**line**: 12193

**role**: statement

**summary**: VACUUM [FULL] [FREEZE] [VERBOSE] [ANALYZE] [relations] or VACUUM (options) [relations].

**proposedSyntax**: VacuumStatementSyntax

**first**: VACUUM

#### nonterminals [23]

**name**: AnalyzeStmt

**line**: 12225

**role**: statement

**summary**: ANALYZE|ANALYSE [(options) | VERBOSE] [relations].

**proposedSyntax**: AnalyzeStatementSyntax

**first**: ANALYZE ANALYSE

#### nonterminals [24]

**name**: analyze_keyword

**line**: 12245

**role**: keyword-category

**summary**: ANALYZE or British ANALYSE (both reserved).

**proposedSyntax**: token

**first**: ANALYZE ANALYSE

#### nonterminals [25]

**name**: opt_analyze

**line**: 12250

**role**: option

**summary**: Optional analyze_keyword in legacy VACUUM.

**proposedSyntax**: token (optional)

**first**: ANALYZE ANALYSE | empty

#### nonterminals [26]

**name**: opt_verbose

**line**: 12255

**role**: option

**summary**: Optional VERBOSE (legacy VACUUM, EXPLAIN ANALYZE, CLUSTER).

**proposedSyntax**: token (optional)

**first**: VERBOSE | empty

#### nonterminals [27]

**name**: opt_full

**line**: 12260

**role**: option

**summary**: Optional FULL in legacy VACUUM.

**proposedSyntax**: token (optional)

**first**: FULL | empty

#### nonterminals [28]

**name**: opt_freeze

**line**: 12264

**role**: option

**summary**: Optional FREEZE in legacy VACUUM.

**proposedSyntax**: token (optional)

**first**: FREEZE | empty

#### nonterminals [29]

**name**: opt_name_list

**line**: 12268

**role**: list

**summary**: Optional parenthesized non-empty name_list (column list); also used by CTE and CREATE STATISTICS.

**proposedSyntax**: ParenthesizedNameListSyntax (optional)

**first**: '(' | empty

#### nonterminals [30]

**name**: vacuum_relation

**line**: 12273

**role**: clause

**summary**: relation_expr followed by optional parenthesized column list.

**proposedSyntax**: VacuumRelationSyntax

**first**: ColId ONLY

#### nonterminals [31]

**name**: vacuum_relation_list

**line**: 12280

**role**: list

**summary**: Comma-separated list of vacuum_relation.

**proposedSyntax**: SeparatedSyntaxList<VacuumRelationSyntax>

**first**: ColId ONLY

#### nonterminals [32]

**name**: opt_vacuum_relation_list

**line**: 12287

**role**: list

**summary**: Optional vacuum_relation_list.

**proposedSyntax**: SeparatedSyntaxList<VacuumRelationSyntax> (may be empty)

**first**: ColId ONLY | empty

#### nonterminals [33]

**name**: ExplainStmt

**line**: 12301

**role**: statement

**summary**: EXPLAIN [ANALYZE [VERBOSE] | VERBOSE | (options)] ExplainableStmt.

**proposedSyntax**: ExplainStatementSyntax

**first**: EXPLAIN

#### nonterminals [34]

**name**: ExplainableStmt

**line**: 12339

**role**: other

**summary**:

SELECT, INSERT, UPDATE, DELETE, MERGE, DECLARE CURSOR, CTAS, CREATE MATERIALIZED VIEW, REFRESH, EXECUTE (incl. CTAS ... AS EXECUTE).

**proposedSyntax**: inline in ExplainStatementSyntax (Statement: StatementSyntax)

**first**: SELECT VALUES TABLE '(' WITH WITH_LA INSERT UPDATE DELETE_P MERGE DECLARE CREATE REFRESH EXECUTE

#### nonterminals [35]

**name**: PrepareStmt

**line**: 12359

**role**: statement

**summary**: PREPARE name [( type_list )] AS PreparableStmt.

**proposedSyntax**: PrepareStatementSyntax

**first**: PREPARE

#### nonterminals [36]

**name**: prep_type_clause

**line**: 12370

**role**: clause

**summary**: Optional parenthesized non-empty parameter type list.

**proposedSyntax**: ParenthesizedTypeListSyntax (optional)

**first**: '(' | empty

#### nonterminals [37]

**name**: PreparableStmt

**line**: 12374

**role**: other

**summary**: SELECT, INSERT, UPDATE, DELETE or MERGE (also used by COPY (...) and CTE bodies).

**proposedSyntax**: inline (StatementSyntax)

**first**: SELECT VALUES TABLE '(' WITH WITH_LA INSERT UPDATE DELETE_P MERGE

#### nonterminals [38]

**name**: ExecuteStmt

**line**: 12389

**role**: statement

**summary**: EXECUTE name [(args)]; also CREATE [temp] TABLE [IF NOT EXISTS] target AS EXECUTE name [(args)] [WITH [NO] DATA].

**proposedSyntax**: ExecuteStatementSyntax; alts 12397/12415: CreateTableAsStatementSyntax whose Query is ExecuteStatementSyntax

**first**: EXECUTE CREATE

#### nonterminals [39]

**name**: execute_param_clause

**line**: 12435

**role**: clause

**summary**: Optional parenthesized non-empty expr_list of EXECUTE arguments.

**proposedSyntax**: ExecuteArgumentListSyntax (optional; SeparatedSyntaxList<ExpressionSyntax> in parens)

**first**: '(' | empty

#### nonterminals [40]

**name**: DeallocateStmt

**line**: 12446

**role**: statement

**summary**: DEALLOCATE [PREPARE] {name | ALL}; PREPARE itself may be the name.

**proposedSyntax**: DeallocateStatementSyntax

**first**: DEALLOCATE

#### nonterminals [41]

**name**: InsertStmt

**line**: 12491

**role**: statement

**summary**: [WITH ...] INSERT INTO insert_target insert_rest [ON CONFLICT ...] [RETURNING ...].

**proposedSyntax**: InsertStatementSyntax

**first**: WITH WITH_LA INSERT

#### nonterminals [42]

**name**: insert_target

**line**: 12509

**role**: clause

**summary**: qualified_name with optional alias that requires AS.

**proposedSyntax**: InsertTargetSyntax (Name, AsKeyword?, Alias?)

**first**: ColId

#### nonterminals [43]

**name**: insert_rest

**line**: 12521

**role**: clause

**summary**: [ (columns) ] [OVERRIDING USER|SYSTEM VALUE] SelectStmt | DEFAULT VALUES.

**proposedSyntax**: inline in InsertStatementSyntax (Columns?, OverridingClauseSyntax?, Source: SelectStatementSyntax | DefaultValuesSyntax)

**first**: SELECT VALUES TABLE '(' WITH WITH_LA OVERRIDING DEFAULT

#### nonterminals [44]

**name**: override_kind

**line**: 12556

**role**: option

**summary**: USER or SYSTEM in OVERRIDING ... VALUE.

**proposedSyntax**: token

**first**: USER SYSTEM_P

#### nonterminals [45]

**name**: insert_column_list

**line**: 12561

**role**: list

**summary**: Comma-separated list of insert_column_item.

**proposedSyntax**: SeparatedSyntaxList<InsertColumnSyntax>

**first**: ColId

#### nonterminals [46]

**name**: insert_column_item

**line**: 12568

**role**: name

**summary**: ColId with optional indirection (subfields/subscripts); check_indirection rejects a non-final .*.

**proposedSyntax**: InsertColumnSyntax (Name token, SyntaxList<IndirectionSyntax>)

**first**: ColId

#### nonterminals [47]

**name**: opt_on_conflict

**line**: 12579

**role**: clause

**summary**: ON CONFLICT [target] DO SELECT [lock strength] [WHERE] | DO UPDATE SET list [WHERE] | DO NOTHING; or empty.

**proposedSyntax**: OnConflictClauseSyntax (optional) with OnConflictDoSelect/DoUpdate/DoNothing action subclasses

**first**: ON | empty

#### nonterminals [48]

**name**: opt_conf_expr

**line**: 12618

**role**: clause

**summary**: Conflict target: ( index_params ) [WHERE pred] | ON CONSTRAINT name | empty.

**proposedSyntax**: ConflictTargetSyntax (closed: ConflictIndexTargetSyntax, ConflictConstraintTargetSyntax; optional)

**first**: '(' ON | empty

#### nonterminals [49]

**name**: returning_clause

**line**: 12642

**role**: clause

**summary**: RETURNING [WITH ( OLD|NEW AS alias, ... )] target_list, or empty.

**proposedSyntax**: ReturningClauseSyntax (optional)

**first**: RETURNING | empty

#### nonterminals [50]

**name**: returning_with_clause

**line**: 12657

**role**: clause

**summary**: Optional WITH ( returning_options ) after RETURNING.

**proposedSyntax**: ReturningWithClauseSyntax (optional)

**first**: WITH | empty

#### nonterminals [51]

**name**: returning_options

**line**: 12662

**role**: list

**summary**: Comma-separated list of returning_option.

**proposedSyntax**: SeparatedSyntaxList<ReturningOptionSyntax>

**first**: OLD NEW

#### nonterminals [52]

**name**: returning_option

**line**: 12667

**role**: option

**summary**: OLD|NEW AS ColId (AS mandatory).

**proposedSyntax**: ReturningOptionSyntax

**first**: OLD NEW

#### nonterminals [53]

**name**: returning_option_kind

**line**: 12679

**role**: keyword-category

**summary**: OLD or NEW (unreserved keywords).

**proposedSyntax**: token

**first**: OLD NEW

#### nonterminals [54]

**name**: DeleteStmt

**line**: 12692

**role**: statement

**summary**: [WITH ...] DELETE FROM relation [alias] [USING from_list] [WHERE expr | WHERE CURRENT OF c] [RETURNING ...].

**proposedSyntax**: DeleteStatementSyntax

**first**: WITH WITH_LA DELETE_P

#### nonterminals [55]

**name**: using_clause

**line**: 12706

**role**: clause

**summary**: Optional USING from_list in DELETE.

**proposedSyntax**: DeleteUsingClauseSyntax (optional; SeparatedSyntaxList<TableReferenceSyntax>)

**first**: USING | empty

#### nonterminals [56]

**name**: LockStmt

**line**: 12719

**role**: statement

**summary**: LOCK [TABLE] relation_expr_list [IN lock_type MODE] [NOWAIT].

**proposedSyntax**: LockStatementSyntax

**first**: LOCK_P

#### nonterminals [57]

**name**: opt_lock

**line**: 12730

**role**: clause

**summary**: Optional IN lock_type MODE.

**proposedSyntax**: LockModeClauseSyntax (optional)

**first**: IN_P | empty

#### nonterminals [58]

**name**: lock_type

**line**: 12734

**role**: option

**summary**: One of eight lock-mode keyword sequences (1-3 tokens).

**proposedSyntax**: inline in LockModeClauseSyntax (mode tokens)

**first**: ACCESS ROW SHARE EXCLUSIVE

#### nonterminals [59]

**name**: opt_nowait

**line**: 12744

**role**: option

**summary**: Optional NOWAIT.

**proposedSyntax**: token (optional)

**first**: NOWAIT | empty

#### nonterminals [60]

**name**: opt_nowait_or_skip

**line**: 12748

**role**: option

**summary**: NOWAIT | SKIP LOCKED | empty; used by for_locking_item.

**proposedSyntax**: inline in LockingClauseSyntax (wait-policy tokens)

**first**: NOWAIT SKIP | empty

#### nonterminals [61]

**name**: UpdateStmt

**line**: 12762

**role**: statement

**summary**: [WITH ...] UPDATE relation [alias] SET list [FROM ...] [WHERE expr | WHERE CURRENT OF c] [RETURNING ...].

**proposedSyntax**: UpdateStatementSyntax

**first**: WITH WITH_LA UPDATE

#### nonterminals [62]

**name**: set_clause_list

**line**: 12780

**role**: list

**summary**: Comma-separated set_clause list (single-column or parenthesized multi-column assignments).

**proposedSyntax**: SeparatedSyntaxList<SetClauseSyntax>

**first**: ColId '('


### decisionPoints (29)

#### decisionPoints [1]

**nonterminal**: AlterDatabaseStmt/AlterDatabaseSetStmt

**line**: 11696

**problem**:

After ALTER DATABASE name Bison chooses among alts 11697/11705/11713/11722, AlterDatabaseSetStmt 11732, RenameStmt 9551, AlterOwnerStmt 10560. OWNER and SET TABLESPACE are shared prefixes, and an empty createdb_opt_list is the default reduction (state 968).

**procedure**:

switch(cur): WITH -> alt 11697, then parse createdb_opt_list, which may be empty. SET -> if Peek1==TABLESPACE && IsColId(Peek2) then alt 11713 (SET TABLESPACE name); otherwise AlterDatabaseSetStmt (SET set_rest), where TABLESPACE is a var_name followed by TO, '=', '.' or FROM. RESET -> AlterDatabaseSetStmt. REFRESH -> expect COLLATION VERSION_P. RENAME -> RenameStmt. OWNER -> AlterOwnerStmt if Peek1==TO, else alt 11705. IDENT|CONNECTION|ENCODING|LOCATION|TABLESPACE|TEMPLATE -> alt 11705. Any other token (WITH_LA, ';', EOF, ...) -> alt 11705 with an empty list; the statement ends and the caller reports any error at that token.

**lookahead**: LL(3) for SET TABLESPACE <ColId>; LL(2) for OWNER TO

##### examples (3)

- ALTER DATABASE d SET TABLESPACE ts
- ALTER DATABASE d SET TABLESPACE = 'x'
- ALTER DATABASE d OWNER bob

#### decisionPoints [2]

**nonterminal**: createdb_opt_items/createdb_opt_item/createdb_opt_name/opt_equal

**line**: 11640

**problem**:

The option list has no separators. Names are a closed token set (IDENT plus 6 keywords, not ColId), and values may be keywords. Item boundaries are safe only because each value is a single token (two for a signed number).

**procedure**:

while cur in {IDENT, CONNECTION, ENCODING, LOCATION, OWNER, TABLESPACE, TEMPLATE}: read the name; CONNECTION must be followed by LIMIT (else error at that token). TryConsume('='). Value: '+'|'-' followed by ICONST|FCONST, or ICONST|FCONST -> NumericOnly; DEFAULT -> default; TRUE_P|FALSE_P|ON|SCONST|NonReservedWord -> string; anything else -> error at cur. Any other keyword (OIDS, SCHEMA, ...) ends the list.

**lookahead**: LL(1)

##### examples (3)

- CREATE DATABASE d OWNER = template TEMPLATE template0
- ALTER DATABASE d oids 1  -- error at oids
- ALTER DATABASE d CONNECTION 5  -- error at 5

#### decisionPoints [3]

**nonterminal**: DropdbStmt

**line**: 11750

**problem**: IF_P is unreserved, so it can be the database name. opt_with (1228) accepts both WITH and WITH_LA.

**procedure**:

After DROP DATABASE: if cur==IF_P && Peek1==EXISTS, consume both; then name (ColId). Then: WITH|WITH_LA -> consume and require '('; '(' -> '(' FORCE (',' FORCE)* ')'; anything else -> end.

**lookahead**: LL(2)

##### examples (3)

- DROP DATABASE if
- DROP DATABASE IF EXISTS if WITH (FORCE, FORCE)
- DROP DATABASE d WITH ORDINALITY  -- error at ORDINALITY

#### decisionPoints [4]

**nonterminal**: AlterDomainStmt

**line**: 11870

**problem**:

After ALTER DOMAIN any_name, SET and DROP each start several alternatives (alter_column_default, NOT NULL, CONSTRAINT, SET SCHEMA from AlterObjectSchemaStmt 10228). In DROP CONSTRAINT, IF can be a constraint name. RENAME (9561/9571) and OWNER TO (10569) share the prefix.

**procedure**:

SET -> Peek1: DEFAULT -> SET DEFAULT a_expr; NOT -> SET NOT NULL_P; SCHEMA -> AlterObjectSchemaStmt; else error at Peek1. DROP -> Peek1: DEFAULT -> DROP DEFAULT; NOT -> DROP NOT NULL_P; CONSTRAINT -> consume, then IF EXISTS only if cur==IF_P && Peek1==EXISTS, then name, then CASCADE|RESTRICT|empty. ADD_P -> DomainConstraint. VALIDATE -> CONSTRAINT name. RENAME/OWNER -> the other statements. NOT before IN/LIKE/... is NOT_LA, which is an error here.

**lookahead**: LL(2)

##### examples (3)

- ALTER DOMAIN d DROP CONSTRAINT if
- ALTER DOMAIN d DROP CONSTRAINT if exists  -- error at end of input
- ALTER DOMAIN d SET SCHEMA s

#### decisionPoints [5]

**nonterminal**: AlterCollationStmt/AlterTSDictionaryStmt/AlterSystemStmt

**line**: 11816

**problem**:

ALTER COLLATION any_name and ALTER TEXT SEARCH DICTIONARY any_name share their prefix with RenameStmt, AlterObjectSchemaStmt and AlterOwnerStmt. ALTER SYSTEM only allows generic_set and generic_reset.

**procedure**:

Parse any_name (ColId ('.' ColLabel)*), then dispatch on one token. COLLATION: REFRESH -> VERSION_P; RENAME/SET/OWNER -> other statements. DICTIONARY: '(' -> definition; RENAME/SET/OWNER -> other statements. SYSTEM: SET -> var_name ('.' ColId)* then TO|'=' then var_list|DEFAULT|NULL_P; RESET -> var_name | ALL.

**lookahead**: LL(1)

##### examples (3)

- ALTER COLLATION c REFRESH VERSION
- ALTER SYSTEM SET TIME ZONE 'UTC'  -- error at ZONE
- ALTER SYSTEM SET transaction TO x

#### decisionPoints [6]

**nonterminal**: AlterTSConfigurationStmt

**line**: 11967

**problem**:

Six alternatives share the prefix ALTER TEXT SEARCH CONFIGURATION any_name. After ALTER MAPPING FOR name_list, either any_with or REPLACE follows.

**procedure**:

ADD_P -> MAPPING FOR name_list any_with any_name_list. ALTER -> MAPPING, then REPLACE -> any_name any_with any_name, or FOR -> name_list then (WITH|WITH_LA -> any_name_list | REPLACE -> any_name any_with any_name | else error). DROP -> MAPPING, then (IF_P EXISTS FOR | FOR) name_list. RENAME/SET/OWNER -> other statements. name_list continues only on ',', so REPLACE right after a name is always the keyword.

**lookahead**: LL(1)

##### examples (3)

- ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR replace REPLACE a WITH b
- ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR word WITH ordinality
- ALTER TEXT SEARCH CONFIGURATION c DROP MAPPING IF EXISTS FOR a, b

#### decisionPoints [7]

**nonterminal**: CreateDomainStmt

**line**: 11857

**problem**:

ColQualList is a loop with no terminator. Bison reduces CreateDomainStmt by default reduction on any token that cannot start a ColConstraint (state 3917), so SplitColQualList runs before the next token is checked.

**procedure**:

CREATE DOMAIN any_name, TryConsume(AS), Typename. Loop while cur in {CONSTRAINT, NOT, NULL_P, UNIQUE, PRIMARY, CHECK, DEFAULT, GENERATED, REFERENCES, DEFERRABLE, INITIALLY, ENFORCED, COLLATE}; NOT_LA ends the loop. Right after the loop, run the SplitColQualList check (a second COLLATE is an error); only then may the caller validate the end of the statement.

**lookahead**: LL(1)

##### examples (3)

- CREATE DOMAIN d AS int COLLATE "C" COLLATE "POSIX" garbage  -- COLLATE error first
- CREATE DOMAIN d int NOT IN  -- syntax error at NOT
- CREATE DOMAIN d AS int PRIMARY KEY

#### decisionPoints [8]

**nonterminal**: CreateConversionStmt

**line**: 12053

**problem**: In the CREATE dispatch, DEFAULT can only start CREATE DEFAULT CONVERSION.

**procedure**:

At CREATE: DEFAULT -> consume, expect CONVERSION_P; CONVERSION_P -> conversion. Then any_name FOR SCONST TO SCONST FROM any_name. SCONST includes filtered USCONST.

**lookahead**: LL(1) after CREATE

##### examples (2)

- CREATE DEFAULT CONVERSION c FOR 'LATIN1' TO 'UTF8' FROM f
- CREATE CONVERSION c FOR 'a' TO 'b' FROM f

#### decisionPoints [9]

**nonterminal**: RepackStmt (REPACK alts)

**line**: 12081

**problem**:

Alts 12081/12092/12103 share the prefix REPACK opt_utility_option_list. USING INDEX may take an index name, but only when a relation was given.

**procedure**:

REPACK; if cur=='(', parse '(' utility_option_list ')'. If IsColId(cur): qualified_name; if cur=='(', parse '(' name_list ')'; if cur==USING: expect INDEX, then parse name if IsColId(cur). Else if cur==USING: expect INDEX with no name (alt 12103). End.

**lookahead**: LL(1)

##### examples (3)

- REPACK USING INDEX idx  -- error at idx
- REPACK (ANALYZE) t (a) USING INDEX
- REPACK VERBOSE t  -- error at VERBOSE

#### decisionPoints [10]

**nonterminal**: RepackStmt (CLUSTER alts)

**line**: 12114

**problem**:

CLUSTER '(' starts either alt 12114 or alt 12126. opt_verbose being empty competes with VERBOSE alone (12152). After a ColId, the choice is name ON (12164) versus qualified_name (12138); state 9 defaults to the opt_verbose-empty reduction.

**procedure**:

CLUSTER; if cur=='(': parse '(' utility_option_list ')'; if IsColId(cur), parse qualified_name [USING name], else end. Otherwise v=TryConsume(VERBOSE) (VERBOSE is type_func_name, never ColId). If !IsColId(cur): end. Else if Peek1==ON: name ON qualified_name. Else: qualified_name [USING name].

**lookahead**: LL(2)

##### examples (3)

- CLUSTER VERBOSE idx ON t
- CLUSTER (VERBOSE) idx ON t  -- error at ON
- CLUSTER t.x ON y  -- error at ON

#### decisionPoints [11]

**nonterminal**: VacuumStmt

**line**: 12193

**problem**:

Parenthesized options versus legacy keywords. Legacy keywords are type_func_name or reserved (never ColId) and must appear in a fixed order.

**procedure**:

VACUUM; if cur=='(': options, then relations. Otherwise TryConsume FULL, FREEZE, VERBOSE, then ANALYZE|ANALYSE, in that order; then relations if IsColId(cur) || cur==ONLY. A keyword out of order is an error at that keyword.

**lookahead**: LL(1)

##### examples (3)

- VACUUM VERBOSE FULL t  -- error at FULL
- VACUUM FULL (VERBOSE)  -- error at (
- VACUUM t * (a)

#### decisionPoints [12]

**nonterminal**: AnalyzeStmt

**line**: 12225

**problem**:

After the keyword, '(' options, VERBOSE, a relation list and the empty case compete; options and VERBOSE are mutually exclusive.

**procedure**:

analyze_keyword; if cur=='(', parse options; else if cur==VERBOSE, consume it. Then relations if IsColId(cur) || cur==ONLY.

**lookahead**: LL(1)

##### examples (3)

- ANALYZE VERBOSE (a)  -- error at (
- ANALYZE (VERBOSE) VERBOSE t  -- error at 2nd VERBOSE
- ANALYZE (VERBOSE) t (a)

#### decisionPoints [13]

**nonterminal**: opt_vacuum_relation_list/vacuum_relation/opt_name_list

**line**: 12273

**problem**: Optional list followed by the end of the statement; each relation may carry a column list.

**procedure**:

If IsColId(cur) || cur==ONLY: repeat { relation_expr (qualified_name ['*'] | ONLY qualified_name | ONLY '(' qualified_name ')'); if cur=='(', parse '(' name_list ')' } while TryConsume(',').

**lookahead**: LL(1)

##### examples (2)

- VACUUM FULL FREEZE VERBOSE ANALYZE ONLY t (a), u
- ANALYZE ONLY t

#### decisionPoints [14]

**nonterminal**: ExplainStmt

**line**: 12301

**problem**:

'(' after EXPLAIN opens either utility options (12329) or a parenthesized SelectStmt (12302). VALUES is both a NonReservedWord option name and the start of a VALUES clause.

**procedure**:

ANALYZE|ANALYSE -> consume, TryConsume(VERBOSE), ExplainableStmt. VERBOSE -> consume, ExplainableStmt. '(' -> let t1=Peek1: if t1 in {SELECT, TABLE, WITH, WITH_LA, '('} or (t1==VALUES && Peek2=='('), parse ExplainableStmt with the full SelectStmt parser starting at '('; otherwise '(' utility_option_list ')' ExplainableStmt (any other t1 errors at t1 on either path). Otherwise ExplainableStmt. A '(' after legacy ANALYZE/VERBOSE is always a select.

**lookahead**: LL(3)

##### examples (3)

- EXPLAIN (VALUES (1))
- EXPLAIN (values, costs off) SELECT 1
- EXPLAIN ANALYZE (FORMAT JSON) SELECT 1  -- error at FORMAT

#### decisionPoints [15]

**nonterminal**: ExplainableStmt/PreparableStmt (+ InsertStmt/UpdateStmt/DeleteStmt opt_with_clause)

**line**: 12339

**problem**:

A leading WITH/WITH_LA with_clause is shared by SELECT, INSERT, UPDATE, DELETE and MERGE; Bison decides only after the with_clause.

**procedure**:

If cur in {WITH, WITH_LA}: parse with_clause, then INSERT|UPDATE|DELETE_P|MERGE -> that DML with the with_clause attached; SELECT|VALUES|TABLE|'(' -> continue SelectStmt (with_clause select_clause ...); else error at cur. Without WITH: SELECT|VALUES|TABLE|'(' -> SelectStmt; INSERT/UPDATE/DELETE_P/MERGE -> DML. ExplainableStmt only: DECLARE, CREATE (see the CTAS decision point), REFRESH, EXECUTE.

**lookahead**: LL(1) after with_clause

##### examples (3)

- EXPLAIN WITH time AS (SELECT 1) SELECT 1
- EXPLAIN WITH x AS (SELECT 1) CREATE TABLE t AS SELECT 1  -- error at CREATE
- PREPARE p AS EXECUTE q  -- error at EXECUTE

#### decisionPoints [16]

**nonterminal**: ExecuteStmt (CTAS alts) / ExplainableStmt CREATE

**line**: 12397

**problem**:

CREATE ... TABLE ... AS EXECUTE shares its whole prefix with CreateAsStmt (4886), and at top level with CreateStmt up to qualified_name. UNLOGGED can be OptTemp or OptNoLog, and IF can be the table name.

**procedure**:

After CREATE, consume OptTemp tokens: TEMPORARY|TEMP|LOCAL (TEMPORARY|TEMP)|GLOBAL (TEMPORARY|TEMP) (emit the GLOBAL warning)|UNLOGGED. If cur==MATERIALIZED and the prefix is none or UNLOGGED -> CreateMatViewStmt. Else expect TABLE; IF NOT EXISTS only if cur==IF_P && Peek1==NOT; parse create_as_target (shared); expect AS. If cur==EXECUTE -> name execute_param_clause opt_with_data (ExecuteStmt); else SelectStmt opt_with_data (CreateAsStmt).

**lookahead**: LL(2)

##### examples (3)

- CREATE TABLE if AS EXECUTE p (1) WITH NO DATA
- EXPLAIN CREATE TEMP MATERIALIZED VIEW mv AS SELECT 1  -- error at MATERIALIZED
- EXPLAIN CREATE TABLE t (a int)  -- error at int

#### decisionPoints [17]

**nonterminal**: ExecuteStmt alt 12389 / execute_param_clause

**line**: 12435

**problem**: The argument list is optional and non-empty when present; opt_with_data exists only in the CTAS forms.

**procedure**: EXECUTE name; if cur=='(', parse '(' a_expr (',' a_expr)* ')'. Stop there; a WITH after a plain EXECUTE is an error.

**lookahead**: LL(1)

##### examples (2)

- EXECUTE p ()  -- error at )
- EXECUTE p(1) WITH NO DATA  -- error at WITH

#### decisionPoints [18]

**nonterminal**: PrepareStmt

**line**: 12359

**problem**:

TRANSACTION is unreserved: PREPARE TRANSACTION 'gid' (TransactionStmt 11421) competes with a prepared statement named transaction.

**procedure**:

After PREPARE: if cur==TRANSACTION && Peek1==SCONST -> TransactionStmt. Else name (ColId), optional '(' type_list ')', expect AS, then PreparableStmt.

**lookahead**: LL(2)

##### examples (3)

- PREPARE transaction AS SELECT 1
- PREPARE TRANSACTION 'gid'
- PREPARE p (int, text) AS INSERT INTO t VALUES ($1, $2)

#### decisionPoints [19]

**nonterminal**: DeallocateStmt

**line**: 12446

**problem**: PREPARE is unreserved, so it is either the noise keyword or the statement name.

**procedure**:

After DEALLOCATE: if cur==PREPARE && (IsColId(Peek1) || Peek1==ALL), consume PREPARE as the keyword. Then ALL -> isall; else name (ColId, which may be PREPARE itself).

**lookahead**: LL(2)

##### examples (3)

- DEALLOCATE PREPARE
- DEALLOCATE PREPARE prepare
- DEALLOCATE PREPARE 1  -- error at 1

#### decisionPoints [20]

**nonterminal**: insert_target

**line**: 12509

**problem**: An alias requires AS; a bare alias would conflict with VALUES.

**procedure**:

qualified_name; if cur==AS, consume it and read a ColId alias. A bare identifier after the table is not an alias, so insert_rest fails at it.

**lookahead**: LL(1)

##### examples (2)

- INSERT INTO t x VALUES (1)  -- error at x
- INSERT INTO t AS values VALUES (1)

#### decisionPoints [21]

**nonterminal**: insert_rest

**line**: 12535

**problem**:

'(' after insert_target starts either the column list or a parenthesized SelectStmt. VALUES is a col_name_keyword (so a ColId) and also starts a VALUES clause.

**procedure**:

Let t1=Peek1 after '('. If t1 in {SELECT, TABLE, WITH, WITH_LA, '('} or (t1==VALUES && Peek2=='('): parse SelectStmt with the full parser starting at '(' (UNION/ORDER BY may follow). Else if IsColId(t1): '(' insert_column_list ')', then an OVERRIDING clause or SelectStmt. Else error at t1.

**lookahead**: LL(3)

##### examples (3)

- INSERT INTO t (values) VALUES (1)
- INSERT INTO t (VALUES (1))
- INSERT INTO t (SELECT 1) UNION (SELECT 2)

#### decisionPoints [22]

**nonterminal**: insert_rest (tails)

**line**: 12521

**problem**: DEFAULT VALUES is allowed only directly after the target; OVERRIDING must be followed by a SelectStmt.

**procedure**:

After insert_target: DEFAULT -> expect VALUES; OVERRIDING -> USER|SYSTEM_P, VALUE_P, SelectStmt; '(' -> the column-list-or-select decision above; SELECT|VALUES|TABLE|WITH|WITH_LA -> SelectStmt; else error. After a column list: OVERRIDING ... SelectStmt, or SelectStmt (DEFAULT here is an error).

**lookahead**: LL(1)

##### examples (3)

- INSERT INTO t (a) DEFAULT VALUES  -- error at DEFAULT
- INSERT INTO t OVERRIDING SYSTEM VALUE DEFAULT VALUES  -- error at DEFAULT
- INSERT INTO t (a) OVERRIDING USER VALUE SELECT 1

#### decisionPoints [23]

**nonterminal**: insert_column_item

**line**: 12568

**problem**:

The opt_indirection loop ends by default reduction on any token other than '.' or '[' (state 4927); check_indirection runs at that point, before ',' or ')' is validated.

**procedure**:

ColId; while cur in {'.', '['}: indirection_el ('.' attr_name | '.' '*' | '[' a_expr ']' | slice). Then, immediately: if an A_Star is not the last element, report improper use of "*" at cur. Then expect ',' or ')'.

**lookahead**: LL(1)

##### examples (3)

- INSERT INTO t (a.*.b) VALUES (1)
- INSERT INTO t (a.*.b garbage
- INSERT INTO t (a[1].b, c) SELECT 1, 2

#### decisionPoints [24]

**nonterminal**: opt_on_conflict/opt_conf_expr

**line**: 12579

**problem**:

There are three conflict-target forms and three DO actions. DO SELECT takes only for_locking_strength: no OF, NOWAIT or SKIP LOCKED.

**procedure**:

If cur==ON: expect CONFLICT. Target: '(' -> index_params ')' [WHERE a_expr]; ON -> CONSTRAINT name; DO -> no target; else error. Expect DO, then: SELECT -> [FOR (UPDATE | NO KEY UPDATE | SHARE | KEY SHARE)] [WHERE a_expr]; UPDATE -> SET set_clause_list [WHERE a_expr]; NOTHING; else error.

**lookahead**: LL(1)

##### examples (3)

- INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR UPDATE NOWAIT RETURNING *  -- error at NOWAIT
- INSERT INTO t VALUES (1) ON CONFLICT ON CONSTRAINT c WHERE x DO NOTHING  -- error at WHERE
- INSERT INTO t VALUES (1) ON CONFLICT DO SELECT

#### decisionPoints [25]

**nonterminal**: returning_clause/returning_with_clause

**line**: 12642

**problem**: WITH directly after RETURNING starts the options block; target_list can never start with WITH or WITH_LA.

**procedure**:

If cur==RETURNING: consume. If cur==WITH: '(' (OLD|NEW) AS ColId (',' ...)* ')'. Then target_list. WITH_LA (WITH before TIME/ORDINALITY) -> error at the WITH token.

**lookahead**: LL(1)

##### examples (3)

- INSERT INTO t VALUES (1) RETURNING WITH (OLD AS o, NEW AS n) o.*, n.*
- INSERT INTO t VALUES (1) RETURNING WITH (old o) *  -- error at o
- INSERT INTO t VALUES (1) RETURNING WITH time  -- error at WITH

#### decisionPoints [26]

**nonterminal**: DeleteStmt/UpdateStmt (relation_expr_opt_alias 14246)

**line**: 12692

**problem**:

A bare alias after the target relation competes with the following keyword. %prec UMINUS makes SET never a bare alias, and LALR state 1514 is shared by UPDATE, DELETE and MERGE.

**procedure**:

After relation_expr: if cur==AS, consume it and read a ColId alias; else if IsColId(cur) && cur!=SET, it is the alias; otherwise there is no alias. UPDATE then requires SET; DELETE continues with [USING from_list] [WHERE ...] [RETURNING ...].

**lookahead**: LL(1)

##### examples (3)

- DELETE FROM t set  -- error at set
- UPDATE t set set = 1
- UPDATE t set SET x = 1  -- error at x

#### decisionPoints [27]

**nonterminal**: LockStmt/opt_lock/lock_type/opt_nowait

**line**: 12719

**problem**: The lock_type alternatives share the prefixes ACCESS, ROW and SHARE.

**procedure**:

LOCK [TABLE] relation_expr (',' relation_expr)*. If cur==IN_P: ACCESS -> SHARE|EXCLUSIVE; ROW -> SHARE|EXCLUSIVE; SHARE -> UPDATE EXCLUSIVE | ROW EXCLUSIVE | nothing; EXCLUSIVE. Then expect MODE. Then TryConsume(NOWAIT).

**lookahead**: LL(1)

##### examples (3)

- LOCK t IN SHARE UPDATE MODE  -- error at MODE
- LOCK TABLE ONLY t, u IN SHARE ROW EXCLUSIVE MODE NOWAIT
- LOCK t IN ROW MODE  -- error at MODE

#### decisionPoints [28]

**nonterminal**: opt_nowait_or_skip

**line**: 12748

**problem**: SKIP must be followed by LOCKED; the following tokens never overlap with this clause.

**procedure**: NOWAIT -> consume; SKIP -> consume, expect LOCKED; otherwise empty.

**lookahead**: LL(1)

##### examples (2)

- SELECT 1 FOR UPDATE SKIP LOCKED
- SELECT 1 FOR UPDATE SKIP  -- error at end of input

#### decisionPoints [29]

**nonterminal**: UpdateStmt/set_clause_list (+ DeleteStmt tails)

**line**: 12762

**problem**:

Clauses come in a fixed order and the list is ','-separated. WHERE CURRENT OF competes with an expression on a column named current.

**procedure**:

UPDATE relation_expr_opt_alias SET set_clause (',' set_clause)*, [FROM from_list], [WHERE: CURRENT_P OF cursor_name if cur==CURRENT_P && Peek1==OF, else a_expr], [RETURNING ...]. DELETE uses the same WHERE and RETURNING handling after using_clause.

**lookahead**: LL(1); LL(2) for WHERE CURRENT OF

##### examples (3)

- UPDATE t * SET a = 1 FROM u WHERE t.id = u.id RETURNING *
- UPDATE t SET (a, b) = (1, 2), c = DEFAULT
- UPDATE t set = 1  -- error at =


### precedenceUses (2)

#### precedenceUses [1]

**line**: 14246

**rule**: relation_expr_opt_alias: relation_expr %prec UMINUS (crossRef), effect in UpdateStmt 12762

**prec**: rule UMINUS > token SET (IDENT level): resolved as reduce

**effect**:

LALR state 1514 resolves reduce (no alias) vs shifting SET as a ColId alias in favour of reduce. After UPDATE t, a following SET is always the SET keyword; an alias named set needs AS. UPDATE t set set = 1 parses; UPDATE t set SET x = 1 errors at x.

#### precedenceUses [2]

**line**: 14246

**rule**: same rule, effect in DeleteStmt 12692 (and MergeStmt) via the shared LALR state 1514

**prec**: SET < UMINUS

**effect**:

State 1514 is merged across UPDATE, DELETE and MERGE (lookaheads $end RETURNING SET USING WHERE ')' ';'), so the shift of SET as an alias is removed everywhere. DELETE FROM t set and MERGE INTO t set USING ... give a syntax error at "set"; DELETE FROM t foo is fine. The RD alias test must be IsColId(cur) && cur != SET. No %prec occurs in 11635-12784, and no other precedence-solved conflict involves this chunk.


### actionChecks (2)

#### actionChecks [1]

**line**: 11864

**nonterminal**: CreateDomainStmt

**message**: multiple COLLATE clauses not allowed

**sqlstate**: 42601

**position**:

parser_errposition(c->location): start of the COLLATE keyword of the second COLLATE clause in ColQualList (ColConstraint 'COLLATE any_name' at gram.y 3994, location @1 at 4005)

**condition**:

ColQualList contains two or more COLLATE any_name items. SplitColQualList runs when CreateDomainStmt is reduced, which is a default reduction on any token after ColQualList (state 3917), so it fires before any syntax error at that token. Its elog(ERROR, unexpected node type) is unreachable.

#### actionChecks [2]

**line**: 12573

**nonterminal**: insert_column_item

**message**:

improper use of "*" (parser_yyerror: 'improper use of "*" at or near "<lookahead text>"', or 'improper use of "*" at end of input')

**sqlstate**: 42601

**position**:

current lookahead token: the first token after the item's indirection, usually ')' or ','. State 4927 has shifts on '.' and '[', so the lookahead has already been read.

**condition**:

opt_indirection contains '.' '*' (A_Star) followed by another indirection element (e.g. a.*.b, a.*[1], a.*.*). check_indirection runs at the default reduction on any token other than '.' or '['.


### notices (1)

#### notices [1]

**level**: WARNING

**line**: 3835

**message**:

'GLOBAL is deprecated in temporary table creation' comes from OptTemp (crossRef, 3833-3846), not from this chunk, at @1 (GLOBAL). It is reachable via ExecuteStmt 12397/12415 (CREATE GLOBAL TEMP[ORARY] TABLE ... AS EXECUTE) and the EXPLAIN CREATE path. States 1110/1111 reduce without reading a lookahead, so the warning is emitted before any error at the next token. Lines 11635-12784 themselves contain no WARNING or NOTICE.


### crossRefs (48)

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

### tests (30)

#### tests [1]

**sql**: ALTER DATABASE d

**expect**: accept

**reason**: Alt 11705 with an empty createdb_opt_list (default reduction in state 968).

#### tests [2]

**sql**: ALTER DATABASE d WITH ORDINALITY

**expect**: reject

**reason**: WITH becomes WITH_LA, and AlterDatabaseStmt accepts only plain WITH: syntax error at or near "WITH".

#### tests [3]

**sql**: ALTER DATABASE d SET TABLESPACE = 'x'

**expect**: accept

**reason**: The token after TABLESPACE is '=', so this is AlterDatabaseSetStmt (generic_set on var tablespace), not alt 11713.

#### tests [4]

**sql**: ALTER DATABASE d CONNECTION LIMIT 5 OWNER TO bob

**expect**: reject

**reason**:

OWNER TO is only valid directly after the name (AlterOwnerStmt); here OWNER is an option name: syntax error at or near "TO".

#### tests [5]

**sql**: DROP DATABASE if

**expect**: accept

**reason**: IF_P is not followed by EXISTS, so it is the database name.

#### tests [6]

**sql**: DROP DATABASE d WITH ORDINALITY

**expect**: reject

**reason**: opt_with accepts WITH_LA, then '(' is required: syntax error at or near "ORDINALITY".

#### tests [7]

**sql**: CREATE DOMAIN d AS int COLLATE "C" COLLATE "POSIX" garbage

**expect**: reject

**reason**:

CreateDomainStmt is reduced by default before 'garbage' is checked: ERROR 42601 'multiple COLLATE clauses not allowed', cursor at the second COLLATE (character 36).

#### tests [8]

**sql**: CREATE DOMAIN d AS int PRIMARY KEY

**expect**: accept

**reason**: ColQualList accepts any column constraint; DefineDomain rejects it only after parsing.

#### tests [9]

**sql**: ALTER TEXT SEARCH CONFIGURATION c ALTER MAPPING FOR word WITH ordinality

**expect**: accept

**reason**: any_with accepts WITH_LA, and ordinality is a ColId dictionary name.

#### tests [10]

**sql**: ALTER SYSTEM SET TIME ZONE 'UTC'

**expect**: reject

**reason**: ALTER SYSTEM uses generic_set only: TIME is a var_name, then TO or '=' is required: syntax error at or near "ZONE".

#### tests [11]

**sql**: REPACK USING INDEX idx

**expect**: reject

**reason**:

An index name is allowed only after a relation (alt 12081); alt 12103 ends after USING INDEX: syntax error at or near "idx".

#### tests [12]

**sql**: CLUSTER VERBOSE idx ON t

**expect**: accept

**reason**: Pre-8.3 form (alt 12164): a name followed by ON.

#### tests [13]

**sql**: CLUSTER (VERBOSE) idx ON t

**expect**: reject

**reason**: After parenthesized options only qualified_name [USING name] is allowed (alt 12114): syntax error at or near "ON".

#### tests [14]

**sql**: VACUUM VERBOSE FULL t

**expect**: reject

**reason**: Legacy keyword order is fixed and FULL is not a ColId: syntax error at or near "FULL".

#### tests [15]

**sql**: EXPLAIN (VALUES (1))

**expect**: accept

**reason**: '(' VALUES '(' takes the parenthesized-SelectStmt path (12302), not options.

#### tests [16]

**sql**: EXPLAIN (values, costs off) SELECT 1

**expect**: accept

**reason**:

VALUES not followed by '(' is an option name (NonReservedWord); the raw parser accepts it and the unknown option is rejected at execution.

#### tests [17]

**sql**: EXPLAIN ANALYZE (FORMAT JSON) SELECT 1

**expect**: reject

**reason**: After legacy ANALYZE, '(' must start a select; FORMAT is FORMAT_LA here: syntax error at or near "FORMAT".

#### tests [18]

**sql**: EXPLAIN (WITH ordinality AS (SELECT 1) SELECT 1)

**expect**: accept

**reason**: with_clause accepts WITH_LA, so '(' WITH_LA takes the select path.

#### tests [19]

**sql**: PREPARE transaction AS SELECT 1

**expect**: accept

**reason**: TRANSACTION is not followed by SCONST, so it is the statement name.

#### tests [20]

**sql**: DEALLOCATE PREPARE

**expect**: accept

**reason**: PREPARE followed by end of input is the statement name.

#### tests [21]

**sql**: CREATE TABLE if AS EXECUTE p (1) WITH NO DATA

**expect**: accept

**reason**: IF is not followed by NOT, so it is the table name; AS EXECUTE selects ExecuteStmt alt 12397.

#### tests [22]

**sql**: INSERT INTO t (values) VALUES (1)

**expect**: accept

**reason**: '(' VALUES ')' is a column named values.

#### tests [23]

**sql**: INSERT INTO t (a) DEFAULT VALUES

**expect**: reject

**reason**: DEFAULT VALUES is not allowed after a column list: syntax error at or near "DEFAULT".

#### tests [24]

**sql**: INSERT INTO t (a.*.b) VALUES (1)

**expect**: reject

**reason**:

check_indirection at the insert_column_item reduction: ERROR 42601 improper use of "*" at or near ")" (cursor at character 21).

#### tests [25]

**sql**: INSERT INTO t.* VALUES (1)

**expect**: reject

**reason**:

Valid per the grammar, but the qualified_name action check_qualified_name rejects A_Star at the lookahead: syntax error at or near "VALUES".

#### tests [26]

**sql**: INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR KEY SHARE WHERE true RETURNING *

**expect**: accept

**reason**: PG19 DO SELECT with opt_for_locking_strength and where_clause.

#### tests [27]

**sql**: INSERT INTO t VALUES (1) ON CONFLICT DO SELECT FOR UPDATE NOWAIT RETURNING *

**expect**: reject

**reason**: DO SELECT takes only for_locking_strength (no NOWAIT, SKIP LOCKED or OF): syntax error at or near "NOWAIT".

#### tests [28]

**sql**: INSERT INTO t VALUES (1) RETURNING WITH (OLD AS o, NEW AS n) o.*, n.*

**expect**: accept

**reason**: returning_with_clause with OLD/NEW AS ColId options.

#### tests [29]

**sql**: DELETE FROM t set

**expect**: reject

**reason**: LALR state 1514 is shared with UPDATE, and SET < UMINUS removes the alias shift: syntax error at or near "set".

#### tests [30]

**sql**: UPDATE t set set = 1

**expect**: accept

**reason**: By precedence the first set is the SET keyword; the second is a column named set.


### notes (12)

- Verification: every test outcome and error token was checked by simulating the REL_19 LALR tables (bison 3.8.2 report) on hand-tokenized input with the parser.c filter applied. Action-check timing was confirmed from the observed reductions: CreateDomainStmt with lookahead garbage, insert_column_item with lookahead ')', qualified_name with lookahead VALUES.
- Default reductions: an action check runs when its rule is reduced, which happens on any lookahead that cannot extend the construct. So 'multiple COLLATE clauses' and 'improper use of "*"' fire before a syntax error at the next token. The RD must run these checks as soon as the construct ends, before validating the next token.
- parser_yyerror-style checks (check_indirection here; check_qualified_name in crossRef qualified_name) report at the token after the construct. They can blame a valid token (INSERT INTO t.* VALUES (1) gives a syntax error at "VALUES"); at EOF the message ends with 'at end of input'.
- Inputs the raw parser accepts that may be unexpected: ALTER DATABASE d; ALTER/CREATE DATABASE d WITH; ALTER DATABASE d OWNER bob and TABLESPACE x (as options); ALTER DATABASE d SET TABLESPACE = 'x' (a GUC); CREATE DOMAIN with PRIMARY KEY, REFERENCES or GENERATED; ON CONFLICT DO SELECT without RETURNING (rejected later in analysis); unknown EXPLAIN/VACUUM option names; DROP DATABASE d (FORCE, FORCE).
- Inputs it rejects that may be unexpected: a bare alias named set in DELETE/MERGE/UPDATE; INSERT INTO t x (alias needs AS); OVERRIDING ... DEFAULT VALUES; (cols) DEFAULT VALUES; REPACK USING INDEX idx; CLUSTER (opts) idx ON t; EXPLAIN ANALYZE (opts) ...; ALTER SYSTEM SET TIME ZONE/SCHEMA/NAMES; createdb option names that are keywords other than the six (e.g. OIDS); DO SELECT ... NOWAIT/SKIP LOCKED/OF.
- Lookahead filter: opt_with (DROP/CREATE DATABASE) and any_with accept WITH_LA, so the error moves to the next token. AlterDatabaseStmt's WITH, returning_with_clause and opt_with_data do not, so the error is at the WITH token. with_clause accepts WITH_LA, so a leading WITH_LA or '(' WITH_LA starts a select or DML. FORMAT_LA is a valid utility option name. NOT_LA cannot start a ColConstraint (CREATE DOMAIN d int NOT IN errors at NOT). USCONST becomes SCONST and UIDENT becomes IDENT before these rules see them.
- When the '(' decision in EXPLAIN or INSERT picks the select path, call the full SelectStmt parser at '(' rather than select_with_parens: UNION, ORDER BY, LIMIT or FOR may follow the ')' (EXPLAIN (SELECT 1) UNION SELECT 2; INSERT INTO t (SELECT 1) UNION (SELECT 2)).
- Legacy keywords come in a fixed order and cannot be combined with parenthesized options: VACUUM FULL FREEZE VERBOSE ANALYZE; EXPLAIN ANALYZE VERBOSE; ANALYZE VERBOSE; CLUSTER VERBOSE. VERBOSE, FULL and FREEZE are type_func_name keywords and ANALYZE/ANALYSE are reserved, so none of them is ever a ColId relation or index name.
- Order of action errors inside CREATE DOMAIN: ColConstraintElem action errors fire at their own reduction, before SplitColQualList. Example: GENERATED BY DEFAULT AS (expr) gives 'for a generated column, GENERATED ALWAYS must be specified' (42601, at BY).
- Action errors from other chunks that this chunk can trigger: ALTER DATABASE d SET CATALOG 'x' gives 'current database cannot be changed' (0A000, at the string). ALTER DOMAIN ADD ... runs processCASbits ('%s constraints cannot be marked NOT VALID/DEFERRABLE/NO INHERIT/...', 0A000). qualified_name gives 'improper qualified name (too many dotted names): a.b.c.d' (42601, at the first name) for INSERT, REPACK, CLUSTER and LOCK targets.
- CST modelling: PG turns ExecuteStmt alts 12397/12415 into CreateTableAsStmt; model them as CreateTableAsStatementSyntax (shared with CreateAsStmt) whose query is ExecuteStatementSyntax. Keep the REPACK and CLUSTER forms as separate node classes. AlterDatabaseSetStmt and AlterDatabaseStmt alts 11713/11722 are distinct statements.
- Statements from other chunks that share prefixes and must be included in the dispatchers: RenameStmt, AlterObjectSchemaStmt and AlterOwnerStmt (ALTER DATABASE/COLLATION/DOMAIN/TEXT SEARCH ...); TransactionStmt (PREPARE TRANSACTION Sconst); CreateStmt, CreateAsStmt and CreateMatViewStmt (CREATE [temp] TABLE / MATERIALIZED VIEW); CreatedbStmt (uses createdb_opt_list and opt_with, including WITH_LA).
