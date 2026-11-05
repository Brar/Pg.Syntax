# Grammar spec, chunk 02: `ConstraintsSetStmt` … `PartitionBoundSpec`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 2](../planning/workflows/gram19-rd-spec/agents/02-spec-2-constraintssetstmt.md) and its adversarial review [verify 2](../planning/workflows/gram19-rd-spec/agents/17-verify-2-constraintssetstmt.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-02-nn`, `PREC-02-nn`, `CHK-02-nn`, `T-02-nnn`, `N-02-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **23 nonterminals** (gram.y lines 2075–3216), 20 decision procedures, 0 precedence entries, 10 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `ConstraintsSetStmt`

gram.y 2075 · role: statement

- **Summary:** SET CONSTRAINTS {ALL | qualified_name, ...} {DEFERRED | IMMEDIATE}. Shares the SET prefix with VariableSetStmt.
- **Node mapping:** SetConstraintsStatementSyntax
- **FIRST:** SET (then CONSTRAINTS, not followed by TO/'='/'.'/FROM)

### `constraints_set_list`

gram.y 2086 · role: list

- **Summary:** ALL, or a comma-separated list of qualified_name constraint names. DEFERRED and IMMEDIATE are legal names here.
- **Node mapping:** inline in SetConstraintsStatementSyntax: AllKeyword token XOR SeparatedSyntaxList\<QualifiedNameSyntax>
- **FIRST:** ALL | ColId (IDENT, unreserved, col_name keywords)

### `constraints_set_mode`

gram.y 2091 · role: option

- **Summary:** DEFERRED (true) or IMMEDIATE (false).
- **Node mapping:** token
- **FIRST:** DEFERRED | IMMEDIATE

### `CheckPointStmt`

gram.y 2100 · role: statement

- **Summary:** CHECKPOINT with an optional parenthesized utility option list.
- **Node mapping:** CheckpointStatementSyntax (Options: UtilityOptionListSyntax?)
- **FIRST:** CHECKPOINT

### `DiscardStmt`

gram.y 2117 · role: statement

- **Summary:** DISCARD ALL | TEMP | TEMPORARY | PLANS | SEQUENCES. TEMP and TEMPORARY give the same target.
- **Node mapping:** DiscardStatementSyntax (TargetKeyword token)
- **FIRST:** DISCARD

### `AlterTableStmt`

gram.y 2165 · role: statement

*Corrected by review item R-02-OC-4.*

- **Summary:** ALTER TABLE|INDEX|SEQUENCE|VIEW|MATERIALIZED VIEW|FOREIGN TABLE [IF EXISTS] target, then cmds or a partition cmd. Also the ALL IN TABLESPACE move-all forms.
- **Node mapping:** AlterTableStatementSyntax (kind tokens, IfExists?, target, SeparatedSyntaxList\<AlterTableCommandSyntax>); AlterTableMoveAllStatementSyntax for the ALL IN TABLESPACE forms
- **FIRST:** ALTER + {TABLE, INDEX, SEQUENCE, VIEW, MATERIALIZED, FOREIGN TABLE} (bare ALTER FOREIGN is shared with ALTER FOREIGN DATA WRAPPER: DP-02-19)

### `alter_table_cmds`

gram.y 2390 · role: list

- **Summary:** One or more alter_table_cmd, separated by commas.
- **Node mapping:** SeparatedSyntaxList\<AlterTableCommandSyntax>
- **FIRST:** FIRST(alter_table_cmd)

### `partition_cmd`

gram.y 2395 · role: clause

- **Summary:** ATTACH PARTITION qn PartitionBoundSpec | DETACH PARTITION qn [CONCURRENTLY | FINALIZE]. Allowed only as the sole command of ALTER TABLE.
- **Node mapping:** AttachPartitionCommandSyntax | DetachPartitionCommandSyntax (subclasses of AlterTableCommandSyntax)
- **FIRST:** ATTACH | DETACH

### `index_partition_cmd`

gram.y 2438 · role: clause

- **Summary:** ALTER INDEX qn ATTACH PARTITION qualified_name. No bound, and no IF EXISTS variant exists.
- **Node mapping:** AttachPartitionCommandSyntax (Bound absent)
- **FIRST:** ATTACH

### `alter_table_cmd`

gram.y 2455 · role: clause

- **Summary:** About 60 subcommands: ADD column/constraint, ALTER [COLUMN] actions, ALTER/VALIDATE/DROP CONSTRAINT, DROP column, SET/RESET, triggers, rules, RLS, owner, options.
- **Node mapping:** AlterTableCommandSyntax (closed base). Subclasses: AddColumn, AddConstraint, AlterColumn (+AlterColumnActionSyntax subclasses), DropColumn, AlterConstraint, ValidateConstraint, DropConstraint, SetWithoutOids/Cluster, ClusterOn, SetLogged, Enable/DisableTrigger, Rule, RowLevelSecurity, Inherit, OfType, NotOf, OwnerTo, SetAccessMethod, SetTablespace, Set/ResetRelOptions, ReplicaIdentity, GenericOptions (each ...CommandSyntax)
- **FIRST:** ADD_P ALTER DROP VALIDATE SET RESET CLUSTER ENABLE_P DISABLE_P INHERIT NO OF NOT OWNER REPLICA FORCE OPTIONS

### `alter_column_default`

gram.y 3081 · role: clause

- **Summary:** SET DEFAULT a_expr, or DROP DEFAULT (NULL). Also reused by ALTER DOMAIN (11872).
- **Node mapping:** SetDefaultActionSyntax | DropDefaultActionSyntax
- **FIRST:** SET (+DEFAULT) | DROP (+DEFAULT)

### `opt_collate_clause`

gram.y 3086 · role: clause

- **Summary:** Optional COLLATE any_name after the new column type. Also used by ALTER TYPE ALTER ATTRIBUTE and TableFuncElement.
- **Node mapping:** CollateClauseSyntax? (optional child)
- **FIRST:** COLLATE | empty

### `alter_using`

gram.y 3099 · role: clause

- **Summary:** Optional USING a_expr conversion expression for ALTER COLUMN TYPE.
- **Node mapping:** UsingExpressionClauseSyntax? (optional child)
- **FIRST:** USING | empty

### `replica_identity`

gram.y 3104 · role: option

- **Summary:** NOTHING | FULL | DEFAULT | USING INDEX name.
- **Node mapping:** inline in ReplicaIdentityCommandSyntax (a keyword token, or USING INDEX tokens + name token)
- **FIRST:** NOTHING | FULL | DEFAULT | USING

### `reloptions`

gram.y 3139 · role: list

- **Summary:** Parenthesized, non-empty reloption_list.
- **Node mapping:** RelOptionListSyntax ('(' SeparatedSyntaxList\<RelOptionSyntax> ')')
- **FIRST:** '('

### `opt_reloptions`

gram.y 3143 · role: clause

- **Summary:** Optional WITH reloptions. Used by CREATE INDEX, VIEW, TABLESPACE and the MATVIEW target.
- **Node mapping:** WithRelOptionsClauseSyntax? (optional child)
- **FIRST:** WITH (plain WITH; never WITH_LA) | empty

### `reloption_list`

gram.y 3147 · role: list

