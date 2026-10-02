# gram19-rd-spec / spec 2: ConstraintsSetStmt…

> Verbatim rendering of agent `a391a1892cf63dd09` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`02-spec-2-constraintssetstmt.json`](02-spec-2-constraintssetstmt.json). Review fixes from later agents are NOT applied here.

### nonterminals (23)

#### nonterminals [1]

**name**: ConstraintsSetStmt

**line**: 2075

**role**: statement

**summary**: SET CONSTRAINTS {ALL | qualified_name, ...} {DEFERRED | IMMEDIATE}. Shares the SET prefix with VariableSetStmt.

**proposedSyntax**: SetConstraintsStatementSyntax

**first**: SET (then CONSTRAINTS, not followed by TO/'='/'.'/FROM)

#### nonterminals [2]

**name**: constraints_set_list

**line**: 2086

**role**: list

**summary**: ALL, or a comma-separated list of qualified_name constraint names. DEFERRED and IMMEDIATE are legal names here.

**proposedSyntax**: inline in SetConstraintsStatementSyntax: AllKeyword token XOR SeparatedSyntaxList<QualifiedNameSyntax>

**first**: ALL | ColId (IDENT, unreserved, col_name keywords)

#### nonterminals [3]

**name**: constraints_set_mode

**line**: 2091

**role**: option

**summary**: DEFERRED (true) or IMMEDIATE (false).

**proposedSyntax**: token

**first**: DEFERRED | IMMEDIATE

#### nonterminals [4]

**name**: CheckPointStmt

**line**: 2100

**role**: statement

**summary**: CHECKPOINT with an optional parenthesized utility option list.

**proposedSyntax**: CheckpointStatementSyntax (Options: UtilityOptionListSyntax?)

**first**: CHECKPOINT

#### nonterminals [5]

**name**: DiscardStmt

**line**: 2117

**role**: statement

**summary**: DISCARD ALL | TEMP | TEMPORARY | PLANS | SEQUENCES. TEMP and TEMPORARY give the same target.

**proposedSyntax**: DiscardStatementSyntax (TargetKeyword token)

**first**: DISCARD

#### nonterminals [6]

**name**: AlterTableStmt

**line**: 2165

**role**: statement

**summary**:

ALTER TABLE|INDEX|SEQUENCE|VIEW|MATERIALIZED VIEW|FOREIGN TABLE [IF EXISTS] target, then cmds or a partition cmd. Also the ALL IN TABLESPACE move-all forms.

**proposedSyntax**:

AlterTableStatementSyntax (kind tokens, IfExists?, target, SeparatedSyntaxList<AlterTableCommandSyntax>); AlterTableMoveAllStatementSyntax for the ALL IN TABLESPACE forms

**first**: ALTER + {TABLE, INDEX, SEQUENCE, VIEW, MATERIALIZED, FOREIGN}

#### nonterminals [7]

**name**: alter_table_cmds

**line**: 2390

**role**: list

**summary**: One or more alter_table_cmd, separated by commas.

**proposedSyntax**: SeparatedSyntaxList<AlterTableCommandSyntax>

**first**: FIRST(alter_table_cmd)

#### nonterminals [8]

**name**: partition_cmd

**line**: 2395

**role**: clause

**summary**:

ATTACH PARTITION qn PartitionBoundSpec | DETACH PARTITION qn [CONCURRENTLY | FINALIZE]. Allowed only as the sole command of ALTER TABLE.

**proposedSyntax**: AttachPartitionCommandSyntax | DetachPartitionCommandSyntax (subclasses of AlterTableCommandSyntax)

**first**: ATTACH | DETACH

#### nonterminals [9]

**name**: index_partition_cmd

**line**: 2438

**role**: clause

**summary**: ALTER INDEX qn ATTACH PARTITION qualified_name. No bound, and no IF EXISTS variant exists.

**proposedSyntax**: AttachPartitionCommandSyntax (Bound absent)

**first**: ATTACH

#### nonterminals [10]

**name**: alter_table_cmd

**line**: 2455

**role**: clause

**summary**:

About 60 subcommands: ADD column/constraint, ALTER [COLUMN] actions, ALTER/VALIDATE/DROP CONSTRAINT, DROP column, SET/RESET, triggers, rules, RLS, owner, options.

**proposedSyntax**:

AlterTableCommandSyntax (closed base). Subclasses: AddColumn, AddConstraint, AlterColumn (+AlterColumnActionSyntax subclasses), DropColumn, AlterConstraint, ValidateConstraint, DropConstraint, SetWithoutOids/Cluster, ClusterOn, SetLogged, Enable/DisableTrigger, Rule, RowLevelSecurity, Inherit, OfType, NotOf, OwnerTo, SetAccessMethod, SetTablespace, Set/ResetRelOptions, ReplicaIdentity, GenericOptions (each ...CommandSyntax)

**first**: ADD_P ALTER DROP VALIDATE SET RESET CLUSTER ENABLE_P DISABLE_P INHERIT NO OF NOT OWNER REPLICA FORCE OPTIONS

#### nonterminals [11]

**name**: alter_column_default

**line**: 3081

**role**: clause

**summary**: SET DEFAULT a_expr, or DROP DEFAULT (NULL). Also reused by ALTER DOMAIN (11872).

**proposedSyntax**: SetDefaultActionSyntax | DropDefaultActionSyntax

**first**: SET (+DEFAULT) | DROP (+DEFAULT)

#### nonterminals [12]

**name**: opt_collate_clause

**line**: 3086

**role**: clause

**summary**: Optional COLLATE any_name after the new column type. Also used by ALTER TYPE ALTER ATTRIBUTE and TableFuncElement.

**proposedSyntax**: CollateClauseSyntax? (optional child)

