# gram19-rd-spec / verify 2: ConstraintsSetStmt…

> Verbatim rendering of agent `a8d99236323baa662` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`17-verify-2-constraintssetstmt.json`](17-verify-2-constraintssetstmt.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (0)


### missingDecisionPoints (2)

#### missingDecisionPoints [1]

**nonterminal**: AlterTableStmt

**line**: 2368

**problem**:

Routing on 'ALTER FOREIGN' is not specified. The spec's FIRST set lists bare FOREIGN, but ALTER FOREIGN DATA WRAPPER (AlterFdwStmt 5567/5576, RenameStmt 9581, AlterOwnerStmt 10704) shares the ALTER FOREIGN prefix with ALTER FOREIGN TABLE (2368/2378, RenameStmt 9833-9961, AlterObjectSchemaStmt 10438/10448).

**procedure**:

At statement start with t0=ALTER, t1=FOREIGN: if t2=TABLE, enter this chunk's routing (IF EXISTS, then relation_expr, then the sibling dispatch). If t2=DATA_P, route to the FDW statements (DATA WRAPPER name ...). Otherwise report a syntax error at t2 (e.g. 'ALTER FOREIGN x' fails at x, position 15).

#### missingDecisionPoints [2]

**nonterminal**: AlterTableStmt

**line**: 9723

**problem**:

The sibling dispatch says 'RENAME: RenameStmt (all kinds)', but the spec parses kind, IF EXISTS and target once, so the RENAME tail must depend on the kind. RENAME TO name exists for all six kinds, with and without IF EXISTS. RENAME [COLUMN] name TO name exists only for TABLE, VIEW, MATERIALIZED VIEW and FOREIGN TABLE (9855-9961). RENAME CONSTRAINT name TO name exists only for TABLE (9927/9938).

**procedure**:

After the target and RENAME: t=TO gives RENAME TO name for every kind. t=CONSTRAINT continues with name TO name only for kind TABLE; for every other kind it is a syntax error at CONSTRAINT. Otherwise (t=COLUMN or a ColId), opt_column name TO name is allowed only for TABLE, VIEW, MATERIALIZED VIEW and FOREIGN TABLE; for INDEX and SEQUENCE it is a syntax error at t. Verified: ALTER INDEX i RENAME COLUMN a TO b fails at COLUMN (22); ALTER SEQUENCE s RENAME a TO b fails at a (25); ALTER FOREIGN TABLE f RENAME CONSTRAINT a TO b fails at CONSTRAINT (30); ALTER VIEW v RENAME CONSTRAINT a TO b fails at CONSTRAINT (21).


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: ALTER TABLE t ALTER CONSTRAINT c NOT VALID NOT x

**expect**: reject

**reason**:

The second NOT is shifted as a further ConstraintAttributeElem, so the ALTER CONSTRAINT rule never reduces and its NOT VALID check never runs: syntax error at or near "x", position 48 (not 0A000).

#### extraTests [2]

**sql**: ALTER TABLE t ALTER c SET AS int[]

**expect**: reject

**reason**:

SeqOptElem AS takes SimpleTypename (no array bounds). Numeric, SimpleTypename and SeqOptElem reduce in consistent states, so 'sequence option "as" not supported here' (42601) at position 27 is raised before '[' is read.

#### extraTests [3]

**sql**: ALTER TABLE t ALTER c ADD GENERATED ALWAYS AS IDENTITY (AS int RESTART OWNED BY x.y)

**expect**: accept

**reason**:

OptParenthesizedSeqOptList has no as/restart/owned_by restriction. The 3194 check applies only to SET SeqOptElem in the identity option list, so an implementation must not share it.

#### extraTests [4]

**sql**: ALTER INDEX i RENAME COLUMN a TO b

**expect**: reject

**reason**:

INDEX has only RENAME TO; RENAME [COLUMN] exists for TABLE, VIEW, MATVIEW and FOREIGN TABLE: syntax error at or near "COLUMN", position 22.

#### extraTests [5]

**sql**: ALTER FOREIGN TABLE f RENAME CONSTRAINT a TO b

**expect**: reject

**reason**:

RENAME CONSTRAINT exists only for ALTER TABLE. FOREIGN TABLE's RENAME opt_column name needs a ColId, and CONSTRAINT is reserved: syntax error at or near "CONSTRAINT", position 30.

#### extraTests [6]

**sql**: SET CONSTRAINTS a[1] DEFERRED

**expect**: reject

**reason**:

qualified_name ColId indirection reduces only after DEFERRED is read; check_qualified_name then calls parser_yyerror: 'syntax error at or near "DEFERRED"', position 22.

#### extraTests [7]

**sql**: SET CONSTRAINTS a.b.c.d DEFERRED

**expect**: reject

**reason**:

makeRangeVarFromQualifiedName: 'improper qualified name (too many dotted names): a.b.c.d', 42601, position 17 (@1 of qualified_name).

#### extraTests [8]

**sql**: ALTER TABLE t ALTER CONSTRAINT c INITIALLY DEFERRED NOT DEFERRABLE

**expect**: reject

**reason**:

The ConstraintAttributeSpec special-case message is checked before the generic conflict: 'constraint declared INITIALLY DEFERRED must be DEFERRABLE', 42601, position 53 (@2 = NOT).

#### extraTests [9]

**sql**: ALTER INDEX IF EXISTS i NO DEPENDS ON EXTENSION e

**expect**: reject

**reason**:

AlterObjectDependsStmt has no IF EXISTS form. After IF EXISTS, NO can only start NO INHERIT or NO FORCE: syntax error at or near "DEPENDS", position 28.

#### extraTests [10]

**sql**: ALTER TABLE t OWNER TO U&"none" 'abc

**expect**: reject

**reason**:

Lexer-timing case. base_yylex lexes the token after UIDENT to look for UESCAPE, so the unterminated literal fails first: 'unterminated quoted string at or near "'abc"', 42601, position 33. With plain none (ALTER TABLE t OWNER TO none 'abc), RoleSpec reduces in consistent states and gives 42939 at 24.


### otherCorrections (6)

- Note 1 says the chunk embeds 'a_expr, b_expr and Typename', but no b_expr occurs in 2075-3310. What it actually embeds: a_expr (2525 SET EXPRESSION AS, 3082 SET DEFAULT, 3100 USING), expr_list (3273, 3286), Typename (2692), SimpleTypename via SeqOptElem AS, and RoleSpec/role_list (2218, 2272, 2356, 2986).
- The asymmetries note leaves out that ALTER [COLUMN] c ADD GENERATED ... AS IDENTITY '(' SeqOptList ')' (2620, OptParenthesizedSeqOptList) accepts AS, RESTART and OWNED BY. The 3194 'not supported here' check fires only for SET SeqOptElem inside alter_identity_column_option_list.
- The timing note ('peek only where Bison reads a lookahead'; lexer errors in the next token are never reported) must also model base_yylex's own one-token pre-lex after FORMAT, NOT, NULLS_P, WITH, WITHOUT, UIDENT and USCONST (the UESCAPE probe). The chunk's own consistent-state checks (Iconst SET STATISTICS, the hash bound after ')', SET SeqOptElem) are never directly preceded by such a token, so the stated claims hold. RoleSpec reached through OWNER TO or OWNED BY role_list is affected: see the U&"none" extra test.
- The AlterTableStmt 'first' entry lists bare FOREIGN; it should be FOREIGN TABLE. 'RENAME: RenameStmt (all kinds)' is true only for RENAME TO (see the missing decision point on kind-dependent RENAME tails).
- CST: set_statistics_value is proposed 'inline in SetStatisticsActionSyntax', but ALTER STATISTICS also uses it (4856, 4865). A shared node avoids duplicating its shape (SignedIntegerSyntax | DEFAULT token).
- Verification note, not a spec error: every decision-point example, all 30 tests, and every listed line number and SQLSTATE were checked. Each input was replayed against Bison 3.8.2's generated REL_19_STABLE (4a80214270a7) LALR tables (bison --xml to stdout, kwlist.h keywords, base_yylex filter, yacc.c default-reduction and consistent-state semantics), with this chunk's action checks modelled. All matched. No PostgreSQL build was run, because this was a read-only plan-mode session.

### verdict

Highly reliable: all 23 nonterminals are present, and every decision procedure, all 10 action checks (codes, positions and when they fire) and all 30 tests match Bison's REL_19 table behaviour exactly. The remaining gaps are small: RENAME tails that depend on the object kind, routing for ALTER FOREIGN TABLE vs DATA WRAPPER, the unrestricted option list in ADD GENERATED AS IDENTITY, a caveat on when the lookahead filter reads ahead, and a stray mention of b_expr.