- **Summary:** Comma-separated reloption_elem.
- **Node mapping:** SeparatedSyntaxList\<RelOptionSyntax>
- **FIRST:** ColLabel

### `reloption_elem`

gram.y 3153 · role: option

- **Summary:** ColLabel ['.' ColLabel] ['=' def_arg]. Like def_elem, plus a namespace qualifier.
- **Node mapping:** RelOptionSyntax (Namespace?, Dot?, Name, Equals?, Value: DefinitionArgumentSyntax?)
- **FIRST:** ColLabel: IDENT or any keyword token; not the filter tokens NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA

### `alter_identity_column_option_list`

gram.y 3173 · role: list

- **Summary:** Identity-column options of ALTER COLUMN, written one after another without separators.
- **Node mapping:** SyntaxList\<IdentityColumnOptionSyntax>
- **FIRST:** RESTART | SET

### `alter_identity_column_option`

gram.y 3180 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** RESTART [[WITH] NumericOnly] | SET SeqOptElem (except AS/RESTART/OWNED BY) | SET GENERATED ALWAYS|BY DEFAULT.
- **Node mapping:** IdentityColumnOptionSyntax: RestartIdentityOptionSyntax | SetSequenceOptionSyntax | SetGeneratedOptionSyntax
- **FIRST:** RESTART | SET

### `set_statistics_value`

gram.y 3206 · role: option

*Corrected by review item R-02-OC-5.*

- **Summary:** SignedIconst statistics target, or DEFAULT (NULL).
- **Node mapping:** a shared node (SignedIntegerSyntax | DEFAULT token), not inline: SetStatisticsActionSyntax and ALTER STATISTICS (4856, 4865) both use it, and a shared node avoids duplicating its shape
- **FIRST:** ICONST | '+' | '-' | DEFAULT

### `set_access_method_name`

gram.y 3211 · role: name

- **Summary:** Access method ColId, or DEFAULT (NULL).
- **Node mapping:** token
- **FIRST:** ColId | DEFAULT

### `PartitionBoundSpec`

gram.y 3216 · role: clause

- **Summary:** FOR VALUES WITH (hash) | IN (list) | FROM (...) TO (...), or DEFAULT. The hash form is validated in the action.
- **Node mapping:** PartitionBoundSpecSyntax: HashPartitionBoundSyntax | ListPartitionBoundSyntax | RangePartitionBoundSyntax | DefaultPartitionBoundSyntax
- **FIRST:** FOR | DEFAULT

## Decision procedures

### DP-02-01 · ConstraintsSetStmt · gram.y 2076

- **Problem:** SET CONSTRAINTS ... competes with VariableSetStmt 'SET var_name ...', whose var_name can start with the unreserved keyword CONSTRAINTS. Bison shifts CONSTRAINTS and decides on the next token; its default reduction turns CONSTRAINTS into var_name.
- **Lookahead:** LL(3) from statement start (2 tokens after SET)
- **Procedure:** At statement start with t0=SET and t1=CONSTRAINTS: if t2 is one of {TO, '=', '.', FROM}, parse VariableSetStmt with CONSTRAINTS as the first ColId of var_name. Otherwise parse ConstraintsSetStmt. This applies only directly after SET; after SET LOCAL or SET SESSION, CONSTRAINTS is always a var_name. A t2 that is invalid for both statements is reported at t2 on either path.
- **Examples:**
  - SET CONSTRAINTS ALL DEFERRED
  - SET CONSTRAINTS TO DEFERRED  (GUC 'constraints')
  - SET constraints.x = 1

### DP-02-02 · constraints_set_list · gram.y 2086

- **Problem:** ALL (reserved) competes with qualified_name_list. DEFERRED and IMMEDIATE are unreserved, so the first token after CONSTRAINTS or ',' is always a name, even if it spells the mode.
- **Lookahead:** LL(1)
- **Procedure:** After CONSTRAINTS: if t=ALL, consume it. Otherwise parse qualified_name (ColId plus optional indirection) and repeat while t=','. Then require DEFERRED or IMMEDIATE, and report the error at the current token if it is neither (for example ',' after ALL, or end of input).
- **Examples:**
  - SET CONSTRAINTS deferred IMMEDIATE
  - SET CONSTRAINTS IMMEDIATE -> error at end of input
  - SET CONSTRAINTS ALL, c DEFERRED -> error at ','

### DP-02-03 · AlterTableStmt · gram.y 2165

- **Problem:** IF (unreserved) can be the target name. The ALL IN TABLESPACE form exists only for TABLE, INDEX and MATERIALIZED VIEW.
- **Lookahead:** LL(2)
- **Procedure:** After ALTER \<kind>: if kind is TABLE, INDEX or MATERIALIZED VIEW and t=ALL, parse the move-all form: ALL IN TABLESPACE name [OWNED BY role_list] SET TABLESPACE name [NOWAIT] (AlterTableMoveAllStmt). Else, if t=IF_P and t+1=EXISTS, consume both. Then parse the target: relation_expr for TABLE and FOREIGN TABLE (ONLY qn | ONLY '(' qn ')' | qn ['\*']), qualified_name for the other kinds. IF not followed by EXISTS is an ordinary ColId. ALL with any other kind is a syntax error at ALL (it is reserved).
- **Examples:**
  - ALTER TABLE if ADD c int
  - ALTER TABLE IF EXISTS if DROP c
  - ALTER VIEW ALL IN TABLESPACE a SET TABLESPACE b -> error at ALL

### DP-02-04 · AlterTableStmt · gram.y 2165

*Corrected by review item R-02-OC-4.*

- **Problem:** Several statements share the prefix 'ALTER \<kind> [IF EXISTS] target': RenameStmt (9723..9961), AlterObjectSchemaStmt (10308..10448), AlterObjectDependsStmt (10165, 10175) and AlterSeqStmt (5051). Bison defers the choice until after the target.
- **Lookahead:** LL(2)
- **Procedure:** After the target, dispatch on t. RENAME: RenameStmt; only RENAME TO exists for all kinds, and the rest of the RENAME tail depends on the kind (DP-02-20). SET with t+1=SCHEMA: AlterObjectSchemaStmt (every kind except INDEX). INDEX or MATVIEW without IF EXISTS, with t=DEPENDS or (t=NO and t+1=DEPENDS): AlterObjectDependsStmt. SEQUENCE with t in {AS, CACHE, CYCLE, INCREMENT, LOGGED, MAXVALUE, MINVALUE, OWNED, SEQUENCE, START, RESTART, UNLOGGED}, or t=NO and t+1 in {CYCLE, MAXVALUE, MINVALUE}: AlterSeqStmt (SeqOptList). TABLE (with or without IF EXISTS) and t in {ATTACH, DETACH}: partition_cmd. INDEX without IF EXISTS and t=ATTACH: index_partition_cmd. Anything else: alter_table_cmds. The failing token matches Bison, including after opt_no's default reduction and for NO followed by something other than INHERIT/FORCE.
- **Examples:**
  - ALTER INDEX i SET SCHEMA s -> error at SCHEMA
  - ALTER SEQUENCE s NO CYCLE (AlterSeqStmt) vs ALTER SEQUENCE s NO INHERIT p (AlterTableStmt)
  - ALTER INDEX IF EXISTS i ATTACH PARTITION p -> error at ATTACH