**first**: COLLATE | empty

#### nonterminals [13]

**name**: alter_using

**line**: 3099

**role**: clause

**summary**: Optional USING a_expr conversion expression for ALTER COLUMN TYPE.

**proposedSyntax**: UsingExpressionClauseSyntax? (optional child)

**first**: USING | empty

#### nonterminals [14]

**name**: replica_identity

**line**: 3104

**role**: option

**summary**: NOTHING | FULL | DEFAULT | USING INDEX name.

**proposedSyntax**: inline in ReplicaIdentityCommandSyntax (a keyword token, or USING INDEX tokens + name token)

**first**: NOTHING | FULL | DEFAULT | USING

#### nonterminals [15]

**name**: reloptions

**line**: 3139

**role**: list

**summary**: Parenthesized, non-empty reloption_list.

**proposedSyntax**: RelOptionListSyntax ('(' SeparatedSyntaxList<RelOptionSyntax> ')')

**first**: '('

#### nonterminals [16]

**name**: opt_reloptions

**line**: 3143

**role**: clause

**summary**: Optional WITH reloptions. Used by CREATE INDEX, VIEW, TABLESPACE and the MATVIEW target.

**proposedSyntax**: WithRelOptionsClauseSyntax? (optional child)

**first**: WITH (plain WITH; never WITH_LA) | empty

#### nonterminals [17]

**name**: reloption_list

**line**: 3147

**role**: list

**summary**: Comma-separated reloption_elem.

**proposedSyntax**: SeparatedSyntaxList<RelOptionSyntax>

**first**: ColLabel

#### nonterminals [18]

**name**: reloption_elem

**line**: 3153

**role**: option

**summary**: ColLabel ['.' ColLabel] ['=' def_arg]. Like def_elem, plus a namespace qualifier.

**proposedSyntax**: RelOptionSyntax (Namespace?, Dot?, Name, Equals?, Value: DefinitionArgumentSyntax?)

**first**: ColLabel: IDENT or any keyword token; not the filter tokens NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA

#### nonterminals [19]

**name**: alter_identity_column_option_list

**line**: 3173

**role**: list

**summary**: Identity-column options of ALTER COLUMN, written one after another without separators.

**proposedSyntax**: SyntaxList<IdentityColumnOptionSyntax>

**first**: RESTART | SET

#### nonterminals [20]

**name**: alter_identity_column_option

**line**: 3180

**role**: option

**summary**: RESTART [[WITH] NumericOnly] | SET SeqOptElem (except AS/RESTART/OWNED BY) | SET GENERATED ALWAYS|BY DEFAULT.

**proposedSyntax**: IdentityColumnOptionSyntax: RestartIdentityOptionSyntax | SetSequenceOptionSyntax | SetGeneratedOptionSyntax

**first**: RESTART | SET

#### nonterminals [21]

**name**: set_statistics_value

**line**: 3206

**role**: option

**summary**: SignedIconst statistics target, or DEFAULT (NULL).

**proposedSyntax**: inline in SetStatisticsActionSyntax (SignedIntegerSyntax | DEFAULT token)

**first**: ICONST | '+' | '-' | DEFAULT

#### nonterminals [22]

**name**: set_access_method_name

**line**: 3211

**role**: name

**summary**: Access method ColId, or DEFAULT (NULL).

**proposedSyntax**: token

**first**: ColId | DEFAULT

#### nonterminals [23]

**name**: PartitionBoundSpec

**line**: 3216

**role**: clause

**summary**: FOR VALUES WITH (hash) | IN (list) | FROM (...) TO (...), or DEFAULT. The hash form is validated in the action.

**proposedSyntax**:

PartitionBoundSpecSyntax: HashPartitionBoundSyntax | ListPartitionBoundSyntax | RangePartitionBoundSyntax | DefaultPartitionBoundSyntax

**first**: FOR | DEFAULT


### decisionPoints (18)

#### decisionPoints [1]

**nonterminal**: ConstraintsSetStmt

**line**: 2076

**problem**:

SET CONSTRAINTS ... competes with VariableSetStmt 'SET var_name ...', whose var_name can start with the unreserved keyword CONSTRAINTS. Bison shifts CONSTRAINTS and decides on the next token; its default reduction turns CONSTRAINTS into var_name.

**procedure**:

At statement start with t0=SET and t1=CONSTRAINTS: if t2 is one of {TO, '=', '.', FROM}, parse VariableSetStmt with CONSTRAINTS as the first ColId of var_name. Otherwise parse ConstraintsSetStmt. This applies only directly after SET; after SET LOCAL or SET SESSION, CONSTRAINTS is always a var_name. A t2 that is invalid for both statements is reported at t2 on either path.

**lookahead**: LL(3) from statement start (2 tokens after SET)

##### examples (3)

- SET CONSTRAINTS ALL DEFERRED
- SET CONSTRAINTS TO DEFERRED  (GUC 'constraints')
- SET constraints.x = 1

#### decisionPoints [2]

**nonterminal**: constraints_set_list

**line**: 2086

**problem**:

ALL (reserved) competes with qualified_name_list. DEFERRED and IMMEDIATE are unreserved, so the first token after CONSTRAINTS or ',' is always a name, even if it spells the mode.

**procedure**:

After CONSTRAINTS: if t=ALL, consume it. Otherwise parse qualified_name (ColId plus optional indirection) and repeat while t=','. Then require DEFERRED or IMMEDIATE, and report the error at the current token if it is neither (for example ',' after ALL, or end of input).

**lookahead**: LL(1)

##### examples (3)

- SET CONSTRAINTS deferred IMMEDIATE
- SET CONSTRAINTS IMMEDIATE -> error at end of input
- SET CONSTRAINTS ALL, c DEFERRED -> error at ','

