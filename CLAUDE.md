# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

**Pg.Syntax** is a hand-written, recursive-descent parser for PostgreSQL 19's SQL syntax in idiomatic C# 15 / .NET 11.
"Pg.Syntax" is a neutral name: PostgreSQL's trademark policy requires approval for names using the mark. The repository
folder is still called `PostgreSQL.Parser`. License: the PostgreSQL License.

- **The binding plan is [`docs/plan.md`](docs/plan.md).** Read it before starting any milestone.
- **[`docs/planning/decisions.md`](docs/planning/decisions.md)** records who decided what (U = user, R = review,
  P = proposal). Only U items are user decisions.
  - Never present an R or P item as decided by the user.
  - Ask before adding non-goals or scope cuts.
- **Normative docs** (M0 step 2), with every review fix applied:
  - [`docs/grammar-spec/`](docs/grammar-spec/README.md): all 743 nonterminals in 15 chunks (node mapping, decision
    procedures, precedence, action checks, notices, tests). Its README holds the cross-cutting rules and the
    "read horizon" vocabulary; `reconciliation.md` maps every `%prec` use and error site.
  - [`docs/design/`](docs/design/README.md): `lexer.md`, `syntax-tree.md`, `oracle.md`, `pl-plugins.md` (normative)
    and `v2-editable-tree.md` (not normative).
  - Every document's "Review items" appendix records where each review item was applied; designs also have a
    "Plan alignment" list. The plan wins over the docs, and the real oracle wins over both.
- [`docs/planning/`](docs/planning/README.md) holds the raw planning knowledge: research reports and every workflow
  agent result (the spec, designs and adversarial reviews the normative docs were written from).

## Current status

- **M0 is done** (plan, M0, steps 1–6; 2026-12-03): the plan and knowledge base, the normative docs, the bootstrap
  with the C# 15 smoke test, the kernel and generator skeletons, the oracle with OracleRunner and GrammarTools, and
  the recorded corpus with reporting and the CI tiers.
  - All M0 exit conditions are met: CI runs on GitHub (`ci.yml`; eight jobs since 2026-12-25, with Linux arm64 and the stack tests
    with 32 bits).
- **M1 is done** (the lexer and the lookahead filter; 2026-12-04; confirmed by the user that day). The record is
  `docs/design/lexer.md`, "M1 findings"; the choices and what is open are in `docs/planning/decisions.md`, "M1" and
  "Open after M1".
  - **The gate holds**: on all records of the corpus the core and the filtered token streams are PostgreSQL's
    (`LexerOracleTests`, one test per golden file; `lexer.pgo` as text, the rest by the `~lex` hashes).
    `report-baseline.json` holds this as the ratchet (`agree.tokens`).
  - The literal limit (A-01) is confirmed on PostgreSQL at the real size (lexer.md §5.2).
  - The scan.l reference model (`GrammarTools/Flex`) reproduces PostgreSQL's core stream on the whole corpus.
    Fuzzing runs against it in every test run (`LexerFuzzTests`, 200,000 inputs) and ran against PostgreSQL on
    10.2 million inputs without a difference. It found one bug (`\UFFFFFFFF` in an escape string).
  - The lexer runs over any keyword list. The token oracle for PL/pgSQL's 22 reserved keywords is `pgo_lex_pl`;
    PostgreSQL, the lexer and the model agree on 1.4 million inputs.
  - Linear time and no allocation per token are tested (`LexerScalingTests`). CI's slower machine found a
    quadratic case there (operator characters between comments), which is fixed.
  - **Throughput: 257 MB/s on the natural corpus, 19.6 allocated bytes per token. The plan's estimate of 300 MB/s
    is not met.** Claude stopped after a first tuning pass, because the rest depends on M2 (who owns the token
    array). The user accepted this for now (2026-12-04).