### DP-02-05 · alter_table_cmds · gram.y 2390

- **Problem:** partition_cmd is not a list element, and nothing may follow it. The list is comma-separated.
- **Lookahead:** LL(1)
- **Procedure:** Parse partition_cmd only in the position chosen by the dispatch above, then end the statement; a following ',' is the error token. Inside alter_table_cmds, loop on ','. After a ',', ATTACH or DETACH is an error at that token, because neither starts an alter_table_cmd.
- **Examples:**
  - ALTER TABLE t ADD x int, ATTACH PARTITION c DEFAULT -> error at ATTACH
  - ALTER TABLE t ATTACH PARTITION c DEFAULT, ADD x int -> error at ','

### DP-02-06 · partition_cmd · gram.y 2411

- **Problem:** DETACH takes an optional CONCURRENTLY or FINALIZE (empty alternative). The partition name is a ColId.
- **Lookahead:** LL(1)
- **Procedure:** After DETACH PARTITION qualified_name: if t=CONCURRENTLY, consume it (opt_concurrently). If t=FINALIZE, consume it (finalize form). Otherwise take neither. CONCURRENTLY is a type_func_name keyword, so it can never be the partition name; FINALIZE is unreserved, so it can.
- **Examples:**
  - ALTER TABLE t DETACH PARTITION c CONCURRENTLY
  - ALTER TABLE t DETACH PARTITION finalize FINALIZE
  - ... DETACH PARTITION c CONCURRENTLY FINALIZE -> error at FINALIZE

### DP-02-07 · alter_table_cmd · gram.y 2457

- **Problem:** ADD forms: IF and EXCLUDE are unreserved, so each can be a column name, or start IF NOT EXISTS / an exclusion constraint.
- **Lookahead:** LL(2)
- **Procedure:** After ADD: if t=COLUMN, consume it and set hasColumn. If t=IF_P and t+1=NOT, consume IF NOT, expect EXISTS, then parse columnDef. Else, without COLUMN and with t in {CONSTRAINT, CHECK, NOT, UNIQUE, PRIMARY, FOREIGN}: TableConstraint. Else, without COLUMN, t=EXCLUDE and t+1 in {'(', USING}: TableConstraint. Otherwise columnDef, where t must be a ColId (error at t). Typename never starts with NOT, '(' or USING, so these tests are exact.
- **Examples:**
  - ALTER TABLE t ADD if int
  - ALTER TABLE t ADD exclude int  vs  ALTER TABLE t ADD EXCLUDE (c WITH =)
  - ALTER TABLE t ADD IF NOT x -> error at x

### DP-02-08 · alter_table_cmd · gram.y 2497

- **Problem:** ALTER [COLUMN]: COLUMN is optional, the target can be a ColId, an Iconst or the CONSTRAINT keyword, and about 20 actions share the SET and DROP prefixes.
- **Lookahead:** LL(2) after the ColId
- **Procedure:** After ALTER: t=CONSTRAINT goes to ALTER CONSTRAINT. Otherwise take an optional COLUMN. If t=ICONST: Iconst SET STATISTICS set_statistics_value, then run the 1..32767 check at once, before peeking further. Otherwise require a ColId (error at t). Then dispatch on t. SET dispatches on t+1: DEFAULT a_expr | NOT NULL | EXPRESSION AS '(' a_expr ')' | STATISTICS set_statistics_value | '(' reloptions | STORAGE (ColId|DEFAULT) | COMPRESSION (ColId|DEFAULT) | DATA TYPE ...; GENERATED or a SeqOptElem starter begins the identity option list; anything else is an error at t+1. DROP: DEFAULT | NOT NULL | EXPRESSION [IF EXISTS] | IDENTITY [IF EXISTS]. RESET reloptions. ADD GENERATED generated_when AS IDENTITY ['(' SeqOptList ')']. RESTART begins the identity option list. TYPE Typename [COLLATE any_name] [USING a_expr]. OPTIONS alter_generic_options. Any other t is an error at t.
- **Examples:**
  - ALTER TABLE t ALTER c SET DATA TYPE int
  - ALTER TABLE t ALTER 1 SET NOT NULL -> error at NOT
  - ALTER TABLE t ALTER c ADD GENERATED ALWAYS AS (a+1) -> error at '('

### DP-02-09 · alter_table_cmd · gram.y 2727

- **Problem:** ALTER CONSTRAINT name INHERIT competes with ConstraintAttributeSpec, which may be empty and is followed directly by the end of the command.
- **Lookahead:** LL(1)
- **Procedure:** After ALTER CONSTRAINT name: if t=INHERIT, consume it and finish. Otherwise loop while t is in {NOT, DEFERRABLE, INITIALLY, NO, ENFORCED}: NOT takes DEFERRABLE|VALID|ENFORCED, INITIALLY takes IMMEDIATE|DEFERRED, NO takes INHERIT, and any other second token is an error there. Run the ConstraintAttributeSpec conflict checks after each element. On any other t, valid or not, stop, run the NOT VALID check and return; only then report a syntax error at t. An empty attribute list is legal.
- **Examples:**
  - ALTER TABLE t ALTER CONSTRAINT c
  - ALTER TABLE t ALTER CONSTRAINT c INHERIT
  - ALTER TABLE t ALTER CONSTRAINT c NOT VALID x -> NOT VALID error at NOT, not a syntax error

### DP-02-10 · alter_table_cmd · gram.y 2667

- **Problem:** DROP [COLUMN] IF EXISTS vs a column or constraint named 'if'. CASCADE and RESTRICT are unreserved and so can also be names.
- **Lookahead:** LL(2)
- **Procedure:** After DROP: if t=CONSTRAINT, consume it; if then t=IF_P and t+1=EXISTS, consume both; parse name and an optional CASCADE|RESTRICT. Otherwise take an optional COLUMN; if t=IF_P and t+1=EXISTS, consume both; parse ColId and an optional CASCADE|RESTRICT. IF not followed by EXISTS is the name itself. CASCADE or RESTRICT directly after DROP [COLUMN] is the name.
- **Examples:**
  - ALTER TABLE t DROP if
  - ALTER TABLE t DROP COLUMN IF EXISTS -> error at end of input
  - ALTER TABLE t DROP CONSTRAINT restrict RESTRICT

### DP-02-11 · alter_table_cmd · gram.y 2803

- **Problem:** SET at command level is shared by 7 alternatives, plus the separate SET SCHEMA statement.
- **Lookahead:** LL(2)
- **Procedure:** For a command-level SET, dispatch on t+1: WITHOUT then OIDS|CLUSTER; LOGGED; UNLOGGED; ACCESS METHOD (ColId|DEFAULT); TABLESPACE name; '(' reloptions. Anything else is an error at t+1. SET SCHEMA is a separate statement, valid only in the first position (see the sibling dispatch). The filter turns WITHOUT before TIME into WITHOUT_LA, which gives an error at WITHOUT.
- **Examples:**
  - ALTER TABLE t SET WITHOUT OIDS
  - ALTER TABLE t SET ACCESS METHOD DEFAULT
  - ALTER TABLE t SET WITHOUT TIME ZONE -> error at WITHOUT

### DP-02-12 · alter_table_cmd · gram.y 2845