#### decisionPoints [3]

**nonterminal**: AlterTableStmt

**line**: 2165

**problem**: IF (unreserved) can be the target name. The ALL IN TABLESPACE form exists only for TABLE, INDEX and MATERIALIZED VIEW.

**procedure**:

After ALTER <kind>: if kind is TABLE, INDEX or MATERIALIZED VIEW and t=ALL, parse the move-all form: ALL IN TABLESPACE name [OWNED BY role_list] SET TABLESPACE name [NOWAIT] (AlterTableMoveAllStmt). Else, if t=IF_P and t+1=EXISTS, consume both. Then parse the target: relation_expr for TABLE and FOREIGN TABLE (ONLY qn | ONLY '(' qn ')' | qn ['*']), qualified_name for the other kinds. IF not followed by EXISTS is an ordinary ColId. ALL with any other kind is a syntax error at ALL (it is reserved).

**lookahead**: LL(2)

##### examples (3)

- ALTER TABLE if ADD c int
- ALTER TABLE IF EXISTS if DROP c
- ALTER VIEW ALL IN TABLESPACE a SET TABLESPACE b -> error at ALL

#### decisionPoints [4]

**nonterminal**: AlterTableStmt

**line**: 2165

**problem**:

Several statements share the prefix 'ALTER <kind> [IF EXISTS] target': RenameStmt (9723..9961), AlterObjectSchemaStmt (10308..10448), AlterObjectDependsStmt (10165, 10175) and AlterSeqStmt (5051). Bison defers the choice until after the target.

**procedure**:

After the target, dispatch on t. RENAME: RenameStmt (all kinds). SET with t+1=SCHEMA: AlterObjectSchemaStmt (every kind except INDEX). INDEX or MATVIEW without IF EXISTS, with t=DEPENDS or (t=NO and t+1=DEPENDS): AlterObjectDependsStmt. SEQUENCE with t in {AS, CACHE, CYCLE, INCREMENT, LOGGED, MAXVALUE, MINVALUE, OWNED, SEQUENCE, START, RESTART, UNLOGGED}, or t=NO and t+1 in {CYCLE, MAXVALUE, MINVALUE}: AlterSeqStmt (SeqOptList). TABLE (with or without IF EXISTS) and t in {ATTACH, DETACH}: partition_cmd. INDEX without IF EXISTS and t=ATTACH: index_partition_cmd. Anything else: alter_table_cmds. The failing token matches Bison, including after opt_no's default reduction and for NO followed by something other than INHERIT/FORCE.

**lookahead**: LL(2)

##### examples (3)

- ALTER INDEX i SET SCHEMA s -> error at SCHEMA
- ALTER SEQUENCE s NO CYCLE (AlterSeqStmt) vs ALTER SEQUENCE s NO INHERIT p (AlterTableStmt)
- ALTER INDEX IF EXISTS i ATTACH PARTITION p -> error at ATTACH

#### decisionPoints [5]

**nonterminal**: alter_table_cmds

**line**: 2390

**problem**: partition_cmd is not a list element, and nothing may follow it. The list is comma-separated.

**procedure**:

Parse partition_cmd only in the position chosen by the dispatch above, then end the statement; a following ',' is the error token. Inside alter_table_cmds, loop on ','. After a ',', ATTACH or DETACH is an error at that token, because neither starts an alter_table_cmd.

**lookahead**: LL(1)

##### examples (2)

- ALTER TABLE t ADD x int, ATTACH PARTITION c DEFAULT -> error at ATTACH
- ALTER TABLE t ATTACH PARTITION c DEFAULT, ADD x int -> error at ','

#### decisionPoints [6]

**nonterminal**: partition_cmd

**line**: 2411

**problem**: DETACH takes an optional CONCURRENTLY or FINALIZE (empty alternative). The partition name is a ColId.

**procedure**:

After DETACH PARTITION qualified_name: if t=CONCURRENTLY, consume it (opt_concurrently). If t=FINALIZE, consume it (finalize form). Otherwise take neither. CONCURRENTLY is a type_func_name keyword, so it can never be the partition name; FINALIZE is unreserved, so it can.

**lookahead**: LL(1)

##### examples (3)

- ALTER TABLE t DETACH PARTITION c CONCURRENTLY
- ALTER TABLE t DETACH PARTITION finalize FINALIZE
- ... DETACH PARTITION c CONCURRENTLY FINALIZE -> error at FINALIZE

#### decisionPoints [7]

**nonterminal**: alter_table_cmd

**line**: 2457

**problem**:

ADD forms: IF and EXCLUDE are unreserved, so each can be a column name, or start IF NOT EXISTS / an exclusion constraint.

**procedure**:

After ADD: if t=COLUMN, consume it and set hasColumn. If t=IF_P and t+1=NOT, consume IF NOT, expect EXISTS, then parse columnDef. Else, without COLUMN and with t in {CONSTRAINT, CHECK, NOT, UNIQUE, PRIMARY, FOREIGN}: TableConstraint. Else, without COLUMN, t=EXCLUDE and t+1 in {'(', USING}: TableConstraint. Otherwise columnDef, where t must be a ColId (error at t). Typename never starts with NOT, '(' or USING, so these tests are exact.

**lookahead**: LL(2)

##### examples (3)

- ALTER TABLE t ADD if int
- ALTER TABLE t ADD exclude int  vs  ALTER TABLE t ADD EXCLUDE (c WITH =)
- ALTER TABLE t ADD IF NOT x -> error at x

#### decisionPoints [8]

**nonterminal**: alter_table_cmd

**line**: 2497

**problem**:

ALTER [COLUMN]: COLUMN is optional, the target can be a ColId, an Iconst or the CONSTRAINT keyword, and about 20 actions share the SET and DROP prefixes.

**procedure**:

After ALTER: t=CONSTRAINT goes to ALTER CONSTRAINT. Otherwise take an optional COLUMN. If t=ICONST: Iconst SET STATISTICS set_statistics_value, then run the 1..32767 check at once, before peeking further. Otherwise require a ColId (error at t). Then dispatch on t. SET dispatches on t+1: DEFAULT a_expr | NOT NULL | EXPRESSION AS '(' a_expr ')' | STATISTICS set_statistics_value | '(' reloptions | STORAGE (ColId|DEFAULT) | COMPRESSION (ColId|DEFAULT) | DATA TYPE ...; GENERATED or a SeqOptElem starter begins the identity option list; anything else is an error at t+1. DROP: DEFAULT | NOT NULL | EXPRESSION [IF EXISTS] | IDENTITY [IF EXISTS]. RESET reloptions. ADD GENERATED generated_when AS IDENTITY ['(' SeqOptList ')']. RESTART begins the identity option list. TYPE Typename [COLLATE any_name] [USING a_expr]. OPTIONS alter_generic_options. Any other t is an error at t.

**lookahead**: LL(2) after the ColId

##### examples (3)

- ALTER TABLE t ALTER c SET DATA TYPE int
- ALTER TABLE t ALTER 1 SET NOT NULL -> error at NOT
- ALTER TABLE t ALTER c ADD GENERATED ALWAYS AS (a+1) -> error at '('

#### decisionPoints [9]

**nonterminal**: alter_table_cmd

**line**: 2727

**problem**:

ALTER CONSTRAINT name INHERIT competes with ConstraintAttributeSpec, which may be empty and is followed directly by the end of the command.

**procedure**:

After ALTER CONSTRAINT name: if t=INHERIT, consume it and finish. Otherwise loop while t is in {NOT, DEFERRABLE, INITIALLY, NO, ENFORCED}: NOT takes DEFERRABLE|VALID|ENFORCED, INITIALLY takes IMMEDIATE|DEFERRED, NO takes INHERIT, and any other second token is an error there. Run the ConstraintAttributeSpec conflict checks after each element. On any other t, valid or not, stop, run the NOT VALID check and return; only then report a syntax error at t. An empty attribute list is legal.

**lookahead**: LL(1)

##### examples (3)

- ALTER TABLE t ALTER CONSTRAINT c
- ALTER TABLE t ALTER CONSTRAINT c INHERIT
- ALTER TABLE t ALTER CONSTRAINT c NOT VALID x -> NOT VALID error at NOT, not a syntax error

#### decisionPoints [10]

**nonterminal**: alter_table_cmd

**line**: 2667

**problem**:

DROP [COLUMN] IF EXISTS vs a column or constraint named 'if'. CASCADE and RESTRICT are unreserved and so can also be names.

**procedure**:

After DROP: if t=CONSTRAINT, consume it; if then t=IF_P and t+1=EXISTS, consume both; parse name and an optional CASCADE|RESTRICT. Otherwise take an optional COLUMN; if t=IF_P and t+1=EXISTS, consume both; parse ColId and an optional CASCADE|RESTRICT. IF not followed by EXISTS is the name itself. CASCADE or RESTRICT directly after DROP [COLUMN] is the name.

**lookahead**: LL(2)

##### examples (3)

- ALTER TABLE t DROP if
- ALTER TABLE t DROP COLUMN IF EXISTS -> error at end of input
- ALTER TABLE t DROP CONSTRAINT restrict RESTRICT

#### decisionPoints [11]

**nonterminal**: alter_table_cmd

**line**: 2803

**problem**: SET at command level is shared by 7 alternatives, plus the separate SET SCHEMA statement.

**procedure**:

For a command-level SET, dispatch on t+1: WITHOUT then OIDS|CLUSTER; LOGGED; UNLOGGED; ACCESS METHOD (ColId|DEFAULT); TABLESPACE name; '(' reloptions. Anything else is an error at t+1. SET SCHEMA is a separate statement, valid only in the first position (see the sibling dispatch). The filter turns WITHOUT before TIME into WITHOUT_LA, which gives an error at WITHOUT.

**lookahead**: LL(2)

##### examples (3)

- ALTER TABLE t SET WITHOUT OIDS
- ALTER TABLE t SET ACCESS METHOD DEFAULT
- ALTER TABLE t SET WITHOUT TIME ZONE -> error at WITHOUT

#### decisionPoints [12]

**nonterminal**: alter_table_cmd

**line**: 2845

**problem**: ENABLE, DISABLE, NO, FORCE and REPLICA prefixes are shared by several alternatives.

**procedure**:

ENABLE: TRIGGER (ALL|USER|name) | ALWAYS (TRIGGER|RULE) name | REPLICA (TRIGGER|RULE) name | RULE name | ROW LEVEL SECURITY. DISABLE: TRIGGER (ALL|USER|name) | RULE name | ROW LEVEL SECURITY (no ALWAYS/REPLICA forms). NO: INHERIT qualified_name | FORCE ROW LEVEL SECURITY. FORCE ROW LEVEL SECURITY. REPLICA IDENTITY replica_identity. ALL and USER are reserved, so they are never trigger names. Report the error at the first token that does not match.

**lookahead**: LL(2) (LL(3) for ENABLE ALWAYS/REPLICA)

##### examples (3)

- ALTER TABLE t ENABLE TRIGGER USER
- ALTER TABLE t DISABLE ALWAYS TRIGGER x -> error at ALWAYS
- ALTER TABLE t NO FORCE ROW LEVEL SECURITY

#### decisionPoints [13]

**nonterminal**: alter_identity_column_option_list

