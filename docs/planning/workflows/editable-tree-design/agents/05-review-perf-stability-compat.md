# editable-tree-design / review:perf-stability-compat

> Verbatim rendering of agent `a37adc38e3a6944b9` (phase: Review) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`05-review-perf-stability-compat.json`](05-review-perf-stability-compat.json). Review fixes from later agents are NOT applied here.

### defects (16)

#### defects [1]

**severity**: critical

**issue**:

The design claims incremental ≡ full (§10.3 L2/L3, §7.2 tail info, §10.1 EOF reuse). This is false when an unterminated block comment starts in the trailing trivia of the last top-level ';'.
- Trailing(';') absorbs that comment up to the end of the text. By §5.2 the boundary after that ';' is therefore 'clean', and it coincides with EOF's full start.
- scan.l reports 'unterminated /* comment' at the OUTER comment start: SET_YYLLOC appears only in the INITIAL {xcstart} rule (scan.l:443-479). scanner_yyerror quotes scanbuf+yylloc, i.e. everything from the comment start to the end of the text.
- So the diagnostic depends on text BEFORE EOF's full start. Yet it is stored in TailParseInfo and reused whenever a new clean boundary b at end-of-text aligns with the old EOF.
- Result: a stale, spurious or missing FirstError, which is the guarantee the whole project is built around.
- Requester-based ownership (§7.3) has the same flaw. Library warnings raised in a ';' trailing comment (lone surrogates) are stored in the NEXT statement, with offsets before its full start. They go stale when only the previous statement is reparsed.

**counterexample**:

(A) Spurious error.
- Old text 'SELECT 1; /* a SELECT 2;' (24 chars). The tail holds 42601 'unterminated /* comment at or near "/* a SELECT 2;"', cursor 11, offset -14 relative to EOF.
- Insert '*/' at 15, giving 'SELECT 1; /* a */SELECT 2;'.
- Blender: dirty={S0}. S0' ends at 17, which is < Map(24)=26. S1' ends at b=26, a clean boundary. Unmap(26)=24 is the old EOF full start, and CleanBefore_old(EOF) holds.
- So the old EOF and TailParseInfo are spliced in, and FirstError 42601 is reported at offset 12. Parse(new text) has no error.

(B) Missing error.
- Old text 'SELECT 1; /* a */ SELECT 2; /* b */ SELECT 3;' (45 chars, no diagnostics).
- Delete the first '*/' (offsets 15-16). The nested '/* b */' now keeps the outer comment open to EOF. PostgreSQL reports 'unterminated /* comment at or near "/* a  SELECT 2; /* b */ SELECT 3;"' at cursor 11.
- The blender reparses only S0 (b=43, Unmap(43)=45 = old EOF full start) and reuses the old empty TailParseInfo, so FirstError = null.

**fix**:

- Strengthen §5.2: a ';' whose trailing trivia contains an unterminated block comment is never a clean boundary (ExitClean=false). The same applies when the comment ends at a U+0000.
- With that rule, such an old EOF is never CleanBefore_old, and a new b at such a ';' is never a splice point. The run is then reparsed through EOF.
- Reuse the old EOF and TailParseInfo only together with a reused statement immediately before it.
- Make diagnostic ownership location-based. Store each diagnostic in the statement (or tail) whose full span contains the text that produced it. Its key may still point past that span; §7.4 normalizes it.
- Add both counterexamples to the §10.4 gate, plus 'insert or delete a U+0000 inside a trailing comment'.

#### defects [2]

**severity**: major

**issue**:

§10.1 builds the dirty set only from RawStatements, so EOF is never dirty. EOF's leading trivia holds the blank lines and comments after the last statement, and its trailing trivia holds the text after U+0000.
- An edit that lies entirely in EOF's trivia, more than 2 characters past the last statement's full end, produces no dirty run. The 'new root' is then the old root, and ToFullString no longer equals the new text (G1) or Parse (G3).
- The same gap affects Reparse() and WithChangedText on unverified trees. WithSlots dropped the root's TailParseInfo, and these paths never rebuild it, so their results are not verified. That contradicts §7.5 and §8.4.
- Roslyn avoids this: ExtendToAffectedRange clamps the change into the tree, and FindToken returns the EOF token (Blender.cs:111-143).

**counterexample**:

- Text: 'SELECT 1;' followed by three LFs. The first LF is the ';' trailing trivia. EOF's full start is 10, and its leading trivia is the other two LFs.
- Type 'S' at offset 12. The dirty set is the statements meeting [10,12], which is empty.
- The result keeps the old EOF. The typed text is missing, and so is its 'syntax error at or near "S"'.
- Typing inside a final '-- note' line, or anywhere after a U+0000, behaves the same way.

**fix**:

- Treat EOF as pseudo-statement m in §10.1.
- EOF is dirty when any of these holds:
  - its full span (closed at the text end) meets [r.Start-2, r.End];
  - the root lacks TailParseInfo;
  - in an unverified tree, the last statement is untrusted.
- Restart from the last clean boundary before EOF.
- Add three cases to the parity gate: appending below blank lines, editing a trailing comment, and editing after U+0000.

#### defects [3]

**severity**: major

**issue**:

Reparse(), Verify() and WithChangedText on unverified trees (§7.6, §10.1) restart a dirty run at FullStart(S_k) of the current tree. Their dirty set is 'untrusted ∪ annotated', so a trusted predecessor's ';' keeps the trailing trivia it was given against its ORIGINAL successor.
- §5.3 Trailing(';') takes whitespace and comments, including /* */, up to the first EOL or the next token.
- If an edit gives S_k leading trivia that this rule would absorb, the 'reparsed' tree splits the gap differently from Parse(text). G3 and validator rule 7 then fail.
- Every later incremental version inherits the non-canonical split.
- The r.Start-2 rule covers this case only for text changes on verified trees.

**counterexample**:

- t = Parse('SELECT 1;SELECT 2;').
- Edit: give S1's first token the leading trivia BlockComment('/* c */') + Space. The text becomes 'SELECT 1;/* c */ SELECT 2;'.
- Reparse(): dirty = {S1}, CleanBefore(1) holds, and the restart is at offset 9. Result: S1'.Leading = '/* c */ ', while S0's ';' keeps Trailing = ''.
- Parse(text): S0's ';' has Trailing = '/* c */ ' and S1.Leading = ''.
- The two trees are not structurally equal.

**fix**:

- Whenever a dirty run starts at k > 0 in a tree that is not a fresh parse, also mark S_{k-1} dirty, unless its last token's trailing trivia ends with an EndOfLine. This is the same conservative behaviour the -2 look-back gives text edits.
- Equivalent alternative: restart at the start of S_{k-1}'s ';' and rebuild that token.
- Add tree-edit cases that insert or remove leading trivia at statement starts to the Reparse parity gate.

#### defects [4]

**severity**: major

**issue**:

The trust rule (§7.5) is decided on green kinds. Condition (b) needs the predecessor to end with a present ';', with a bracket stack that is 'simulated only over untrusted statements' from green tokens.
- Edited trees can hold trivia or tokens that do not re-lex the way the tree says. For example:
  - a LineComment placed directly before the next token (the factory forbids CR/LF, but nothing forces an EOL after the comment);
  - an unterminated MultiLineCommentTrivia, InvisibleTextTrivia (U+0000) or SkippedTextTrivia copied in from another tree.
- In the actual text, the 'present ;' or the whole trusted statement is then comment text or invisible. The statement's stored diagnostics are still reported as exact. This contradicts 'Why the rule is exact' and the §20.5 gate.
- ToSql has the mirror problem. Its re-lex finds the mismatch, but inserting a space cannot repair a '--' comment, so it throws InvalidOperationException on an ordinary edit.

**counterexample**:

- Parse('SELECT 1;' LF 'SELECT 1/;' LF). S1 carries 42601 'syntax error at or near ";"'.
- Edit: root.ReplaceToken(S0.Semicolon, semi.WithTrailingTrivia(SyntaxFactory.LineComment("-- c"))). The text becomes 'SELECT 1;-- cSELECT 1/;' LF.
- S0 is untrusted, but it ends with a present ';' and an empty simulated stack. S1 is self-contained and its base is unchanged, so S1 is trusted and its 42601 is reported.
- Parse(text) has no diagnostics, because S1 is comment text.

**fix**:

Make the trust walk lexical.
- For each maximal untrusted run, write its text and re-lex it with the real lexer and filter, starting from the preceding trusted boundary. This costs O(untrusted text), the same as the current simulation.
- The next statement is trusted only if the re-lex meets all of these:
  - it ends exactly at that statement's full start;
  - it is in INITIAL with an empty bracket stack;
  - it ends right after a present ';' token;
  - no U+0000 and no unterminated comment occurred.
- Give ToSql and SyntaxEditor(ensureLexicalSafety) one more fix-up before they throw: insert an EndOfLine after a '--' comment that is followed by a token on the same line.

#### defects [5]

**severity**: major

**issue**:

§15.1 keys embedded trees by (green body token identity, language, options) and lets 'identical bodies share one parse'. A PL/pgSQL compile, however, depends on the routine context the plan already passes to the plugin:
- the namespace from RoutineSignature and the trigger kind;
- OUT parameters and polymorphic substitution;
- SET items such as plpgsql.variable_conflict.
Two things make the cache return trees and diagnostics computed for a different signature or a different function:
- the body green survives signature edits, because ReplaceNode on the parameter list does not touch it;
- short bodies (≤ 42 chars including trivia) are shared process-wide through the tier-1 token cache.
ParseIncremental (§15.5) has the same hole.

**counterexample**:

- CREATE FUNCTION f(a int) RETURNS void LANGUAGE plpgsql AS $$BEGIN a := 1; END$$;
- Rename the parameter a to b in the signature only. The body token instance is unchanged, so the cache hits.
- The cached PL/pgSQL tree therefore lacks '"a" is not a known variable'. That error comes from pl_gram.y (stmt_execsql -> word_is_not_variable) and is raised by the validator.
- Likewise, f(a int) and g(b int) with this identical 21-character body share one tier-1 token and therefore one parse.
- A RETURN-with-value body under OUT parameters behaves the same way ('RETURN cannot have a parameter in function with OUT parameters').

**fix**:

- Key embedded entries by (body token, language, options, RoutineContext fingerprint).
- Compute the fingerprint from the host statement's signature greens: parameter names, modes and types; the return clause; trigger-ness; and the relevant SET items.
- Alternative: key by the enclosing RawStatement green together with the token.
- Call ParseIncremental only when the fingerprint is unchanged.
- Remove 'identical bodies share one parse' unless the contexts are equal.

#### defects [6]

**severity**: major

**issue**:

The per-statement cap (§7.3, conflict #18) keeps 'the first N diagnostics by key, never dropping anything keyed at or before the statement's first Error'.
- Reachability is a global property: it depends on whether an EARLIER statement has an Error.
- So a statement without an Error can drop NOTICE/WARNINGs that PostgreSQL emits and that the oracle compares (G2).
- This reintroduces the prior tree review's defect 'MaxDiagnostics cap conflicts with NOTICE/WARNING equality', which the plan had already fixed.

**counterexample**:

- A generated CREATE TABLE has 200 column names of 64 bytes or more and no error.
- PostgreSQL emits 200 NOTICE 42622 'identifier ... will be truncated to ...'.
- With MaxDiagnosticsPerStatement < 200, fewer are stored, and the NOTICE list no longer equals the oracle's.

**fix**:

- Never cap NOTICE/WARNING; their number is already bounded by the token count.
- Cap only Errors after the statement's first Error, and library-only diagnostics after it.
- Apply the same rule to the view's MaxDiagnostics: it never drops a NOTICE/WARNING keyed before FirstError, and drops none of them when there is no Error.

#### defects [7]

**severity**: major

**issue**:

§14 makes psql script mode the default for .sql editors and maps didChange to SourceText.WithChanges -> WithChangedText. Several parts of the design do not fit that mapping:
- WithChangedText is defined for a single Default-mode SyntaxTree; §10.1 falls back to Parse for other modes.
- Script segments are separate SyntaxTrees.
- Segment-granular incremental reparse is scheduled for M11.
- M9 already ships the LSP host and claims the keystroke targets.
In the default editor configuration, therefore, every keystroke from M9 to M11 re-splits and reparses the whole script, and whole-document features re-materialize red nodes.

**counterexample**:

- A 10 MB .sql file is open in the M9 reference LSP host.
- Each keystroke costs a full psql split plus a full parse: about 200 ms at 50 MB/s.
- The stated targets are p50 < 0.5 ms and p99 < 2 ms.

**fix**:

Choose one of two options:
- make Default mode the LSP default until M11; or
- move segment-level reuse into M9.
Segments are independent raw_parser units with base 1, so segment-level reuse means:
- re-run the psql splitter from the segment containing r.Start-2 until it reaches an aligned segment start whose complete psql state is equal (see the next defect);
- then run the statement blender inside the changed segments.
In either case, add a script-level container with WithChangedText to the LSP mapping.

#### defects [8]

**severity**: major

**issue**:

§10.5 reuses a segment at an aligned start whose psql entry state is equal, and defines that state only as 'normal or COPY data'. psql's sent buffers and its splitting also depend on:
- the variable environment: :var interpolation, fed by \set, \unset, \gset and \getenv;
- the \if/\elif/\else conditional stack, because inactive branches are not sent (mainloop.c cond_stack, psql_scan_set_passthrough);
- SINGLELINE, where a newline terminates the statement (mainloop.c:421).
Editing a meta-command line therefore changes later segments without touching their text.

**counterexample**:

- Script: '\set t foo', then 'SELECT * FROM :t;'.
- Change line 1 to '\set t select'.
- Segment 2 is aligned and its entry state is 'normal', so it is reused with no diagnostics.
- psql now sends 'SELECT * FROM select;', which is a syntax error at or near "select".
- Toggling '\if false' to '\if true' around 'SELECT 1 +;' has the same effect.

**fix**:

- Define the segment entry state as (lexer/COPY state, conditional stack, SINGLELINE/SINGLESTEP, hash of the values of the variables the segment reads).
- Record which variables each segment reads.
- An edit to a state-changing meta-command invalidates every later segment whose dependencies changed.
- Add random edits of \set and \if lines to the script parity gate.

#### defects [9]

**severity**: minor

**issue**:

§5.1 claims transient memory of O(largest statement + 16 KB). A window ends only at a ';' where the bracket stack is empty AND psql begin-depth is 0, which breaks that claim:
- An unmatched '(' or '[' keeps every later window open to EOF. That is the normal state while typing.
- psql's begin heuristic (psqlscan_track_identifier) increments begin_depth for any bare 'begin' at paren depth 0 in a CREATE FUNCTION/PROCEDURE statement. This can leave begin-depth > 0 for the rest of a valid file, even in Default mode, where psql semantics do not apply at all.
- Compact() runs 'per completed statement'. If it shifts the live suffix, each call costs O(window).

**counterexample**:

- A 100 MB dump has 'CREATE FUNCTION f() RETURNS int LANGUAGE sql SET search_path = begin RETURN 1;' near the top. psql begin_depth stays 1 until a bare END appears, so the window runs to EOF: roughly 16 B x 25M tokens = 400 MB of TokenData.
- 500k one-line statements in a 16 KB window: shifting about 4k live entries per statement adds up to about 32 GB of memmove.

**fix**:

- In Default mode, end windows on the bracket stack only.
- Compact amortized: use a ring buffer, or compact only when the dead prefix is at least as large as the live part.
- Document memory as O(largest run + 16 KB).
- Benchmark the unmatched-bracket case for memory as well as time.

#### defects [10]

**severity**: minor

**issue**:

The keystroke contract (§8.5 'O(relexed + reparsed text + log m)'; §19 p50 < 0.5 ms) leaves out per-version work that the design itself requires:
- The PG cursor code-point index is an O(n) count per 4K block, per SourceText. Block alignment shifts after every insertion, so it cannot be reused.
- The line map costs O(lines) per version.
- The rope has no segment-count reduction. Roslyn's CompositeText reduces from 64 to 32 segments.
- TokenWindow lexes at least 16 KB ahead, even for a 100-byte dirty statement.
- The lint suppression map, outline and folding are O(n) per tree.

**counterexample**:

- A 10 MB script where LSP publishes diagnostics after each change: rebuilding the code-point index scans 20 MB (about 1–2 ms) before a single PgCursorPosition exists.
- After thousands of edits, an unreduced rope makes the indexer and CopyTo O(#edits).

**fix**:

- Make the code-point index line- or chunk-based and incremental, like the line map. Alternatively, derive PgCursorPosition lazily from line-level counts.
- Adopt Roslyn's segment reduction for ChangedText.
- Size incremental windows to the dirty run.
- Cache suppression intervals, outline and folding per green RawStatement.
- Add these costs to the doubling and keystroke benchmarks.

#### defects [11]

**severity**: minor

**issue**:

§4.5 lists N among the StringToken forms. But core_yylex lexes N'...' as TWO tokens: the NCHAR keyword spelled 'N' or 'n' (scan.l {xnstart}: yyless(1)), then SCONST. gram.y parses the pair as ConstTypename Sconst: 2 shifts and CoreTokenCount 2. Either modelling choice has a problem:
- As one token, the LR accounting, CoreTokenCount and RaiseIndex keys are off by one.
- As two tokens (the correct model), the §13.2 hard constraints do not stop the formatter or NormalizeWhitespace from separating them, and that changes meaning.

**counterexample**:

- SELECT N'abc'; under NormalizeWhitespace's keyword-literal spacing becomes SELECT N 'abc';
- The lone N now lexes as IDENT n. The typed literal's type becomes n instead of bpchar, so Semantic equivalence and G9 fail.

**fix**:

- Model N'...' as NcharKeyword (text N or n, no trivia) followed by a string token.
- Remove N from the StringToken forms.
- Generate a 'must not separate' pair (NCHAR spelled N/n before a quote).
- Enforce that pair as a hard constraint in the formatter, NormalizeWhitespace and ToSql.

#### defects [12]

**severity**: minor

**issue**:

The §12.6 NeedsSeparator rule list, which the generator implements, has gaps, and the formatter has a related one:
- It omits '"' followed by '"': two adjacent quoted identifiers merge through scan.l's xddouble rule.
- It has no psql-output rule for ':' followed by a variable_char, a quote, a double quote or '{'. psql interpolates these in script mode.
- §13.2 IdentifierCase.Lower does not say ASCII-only, while downcase_identifier folds only A-Z in UTF-8.

**counterexample**:

- SELECT "a" "b" (column a, bare alias b) printed compactly becomes SELECT "a""b": one column named a"b.
- arr[1 : n] printed as arr[1:n] makes psql interpolate :n.
- SELECT ÄBC lowered with ToLowerInvariant becomes äbc, which is not the column Äbc.

**fix**:

- Add the dquote-dquote rule, including U&"..." followed by ".
- Add a psql-output profile for ':' adjacency.
- Specify ASCII-only case folding for IdentifierCase.
- Extend the exhaustive pair test with quoted identifiers and psql variables.

#### defects [13]

**severity**: minor

**issue**:

CompleteStatement computes MaxLrAboveBase as checked((ushort)(_maxLr - s.LrBase)).
- Nothing in the design caps _maxLr once HitLrLimit is set, and recovery keeps parsing nesting beyond YYMAXDEPTH on the large stack.
- Unless the hard depth cap is below 65,535 + base, the checked cast throws OverflowException out of Parse.
- That violates G5: parsing never throws because of its input.

**counterexample**:

- Input: SELECT followed by 70,000 '(' then 1 then 70,000 ')'.
- Memory is exhausted at state 10,000, and recovery continues to a depth of about 70,000 on the 256 MB stack.
- The checked ushort cast then overflows.

**fix**:

- Saturate MaxLrAboveBase at YYMAXDEPTH, or stop LR accounting after HitLrLimit.
- Never use checked arithmetic on input-derived quantities.
- Add this input to the depth suite.

#### defects [14]

**severity**: minor

**issue**:

Parse info depends on options:
- BackslashQuote changes the E'' errors;
- StopAtFirstError changes the tail;
- MaxDiagnosticsPerStatement changes the stored lists.
Yet IsVerified is 'decided structurally':
- SyntaxTree.Create(root, options) and WithRoot call any parsed root verified;
- the trust rule reuses statements moved between trees that were parsed with different options.

**counterexample**:

- Parse the text SELECT E'\'' with BackslashQuote = Off. scan.l raises 22P06 'unsafe use of \' in a string literal'.
- SyntaxTree.Create(thatRoot) with default options reports this error as exact.
- Parse(text) with default options (SafeEncoding, UTF-8) reports nothing.

**fix**:

- Store a fingerprint of the result-affecting options in StatementParseInfo and TailParseInfo.
- IsVerified and the trust rule both require that fingerprint to equal the tree's options.
- Create and WithRoot with different options produce unverified trees.

#### defects [15]

**severity**: minor

**issue**:

§16 omits these algorithms:
- LintDriver;
- SyntacticScopes (FindDefinition, FindReferences, RenameLocal);
- DocumentOutline and Folding;
- GetSelectionRanges and TryGetMatchingToken;
- completion;
- EmbeddedSource/BodyEncoder composition.
All of them walk scope or node nesting that can reach about 3,300–10,000 levels, or 1M for left-associative chains.
Separately, 'nested hops bypass the semaphore' needs a nesting marker that flows into tasks:
- a hopped callback can block on thread-pool work that itself hops, and that work needs fresh permits;
- once all ProcessorCount permits are held by waiting hops, the process deadlocks.

**counterexample**:

- A recursive FindReferences over 3,329 nested scalar subqueries (the measured maximum), with frames of about 300 B, uses about 1 MB of stack. It overflows the §20.15 1 MB test thread.
- A lint rule that runs Parallel.ForEach over subtrees inside a walker hop deadlocks on a 32-core machine once 32 outer hops are waiting.

**fix**:

- Add these algorithms to §16 as explicit-stack implementations, with 1 MB-thread tests.
- Carry the 'already on a large stack' marker in an AsyncLocal.
- Never block on a permit while holding one; fall back to an unbounded hop or to the iterative alternative.

#### defects [16]

**severity**: minor

**issue**:

Two budgets rest on the same assumption of about 6.5 characters per token:
- the 10 B/char allocation estimate (65 B per token);
- the 50 MB/s throughput floor (130 ns per token).
Typical DML runs at 3–5 characters per token, trivia included. At that density the same per-token costs give:
- 13–22 B/char, above the 12 B/char ceiling;
- 23–38 MB/s, below the floor.
The targets contradict each other before anything is measured.

**counterexample**:

- 'SELECT a.b, c FROM t WHERE x = 1;' is 33 characters and 13 tokens (2.5 chars/token).
- At 65 B/token that is about 26 B/char; at 130 ns/token it is about 20 MB/s.

**fix**:

- Measure characters per token for each corpus at M1.
- State the budgets per token, and derive the per-character targets per corpus.
- Then either re-derive the 12 B/char ceiling and the 50 MB/s floor consistently, or reduce the per-token cost (node-cache hit rate, nonterminals per token).


### verdict

Not ready to freeze: fix the critical defect and the seven majors before the M2 API review. The statement-granular architecture itself holds.

**Confirmed sound**, by read-only checks against scan.l, parser.c, gram.y, psqlscan.l and Roslyn:
- **Lexical barrier:** no flex rule crosses a ';'. The base_yylex look-ahead (FORMAT, NOT, NULLS, WITH, WITHOUT, UIDENT, USCONST) reads at most the ';' itself.
- **Look-back:** Trailing(';') reads at most 2 characters past its stop, so the r.Start-2 look-back is enough, CRLF merges included.
- **Unterminated tokens:** unterminated strings, quoted identifiers and dollar quotes are tokens, so they leave no clean boundary after them.
- **BEGIN ATOMIC:** exact. Clean boundaries are parser-level top-level ';', and a routine_body_stmt_list ';' never ends a RawStatement. An edit that opens or closes a body is reparsed until an aligned boundary.
- **LR bases:** 1 for the first statement and 3 after it, matching parse_toplevel/stmtmulti, whose actions contain no checks.
- **LrOk:** correct if 'fits' means base + MaxLrAboveBase <= YYMAXDEPTH - 1, because Bison exhausts when the 10,000th state is pushed.
- **Other facts:** the 13 AS_LABEL keywords, the RoleSpec rule and the precedence table are correct.
- **Concurrency:** red creation, weak lists, value caches and the lossy shared caches are race-free and bounded as specified.

**Refuted:**
- **Incremental ≡ full** fails in three cases:
  - an unterminated /* in the last ';' trailing trivia gives a stale, spurious or missing FirstError (critical);
  - edits confined to EOF trivia;
  - Reparse on edited trees, whose trivia split is not canonical.
- **Trust-rule exactness** fails for edited trivia.
- **NOTICE equality** fails under the per-statement cap.
- **Embedded-cache correctness** fails after signature edits.
- **Script mode**, the editor default, has neither the latency nor the correctness story: no incremental reparse before M11, and its planned entry state ignores psql variables and \if.

The minor defects can be folded into M1/M2 work.