- **Problem:** ENABLE, DISABLE, NO, FORCE and REPLICA prefixes are shared by several alternatives.
- **Lookahead:** LL(2) (LL(3) for ENABLE ALWAYS/REPLICA)
- **Procedure:** ENABLE: TRIGGER (ALL|USER|name) | ALWAYS (TRIGGER|RULE) name | REPLICA (TRIGGER|RULE) name | RULE name | ROW LEVEL SECURITY. DISABLE: TRIGGER (ALL|USER|name) | RULE name | ROW LEVEL SECURITY (no ALWAYS/REPLICA forms). NO: INHERIT qualified_name | FORCE ROW LEVEL SECURITY. FORCE ROW LEVEL SECURITY. REPLICA IDENTITY replica_identity. ALL and USER are reserved, so they are never trigger names. Report the error at the first token that does not match.
- **Examples:**
  - ALTER TABLE t ENABLE TRIGGER USER
  - ALTER TABLE t DISABLE ALWAYS TRIGGER x -> error at ALWAYS
  - ALTER TABLE t NO FORCE ROW LEVEL SECURITY

### DP-02-13 · alter_identity_column_option_list · gram.y 3173

- **Problem:** The list has no separators, and its first element's SET shares the prefix with the other ALTER COLUMN SET actions.
- **Lookahead:** LL(1) per element
- **Procedure:** The ALTER [COLUMN] dispatch chooses the first element. Each element is one of: RESTART with an optional value; SET GENERATED (ALWAYS | BY DEFAULT); SET SeqOptElem. For SET SeqOptElem, run the as/restart/owned_by check as soon as the SeqOptElem is complete. Continue while t is SET or RESTART. After a SET inside the list, only GENERATED or a SeqOptElem starter is valid; anything else is an error at that token.
- **Examples:**
  - ALTER TABLE t ALTER c SET INCREMENT 2 SET START 1 RESTART
  - ALTER TABLE t ALTER c RESTART SET NOT NULL -> error at NOT
  - ALTER TABLE t ALTER c SET AS int -> 'sequence option "as" not supported here' at AS

### DP-02-14 · alter_identity_column_option · gram.y 3180

- **Problem:** RESTART has an optional value, introduced by an optional WITH (opt_with is empty, WITH or WITH_LA).
- **Lookahead:** LL(1)
- **Procedure:** After RESTART (as an identity option or as SeqOptElem): if t is WITH or WITH_LA, consume it and require NumericOnly. If t is ICONST, FCONST, '+' or '-', parse NumericOnly. Otherwise it is a bare RESTART. NumericOnly = FCONST | '+' FCONST | '-' FCONST | SignedIconst. SeqOptElem START has no bare form.
- **Examples:**
  - ALTER TABLE t ALTER c RESTART 5
  - ALTER TABLE t ALTER c RESTART, DROP d
  - ALTER TABLE t ALTER c RESTART WITH TIME -> WITH_LA accepted, error at TIME

### DP-02-15 · opt_collate_clause · gram.y 3086

- **Problem:** Two optional trailing clauses follow Typename in ALTER COLUMN TYPE: opt_collate_clause, then alter_using (3099).
- **Lookahead:** LL(1)
- **Procedure:** After Typename: if t=COLLATE, parse any_name. Then, if t=USING, parse a_expr, which stops at ',', ';' or end of input. A COLLATE after the USING expression belongs to a_expr (a_expr COLLATE any_name). A second COLLATE before USING is an error at that token.
- **Examples:**
  - ALTER TABLE t ALTER c TYPE text COLLATE "C" USING c COLLATE "POSIX"
  - ALTER TABLE t ALTER c TYPE int USING c::int
  - ALTER TABLE t ALTER c TYPE int COLLATE "C" COLLATE "POSIX" -> error at 2nd COLLATE

### DP-02-16 · reloption_elem · gram.y 3153

- **Problem:** An optional '.'-qualified name and an optional '=' value give four alternatives with a shared prefix. ColLabel is any keyword.
- **Lookahead:** LL(1)
- **Procedure:** Parse a ColLabel. If t='.', parse another ColLabel. If t='=', parse def_arg. ',' or ')' ends the element. ColLabel accepts IDENT and every keyword token, but none of the filter tokens NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, FORMAT_LA.
- **Examples:**
  - ALTER TABLE t SET (fillfactor = 70, toast.autovacuum_enabled = off)
  - ALTER TABLE t SET (with = 1)
  - ALTER TABLE t SET (with ordinality) -> error at 'with' (WITH_LA)

### DP-02-17 · PartitionBoundSpec · gram.y 3216

- **Problem:** Three FOR VALUES forms share a two-token prefix, plus DEFAULT. The hash checks must fire immediately.
- **Lookahead:** LL(1) after FOR VALUES
- **Procedure:** t=DEFAULT gives the default bound. t=FOR: require VALUES, then one of: WITH '(' NonReservedWord ICONST {',' NonReservedWord ICONST} ')', running the hash checks right after ')' and before reading the next token; IN '(' expr_list ')'; FROM '(' expr_list ')' TO '(' expr_list ')'. WITH before '(' stays plain WITH.
- **Examples:**
  - ... FOR VALUES WITH (modulus 4, remainder 0)
  - ... FOR VALUES FROM (MINVALUE) TO (MAXVALUE)
  - ... FOR VALUES WITH (modulus -4, remainder 0) -> error at '-'

### DP-02-18 · CheckPointStmt, DiscardStmt, set_statistics_value, set_access_method_name, replica_identity, opt_reloptions · gram.y 2100

- **Problem:** Optional or empty alternatives and leaf keyword choices, all decidable from one token.
- **Lookahead:** LL(1)
- **Procedure:** CHECKPOINT: '(' starts utility_option_list ')', otherwise no options. DISCARD: ALL|TEMP|TEMPORARY|PLANS|SEQUENCES. set_statistics_value: ICONST | '+' ICONST | '-' ICONST | DEFAULT (FCONST is an error at that token). set_access_method_name: DEFAULT vs ColId. replica_identity: NOTHING|FULL|DEFAULT|USING INDEX name. opt_reloptions: WITH, which is never WITH_LA before '('.
- **Examples:**
  - CHECKPOINT (MODE FAST)
  - ALTER TABLE t ALTER c SET STATISTICS -1
  - ALTER TABLE t REPLICA IDENTITY USING INDEX i

### DP-02-19 · AlterTableStmt · gram.y 2368

*Source: added from review item R-02-MDP-1.*

- **Problem:** Routing on 'ALTER FOREIGN' is not specified. The spec's FIRST set lists bare FOREIGN, but ALTER FOREIGN DATA WRAPPER (AlterFdwStmt 5567/5576, RenameStmt 9581, AlterOwnerStmt 10704) shares the ALTER FOREIGN prefix with ALTER FOREIGN TABLE (2368/2378, RenameStmt 9833-9961, AlterObjectSchemaStmt 10438/10448).
- **Procedure:** At statement start with t0=ALTER, t1=FOREIGN: if t2=TABLE, enter this chunk's routing (IF EXISTS, then relation_expr, then the sibling dispatch). If t2=DATA_P, route to the FDW statements (DATA WRAPPER name ...). Otherwise report a syntax error at t2 (e.g. 'ALTER FOREIGN x' fails at x, position 15).