**line**: 3173

**problem**: The list has no separators, and its first element's SET shares the prefix with the other ALTER COLUMN SET actions.

**procedure**:

The ALTER [COLUMN] dispatch chooses the first element. Each element is one of: RESTART with an optional value; SET GENERATED (ALWAYS | BY DEFAULT); SET SeqOptElem. For SET SeqOptElem, run the as/restart/owned_by check as soon as the SeqOptElem is complete. Continue while t is SET or RESTART. After a SET inside the list, only GENERATED or a SeqOptElem starter is valid; anything else is an error at that token.

**lookahead**: LL(1) per element

##### examples (3)

- ALTER TABLE t ALTER c SET INCREMENT 2 SET START 1 RESTART
- ALTER TABLE t ALTER c RESTART SET NOT NULL -> error at NOT
- ALTER TABLE t ALTER c SET AS int -> 'sequence option "as" not supported here' at AS

#### decisionPoints [14]

**nonterminal**: alter_identity_column_option

**line**: 3180

**problem**: RESTART has an optional value, introduced by an optional WITH (opt_with is empty, WITH or WITH_LA).

**procedure**:

After RESTART (as an identity option or as SeqOptElem): if t is WITH or WITH_LA, consume it and require NumericOnly. If t is ICONST, FCONST, '+' or '-', parse NumericOnly. Otherwise it is a bare RESTART. NumericOnly = FCONST | '+' FCONST | '-' FCONST | SignedIconst. SeqOptElem START has no bare form.

**lookahead**: LL(1)

##### examples (3)

- ALTER TABLE t ALTER c RESTART 5
- ALTER TABLE t ALTER c RESTART, DROP d
- ALTER TABLE t ALTER c RESTART WITH TIME -> WITH_LA accepted, error at TIME

#### decisionPoints [15]

**nonterminal**: opt_collate_clause

**line**: 3086

**problem**: Two optional trailing clauses follow Typename in ALTER COLUMN TYPE: opt_collate_clause, then alter_using (3099).

**procedure**:

After Typename: if t=COLLATE, parse any_name. Then, if t=USING, parse a_expr, which stops at ',', ';' or end of input. A COLLATE after the USING expression belongs to a_expr (a_expr COLLATE any_name). A second COLLATE before USING is an error at that token.

**lookahead**: LL(1)

##### examples (3)

- ALTER TABLE t ALTER c TYPE text COLLATE "C" USING c COLLATE "POSIX"
- ALTER TABLE t ALTER c TYPE int USING c::int
- ALTER TABLE t ALTER c TYPE int COLLATE "C" COLLATE "POSIX" -> error at 2nd COLLATE

#### decisionPoints [16]

**nonterminal**: reloption_elem

**line**: 3153

**problem**:

An optional '.'-qualified name and an optional '=' value give four alternatives with a shared prefix. ColLabel is any keyword.

**procedure**:

Parse a ColLabel. If t='.', parse another ColLabel. If t='=', parse def_arg. ',' or ')' ends the element. ColLabel accepts IDENT and every keyword token, but none of the filter tokens NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, FORMAT_LA.

**lookahead**: LL(1)

##### examples (3)

- ALTER TABLE t SET (fillfactor = 70, toast.autovacuum_enabled = off)
- ALTER TABLE t SET (with = 1)
- ALTER TABLE t SET (with ordinality) -> error at 'with' (WITH_LA)

#### decisionPoints [17]

**nonterminal**: PartitionBoundSpec

**line**: 3216

**problem**: Three FOR VALUES forms share a two-token prefix, plus DEFAULT. The hash checks must fire immediately.

**procedure**:

t=DEFAULT gives the default bound. t=FOR: require VALUES, then one of: WITH '(' NonReservedWord ICONST {',' NonReservedWord ICONST} ')', running the hash checks right after ')' and before reading the next token; IN '(' expr_list ')'; FROM '(' expr_list ')' TO '(' expr_list ')'. WITH before '(' stays plain WITH.

**lookahead**: LL(1) after FOR VALUES

##### examples (3)

- ... FOR VALUES WITH (modulus 4, remainder 0)
- ... FOR VALUES FROM (MINVALUE) TO (MAXVALUE)
- ... FOR VALUES WITH (modulus -4, remainder 0) -> error at '-'

#### decisionPoints [18]

**nonterminal**: CheckPointStmt, DiscardStmt, set_statistics_value, set_access_method_name, replica_identity, opt_reloptions

**line**: 2100

**problem**: Optional or empty alternatives and leaf keyword choices, all decidable from one token.

**procedure**:

CHECKPOINT: '(' starts utility_option_list ')', otherwise no options. DISCARD: ALL|TEMP|TEMPORARY|PLANS|SEQUENCES. set_statistics_value: ICONST | '+' ICONST | '-' ICONST | DEFAULT (FCONST is an error at that token). set_access_method_name: DEFAULT vs ColId. replica_identity: NOTHING|FULL|DEFAULT|USING INDEX name. opt_reloptions: WITH, which is never WITH_LA before '('.

**lookahead**: LL(1)

##### examples (3)

- CHECKPOINT (MODE FAST)
- ALTER TABLE t ALTER c SET STATISTICS -1
- ALTER TABLE t REPLICA IDENTITY USING INDEX i


### precedenceUses (0)


### actionChecks (10)

#### actionChecks [1]

**line**: 2569

**nonterminal**: alter_table_cmd

**message**: column number must be in range from 1 to 32767

**sqlstate**: 22023

**position**: @3: start of the Iconst (ICONST) token

**condition**:

ALTER [COLUMN] <ICONST> SET STATISTICS v, with ICONST = 0 or > 32767. ICONST covers 0..2147483647; larger literals lex as FCONST and give a syntax error instead. Raised by consistent-state reductions right after set_statistics_value, before the next token is read.