- **M2: the spike has passed (user, 2026-12-22), its two follow-ups are done, and the tree is in progress** (since
  2026-12-23, after the user's "Continue"). The spike was started on 2026-12-22 after the user said "Let's use up the remaining token
  budget here … foreground work only"; that this was the go-ahead for M2 was Claude's reading at the time
  (`docs/planning/decisions.md`, "M2 spike"). On 2026-12-23 the user said "Resume. Multi-agent background work is
  possible again.": background commands and agents are allowed again.
  - **The tree so far** (`docs/design/syntax-tree.md`, "M2 tree findings"; choices: `docs/planning/decisions.md`, "the
    tree, first part"). `SyntaxTree.Parse` builds nodes for all expressions, types and queries (the grammar of M2 and M3)
    and for the PL/pgSQL modes. `tests/Pg.Syntax.Tests/Syntax/tree-examples.txt` shows what the trees look like.
    - A statement of a later milestone is an `UnmodeledStatementSyntax` with its tokens.
    - **Recovery** (`Parser.Repair.cs`, `Parser.Recovery.cs`; syntax-tree.md §4.3 to §4.9; `ParseOptions.Recovery`): a
      statement is parsed strictly first, as PostgreSQL does, so nothing in the recovery can change the first error. If it
      has an error and its procedures build nodes, small corrections are tried at the error, each with a strict parse of the
      statement (`_trial`): insert or skip a token, read a reserved word as a name, end the statement. Then it is parsed
      once more with the best ones and `_recovering` set; the rules of `Parser.Recovery.cs` decide only behind an error that
      nothing repairs. `recovery-examples.txt` shows what it makes of faulty texts, and `RecoveryQualityTests` measures it
      (a ratchet: 95.6 % of the tokens stay in their place after one mistake; 86.3 % before there were corrections).
      What recovery notes on tokens (flags, `Aux`) must be gone when the statement ends: `Faulty_statements_do_not_change_each_other`.
    - **A missing quote** (`Parser.Quotes.cs`; syntax-tree.md §4.9; decided by the user on 2026-12-24): if a quote is left over
      in the text, recovery looks for the string that should have ended before, and reads the text again with that one ended
      at its line, before the next statement, or before another string on its line, or without a quote whose partner is missing
      (`QuoteRepair` of the lexer; such a quote is an `OtherCharacterToken` that every loop over raw tokens must pass over:
      `IsPassedOverQuote`). **The tokens change during the parse then** (`_tokens`, `_end`, `_lexed`): whatever
      remembers a token's index must be reset in `ReadAgain`. PostgreSQL's error is rendered before that. Reviewed on
      2026-12-24, three times (31, 25 and 15 points; syntax-tree.md, "M2 tree findings"). The rules about the lines of a
      string are in `LiteralLines.cs`. Every one of them was measured on 112 scripts typed key by key; before changing one,
      measure again (`artifacts/session-tools/tune/`). **This topic is closed**: Claude told the user that nothing more is
      built for missing quotes; mistakes are mended, better guesses are not looked for.
    - **Reviewed on 2026-12-23**, the tree by seven agents and the corrections by four more; what they found and what was done
      is in syntax-tree.md, "M2 tree findings".
    - **Three checks**, on every record of the corpus and on every random walk: bison's steps (as in the spike),
      `TreeValidator` (every character and token has its one place; parents, spans and flags fit), and `TreeShape` (every
      node covers what bison reduced to its nonterminal: `tests/Pg.Syntax.Tests/Parsing/tree-shape.txt`).
    - Cost: about 80 MB/s with the tree (146 without) on the natural corpus, 116 allocated bytes per token (110 before recovery
      came). Nothing is tuned. On 1 MB of accepted queries on the idle machine: 8.0 ms with the JIT, 13.4 ms as NativeAOT
      (syntax-tree.md §6.4). For long texts the pauses of the garbage collector are what is noticed most (§5.3).
    - **Trimming and NativeAOT work and are held by CI** (user, 2026-12-25): `tests/Pg.Syntax.Publishing`.
    - **The rest of the API was built on 2026-12-24**, in four parts, reviewed as a proposal before (48 points) and as code after (34 points; choices, all P:
      `docs/planning/decisions.md`, "the missing members of the tree's API"): parsing a part of a text in place
      (`Parse(SourceText, TextSpan)`: **all offsets are those of the whole text, so nothing may assume that a text begins at 0**;
      `SegmentTests` compares with copies), cancellation, lines and positions; token values, structured trivia, missing tokens in
      navigation, `NeedsQuotes`; equivalence, traversal, `FindNode`, `HasErrors` per statement; the catalog of diagnostics.
    - **The stack safety was built on 2026-12-24** (syntax-tree.md §5.1; choices, all P: decisions.md, "the stack safety").
      `Infrastructure/LargeStack.cs` starts the threads. A statement that is too deep for the last stack ends with the error
      `StatementTooDeep`, and an exception of the parser becomes the error `InternalError` (not in the tests:
      `SyntaxTree.ThrowsOnInternalError`). **So every exit of a procedure where `EnterRecursion` says no must leave a whole tree
      behind**: `StackSafetyTests.A_statement_can_be_too_deep_in_every_procedure` forces them all with `ParseOptions.MaxDepth`.
      `LibraryRecursionTests` reads the compiled assemblies: no circle of calls without a question for stack, and no two types that
      need each other while they are initialized. For 32 bits: `dotnet publish tests/Pg.Syntax.Tests -c Release -r win-x86
      --self-contained -o artifacts/x86`, then run the exe with `-class "*StackSafetyTests"`. For Linux without CI:
      `artifacts/session-tools/lin.sh '-class "*StackSafetyTests"'` (builds and runs in WSL).
      **Reviewed on 2026-12-25** by three agents that attacked it (27 points, all right, all fixed). What to keep in mind: a limit that is
      measured with single constructs says nothing about two nested in each other; `StatementTooDeep` is the `FirstError` unless
      PostgreSQL's comes before it (U, 2026-12-25); code of the user never runs while a permit is held; nothing is allocated in the
      worker's `catch`. A walker without a thread throws (U, 2026-12-25; decisions.md, "five questions").
    - **Missing for M2, in this order** (each is a step of its own: report, then wait for "Continue"):
      1. **Comparing two types over nodes** (next; the user has been told). The one check that needs it is makeOrderedSetArgs
         (CHK-07-02): in `DROP AGGREGATE f(VARIADIC numeric(-1) ORDER BY VARIADIC dec(- 1))` both types must be the same to PostgreSQL's
         `equal()`. `Parser.TypeComparison.cs` compares tokens and says `Unknown` if the modifiers are expressions that are written
         differently; `Parser.Signatures.cs` calls it. `equal()` looks at the nodes gram.y builds and not at positions: parentheses
         leave no node, a sign in front of a constant is folded into it (`doNegate`), INT is `pg_catalog.int4`.
         `EquivalenceMode.Semantic` is no replacement: to it `(1)` and `1` are different. Afterwards the fallbacks go away: `Unsupported`,
         `_undecided`, the messages `NotDecided` and `NotImplemented` with their places in `DiagnosticCatalogTests` and in the documents
         (`ParseOutcome.Unsupported` is also used for `StatementTooDeep`). Until then a random campaign of a million scripts reports two or
         three such texts, because the tests know none that is neither accepted nor rejected. Ask PostgreSQL about systematic lists
         (`fuzz parser --inputs`).
      2. The toy-language check of the kernel (plan, "Pluggable procedural languages"; pl-plugins.md §5).
      3. Allocation tuning with budget tests, measured with the JIT and as NativeAOT; then the whole oracle tier (below).
      4. The API review: first a guide in the repository, then the open points one by one (user, 2026-12-24).
  - `src/Pg.Syntax/Parsing`: the parser. It decides accept or reject and PostgreSQL's first error, counts bison's stack
    height, and builds the tree. **It recognizes the whole of gram.y** (all 3,476 rules, M2 to M8 by
    the milestone map), with the type-name, PL/pgSQL expression and PL/pgSQL assignment modes. One file per
    area: expressions with the single pass over parentheses, types, SELECT with FROM and its tail, the JSON and
    XML forms, DML, the utility statements, and the DDL statements (`Parser.CreateTable.cs`,
    `Parser.AlterTable.cs`, `Parser.CreateFunction.cs`, `Parser.Define.cs`, `Parser.Grant.cs` and others).
    - Statements that share a beginning are parsed once and told apart after it: CREATE TABLE and CREATE TABLE
      AS by two tokens behind a parenthesis; the ALTER statements of a kind by the token after the name, with
      RENAME, OWNER TO, SET SCHEMA and DEPENDS ON EXTENSION as tails (`Parser.AlterTails.cs`).
    - A CREATE statement knows where it stands (`CreateContext`): as a statement, under EXPLAIN, or as an
      element of CREATE SCHEMA.
    - An operand carries what PostgreSQL's `exprLocation` would give for its node, because some checks point
      there. A type name and some clauses say whether bison completes them without reading on, because a check
      after them takes its trigger from that.
    - `ParseOutcome.Unsupported` remains for one case: a check that compares two types written differently, in
      type modifiers that are expressions (`CompareTypes`), which needs nodes.
  - **The spike's gate**: `tests/Pg.Syntax.Tests/Parsing/spike-rules.txt` lists the gram.y rules the parser
    implements (now all of them). `ParserSpikeTests` runs every corpus record that bison parses with these rules alone
    and compares the outcome and first error with the golden record, and the parser's steps with bison's. **A change of
    the parser goes with a change of this list**, and the test must stay green. Each run writes what differs to
    `artifacts/parser-spike/<file>.txt`.
    - **The steps** (`LrStep`, `BisonModel.Agrees`): every shift and every push of an empty rule in order, with the
      stack height after it and with whether bison had read the next token; also those between the last shift and a
      syntax error, where bison still reduces by default; and for an action's error whether bison had read on.
    - `SpikeRun` judges the whole corpus once, in parallel, for all tests of the gate.
  - **Random walks** (`ParserModelTests`, `RandomWalks`): the parser against bison's automaton on sentences the corpus
    does not have, 200,000 in every test run and 5,000 at bison's stack limit. `PGSYNTAX_FUZZ_SEED` and
    `PGSYNTAX_FUZZ_COUNT` choose others (8 million take 20 s). They are the quickest check of a change of the parser.
  - **`OracleRunner fuzz parser`** asks PostgreSQL about walks and token mutants, 20,000 a second. On 2026-12-23:
    10,000,000 inputs (seed 20261224), 44,680 of them at bison's stack limit, no difference in the notices or the first
    error. With `--inputs <file>` it compares inputs from
    a file. **Write systematic lists after a change of the grammar procedures**: review agents found two mistakes that
    way (100 million inputs) which no random campaign had met.
  - `ParserFirstSetTests` holds the parser's hand-written token sets against the FIRST sets of gram.y.
  - **The spike has passed** (user, 2026-12-22). Findings: `docs/design/syntax-tree.md`, "M2 spike findings".
  - The outcome includes the notices and warnings before it (the lexer's truncation notices, the parser's
    GLOBAL warning), and the gate compares them with PostgreSQL's as an ordered list.
  - **Measured on 2026-12-23: all 180,544 records of the corpus are in the gate and all of them pass**: the
    outcome, the first error (message, SQLSTATE, position, detail, hint), the notices before it, and bison's steps.
    Among them are all 60,985 LR-state probes, all records that end in an action's error, the depth-limit sentences and
    the 20,000 token mutants (`artifacts/parser-spike/` has the reports of the last run).
  - No milestone is done by the spike: M2 to M8 each need their nodes and their API.
  - **Decided by the user on 2026-12-23** (the three design points of the tree; `docs/planning/decisions.md`, "before the
    tree"): the tree owns the exact token array the lexer hands out (one copy, as today); the text behind a U+0000 is
    trivia of the end token, with a warning; a literal too large for PostgreSQL has its whole value. All three are done.
  - **Done on 2026-12-23**, both decided the day before: the comparison of the empty rules' triggers, and the gate-set
    rule (every rule bison had begun anywhere on its stack counts). The new rule moved 8,670 records to later
    milestones, 3,431 of them out of M2; the question to the user had said 1,207 (decisions.md says why).
  - **Every procedure on a recursive cycle needs `EnterRecursion`** (`bugs/0012`). `ParserRecursionTests` reads
    the parser's source and fails on a cycle of calls without it.
  - Cost without a tree, on the whole natural corpus (2026-12-23, `ParserBenchmarks`): lexing with parsing runs at
    146 MB/s, lexing alone at 190 MB/s in the same run (its spread was 13 %; the lexer benchmark had 257 MB/s on
    2026-12-04). So the parser adds about 8 ns per token to the lexer's 27. This is the baseline for building nodes.
  - **What to know when work resumes** (the state on 2026-12-25):
    - One "not implemented" case is left (`CompareTypes`, above); no corpus record reaches it. Two fallbacks in the code
      can say it too, but nothing reaches them.
    - `RenderedDiagnostic` (`Lexing/LexedText.cs`) has a `Detail` for PostgreSQL's DETAIL line. Only the errors
      of a publication's object list have one.
    - The whole oracle tier was run on 2026-12-23 without a difference (drift, verify on 20,000 records, grammar
      validate, 2 million lexer inputs, 10 million parser inputs, trace, report). On 2026-12-24 and 25 only parts of it: 1 million
      parser and lexer inputs, 4 million pairs for `fuzz equivalence`, 18 mixed nestings. The whole is due before M2 is reported done.
    - **All open questions were asked** on 2026-12-24 (eleven) and 2026-12-25 (five); decisions.md has the answers. None is open.
      At the end of a step the user wants them brought at once, through AskUserQuestion, not only listed.
    - **The reviews of finished code pay off each time** (34 and 27 points on code whose tests were all green). After a step: reviewers
      with one task each, a checker for each, then fix everything. The texts of the last two are in `artifacts/reviews/`.
    - **Release builds and other platforms show other things**: CI found a name that only a release build compiles, and a stack overflow
      that only Linux x64 has. Build both configurations before a push.
  - **How a parse procedure is written** (read before changing `src/Pg.Syntax/Parsing`):
    - **A procedure returns its node**, never null unless the part is optional. After an error it goes on and gets
      missing tokens and nodes. `Eat()`, `Expect(kind)`, `EatOptional(kind)` and `ExpectOneOf(kinds)` return handles
      (0: no token); `EatName()`, `ExpectColId()` and `ExpectColLabel()` mark the word as a name. Lists: `BeginNodes()`,
      `Add`, `AddSeparator`, `TakeNodes`/`TakeSeparated` in the same procedure. The arguments of a node's constructor are
      evaluated in the order of the text, so the calls that parse can stand in it.
    - A new node: declare it in `src/Pg.Syntax/Syntax/Nodes`, append its kind to `SyntaxKinds.manifest`, and say in
      `tree-shape.txt` what it is to gram.y. A statement that gets its nodes no longer goes through `Unmodeled`.
    - `_cur` is the current token's kind after the lookahead filter: NOT_LA and its like are kinds of their own
      (`ParserKinds.NotLa`, …) and never names. `Peek()` and `PeekSecond()` look one and two tokens further, and
      nothing looks further. `EatToken()` shifts and returns the token's index; `Expect(kind)`, `ExpectColId()`
      and `ExpectColLabel()` report a syntax error at the current token if it does not fit.
    - After the first error `Stop()` makes every token the end of the input, so procedures simply run on.
      `_stopped` guards code that reads a token's value (`NameOf`) or decides a check from what was parsed.
    - **A token can be one that a correction inserted.** `_cur` has its kind then, `Eat()` returns the handle of a missing
      token, and `_pos` is the token of the text before which it stands. So also behind a token that fits, ask for the
      handle (`> 0`) before reading its value or its position.
    - **In a procedure that builds nodes the parse can also go on behind an error** (`_recovering`), with real tokens. So
      it must not assume anything after a `SyntaxError()` or a failed `Expect`: ask for the handle (`< 0`: missing) before
      reading a token's value, and skip a check whose parts have something missing. A list uses `EatComma(Element.X)`, a
      query's clause has `SkipToClause` before it, and every `(` or `[` that is shifted needs its `Expect` of the closing
      one on every path. An action's error (`Check`) does not stop such a procedure either.
    - Stack height: `int m = LrMark()` where a nonterminal begins, `LrReduce(m)` where bison reduces it. A rule
      over no tokens pushes: `LrReduce(mark)` with nothing shifted since the mark, or `LrReduce(LrMark())`.
      Rules of one symbol are not mirrored. An empty rule takes `Trigger.LastShifted` where it is the only
      action of its state and bison has not read on before; there are 34 such states
      (`artifacts/session-tools/epsilon.py` lists them).
    - **Where a token fits nothing, leave the error to the caller if the construct could end here**, so that the
      callers push what bison pushes by default. A procedure that reports the error itself where bison first reduces an
      empty rule uses `SyntaxErrorAfterEmptyRule`. An error of an action, also "syntax error" of `check_func_name`
      and its like, goes through `Check` or `CheckNear`, never through `SyntaxError`.
    - After a change run the walks first, then the gate: `artifacts/session-tools/both.sh` runs both.
    - The checks of gram.y's actions: `Check(code, trigger, token[, argument])`, `CheckAt(code, trigger,
      position)`, `CheckNear(code, trigger)` for `parser_yyerror`, `Warn` for warnings. The trigger says whether
      bison had read the next token when the action ran; a lexer error in that token wins only then. Where it
      depends on how the construct before ended, the procedure that parsed it returns that ("closed").
    - A new message is a `ParseErrorCode` with its text, SQLSTATE, hint and detail in `ParseMessages.Describe`
      (`ParseDiagnostic.cs`); the public `DiagnosticCatalog` is made of these.
    - A procedure on a cycle of calls enters `EnterRecursion()` and leaves with `LeaveRecursion()` on every
      path. `ParserRecursionTests` matches calls by name, so two overloads that call each other look like a
      cycle: give them different names.
    - A new rule goes into `spike-rules.txt`: a nonterminal's name for all its rules, `name: symbols` for one,
      `!name: symbols` to leave one out, `~name` for "its first tokens are known, it is not implemented".
    - Before writing a rule's procedure, read its decision procedures and checks in the spec
      (`docs/grammar-spec/chunk-NN.md`, DP and CHK entries) and gram.y's action for the position and the order
      of its checks. In the DDL work of the spike they needed no correction.
- **Commits**: each verified part is committed on `main` and pushed to `origin` (user, 2026-12-04).
- **The nonterminal-to-milestone map** (`tests/Pg.Syntax.GrammarTools/Data/REL_19/milestone-seeds.tsv`) was approved
  by the user on 2026-12-04. The rule that reductions over no tokens do not count for a gate set was confirmed on
  2026-12-24. After a change of the map:
  `OracleRunner grammar milestones`, `OracleRunner trace`, `OracleRunner report --update-baseline`.
- What exists in code:
  - `src/Pg.Syntax.Abstractions`: `TextSpan`, a minimal `SourceText`, and the storage-free kernel
    (`LanguageSyntaxTree/Node/Token`, `LanguageNodeOrToken`, `ChildSyntaxList`, `LanguageSyntaxFacts`).
  - `src/Pg.Syntax`: the generated `SyntaxKind`, `SyntaxFacts`, `SyntaxLanguageFacts` and `KeywordCategory`, and
    the lexer in `Lexing/` (all internal): `Lexer<TKeywords>` (scan.l by hand, generic over the keyword list),
    `TokenFilter` (parser.c's `base_yylex` as flags on the core tokens), `LiteralDecoder`/`TokenValues` (values,
    generic over a struct sink), `LexedText` (the entry point: text, tokens, diagnostics in PostgreSQL's order,
    cursor positions) and `LexMessages`. `Parsing/` (internal) is the parser: `Parser` in one partial file
    per area (`Parser.Tree.cs`: what the nodes are built with), `ParseOutcome`, and `ParseDiagnostic.cs` with the error
    codes and their messages. `Syntax/`: `SyntaxTree` (owns the token table; positions, parents and values are computed when
    asked for), `SyntaxNode`, `SyntaxToken`, trivia and lists by hand; the node declarations in `Nodes/`, from which the
    generator writes the classes and visitors.
  - `tests/Pg.Syntax.Tests/Parsing`: the spike's gate (`spike-rules.txt`, `SpikeGate`, `ParserSpikeTests`),
    `BisonModel`, `TreeShape` and `ParserModelTests` (the walks), `ParserFirstSetTests` and `ParserRecursionTests`.
    `CorpusInputs` (in `Oracle/`) hands out the whole corpus in parallel. Tests of the tree: `tests/Pg.Syntax.Tests/Syntax`. `ParserProbe` (in `src/Pg.Syntax.Testing/CorpusTexts.cs`)
    runs the parser for tests and for `ParserBenchmarks`. For the gate, `LalrSimulator` can stop where the lexer
    failed (`LalrOutcome.Incomplete`) and shows its stack.
  - `src/Pg.Syntax.Testing` (not packed): the shared test utilities. `CanonicalLexerDump` writes the lexer's token
    streams in the oracle's text form. It and `Pg.Syntax.Tests` are the only assemblies that see internals.
  - `src/Pg.Syntax.Generators`: the generator skeleton. `tests/Pg.Syntax.Smoke`: a miniature language on the kernel.
  - `tools/oracle`: the build scripts, patches and the `pg_parse_oracle` C module. Three builds live in WSL under
    `~/pgparser`: `oracle` (pristine), `trace` (bison's YYDEBUG trace) and `capture` (records every `raw_parser`
    input).
  - `tools/OracleRunner`: drives the oracle (WSL host, batches, the crash protocol) and is the only writer of
    golden files: `extract`, `generate`, `fuzz`, `adopt`, `vectors`, `trace`, `record`, `verify`, `report`, `drift`.
  - `tests/Pg.Syntax.GrammarTools` (test-only, never ground truth): bison's tables and report of the oracle build
    (`Data/REL_19`), the gram.y reader, the grammar oracle (`LalrSimulator`, a port of bison's parser loop), the
    lookahead analysis, the generators, the milestone map and the structural rule set. Bison's own trace of every
    one of the 179,171 stored records equals the grammar oracle's.
    - `Flex/`: the lexer's reference model. `FlexSpec` reads scan.l (`Data/REL_19/scan.l.gz`, written by
      `grammar import`), `FlexAutomaton` matches as flex does, `ScanLModel` holds the translated actions and
      refuses a scan.l whose rules it does not know.
  - `tests/Pg.Syntax.Tests/Oracle`: **the recorded corpus**, 180,544 records of what PostgreSQL 19.0 says (38.8 MB).
    - `capture/` (PostgreSQL's own suites), `deparse/`, `pg/` (static sources): the natural corpus.
    - `generated/` (coverage, lrstates, keywords, depth, actions), `fuzz/mutants.pgo` (20,000 token mutants),
      `fuzz/lexer.pgo` (9,772 inputs of the lexer fuzzer; `fuzz/campaigns.json` names seeds and counts).
    - `regressions.pgo`: inputs on which the parser once differed from PostgreSQL, and neighbours of them (221,
      written by `adopt`).
    - `vectors.pgo`, `lexer.pgo`: the test vectors of the normative documents. All of them agree with PostgreSQL.
    - `manifest.tsv` pins every file; `gates.tsv` gives each record's milestone; `report-baseline.json` is the
      ratchet; `known-diffs.tsv` is empty. `PgoCorpus` loads the files for tests.
  - The projects for later phases (PlPgSql, Testing, samples) are created with their first content.
- **The remote** is `origin` = `https://github.com/Brar/Pg.Syntax` (public; created by the user on 2026-12-04).
  - It uses SHA-256 object names, so the local history was converted on that day: every commit id changed. The old
    SHA-1 repository is in the gitignored `artifacts/git-sha1-backup-2026-12-04`.
  - `ci.yml` runs on every push to `main`.
  - The history was rewritten a second time on 2026-12-04, at the user's request: some passages were reworded in
    every commit, and the result was force-pushed. Every commit id changed again. The repository before that is in
    the gitignored `artifacts/git-backup-2026-12-04-before-history-rewrite`.
- **The oracle tier is run by hand** (user, 2026-12-04: no self-hosted runner, no nightly workflow). After work on
  the lexer, the parser, the corpus or `tools/oracle`, and before a milestone is reported done, run on this machine:
  `OracleRunner drift`, `OracleRunner verify --sample 20000` (or `--all`), `OracleRunner grammar validate`,
  `OracleRunner fuzz lexer --count 2000000`, `OracleRunner fuzz parser --count 2000000`, `OracleRunner fuzz equivalence --count
  1000000`, `OracleRunner report`, and stop
  the servers afterwards.
- **All open questions were asked on 2026-12-24** (`docs/planning/decisions.md`, "all open questions, and the user's answers", with
  what is left for later milestones): the types of the tree are in the namespace `Pg.Syntax`, also those in the `Syntax/` folders; no `Diagnostic.Expected`; embedded
  languages have trees of their own; the members left out stay out; recovery knows no other SQL dialects; the API review
  begins with a guide in the repository.
- Open items: `docs/planning/decisions.md` lists the questions for the M2 API review and the choices made in M0
  steps 3 to 6 and in M1 (P, open to change). "Open after M1" there is the list to read before M2.
  - Two CI runs failed during M1, both in `LexerScalingTests` on the Windows leg: a test that depended on memory
    pressure, and a real quadratic case in the lexer. Both are fixed.
  - If `gh run view` answers HTTP 502 for a failed run, read the job's log through
    `gh api repos/Brar/Pg.Syntax/commits/<sha>/check-runs` and
    `gh api --allow-escape-sequences repos/Brar/Pg.Syntax/actions/jobs/<id>/logs`.
  - Committed test data is 42.3 MB of the plan's 50 MB cap (the sum of the file sizes of the corpus and of the
    GrammarTools data; the 42.5 MB noted after step 6 was disk usage, and the same sum was 40.4 MB then).
  - `REL_19_STABLE` changed `exprLocation` after 19.0 (a stack-depth check); it matters when the pin moves to 19.1.
- **Resume**: M2 is worked on in the session `5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f` (`claude --resume
  5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f` in this folder; also M0 steps 2 to 5 and the spike; transcripts are kept five years). On
  2026-12-25 its context was compacted with everything committed and pushed, CI green, no oracle server running and no worktree left.
  - **To pick up**: "Missing for M2" above says what comes next. Then read the last sections of `docs/planning/decisions.md` (from "all open
    questions, and the user's answers" on), syntax-tree.md §5.1 and "M2 tree findings", and `bugs/README.md` (not in git; 46 notes; it
    also has open points about the public repository that are written nowhere else).
  - The session of M0 step 6 and M1 is `2ac28513-b604-4092-a4a9-e512b7b5077e`. It also set up `bugs/`, rewrote
    the history and dropped the self-hosted runner.
  - Local copies of the transcripts (gitignored): `artifacts/session-archive-2026-11-12/` (`5b1c8078-…` up to
    step 5), `artifacts/session-archive-2026-12-03/` and `artifacts/session-archive-2026-12-04/` (`2ac28513-…`),
    `artifacts/session-archive-2026-12-22/` (`5b1c8078-…` with the spike) and `artifacts/session-archive-2026-12-25/` (the same,
    up to the stack safety, compressed). The step 2 record is in
    `docs/planning/m0-step2/`, with its raw transcripts in the gitignored `artifacts/m0-step2-archive/`.
  - `artifacts/session-tools/` (gitignored, on this machine only) keeps the helper scripts of the spike work.
    They assume Git Bash and this folder's path, and are easy to write again:
    - `edit.py`: `edit(path, [(old, new)])` for exact replacements that fail if a text is not there exactly once. `speed/`: compares the
      speed of two builds. `api/`: mistakes put into the library one at a time (`mutapi.py`, `mutstk.py`), and measurements of
      cancellation and of parses with little stack. `trim/perf/`: the forms JIT, trimmed, ReadyToRun and NativeAOT.
    - `lin.sh '<filters>'`: builds and runs tests on Linux, in WSL (`CPUS=2` if the machine is busy).
    - `bt.sh <class>...`: builds the tests, stops at an error, and runs these classes in one process (use this one: it never runs an
      old build).
    - `alltests.sh`: builds release and debug, and runs all tests in three processes at once (2 to 5 min, more if the machine is busy). `t.sh <class>...`: builds, then runs these
      test classes at the same time.
    - `rec.sh [walks] [seed]`: runs the walks and groups what differs, with the shortest text of each group.
    - `both.sh [walks] [seed]`: builds the tests and runs the walks and the gate at the same time. `walks.sh` runs the
      walks alone. `steps.py [text]` groups what differs by bison's step and the parser's.
    - `lr.py "<tokens>" [-q]`: runs a token sentence over `gram.output` and prints bison's steps and the state it ends
      in. `epsilon.py`: the 34 states that push an empty rule without reading on.
    - `spike.sh`: builds the tests, runs `ParserSpikeTests` and prints how many records are in the gate and what
      differs, from `artifacts/parser-spike/`.
    - `commit.sh <message file>`: the whitespace format of the changed C# files with the CR stripped, all tests, the format
      check, then commit and push. It adds everything under `src`, `tests`, `tools`, `benchmarks` and `docs`, and
      `CLAUDE.md`.
    - `rules.py <nonterminals>`: their rules from `gram.output.gz`, with bison's table index.
    - `todo.py [milestones]`: the nonterminals of the milestone map that `spike-rules.txt` does not list.
    - `tags.py`: the statement tags of the corpus's accepted records, by count.

## Build and test

Run from the repository root; `Pg.Syntax.slnx` is picked up automatically. Compiler output follows the OS language
(German on this machine): set `DOTNET_CLI_UI_LANGUAGE=en` for English messages.

| Task | Command |
|---|---|
| Build | `dotnet build` |
| All tests | `dotnet test` |
| One test | `dotnet test --project tests/Pg.Syntax.Tests --filter-method "*Runs_on_dotnet_11"` |
| One class | `dotnet test --project tests/Pg.Syntax.Tests --filter-class "*LanguageSmokeTests"` |
| The spike parser's gate | `dotnet test --project tests/Pg.Syntax.Tests --filter-class "*ParserSpikeTests"` (20 s; details in `artifacts/parser-spike`) |
| The parser on random walks | `PGSYNTAX_FUZZ_SEED=7 PGSYNTAX_FUZZ_COUNT=4000000 dotnet test --project tests/Pg.Syntax.Tests --filter-class "*ParserModelTests"` (no oracle; what differs: `artifacts/parser-spike/_walks.txt`) |
| Tests under tr-TR | `PGSYNTAX_TEST_CULTURE=tr-TR dotnet test` |
| The library trimmed and as NativeAOT, compared with the JIT | `bash tests/Pg.Syntax.Publishing/check.sh win-x64` (25 s; also in CI) |
| NativeAOT smoke test | `dotnet publish tests/Pg.Syntax.Smoke.Aot -c Release -r win-x64 -o artifacts/smoke-aot`, then `artifacts/smoke-aot/Pg.Syntax.Smoke.Aot --require-aot` |
| Benchmarks, one cold run each | `dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*' --job Dry` |
| The lexer benchmark (MB/s, B/token) | `dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*Lexer*'` (80 s) |
| Write `tree-examples.txt` and `recovery-examples.txt` again | `PGSYNTAX_UPDATE_EXAMPLES=1 dotnet test --project tests/Pg.Syntax.Tests --filter-class "*ExamplesTests"`, then review the difference |
| Scripts with random mistakes | `PGSYNTAX_FUZZ_SEED=7 PGSYNTAX_FUZZ_COUNT=700000 dotnet test --project tests/Pg.Syntax.Tests --filter-class "*RecoveryTests"` (no oracle) |
| The parser benchmark | `dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*ParserBenchmarks*'` (60 s) |
| Formatting | `dotnet format --verify-no-changes` |
| Fix the whitespace of the parser's files | `dotnet format whitespace --include src/Pg.Syntax/Parsing/ tests/Pg.Syntax.Tests/Parsing/`, then strip the CR it writes from those files (`sed -i 's/\r$//'`; `bugs/0009`) |
| Packages | `dotnet pack -c Release -o artifacts/packages` |
| Grammar-spec completeness | `python tools/planning/m0_step2.py check` (needs `refs/postgresql`) |
| Docs rendering lint | `python tools/planning/lint_markdown.py <files>` |
| Oracle listings in oracle.md | `python tools/planning/sync_listings.py check` (`update` after editing `tools/oracle`) |

The oracle (needs WSL `Ubuntu-26.04`; `dotnet test` never does). `OracleRunner` stands for
`dotnet run --project tools/OracleRunner --`:

| Task | Command |
|---|---|
| Build and self-test the oracle builds | `OracleRunner oracle build --variant all` (about 45 s each; `oracle`, `trace`, `capture`) |
| Ask PostgreSQL about one input | `OracleRunner parse "SELECT 1 +" [--mode type\|expr\|assign1..3] [--lex] [--plpgsql] [--trace] [--tree]` |
| Re-import the grammar into GrammarTools | `OracleRunner grammar import` (writes `tests/Pg.Syntax.GrammarTools/Data/REL_19`) |
| Established facts / analysis reports | `OracleRunner grammar facts`, `OracleRunner grammar report` (to `artifacts/grammar`) |
| Check the grammar oracle against PostgreSQL | `OracleRunner grammar validate`, `OracleRunner grammar suites` (about 75 s) |
| Record PostgreSQL's test suites again | `OracleRunner oracle capture` (about 2 min), then `OracleRunner extract` |
| Has upstream changed the grammar files? | `OracleRunner drift` (fetches `REL_19_STABLE` into `refs/postgresql`) |
| Is the corpus still what PostgreSQL says? | `OracleRunner verify --sample 20000`, or `--all` (about 3 min) |
| Record the committed inputs again (pin bump) | `OracleRunner record [--source capture/]` |
| Record the documents' vectors and compare | `OracleRunner vectors` (report: `artifacts/oracle/vectors-report.md`) |
| Regenerate a suite | `OracleRunner generate coverage\|lrstates\|keywords\|depth\|actions\|mutants` (depth: 4 min) |
| Fuzz the lexer against PostgreSQL | `OracleRunner fuzz lexer [--seed s] [--count n]` (5 million inputs: 2 min); `--record 10000` rewrites `fuzz/lexer.pgo` |
| The same over PL/pgSQL's keywords | `OracleRunner fuzz lexer --keywords plpgsql [--count n]` (pl_scanner.c's use of the core lexer) |
| Fuzz the parser against PostgreSQL | `OracleRunner fuzz parser [--seed s] [--count n]` (build with `-c Release`; 1 million inputs: 50 s; report: `artifacts/oracle/fuzz-parser-<seed>.txt`) |
| Are equivalent texts the same to PostgreSQL? | `OracleRunner fuzz equivalence [--seed s] [--count n]` (`IsEquivalentTo` with `Semantic` against PostgreSQL's parse trees; 1 million pairs: 80 s) |
| Compare inputs from a file | `OracleRunner fuzz parser --inputs <file>` (per line a mode 0 to 5, a tab, the text); `parse` shows the parser's answer too |
| Keep inputs on which the parser differed | `OracleRunner adopt <file>` (`regressions.pgo`; then `trace` and `report --update-baseline`) |
| PostgreSQL's throughput, for context | `dotnet run -c Release --project tools/OracleRunner -- bench` (`pgo_bench`: raw_parser on the natural corpus) |
| Fuzz the lexer against the scan.l model | `PGSYNTAX_FUZZ_SEED=7 PGSYNTAX_FUZZ_COUNT=4000000 dotnet test --project tests/Pg.Syntax.Tests --filter-class "*LexerFuzzTests"` (no oracle; 1 min) |
| Gate sets, trace data, rule coverage | `OracleRunner trace` (about 4 min; after any change of the corpus or the map) |
| Corpus statistics and the ratchet | `OracleRunner report [--update-baseline]` (no oracle needed) |

- Tests are xunit.v3 on Microsoft.Testing.Platform (`global.json` selects the runner), so filters are
  `--filter-method`, `--filter-class`, `--filter-namespace` and `--filter-trait`, not `--filter`.
- Warnings are errors, including code style (`.editorconfig`): culture-sensitive calls (CA1304–CA1311), naming
  (`_field`, `s_staticField`) and unused usings.
- CA1305 does not catch numbers inside interpolated strings: format them with the invariant culture in product code.
- Package versions live in `Directory.Packages.props`. The generator stays on Roslyn 4.12 on purpose.
- **Adding a syntax kind**: append a line `<number> <Name> [description]` to `src/Pg.Syntax/Syntax/SyntaxKinds.manifest`
  with a never-used number (tokens and trivia 1–999, keywords 1000–2999, nodes 3000+). Never renumber or delete a
  line; the generator reports manifest problems as PGSG02x errors.
- A project that implements a language on the kernel sets `<NoWarn>$(NoWarn);PGPL001</NoWarn>` (the implementer
  tier is `[Experimental]`) and carries `[assembly: SyntaxLanguage(...)]`; see `tests/Pg.Syntax.Smoke`.
- `vendor/postgresql/` files are byte-exact copies, pinned by tests. Never edit them, except to move the pin, which
  the user decides (vendor/postgresql/README.md has the steps; the last move was to `REL_19_0` on 2026-12-03).
- **Golden files** (`tests/Pg.Syntax.Tests/Oracle`): written only by OracleRunner, pinned by `manifest.tsv`, byte-exact
  in git (`-text`). After any change of the corpus run `OracleRunner trace` and `OracleRunner report
  --update-baseline`, or the tests of `gates.tsv` and the baseline fail. `known-diffs.tsv` is the only hand-edited
  file there.
  - The capture differs from run to run, so `extract` after a new capture rewrites about a fifth of `capture/`.
    Do that only on purpose; `record` and `verify` work on the committed inputs.
  - `extract` replaces the recording user's name and the build paths; never commit a capture that was not
    extracted by it.
- **`tools/oracle`**: every file there is part of the build stamp, so any edit makes all three builds stale.
  After an edit: `sync_listings.py update` (oracle.md shows these files), rebuild with `oracle build --variant all`,
  and run no other oracle command while a build is running. The bans and tables in
  `tests/Pg.Syntax.GrammarTools/Data/REL_19` are written by `grammar import`, `grammar tune`, `grammar milestones`
  and `trace`, never by hand; `coverage-manual.tsv`, `milestone-seeds.tsv`, `action-seeds.tsv` and
  `Data/pure-helpers.txt` are hand-written and reviewed.
- **The lexer** (`src/Pg.Syntax/Lexing`) is checked three ways, and a change must pass all three: the corpus
  (`LexerOracleTests`), the scan.l model on random inputs (`LexerFuzzTests`), and PostgreSQL itself
  (`OracleRunner fuzz lexer`, which needs the oracle and is not part of `dotnet test`).
  - The model (`GrammarTools/Flex/ScanLModel`) is a translation of scan.l's actions and must stay one: never
    change it to match the lexer. If the two differ, ask PostgreSQL (`OracleRunner parse --lex`).
  - `LexerFuzzInputs` has a `GeneratorVersion`: a change that gives other inputs for the same seed raises it, and
    `fuzz/lexer.pgo` is recorded again (then `trace` and `report --update-baseline`).
- A `\uXXXX` escape in a file written with the Write tool can arrive as the character itself (seen with U+2028,
  U+00A0, U+FFFD). Check such files, or write them from a Python script.
- The grammar oracle (GrammarTools) only screens and generates. Whatever it predicts, only the real oracle's
  answer is ever recorded or trusted; a difference between the two is a bug to find, on either side.
- In the trace and in GrammarTools a rule number is bison's table index: gram.output's rule number plus 1.
- **Bugs found on the way go to `bugs/`** (user, 2026-12-04): one file per bug, written when the bug is found.
  The folder is gitignored and exists on this machine only; `bugs/README.md` has the rules, the template and the
  index. It covers bugs in our code and tools and bugs in other software (PostgreSQL, .NET tooling, services).
  - Some may matter for security. For a bug in other software, committed files (docs, comments, test names, commit
    messages) describe the behaviour only as far as the parser must reproduce it, and say nothing about a possible
    security impact. This reading of "they might be CVEs" is Claude's; nothing is reported anywhere without the
    user.
  - Do not search public sources with a bug's description without asking.
- **Never run `git clean` here.** `refs/`, `artifacts/` (the planning and session backups), `bugs/` and any new, still
  untracked work would be deleted. Use `dotnet build --no-incremental` for a clean build.
- Multi-file heredoc commands in the Bash tool can fail on quoting: create source files with the Write tool, and run
  longer Python edits from a script file written with the Write tool. For C# edits use the Edit tool: a heredoc
  turns `\\t` into a real tab and breaks on `'('`.
- WSL commands: `wsl.exe -d Ubuntu-26.04 --exec bash -c '<script>'`. Without `--exec`, the outer shell expands the
  variables of the script first.
- Shell note: heredocs in the Bash tool collapse `\\` to `\`, though not reliably; write files that contain
  backslashes with the Write tool, and run Python edits that contain them from a script file.
- A `cd` in a Bash call persists. Stay in the repository root: a later relative path otherwise points elsewhere.
- A very long Bash command is not run on Windows ("too long to hand to the shell"). Write a long script or source
  file with the Write tool (not under `/tmp`) and run it with a short command.
- `dotnet format whitespace` moves the braces of `case X: { … }` blocks. A later text replacement must match the
  file as it is then: read the passage first.
- `dotnet run --no-build` of OracleRunner locks its Debug output, so a `dotnet build` during a long oracle run
  fails. Build with `-c Release` to check code meanwhile.

## C# 15 on the GA compiler (verified by `tests/Pg.Syntax.Smoke`)

- `closed` classes are implicitly abstract: write `closed partial class`, never `closed abstract` (CS9384).
  Exhaustive switches over their subtypes need no default arm, also through nested closed classes and from another
  assembly; a missing subtype is CS8509.
- A custom union is a `[Union]` struct implementing `IUnion`. A switch over a union value that may have no value
  needs a `null` arm (CS8655); without one, a valueless union throws `SwitchExpressionException`.
- Loops are labeled as `name:` on the line before the loop, then `break name;` or `continue name;`.
- The generator is netstandard2.0: no `System.Index`, so no list patterns or `^` there. It detects `closed` by token
  text and reads optionality from `NullableAnnotation`.

## Non-negotiables (from the plan)

- **100% syntax compatibility with PostgreSQL 19**, pinned to the tag `REL_19_0`, commit
  `5c839a2a08b9b87a349be97371fac6c5a2873b10` (re-pinned on 2026-12-03; the grammar files did not change).
  - Same accept/reject as `raw_parser()`, including the 94 check sites in gram.y actions and helpers (one of them,
    gram.y:19785, is dead code that no input reaches) and Bison's YYMAXDEPTH behaviour.
  - The first Error diagnostic equals PostgreSQL's (message, SQLSTATE, cursor position, detail, hint).
  - The real PostgreSQL oracle (built in WSL `Ubuntu-26.04`) is the ground truth, over any document.
- **Hand-written recursive descent.** No generated LALR tables and no flex/bison emulation in the product.
  - Every parse method's doc comment starts with `gram.y: <nonterminal>`.
- **v1 tree**: source-backed, read-only, full-fidelity, typed, immutable. No per-token heap allocations.
  - The editable Roslyn-style tree is a documented potential v2 only.
  - The public API never exposes storage (token indices, internal structs).
- **Stability**: linear time, no recursion over the tree in library code, no stack overflow, and no exception escapes
  except `OperationCanceledException` on cancellation. (Two limits, U, 2026-12-25: no memory even for the error, and a walker
  that may not or cannot start a thread.) This covers all SQL text and tree navigation; API misuse (null
  arguments, out-of-range spans, invalid registrations) throws the standard argument exceptions.
- `.pgo` golden files are written only by the OracleRunner tool; never hand-edit them.

## Reference checkouts (`refs/`, gitignored)

Each directory is an independent upstream clone, used as read-only reference material. Don't edit files inside them.

- `refs/postgresql` is on **master (20devel), not the target**. `refs/postgresql-19` is a worktree of it at the
  pinned commit: read REL_19 files there, or byte-exact with
  `git -C refs/postgresql show 5c839a2a08b9b87a349be97371fac6c5a2873b10:<path>`.
  - REL_19 differs from master in `gram.y` only by master's `JSON_TABLE … PLAN` clause.
  - `scan.l`, `parser.c`, `kwlist.h` and `psqlscan.l` are identical.
- `refs/roslyn`: dotnet/roslyn `main`, the architectural model (lexer, `SyntaxParser`, `LanguageParser`, red/green
  trees, the syntax generator).

### Where to look in PostgreSQL
- `src/backend/parser/gram.y`: the grammar (precedence block near the top; 59 live `%prec` uses; 743 nonterminals).
- `src/backend/parser/scan.l`: the lexer, to be reproduced exactly (longest match, junk rules, string forms, errors).
- `src/backend/parser/parser.c`: the `base_yylex` lookahead filter (NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, FORMAT_LA,
  UIDENT/USCONST with UESCAPE).
- `src/include/parser/kwlist.h`: 499 keywords with categories and bare-label flags.
- `src/backend/nodes/nodeFuncs.c` `exprLocation`: the error-position rules for action checks.
- `src/fe_utils/psqlscan.l`, `src/bin/psql/mainloop.c`: psql statement splitting.
- `src/pl/plpgsql/src/pl_gram.y`, `pl_scanner.c`: the PL/pgSQL phase (M10b).
- `src/test/regress/sql/*.sql` and `expected/*.out`: the main SQL corpus.

### Where to look in Roslyn
- `src/Compilers/CSharp/Portable/Parser/`: `Lexer.cs`, `SlidingTextWindow.cs`, `QuickScanner.cs`, `SyntaxParser.cs`
  (token stream, reset points, recovery), `LanguageParser.cs` (recursive descent, precedence climbing, stack guard).
- `src/Compilers/Core/Portable/Syntax/`: `GreenNode.cs`, `SyntaxNode.cs`, `SyntaxToken.cs`, `InternalSyntax/` (lists,
  builders, node cache).
- `src/Tools/CompilerGeneratorTools/Source/CSharpSyntaxGenerator/`: generating syntax nodes from a model.

## Environment

- .NET SDK `11.0.100` (GA, installed 2026-11-12), pinned in `global.json` with `rollForward: latestFeature` and no
  prereleases. C# 15 is the default LangVersion; `Directory.Build.props` sets it explicitly.
- NativeAOT publishing works on this machine (the MSVC toolchain is installed).
- **The machine is shared with other work of the user**, also in WSL, and can be out of memory or at full load without notice. Look at the
  free memory before running things in parallel, run the three parts of the tests one after the other if there are less than about
  6 GB, measure speed only when it is idle, and never stop a process that is not yours. With little memory the system also ends
  background commands of the session, so wait for CI with a short loop in the foreground.
- `PGSYNTAX_FUZZ_COUNT` and `PGSYNTAX_FUZZ_SEED` are read by several test classes: set them only for a run of one class.
- WSL `Ubuntu-26.04` has the .NET SDK 11.0.101 (installed by the user on 2026-12-25). `artifacts/session-tools/lin.sh '<filters>'` copies the
  working tree to `~/pgparser/repo` there, builds it and runs the tests on Linux. Do not build under `/mnt/c`: the `obj` folders would be
  shared with Windows. `Ubuntu-24.04` has only SDK 9. Linux arm64 only runs in CI.
- WSL `Ubuntu-26.04` has bison 3.8.2, flex 2.6.4, gcc 15, make, perl, pkg-config, readline, ICU and zlib, for the
  PostgreSQL oracle build. `Ubuntu-24.04` also exists, so always name the distro.
- The oracle builds are in WSL under `~/pgparser/{oracle,trace,capture}` (sources, install, cluster, logs; ports
  54319 to 54321, unix sockets only). They are disposable: `oracle build` recreates them from `refs/postgresql`.
  OracleRunner also runs on Linux itself, in `~/pgparser/repo` (`LocalLinuxHost`; tried on 2026-12-25 with `parse`, `fuzz parser` and
  `oracle stop`).
- Windows interop puts `/mnt/c/...` paths (PostgreSQL 18 bin, Strawberry Perl) on the WSL `PATH`; build scripts must
  sanitize `PATH`.