### DP-02-20 · AlterTableStmt · gram.y 9723

*Source: added from review item R-02-MDP-2.*

- **Problem:** The sibling dispatch says 'RENAME: RenameStmt (all kinds)', but the spec parses kind, IF EXISTS and target once, so the RENAME tail must depend on the kind. RENAME TO name exists for all six kinds, with and without IF EXISTS. RENAME [COLUMN] name TO name exists only for TABLE, VIEW, MATERIALIZED VIEW and FOREIGN TABLE (9855-9961). RENAME CONSTRAINT name TO name exists only for TABLE (9927/9938).
- **Procedure:** After the target and RENAME: t=TO gives RENAME TO name for every kind. t=CONSTRAINT continues with name TO name only for kind TABLE; for every other kind it is a syntax error at CONSTRAINT. Otherwise (t=COLUMN or a ColId), opt_column name TO name is allowed only for TABLE, VIEW, MATERIALIZED VIEW and FOREIGN TABLE; for INDEX and SEQUENCE it is a syntax error at t. Verified: ALTER INDEX i RENAME COLUMN a TO b fails at COLUMN (22); ALTER SEQUENCE s RENAME a TO b fails at a (25); ALTER FOREIGN TABLE f RENAME CONSTRAINT a TO b fails at CONSTRAINT (30); ALTER VIEW v RENAME CONSTRAINT a TO b fails at CONSTRAINT (21).

## Precedence

None in this chunk.

## Action checks

### CHK-02-01 · alter_table_cmd · gram.y 2569

- **Message:** `column number must be in range from 1 to 32767`
- **SQLSTATE:** `22023`
- **Position:** @3: start of the Iconst (ICONST) token
- **Condition:** ALTER [COLUMN] \<ICONST> SET STATISTICS v, with ICONST = 0 or > 32767. ICONST covers 0..2147483647; larger literals lex as FCONST and give a syntax error instead. Raised by consistent-state reductions right after set_statistics_value, before the next token is read.

### CHK-02-02 · alter_table_cmd · gram.y 2744

- **Message:** `constraints cannot be altered to be NOT VALID`
- **SQLSTATE:** `0A000`
- **Position:** @4: first token of the first ConstraintAttributeElem (YYLLOC_DEFAULT skips the empty base, -1)
- **Condition:** ALTER CONSTRAINT name whose attributes include NOT VALID. Raised when the attribute list ends, on any following token and before a syntax error there. The per-element ConstraintAttributeSpec conflict checks run earlier.

### CHK-02-03 · alter_table_cmd · gram.y 2748

- **Message:** `FOREIGN KEY constraints cannot be marked NOT VALID (processCASbits)`
- **SQLSTATE:** `0A000`
- **Position:** @4
- **Condition:** Unreachable. The only failing branch (CAS_NOT_VALID with not_valid=NULL) is pre-empted by line 2744, and all other output pointers are non-NULL.

### CHK-02-04 · alter_identity_column_option · gram.y 3194

*Corrected by review item R-02-OC-2.*

- **Message:** `sequence option "%s" not supported here  (%s = as | restart | owned_by)`
- **SQLSTATE:** `42601`
- **Position:** @2: first token of SeqOptElem (AS / RESTART / OWNED)
- **Condition:** SET AS SimpleTypename, SET RESTART [[WITH] n] or SET OWNED BY any_name in the ALTER COLUMN identity option list. Raised as soon as SeqOptElem is reduced; 'SET RESTART x' default-reduces and reports this error, not a syntax error at x. It fires only for SET SeqOptElem inside alter_identity_column_option_list: ALTER [COLUMN] c ADD GENERATED ... AS IDENTITY '(' SeqOptList ')' (2620, OptParenthesizedSeqOptList) accepts AS, RESTART and OWNED BY (T-02-033).

### CHK-02-05 · PartitionBoundSpec · gram.y 3233

- **Message:** `modulus for hash partition provided more than once`
- **SQLSTATE:** `42710`
- **Position:** opt->location: start of the repeated element's NonReservedWord
- **Condition:** A second element whose name is 'modulus' (case-folded). Elements are checked in list order, interleaved with the remainder and unknown-name checks.

### CHK-02-06 · PartitionBoundSpec · gram.y 3242

- **Message:** `remainder for hash partition provided more than once`
- **SQLSTATE:** `42710`
- **Position:** opt->location: start of the repeated element's NonReservedWord
- **Condition:** A second element whose name is 'remainder', reached in list order.

### CHK-02-07 · PartitionBoundSpec · gram.y 3249

- **Message:** `unrecognized hash partition bound specification "%s"  (%s = element name: downcased IDENT, quoted text as-is, or keyword text)`
- **SQLSTATE:** `42601`
- **Position:** opt->location: start of that element's name
- **Condition:** An element name other than modulus or remainder, e.g. foo, "MODULUS" or cycle. It is reported before any later duplicate.

### CHK-02-08 · PartitionBoundSpec · gram.y 3257

- **Message:** `modulus for hash partition must be specified`
- **SQLSTATE:** `42601`
- **Position:** @3: the WITH token
- **Condition:** No modulus element. Checked after the loop and before the remainder check. Raised right after ')' without reading the next token.

### CHK-02-09 · PartitionBoundSpec · gram.y 3262

- **Message:** `remainder for hash partition must be specified`
- **SQLSTATE:** `42601`
- **Position:** @3: the WITH token
- **Condition:** A modulus is present but there is no remainder element. Raised before any following token is read.

### CHK-02-10 · PartitionBoundSpec · gram.y 3237

- **Message:** `%s requires an integer value (defGetInt32, also called at 3246)`
- **SQLSTATE:** `42601`
- **Position:** none (no errposition)
- **Condition:** Unreachable: hash_partbound_elem always stores makeInteger(Iconst).

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-02-001** · accept · `SET CONSTRAINTS ALL DEFERRED`  
  Baseline ConstraintsSetStmt (ALL + DEFERRED).
- **T-02-002** · accept · `SET CONSTRAINTS deferred IMMEDIATE`  
  Unreserved DEFERRED is a constraint name (ColId) in list position; IMMEDIATE is the mode.
- **T-02-003** · reject · `SET CONSTRAINTS DEFERRED`  
  DEFERRED is consumed as the constraint name and the mode is missing: 'syntax error at end of input' (42601).
- **T-02-004** · accept · `SET CONSTRAINTS TO DEFERRED`  
  CONSTRAINTS followed by TO is a GUC name: VariableSetStmt constraints='deferred'. Parsing succeeds; only execution would fail.
- **T-02-005** · accept · `ALTER TABLE if ADD COLUMN if int, ADD exclude text`  
  IF not followed by EXISTS is a relation or column name. EXCLUDE not followed by '(' or USING is a column name.
- **T-02-006** · accept · `ALTER TABLE IF EXISTS t ADD IF NOT EXISTS c int, ADD EXCLUDE USING gist (c WITH &&)`  
  IF EXISTS and IF NOT EXISTS forms; EXCLUDE followed by USING starts an exclusion TableConstraint. WITH before an operator stays WITH.
- **T-02-007** · reject · `ALTER INDEX IF EXISTS i ATTACH PARTITION p`  
  index_partition_cmd has no IF EXISTS variant: syntax error at or near "ATTACH", position 25.