#### actionChecks [2]

**line**: 2744

**nonterminal**: alter_table_cmd

**message**: constraints cannot be altered to be NOT VALID

**sqlstate**: 0A000

**position**: @4: first token of the first ConstraintAttributeElem (YYLLOC_DEFAULT skips the empty base, -1)

**condition**:

ALTER CONSTRAINT name whose attributes include NOT VALID. Raised when the attribute list ends, on any following token and before a syntax error there. The per-element ConstraintAttributeSpec conflict checks run earlier.

#### actionChecks [3]

**line**: 2748

**nonterminal**: alter_table_cmd

**message**: FOREIGN KEY constraints cannot be marked NOT VALID (processCASbits)

**sqlstate**: 0A000

**position**: @4

**condition**:

Unreachable. The only failing branch (CAS_NOT_VALID with not_valid=NULL) is pre-empted by line 2744, and all other output pointers are non-NULL.

#### actionChecks [4]

**line**: 3194

**nonterminal**: alter_identity_column_option

**message**: sequence option "%s" not supported here  (%s = as | restart | owned_by)

**sqlstate**: 42601

**position**: @2: first token of SeqOptElem (AS / RESTART / OWNED)

**condition**:

SET AS SimpleTypename, SET RESTART [[WITH] n] or SET OWNED BY any_name in the ALTER COLUMN identity option list. Raised as soon as SeqOptElem is reduced; 'SET RESTART x' default-reduces and reports this error, not a syntax error at x.

#### actionChecks [5]

**line**: 3233

**nonterminal**: PartitionBoundSpec

**message**: modulus for hash partition provided more than once

**sqlstate**: 42710

**position**: opt->location: start of the repeated element's NonReservedWord

**condition**:

A second element whose name is 'modulus' (case-folded). Elements are checked in list order, interleaved with the remainder and unknown-name checks.

#### actionChecks [6]

**line**: 3242

**nonterminal**: PartitionBoundSpec

**message**: remainder for hash partition provided more than once

**sqlstate**: 42710

**position**: opt->location: start of the repeated element's NonReservedWord

**condition**: A second element whose name is 'remainder', reached in list order.

#### actionChecks [7]

**line**: 3249

**nonterminal**: PartitionBoundSpec

**message**:

unrecognized hash partition bound specification "%s"  (%s = element name: downcased IDENT, quoted text as-is, or keyword text)

**sqlstate**: 42601

**position**: opt->location: start of that element's name

**condition**:

An element name other than modulus or remainder, e.g. foo, "MODULUS" or cycle. It is reported before any later duplicate.

#### actionChecks [8]

**line**: 3257

**nonterminal**: PartitionBoundSpec

**message**: modulus for hash partition must be specified

**sqlstate**: 42601

**position**: @3: the WITH token

**condition**:

No modulus element. Checked after the loop and before the remainder check. Raised right after ')' without reading the next token.

#### actionChecks [9]

**line**: 3262

**nonterminal**: PartitionBoundSpec

**message**: remainder for hash partition must be specified

**sqlstate**: 42601

**position**: @3: the WITH token

**condition**: A modulus is present but there is no remainder element. Raised before any following token is read.

#### actionChecks [10]

**line**: 3237

**nonterminal**: PartitionBoundSpec

**message**: %s requires an integer value (defGetInt32, also called at 3246)

**sqlstate**: 42601

**position**: none (no errposition)

**condition**: Unreachable: hash_partbound_elem always stores makeInteger(Iconst).


### notices (0)


### crossRefs (33)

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

### tests (30)

#### tests [1]

**sql**: SET CONSTRAINTS ALL DEFERRED

**expect**: accept

**reason**: Baseline ConstraintsSetStmt (ALL + DEFERRED).

#### tests [2]

**sql**: SET CONSTRAINTS deferred IMMEDIATE

**expect**: accept

**reason**: Unreserved DEFERRED is a constraint name (ColId) in list position; IMMEDIATE is the mode.

#### tests [3]

**sql**: SET CONSTRAINTS DEFERRED

**expect**: reject

**reason**: DEFERRED is consumed as the constraint name and the mode is missing: 'syntax error at end of input' (42601).

#### tests [4]

**sql**: SET CONSTRAINTS TO DEFERRED

**expect**: accept

**reason**:

CONSTRAINTS followed by TO is a GUC name: VariableSetStmt constraints='deferred'. Parsing succeeds; only execution would fail.

#### tests [5]

**sql**: ALTER TABLE if ADD COLUMN if int, ADD exclude text

**expect**: accept

**reason**: IF not followed by EXISTS is a relation or column name. EXCLUDE not followed by '(' or USING is a column name.

#### tests [6]

**sql**: ALTER TABLE IF EXISTS t ADD IF NOT EXISTS c int, ADD EXCLUDE USING gist (c WITH &&)

**expect**: accept

**reason**:

IF EXISTS and IF NOT EXISTS forms; EXCLUDE followed by USING starts an exclusion TableConstraint. WITH before an operator stays WITH.

#### tests [7]

**sql**: ALTER INDEX IF EXISTS i ATTACH PARTITION p

**expect**: reject

**reason**: index_partition_cmd has no IF EXISTS variant: syntax error at or near "ATTACH", position 25.

#### tests [8]

**sql**: ALTER INDEX i SET SCHEMA s

**expect**: reject

**reason**:

AlterObjectSchemaStmt has no INDEX form and alter_table_cmd SET cannot take SCHEMA: syntax error at or near "SCHEMA", position 19.

#### tests [9]

**sql**: ALTER SEQUENCE s OWNER TO CURRENT_USER, NO FORCE ROW LEVEL SECURITY