- **T-02-008** · reject · `ALTER INDEX i SET SCHEMA s`  
  AlterObjectSchemaStmt has no INDEX form and alter_table_cmd SET cannot take SCHEMA: syntax error at or near "SCHEMA", position 19.
- **T-02-009** · accept · `ALTER SEQUENCE s OWNER TO CURRENT_USER, NO FORCE ROW LEVEL SECURITY`  
  Sequence form of AlterTableStmt (alter_table_cmds, not SeqOptList). NO FORCE is an alter_table_cmd, not SeqOptElem NO CYCLE.
- **T-02-010** · reject · `ALTER TABLE t ALTER COLUMN 0 SET STATISTICS 100`  
  Action check: 'column number must be in range from 1 to 32767', SQLSTATE 22023, position 28 (the '0').
- **T-02-011** · reject · `ALTER INDEX i ALTER 32768 SET STATISTICS 5 x`  
  Range error (22023) at position 21 ('32768'). Consistent-state reductions raise it before the trailing 'x' is read, so this is not a syntax error at x.
- **T-02-012** · reject · `ALTER TABLE t ALTER CONSTRAINT c DEFERRABLE NOT VALID`  
  'constraints cannot be altered to be NOT VALID', 0A000, position 34. The position is the first attribute (DEFERRABLE), not NOT.
- **T-02-013** · reject · `ALTER TABLE t ALTER CONSTRAINT c NOT VALID garbage`  
  'garbage' ends the attribute list; the default reduction runs the NOT VALID check first. Result: 0A000 at position 34 ('NOT'), not a syntax error at garbage.
- **T-02-014** · accept · `ALTER TABLE t ALTER CONSTRAINT c`  
  ConstraintAttributeSpec may be empty.
- **T-02-015** · reject · `ALTER TABLE t ALTER CONSTRAINT c DEFERRABLE NOT DEFERRABLE NOT VALID`  
  The per-element ConstraintAttributeSpec check fires first: 'conflicting constraint properties', 42601, position 45 (the first NOT).
- **T-02-016** · reject · `ALTER TABLE t ALTER COLUMN c SET RESTART garbage`  
  SeqOptElem RESTART default-reduces on 'garbage': 'sequence option "restart" not supported here', 42601, position 34 (RESTART).
- **T-02-017** · accept · `ALTER TABLE t ALTER COLUMN c SET INCREMENT BY 2 RESTART WITH 10 SET LOGGED SET GENERATED BY DEFAULT`  
  Identity option list without separators. SET LOGGED is SeqOptElem 'logged', which is not rejected.
- **T-02-018** · reject · `ALTER TABLE t ALTER COLUMN c RESTART SET NOT NULL`  
  Inside the identity list, SET must be followed by GENERATED or a SeqOptElem: syntax error at or near "NOT", position 42.
- **T-02-019** · reject · `ALTER TABLE t ALTER COLUMN c ADD GENERATED ALWAYS AS (a + 1) STORED`  
  ALTER COLUMN ADD GENERATED only supports AS IDENTITY: syntax error at or near "(", position 54.
- **T-02-020** · reject · `ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (MODULUS 4, foo 1, modulus 3)`  
  'unrecognized hash partition bound specification "foo"', 42601, position 62. Raised before the duplicate modulus is reached.
- **T-02-021** · reject · `ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (modulus 4, modulus 2)`  
  'modulus for hash partition provided more than once', 42710, position 62 (the second modulus).
- **T-02-022** · reject · `ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (modulus 2) x`  
  'remainder for hash partition must be specified', 42601, position 45 (WITH). Raised after ')' and before 'x' is read.
- **T-02-023** · reject · `ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (remainder 1)`  
  'modulus for hash partition must be specified', 42601, position 45 (WITH).
- **T-02-024** · reject · `ALTER TABLE t ADD COLUMN x int, ATTACH PARTITION c DEFAULT`  
  partition_cmd cannot be a list element: syntax error at or near "ATTACH", position 33.
- **T-02-025** · reject · `ALTER TABLE t DETACH PARTITION c CONCURRENTLY FINALIZE`  
  CONCURRENTLY and FINALIZE are alternatives: syntax error at or near "FINALIZE", position 47.
- **T-02-026** · reject · `ALTER TABLE t SET WITHOUT TIME ZONE`  
  The filter turns WITHOUT into WITHOUT_LA before TIME: syntax error at or near "WITHOUT", position 19.
- **T-02-027** · accept · `ALTER TABLE t RESET (fillfactor = 10, toast.autovacuum_enabled)`  
  RESET uses reloptions, which allow values and namespace.name. Values are rejected only at execution.
- **T-02-028** · reject · `ALTER TABLE t ALTER c SET DEFAULT 1 NOT NULL`  
  a_expr ends before NOT, and a new action needs ',': syntax error at or near "NOT", position 37.
- **T-02-029** · reject · `ALTER TABLE t DROP IF EXISTS`  
  IF followed by EXISTS commits to the IF EXISTS form, and the column name is missing: syntax error at end of input.
- **T-02-030** · reject · `ALTER TABLE t OWNER TO none`  
  RoleSpec action (another chunk): 'role name "none" is reserved', 42939, position 24.
- **T-02-031** · reject · `ALTER TABLE t ALTER CONSTRAINT c NOT VALID NOT x` · *review R-02-XT-1*  
  The second NOT is shifted as a further ConstraintAttributeElem, so the ALTER CONSTRAINT rule never reduces and its NOT VALID check never runs: syntax error at or near "x", position 48 (not 0A000).
- **T-02-032** · reject · `ALTER TABLE t ALTER c SET AS int[]` · *review R-02-XT-2*  
  SeqOptElem AS takes SimpleTypename (no array bounds). Numeric, SimpleTypename and SeqOptElem reduce in consistent states, so 'sequence option "as" not supported here' (42601) at position 27 is raised before '[' is read.
- **T-02-033** · accept · `ALTER TABLE t ALTER c ADD GENERATED ALWAYS AS IDENTITY (AS int RESTART OWNED BY x.y)` · *review R-02-XT-3*  
  OptParenthesizedSeqOptList has no as/restart/owned_by restriction. The 3194 check applies only to SET SeqOptElem in the identity option list, so an implementation must not share it.
- **T-02-034** · reject · `ALTER INDEX i RENAME COLUMN a TO b` · *review R-02-XT-4*  
  INDEX has only RENAME TO; RENAME [COLUMN] exists for TABLE, VIEW, MATVIEW and FOREIGN TABLE: syntax error at or near "COLUMN", position 22.
- **T-02-035** · reject · `ALTER FOREIGN TABLE f RENAME CONSTRAINT a TO b` · *review R-02-XT-5*  
  RENAME CONSTRAINT exists only for ALTER TABLE. FOREIGN TABLE's RENAME opt_column name needs a ColId, and CONSTRAINT is reserved: syntax error at or near "CONSTRAINT", position 30.
- **T-02-036** · reject · `SET CONSTRAINTS a[1] DEFERRED` · *review R-02-XT-6*  
  qualified_name ColId indirection reduces only after DEFERRED is read; check_qualified_name then calls parser_yyerror: 'syntax error at or near "DEFERRED"', position 22.