**expect**: accept

**reason**:

Sequence form of AlterTableStmt (alter_table_cmds, not SeqOptList). NO FORCE is an alter_table_cmd, not SeqOptElem NO CYCLE.

#### tests [10]

**sql**: ALTER TABLE t ALTER COLUMN 0 SET STATISTICS 100

**expect**: reject

**reason**: Action check: 'column number must be in range from 1 to 32767', SQLSTATE 22023, position 28 (the '0').

#### tests [11]

**sql**: ALTER INDEX i ALTER 32768 SET STATISTICS 5 x

**expect**: reject

**reason**:

Range error (22023) at position 21 ('32768'). Consistent-state reductions raise it before the trailing 'x' is read, so this is not a syntax error at x.

#### tests [12]

**sql**: ALTER TABLE t ALTER CONSTRAINT c DEFERRABLE NOT VALID

**expect**: reject

**reason**:

'constraints cannot be altered to be NOT VALID', 0A000, position 34. The position is the first attribute (DEFERRABLE), not NOT.

#### tests [13]

**sql**: ALTER TABLE t ALTER CONSTRAINT c NOT VALID garbage

**expect**: reject

**reason**:

'garbage' ends the attribute list; the default reduction runs the NOT VALID check first. Result: 0A000 at position 34 ('NOT'), not a syntax error at garbage.

#### tests [14]

**sql**: ALTER TABLE t ALTER CONSTRAINT c

**expect**: accept

**reason**: ConstraintAttributeSpec may be empty.

#### tests [15]

**sql**: ALTER TABLE t ALTER CONSTRAINT c DEFERRABLE NOT DEFERRABLE NOT VALID

**expect**: reject

**reason**:

The per-element ConstraintAttributeSpec check fires first: 'conflicting constraint properties', 42601, position 45 (the first NOT).

#### tests [16]

**sql**: ALTER TABLE t ALTER COLUMN c SET RESTART garbage

**expect**: reject

**reason**:

SeqOptElem RESTART default-reduces on 'garbage': 'sequence option "restart" not supported here', 42601, position 34 (RESTART).

#### tests [17]

**sql**: ALTER TABLE t ALTER COLUMN c SET INCREMENT BY 2 RESTART WITH 10 SET LOGGED SET GENERATED BY DEFAULT

**expect**: accept

**reason**: Identity option list without separators. SET LOGGED is SeqOptElem 'logged', which is not rejected.

#### tests [18]

**sql**: ALTER TABLE t ALTER COLUMN c RESTART SET NOT NULL

**expect**: reject

**reason**: Inside the identity list, SET must be followed by GENERATED or a SeqOptElem: syntax error at or near "NOT", position 42.

#### tests [19]

**sql**: ALTER TABLE t ALTER COLUMN c ADD GENERATED ALWAYS AS (a + 1) STORED

**expect**: reject

**reason**: ALTER COLUMN ADD GENERATED only supports AS IDENTITY: syntax error at or near "(", position 54.

#### tests [20]

**sql**: ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (MODULUS 4, foo 1, modulus 3)

**expect**: reject

**reason**:

'unrecognized hash partition bound specification "foo"', 42601, position 62. Raised before the duplicate modulus is reached.

#### tests [21]

**sql**: ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (modulus 4, modulus 2)

**expect**: reject

**reason**: 'modulus for hash partition provided more than once', 42710, position 62 (the second modulus).

#### tests [22]

**sql**: ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (modulus 2) x

**expect**: reject

**reason**: 'remainder for hash partition must be specified', 42601, position 45 (WITH). Raised after ')' and before 'x' is read.

#### tests [23]

**sql**: ALTER TABLE p ATTACH PARTITION c FOR VALUES WITH (remainder 1)

**expect**: reject

**reason**: 'modulus for hash partition must be specified', 42601, position 45 (WITH).

#### tests [24]

**sql**: ALTER TABLE t ADD COLUMN x int, ATTACH PARTITION c DEFAULT

**expect**: reject

**reason**: partition_cmd cannot be a list element: syntax error at or near "ATTACH", position 33.

#### tests [25]

**sql**: ALTER TABLE t DETACH PARTITION c CONCURRENTLY FINALIZE

**expect**: reject

**reason**: CONCURRENTLY and FINALIZE are alternatives: syntax error at or near "FINALIZE", position 47.

#### tests [26]

**sql**: ALTER TABLE t SET WITHOUT TIME ZONE

**expect**: reject

**reason**: The filter turns WITHOUT into WITHOUT_LA before TIME: syntax error at or near "WITHOUT", position 19.

#### tests [27]

**sql**: ALTER TABLE t RESET (fillfactor = 10, toast.autovacuum_enabled)

**expect**: accept

**reason**: RESET uses reloptions, which allow values and namespace.name. Values are rejected only at execution.

#### tests [28]

**sql**: ALTER TABLE t ALTER c SET DEFAULT 1 NOT NULL

**expect**: reject

**reason**: a_expr ends before NOT, and a new action needs ',': syntax error at or near "NOT", position 37.

#### tests [29]

**sql**: ALTER TABLE t DROP IF EXISTS

**expect**: reject

**reason**: IF followed by EXISTS commits to the IF EXISTS form, and the column name is missing: syntax error at end of input.

#### tests [30]

**sql**: ALTER TABLE t OWNER TO none

**expect**: reject

**reason**: RoleSpec action (another chunk): 'role name "none" is reserved', 42939, position 24.


### notes (16)