- **T-02-037** · reject · `SET CONSTRAINTS a.b.c.d DEFERRED` · *review R-02-XT-7*  
  makeRangeVarFromQualifiedName: 'improper qualified name (too many dotted names): a.b.c.d', 42601, position 17 (@1 of qualified_name).
- **T-02-038** · reject · `ALTER TABLE t ALTER CONSTRAINT c INITIALLY DEFERRED NOT DEFERRABLE` · *review R-02-XT-8*  
  The ConstraintAttributeSpec special-case message is checked before the generic conflict: 'constraint declared INITIALLY DEFERRED must be DEFERRABLE', 42601, position 53 (@2 = NOT).
- **T-02-039** · reject · `ALTER INDEX IF EXISTS i NO DEPENDS ON EXTENSION e` · *review R-02-XT-9*  
  AlterObjectDependsStmt has no IF EXISTS form. After IF EXISTS, NO can only start NO INHERIT or NO FORCE: syntax error at or near "DEPENDS", position 28.
- **T-02-040** · reject · `ALTER TABLE t OWNER TO U&"none" 'abc` · *review R-02-XT-10*  
  Lexer-timing case. base_yylex lexes the token after UIDENT to look for UESCAPE, so the unterminated literal fails first: 'unterminated quoted string at or near "'abc"', 42601, position 33. With plain none (ALTER TABLE t OWNER TO none 'abc), RoleSpec reduces in consistent states and gives 42939 at 24.

## Notes

- **N-02-01:** Lines 2075-3310 contain no %prec, and none of their states has a conflict resolved by token precedence. Every decision is LL(1..3) on token kind and keyword category; no speculation or paren scanning is needed. No b_expr occurs in 2075-3310. What the chunk embeds: a_expr (2525 SET EXPRESSION AS, 3082 SET DEFAULT, 3100 USING) and expr_list (3273, 3286), which use the global precedence climber, Typename (2692), SimpleTypename via SeqOptElem AS, and RoleSpec/role_list (2218, 2272, 2356, 2986). *(corrected by R-02-OC-1)*
- **N-02-02:** Action-check timing: with Bison's default reductions, a completed construct's action runs before any syntax error on the next token. Iconst SET STATISTICS, the hash bound after ')', and SET SeqOptElem forms ending in a fixed token reduce in consistent states. No lookahead is read there, so a lexer error in the next token (e.g. an unterminated literal) is never reported. The RD parser must run checks when the construct completes and either lex lazily or defer lexer errors; it should peek only where Bison reads a lookahead. It must also model base_yylex's own one-token pre-lex after FORMAT, NOT, NULLS_P, WITH, WITHOUT, UIDENT and USCONST (the UESCAPE probe). The chunk's own consistent-state checks (Iconst SET STATISTICS, the hash bound after ')', SET SeqOptElem) are never directly preceded by such a token, so the claims above hold. RoleSpec reached through OWNER TO or OWNED BY role_list is affected: `ALTER TABLE t OWNER TO U&"none" 'abc` gives the unterminated-string lexer error at 33, not 42939 (T-02-040). *(corrected by R-02-OC-3)*
- **N-02-03:** Statement routing: the prefix ALTER TABLE|INDEX|SEQUENCE|VIEW|MATERIALIZED VIEW|FOREIGN TABLE is shared by AlterTableStmt, AlterTableMoveAllStmt (a separate node type), RenameStmt, AlterObjectSchemaStmt, AlterObjectDependsStmt (INDEX/MATVIEW only, no IF EXISTS) and AlterSeqStmt (SEQUENCE). Parse kind, IF EXISTS and target once: relation_expr (ONLY, '\*') for TABLE and FOREIGN TABLE, qualified_name otherwise.
- **N-02-04:** Asymmetries: there is no ALTER INDEX IF EXISTS ... ATTACH PARTITION and no ALTER INDEX ... SET SCHEMA. partition_cmd exists only for ALTER TABLE and never in a list. ALL IN TABLESPACE exists only for TABLE, INDEX and MATERIALIZED VIEW. DISABLE has no ALWAYS/REPLICA forms. The column-number form allows only SET STATISTICS. ALTER COLUMN ADD GENERATED allows only AS IDENTITY. ALTER [COLUMN] c ADD GENERATED ... AS IDENTITY '(' SeqOptList ')' (2620, OptParenthesizedSeqOptList) accepts AS, RESTART and OWNED BY; the 3194 'not supported here' check fires only for SET SeqOptElem inside alter_identity_column_option_list. REL_19 partition_cmd has no MERGE/SPLIT PARTITION. *(corrected by R-02-OC-2)*
- **N-02-05:** Accepted by raw_parser although odd or rejected later: any subcommand for any object kind (e.g. ALTER SEQUENCE s ADD COLUMN c int); ALTER CONSTRAINT c with no attributes; SET LOGGED/UNLOGGED/START/MAXVALUE/NO CYCLE/SEQUENCE NAME as identity options; RESET (x = 1); SET DEFAULT DEFAULT, USING DEFAULT and FOR VALUES IN (DEFAULT), since a_expr includes DEFAULT; OWNER TO public; SET CONSTRAINTS TO x (a GUC named constraints); columns named if, exclude or cascade.
- **N-02-06:** ALTER CONSTRAINT: the per-element conflict errors of ConstraintAttributeSpec (another chunk; @2 = that element) fire before the NOT VALID check. @4 is the first attribute token, not the NOT VALID token. processCASbits(..., "FOREIGN KEY", ...) cannot fail here.
- **N-02-07:** Hash bound: element names come from NonReservedWord, so reserved keywords are syntax errors and quoted names keep their case ("MODULUS" is unrecognized). Values must be unsigned ICONST: '-1' fails at '-', and values beyond int32 lex as FCONST and fail at the literal. Duplicate and unknown names are checked in list order; then modulus-missing is checked before remainder-missing, both reported at the WITH token.
- **N-02-08:** Lookahead filter: WITH before '(' stays WITH (hash bound, opt_reloptions). RESTART/START WITH TIME|ORDINALITY gives WITH_LA, which opt_with accepts; the error then falls on the next token. SET WITHOUT TIME gives WITHOUT_LA and an error at WITHOUT. NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR becomes NOT_LA, which is never valid in this chunk's NOT positions. ColLabel slots reject all \*_LA tokens (SET (with ordinality) fails at 'with'). Error text always uses the original token text.
- **N-02-09:** Locations (YYLLOC_DEFAULT, gram.y 72-83): @n is the first token of RHS symbol n. Empty nonterminals get -1 and are skipped when computing a parent's location. The reported cursor is the character offset + 1.
- **N-02-10:** Name categories: column, constraint, trigger, rule, index, tablespace and partition names are ColId (IDENT, unreserved, col_name), so type_func_name keywords (LEFT, FULL, CONCURRENTLY, ...) are rejected unquoted. OWNER TO uses RoleSpec (NonReservedWord, CURRENT_ROLE, CURRENT_USER or SESSION_USER); 'none' raises 42939. reloption names are ColLabel (any keyword).
- **N-02-11:** SET DEFAULT takes a_expr, not b_expr, and each ALTER COLUMN action is a separate command, so 'SET DEFAULT 1 NOT NULL' is a syntax error at NOT. Actions must be separated by commas.
- **N-02-12:** CST: the identity option list has no separators (SyntaxList); alter_table_cmds is a SeparatedSyntaxList. Keep the optional tokens: COLUMN, SET DATA, WITH in RESTART/START WITH, BY in INCREMENT BY, and TEMP vs TEMPORARY.
- **N-02-13:** Reused elsewhere: alter_column_default (ALTER DOMAIN 11872); opt_collate_clause (ALTER TYPE ALTER ATTRIBUTE 3388, TableFuncElement 14381); set_statistics_value (ALTER STATISTICS 4856); PartitionBoundSpec (CREATE [FOREIGN] TABLE ... PARTITION OF 3775/3796/5795/5817); reloptions and opt_reloptions (OptWith 4748, create_mv_target 4979, CREATE TABLESPACE 5253, IndexStmt 8331/8363, index_elem_options 8424, ALTER TABLESPACE 9493/9503, ViewStmt 11526+).
- **N-02-14:** Cross-chunk checks reachable from these statements: qualified_name (check_qualified_name gives 'syntax error at or near \<lookahead>' for subscripts or .\*; too many dotted names gives 42601 at the name start); columnDef SplitColQualList ('multiple COLLATE clauses not allowed'); TableConstraint processCASbits; RoleSpec 'none'.
- **N-02-15:** No WARNING- or NOTICE-level ereports exist in 2075-3310. The scanner's identifier-truncation NOTICE is lexer-level and not specific to this chunk.
- **N-02-16:** Expected outcomes come from reading REL_19_STABLE (commit 4a80214270a7) and were not executed (read-only task, no PG19 build used). Positions are 1-based character offsets.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- qualified_name_list (17595)
- qualified_name (17607)
- opt_utility_option_list (1159)
- relation_expr (14192)
- name (17625)
- opt_nowait (12744)
- role_list (17842)
- RoleSpec (17800)
- opt_concurrently (1143)
- columnDef (3894)
- TableConstraint (4270)
- opt_column (10109)
- opt_set_data (10113)
- ColId (17930)
- ColLabel (17953)
- Iconst (17750)
- SignedIconst (17753)
- NumericOnly (5155)
- a_expr (15215)
- expr_list (16992)
- Typename (14729)
- any_name (7206)
- column_storage (3968)
- column_compression (3958)
- generated_when (4156)
- OptParenthesizedSeqOptList (5077)
- SeqOptElem (5085)
- opt_with (1228)
- opt_drop_behavior (1153)
- alter_generic_options (5605)
- ConstraintAttributeSpec (6315)
- def_arg (6642)
- hash_partbound (3318; elements are hash_partbound_elem 3311: NonReservedWord Iconst)

## Review items

Every item of the adversarial review ([verify 2](../planning/workflows/gram19-rd-spec/agents/17-verify-2-constraintssetstmt.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** Highly reliable: all 23 nonterminals are present, and every decision procedure, all 10 action checks (codes, positions and when they fire) and all 30 tests match Bison's REL_19 table behaviour exactly. The remaining gaps are small: RENAME tails that depend on the object kind, routing for ALTER FOREIGN TABLE vs DATA WRAPPER, the unrestricted option list in ADD GENERATED AS IDENTITY, a caveat on when the lookahead filter reads ahead, and a stray mention of b_expr.

### Refuted decision procedures

None.

### Missing decision procedures

- **R-02-MDP-1:** added verbatim as DP-02-19.
- **R-02-MDP-2:** added verbatim as DP-02-20.

### Missing action checks

None.


### Extra tests

R-02-XT-1 … R-02-XT-10 are added verbatim as T-02-031 … T-02-040.

### Other corrections

#### R-02-OC-1

> Note 1 says the chunk embeds 'a_expr, b_expr and Typename', but no b_expr occurs in 2075-3310. What it actually embeds: a_expr (2525 SET EXPRESSION AS, 3082 SET DEFAULT, 3100 USING), expr_list (3273, 3286), Typename (2692), SimpleTypename via SeqOptElem AS, and RoleSpec/role_list (2218, 2272, 2356, 2986).

- **Applied:** N-02-01. The stray b_expr is removed, and the note now lists what the chunk really embeds (a_expr, expr_list, Typename, SimpleTypename, RoleSpec/role_list) with their gram.y lines.

#### R-02-OC-2

> The asymmetries note leaves out that ALTER [COLUMN] c ADD GENERATED ... AS IDENTITY '(' SeqOptList ')' (2620, OptParenthesizedSeqOptList) accepts AS, RESTART and OWNED BY. The 3194 'not supported here' check fires only for SET SeqOptElem inside alter_identity_column_option_list.

- **Applied:** N-02-04, CHK-02-04. Both now say that ADD GENERATED ... AS IDENTITY '(' SeqOptList ')' (2620) accepts AS, RESTART and OWNED BY, and that the 3194 check fires only for SET SeqOptElem in alter_identity_column_option_list.

#### R-02-OC-3

> The timing note ('peek only where Bison reads a lookahead'; lexer errors in the next token are never reported) must also model base_yylex's own one-token pre-lex after FORMAT, NOT, NULLS_P, WITH, WITHOUT, UIDENT and USCONST (the UESCAPE probe). The chunk's own consistent-state checks (Iconst SET STATISTICS, the hash bound after ')', SET SeqOptElem) are never directly preceded by such a token, so the stated claims hold. RoleSpec reached through OWNER TO or OWNED BY role_list is affected: see the U&"none" extra test.

- **Applied:** N-02-02. The timing note now also requires modelling base_yylex's one-token pre-lex after FORMAT, NOT, NULLS_P, WITH, WITHOUT, UIDENT and USCONST, and names RoleSpec reached through OWNER TO or OWNED BY as affected (T-02-040).

#### R-02-OC-4

> The AlterTableStmt 'first' entry lists bare FOREIGN; it should be FOREIGN TABLE. 'RENAME: RenameStmt (all kinds)' is true only for RENAME TO (see the missing decision point on kind-dependent RENAME tails).

- **Applied:** Nonterminal `AlterTableStmt` (FIRST), DP-02-04. FIRST now lists FOREIGN TABLE instead of bare FOREIGN, and the sibling dispatch now says that only RENAME TO exists for all kinds, pointing to DP-02-20 for the kind-dependent RENAME tails.

#### R-02-OC-5

> CST: set_statistics_value is proposed 'inline in SetStatisticsActionSyntax', but ALTER STATISTICS also uses it (4856, 4865). A shared node avoids duplicating its shape (SignedIntegerSyntax | DEFAULT token).

- **Applied:** Nonterminal `set_statistics_value` (node mapping). The mapping is now a shared node (SignedIntegerSyntax or DEFAULT token) used by SetStatisticsActionSyntax and ALTER STATISTICS (4856, 4865), instead of inline.

#### R-02-OC-6

> Verification note, not a spec error: every decision-point example, all 30 tests, and every listed line number and SQLSTATE were checked. Each input was replayed against Bison 3.8.2's generated REL_19_STABLE (4a80214270a7) LALR tables (bison --xml to stdout, kwlist.h keywords, base_yylex filter, yacc.c default-reduction and consistent-state semantics), with this chunk's action checks modelled. All matched. No PostgreSQL build was run, because this was a read-only plan-mode session.

- **Applied:** none. This is a verification note, not a spec error, so nothing changed.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