- Lines 2075-3310 contain no %prec, and none of their states has a conflict resolved by token precedence. Every decision is LL(1..3) on token kind and keyword category; no speculation or paren scanning is needed. Embedded a_expr, b_expr and Typename use the global precedence climber.
- Action-check timing: with Bison's default reductions, a completed construct's action runs before any syntax error on the next token. Iconst SET STATISTICS, the hash bound after ')', and SET SeqOptElem forms ending in a fixed token reduce in consistent states. No lookahead is read there, so a lexer error in the next token (e.g. an unterminated literal) is never reported. The RD parser must run checks when the construct completes and either lex lazily or defer lexer errors; it should peek only where Bison reads a lookahead.
- Statement routing: the prefix ALTER TABLE|INDEX|SEQUENCE|VIEW|MATERIALIZED VIEW|FOREIGN TABLE is shared by AlterTableStmt, AlterTableMoveAllStmt (a separate node type), RenameStmt, AlterObjectSchemaStmt, AlterObjectDependsStmt (INDEX/MATVIEW only, no IF EXISTS) and AlterSeqStmt (SEQUENCE). Parse kind, IF EXISTS and target once: relation_expr (ONLY, '*') for TABLE and FOREIGN TABLE, qualified_name otherwise.
- Asymmetries: there is no ALTER INDEX IF EXISTS ... ATTACH PARTITION and no ALTER INDEX ... SET SCHEMA. partition_cmd exists only for ALTER TABLE and never in a list. ALL IN TABLESPACE exists only for TABLE, INDEX and MATERIALIZED VIEW. DISABLE has no ALWAYS/REPLICA forms. The column-number form allows only SET STATISTICS. ALTER COLUMN ADD GENERATED allows only AS IDENTITY. REL_19 partition_cmd has no MERGE/SPLIT PARTITION.
- Accepted by raw_parser although odd or rejected later: any subcommand for any object kind (e.g. ALTER SEQUENCE s ADD COLUMN c int); ALTER CONSTRAINT c with no attributes; SET LOGGED/UNLOGGED/START/MAXVALUE/NO CYCLE/SEQUENCE NAME as identity options; RESET (x = 1); SET DEFAULT DEFAULT, USING DEFAULT and FOR VALUES IN (DEFAULT), since a_expr includes DEFAULT; OWNER TO public; SET CONSTRAINTS TO x (a GUC named constraints); columns named if, exclude or cascade.
- ALTER CONSTRAINT: the per-element conflict errors of ConstraintAttributeSpec (another chunk; @2 = that element) fire before the NOT VALID check. @4 is the first attribute token, not the NOT VALID token. processCASbits(..., "FOREIGN KEY", ...) cannot fail here.
- Hash bound: element names come from NonReservedWord, so reserved keywords are syntax errors and quoted names keep their case ("MODULUS" is unrecognized). Values must be unsigned ICONST: '-1' fails at '-', and values beyond int32 lex as FCONST and fail at the literal. Duplicate and unknown names are checked in list order; then modulus-missing is checked before remainder-missing, both reported at the WITH token.
- Lookahead filter: WITH before '(' stays WITH (hash bound, opt_reloptions). RESTART/START WITH TIME|ORDINALITY gives WITH_LA, which opt_with accepts; the error then falls on the next token. SET WITHOUT TIME gives WITHOUT_LA and an error at WITHOUT. NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR becomes NOT_LA, which is never valid in this chunk's NOT positions. ColLabel slots reject all *_LA tokens (SET (with ordinality) fails at 'with'). Error text always uses the original token text.
- Locations (YYLLOC_DEFAULT, gram.y 72-83): @n is the first token of RHS symbol n. Empty nonterminals get -1 and are skipped when computing a parent's location. The reported cursor is the character offset + 1.
- Name categories: column, constraint, trigger, rule, index, tablespace and partition names are ColId (IDENT, unreserved, col_name), so type_func_name keywords (LEFT, FULL, CONCURRENTLY, ...) are rejected unquoted. OWNER TO uses RoleSpec (NonReservedWord, CURRENT_ROLE, CURRENT_USER or SESSION_USER); 'none' raises 42939. reloption names are ColLabel (any keyword).
- SET DEFAULT takes a_expr, not b_expr, and each ALTER COLUMN action is a separate command, so 'SET DEFAULT 1 NOT NULL' is a syntax error at NOT. Actions must be separated by commas.
- CST: the identity option list has no separators (SyntaxList); alter_table_cmds is a SeparatedSyntaxList. Keep the optional tokens: COLUMN, SET DATA, WITH in RESTART/START WITH, BY in INCREMENT BY, and TEMP vs TEMPORARY.
- Reused elsewhere: alter_column_default (ALTER DOMAIN 11872); opt_collate_clause (ALTER TYPE ALTER ATTRIBUTE 3388, TableFuncElement 14381); set_statistics_value (ALTER STATISTICS 4856); PartitionBoundSpec (CREATE [FOREIGN] TABLE ... PARTITION OF 3775/3796/5795/5817); reloptions and opt_reloptions (OptWith 4748, create_mv_target 4979, CREATE TABLESPACE 5253, IndexStmt 8331/8363, index_elem_options 8424, ALTER TABLESPACE 9493/9503, ViewStmt 11526+).
- Cross-chunk checks reachable from these statements: qualified_name (check_qualified_name gives 'syntax error at or near <lookahead>' for subscripts or .*; too many dotted names gives 42601 at the name start); columnDef SplitColQualList ('multiple COLLATE clauses not allowed'); TableConstraint processCASbits; RoleSpec 'none'.
- No WARNING- or NOTICE-level ereports exist in 2075-3310. The scanner's identifier-truncation NOTICE is lexer-level and not specific to this chunk.
- Expected outcomes come from reading REL_19_STABLE (commit 4a80214270a7) and were not executed (read-only task, no PG19 build used). Positions are 1-based character offsets.
