# pgparser-crosscut-design / review:tree

> Verbatim rendering of agent `af1f822678cc21ab4` (phase: Review) from workflow run `wf_15eeea19-233`.
> Raw result: [`06-review-tree.json`](06-review-tree.json). Review fixes from later agents are NOT applied here.

### defects (21)

#### defects [1]

**severity**: critical

**issue**:

PgLocation, the port of exprLocation, and any other recursion over the CST during parsing are outside the LR-depth stack proof. Bison reduces left-associative chains eagerly, so LR depth stays tiny while the CST's left spine is O(n) deep. MaxBracketDepth is 1, so neither preselection nor EnterRecursion/large-stack retry applies. PG's own exprLocation (nodeFuncs.c:1667-1676) recurses on lexpr without check_stack_depth.

**counterexample**:

Input: (SELECT 1 ORDER BY 1) ORDER BY 1 followed by 100 000 × '+1'. PG raises 42601 'multiple ORDER BY clauses not allowed', cursor 32 (exprLocation of the first SortBy reaches the leftmost '1'); its C recursion needs roughly 3 MB, under the 8 MB stack. A recursive C# PgLocation over a 100k-deep left Binary spine needs well over 5 MB. That overflows the default 1-1.5 MB .NET stack and is an uncatchable StackOverflow, i.e. a process crash.

**fix**:

Make PgLocation iterative: loop down the lexpr / first-located-member spine. Ban recursion over SyntaxNode in Parser/Checks code with an analyzer or test. Add this vector. Document that PG itself crashes for far deeper chains: such inputs are out-of-domain, and our answer is the iterative exprLocation result.

#### defects [2]

**severity**: critical

**issue**:

§4.2 claims RD 'naturally' runs a completed construct's checks before the caller sees the unexpected token, matching default reductions. That is false wherever bison has an explicit error entry. The REL_19 automaton (bison 3.8.2 report) has 181 %nonassoc error entries, for comparison operators, BETWEEN/IN/LIKE/ILIKE/SIMILAR/NOT_LA, IS, ISNULL and NOTNULL. Bison takes them before any default reduction, so enclosing reductions and their checks never run.

**counterexample**:

(SELECT 1 ORDER BY 1) ORDER BY 1 < 2 < 3: state 3430 (a_expr '<' a_expr •) has "'<' error (nonassociative)", so PG reports 42601 'syntax error at or near "<"', cursor 38. A precedence-climbing loop that just stops at the second '<' and returns lets sortby and then select_no_parens complete. insertSelectOptions then fires first: 'multiple ORDER BY clauses not allowed', cursor 32.

**fix**:

Report nonassoc violations inside the operator loop at detection, before returning. General rule: at lookahead t, the RD reports at the innermost construct whose bison state has no default reduction for t (explicit error or shift-only state). It must not complete enclosing constructs or run their checks first. GrammarTools emits the (state, token) explicit-error table and the check-bearing productions above each entry. Add oracle vectors of the form <check construct> + nonassoc chain.

#### defects [3]

**severity**: critical

**issue**:

The large-stack retry and the SqlSyntaxWalker hop run code on 'new Thread(...)' with no exception contract. An unhandled exception on any .NET thread terminates the process, which breaks 'no exception escapes' and the stability goal.

**counterexample**:

A deep input (MaxBracketDepth > 200, so preselected) parsed with a CancellationToken that fires during the parse: OperationCanceledException is thrown on the worker thread and kills the process. Other triggers: OutOfMemoryException or ThreadStartException from Thread.Start when reserving 256 MB / 64 MB fails (32-bit, constrained containers); internal exceptions under ThrowOnInternalError; user visitor exceptions on walker hop threads.

**fix**:

Catch everything in the worker, capture an ExceptionDispatchInfo, Join, and rethrow on the caller. Treat Start failures as 'no large stack', giving StatementTooDeep. Never retry twice: insufficient stack on the large thread also gives StatementTooDeep. Release the semaphore in finally and make the wait cancellable. Never return a parser instance to the [ThreadStatic] cache after an exception.

#### defects [4]

**severity**: major

**issue**:

LR overflow at a goto push is reported at 'the current lookahead'. But REL_19 has 34 consistent states that perform an ε-reduction without reading a lookahead: 12 ConstraintAttributeSpec, 5 opt_indirection, 3 OptRoleList, 3 ColQualList, routine_body_stmt_list, OptSchemaEltList and others. One of them, state 3387 'c_expr: (' a_expr ')' • opt_indirection', lies on the main nesting cycle. There yylloc is still the last shifted token.

**counterexample**:

Input: 'SELECT ' + 9994×'(' + '1' + 9994×')'. Stack height is 3+N after the parens, 4+N at '1' and 5+N at the first ')'. Then state 3387 pushes the ε opt_indirection to 6+N = 10000 before the next ')' is read. PG: 42601 'memory exhausted at or near ")"' at the FIRST ')', cursor 10003. The design's LrReduce→OnLrOverflow(atShiftedToken:false) reports the second ')', cursor 10004. N = 9993 is accepted.

**fix**:

Give LrReduce the same Trigger (LastShifted/Lookahead) analysis as checks, derived from gram.output, and list the 34 states. Add the N=9993 and N=9994 vectors.

#### defects [5]

**severity**: major

**issue**:

Checks are gated by node-level ContainsMissing. Bison reduces a check's production as soon as that production is complete, regardless of missing tokens in enclosing constructs. RD nodes often merge several productions (lists inside statement nodes, fixed-shape type nodes), so a node-level gate suppresses PG's first error.

**counterexample**:

Input: CREATE TRIGGER t BEFORE INSERT OR INSERT ON (truncated). States 4019 and 5239 are consistent, so the TriggerEvents check fires before ON is even read. PG: 'duplicate trigger events specified at or near "INSERT"', cursor 35. If TriggerEvents is a separated list inside CreateTriggerStatementSyntax and the check is gated there, ContainsMissing (missing relation, EXECUTE, …) suppresses it. FirstError then becomes 'syntax error at end of input', cursor 44. Same with 'SELECT 1::float(0)[' (PG: 22023 precision error, cursor 17, from consistent state 3485) if typmod and array bounds share a node.

**fix**:

Run each check at the RD point equivalent to its production's reduction. Gate only on missing or skipped tokens within that production's RHS. Add truncated-input vectors per check site: <construct> + EOF and <construct> + one junk token.

#### defects [6]

**severity**: major

**issue**: The trigger policy is path-dependent within one production, so 'derive the policy per production' is insufficient.

**counterexample**:

Production 'TriggerEvents: TriggerEvents OR TriggerOneEvent'. After OR INSERT/DELETE/TRUNCATE the chain is consistent (states 4019→5239), so the trigger is LastShifted: 'at or near "INSERT"', cursor 35. After OR UPDATE, state 4021 reads a lookahead to test for OF, so the trigger is Lookahead: 'CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON …' reports 'at or near "ON"', cursor 42. The same holds after UPDATE OF cols.

**fix**:

Key the policy by (production, state in which the last RHS terminal was shifted), i.e. per RD alternative or call site. Pass it from the code path that consumed the last token. GrammarTools emits it per alternative and flags goto chains that depend on call context.

#### defects [7]

**severity**: major

**issue**:

The memoized 'look into nested groups' decisions (for example, whether ((… begins a select_with_parens) are evaluated before any LrPush. If they are computed recursively, their depth is the bracket depth of the input, which is not bounded by YYMAXDEPTH. This contradicts the plan's 'single pass, no scan-ahead' ParseParen.

**counterexample**:

Input: 'SELECT ' + 10^7×'(' + '1' + 10^7×')'. PG fails at the 9 997th '(' with 'memory exhausted at or near "("', cursor 10004. The recursive decision at the first '(' descends 10^7 levels. That overflows even the 256 MB stack, or ends in StatementTooDeep, never PG's error.

**fix**:

Compute bracket-group properties iteratively, bottom-up over the lexer's matching-bracket tree in one O(n) pass. Alternatively, cap any look-into-group at YYMAXDEPTH levels, or keep the plan's single-pass ParseParen.

#### defects [8]

**severity**: major

**issue**:

SyntaxKind values are computed: node kinds are 2000+ in name order and keyword kinds are 1000 + kwlist index. Enum constants are compiled into consumer IL, so every node addition or PG keyword insertion silently changes the meaning of already-compiled consumer code. Roslyn uses explicit, never-reused values (e.g. SyntaxKind.cs: ClosedKeyword = 8453).

**counterexample**:

Adding AlterFooStatementSyntax renumbers every node kind after it alphabetically. A consumer compiled against v1 with 'case SyntaxKind.SelectStatement:' now matches a different kind at run time. A PG 20 kwlist insertion shifts all later keyword kinds in the same way.

**fix**:

Check in an append-only kind manifest with explicit values and have the generator consume it. Make renumbering or removal a generator error (obsolete instead of deleting). Keep keyword kinds independent of kwlist order.

#### defects [9]

**severity**: major

**issue**:

Lazy trivia positions are recomputed on every call: FullSpan rescans a trailing-trivia run, and a missing token's FullStart(Before) walks back over skipped runs. Repeated ancestor queries make the public API quadratic, whereas Roslyn green widths make these O(1).

**counterexample**:

Input: 'SELECT NOT NOT … NOT x' (5 000 NOTs, valid; LR depth about 5 003) followed by '-- ' + a 10 MB comment. All 5 000 nested nodes end at x, and each FullSpan.End rescans x's 10 MB trailing trivia, so one FindToken/FindNode descent costs about 5·10^10 char reads. Likewise, 5 000 missing ')' with Before = EOF after a 10^5-token skipped region each walk back over the region. SyntaxTriviaList Count and the indexer are O(gap), so 'for (i < Count) list[i]' over 10^6 newlines is quadratic.

**fix**:

Lazily build per-tree int[] tables in one O(n) pass, published with Interlocked: trailing-trivia end and previous-present-token / full start per raw token. Materialize a gap's trivia items on first indexed access. Add doubling tests for API calls, not only for parsing.

#### defects [10]

**severity**: major

**issue**:

psql's sent buffer is not always a substring of the script, so Parse(text, span) cannot reproduce psql/PG cursor positions for transformed segments.

**counterexample**:

Script 'SELECT 1\; SELECT 2 +;'. psqlscan.l's backslash-semicolon rule emits only ';', so the server receives 'SELECT 1; SELECT 2 +;' and reports 'syntax error at or near ";"', cursor 21. A span over the original text contains the backslash, which our lexer turns into an {other} token: 'syntax error at or near "\"', cursor 9. ':var' and ':'var'' interpolation have the same problem.

**fix**:

Represent a segment as (sent buffer, offset map back to the script). Parse the buffer and map positions back through the offset map. Use Parse(text, span) only for verbatim segments.

#### defects [11]

**severity**: minor

**issue**:

StopAtFirstError cuts at the first parser error in RD detection time. It ignores lexer diagnostics keyed earlier, and suppression rule 4 means a LexError token never stops the parse.

**counterexample**:

Input: 'SELECT NOT 123abc, 1 2'. PG raises 'trailing junk after numeric literal' during NOT's read-ahead. RD continues past the LexError token and cuts only at '2'. Diagnostics then has 2 entries instead of 1, and parsing is not O(prefix).

**fix**:

Cut when the cursor reaches the earliest precomputed lexer-diagnostic trigger index or a parser error, whichever key is smaller. Document that lexing stays O(n).

#### defects [12]

**severity**: minor

**issue**:

Generator pitfalls. ToDisplayString(FullyQualifiedFormat) drops nullable-reference annotations: Roslyn SymbolDisplayFormat.cs:137-144 sets only EscapeKeywordIdentifiers|UseSpecialTypes. Emit.Aggregates combines the full nodes.Collect(), so any slot edit regenerates SyntaxKind, facts and visitors. Microsoft.CodeAnalysis.CSharp 4.14 has no SyntaxKind.ClosedKeyword.

**counterexample**:

'public partial ExpressionSyntax? Alias { get; }' is modelled as required, so the generated constructor asserts or computes first/last from null. Editing one slot in one node invalidates 100k+ lines of aggregate output. A PGSG rule requiring 'closed' categories cannot be written against the 4.14 API.

**fix**:

Use IPropertySymbol.NullableAnnotation, or add IncludeNullableReferenceTypeModifier. Project nodes to an equatable (Name, Kinds, Base, IsCategory) model before Collect. Reference the Roslyn version that matches the SDK's compiler, or test the modifier by token text. Add a snapshot test for an optional node slot.

#### defects [13]

**severity**: minor

**issue**:

The p(j) formula misses the third token of a UESCAPE triple when the merge fails, and the CST token shape for failed merges is unspecified.

**counterexample**:

Input: SELECT 1 U&'x' UESCAPE 'abc. PG reads the third token during the fetch of the U& token and raises 'unterminated quoted string at or near "'abc"', cursor 24. With p(j)=j (j−1 is UESCAPE, not a trigger) the key is (i+2, 0), so the syntax error at the U& token, key (i, 1), sorts first.

**fix**:

Set p(i+1)=p(i+2)=i whenever token i is UIDENT/USCONST and i+1 is UESCAPE, regardless of merge success. Specify a 3-token CST for failed merges, and key 'UESCAPE must be followed…' and 'invalid Unicode escape character' at i.

#### defects [14]

**severity**: minor

**issue**:

The MaxDiagnostics cap conflicts with contract 3 (pre-FirstError NOTICE/WARNING equality) and does not bound memory. CursorPosition is an O(n) scan per diagnostic when the text contains surrogates.

**counterexample**:

Input: 'SELECT ' followed by 1 001 64-character identifiers and then a syntax error. That gives 1 001 NOTICEs before FirstError, so a cap of 1 000 must break either contract 3 or the 'never drops the first' rule. 10^6 junk statements allocate about 200 MB of Diagnostic objects before capping. With one emoji in the text, each cursor computation rescans from Span.Start.

**fix**:

Use a bounded max-heap by key that never drops anything keyed ≤ FirstError, or apply the cap only after FirstError. Compute cursor positions in one sorted sweep or from a per-block surrogate prefix index.

#### defects [15]

**severity**: minor

**issue**:

ContainsSkippedText and ContainsDiagnostics binary-search the [first, last] raw range. That misses skipped tokens in the first token's leading trivia, which lie inside the FullSpan; Roslyn defines Contains* over the full span.

**counterexample**:

Input: 'SELECT ) 1'. If recovery skips ')' into the leading trivia of '1', the literal and target nodes contain skipped text, but searching raw range [idx('1'), idx('1')] returns false.

**fix**: Search the range (previousPresent(first), last], mapping missing first/last tokens through Before.

#### defects [16]

**severity**: minor

**issue**:

Stack-guard robustness gaps. The threadless degrade path is reached only through TryEnsureSufficientExecutionStack returning false, which some runtimes (WASM/Mono) may not report reliably. The first 32 cycle entries are unchecked even if Parse is entered with little stack left. The blocking semaphore can starve the thread pool, or deadlock when Parse is called from a walker hop thread that holds a slot.

**counterexample**:

browser-wasm, no threads: a 9 000-deep NOT chain relies entirely on TryEnsure. Parse called from user code that is already near its stack limit can overflow within the 32 unchecked levels.

**fix**:

Add a hard _depth cap: F_max·YYMAXDEPTH on large stacks, and a platform default when no large stack is available, both ending in StatementTooDeep. Probe the stack at Parse entry. Make the semaphore wait cancellable and never wait while holding a slot.

#### defects [17]

**severity**: minor

**issue**: The LR-accounting rules are incomplete.

**counterexample**:

ε-based left-recursive lists (opt_indirection, ConstraintAttributeSpec, ColQualList, routine_body_stmt_list, OptSchemaEltList) push +1 before the first element, so every element sits at base m+1, not 'm+2 after the first'. In REL_19, func_expr adds four ε pushes after func_application (within_group_clause, filter_clause, null_treatment, over_clause). During virtual-EOF unwinding every ExpectSlow→LrPush re-enters OnLrOverflow while _lr ≥ 10000. _lr is never re-based after a statement with errors.

**fix**:

Document the base per list shape. Freeze LR accounting while _suppressAll is set. Reset _lr at each top-level statement: 1 for the first, 3 for [0, stmtmulti, ';'] afterwards, +1 in MODE parses.

#### defects [18]

**severity**: minor

**issue**:

The ≤64 B/token allocation target is not reachable with the stated layout: a 48 B node base, about one node per token for DML, plus the 16 B TokenData.

**counterexample**:

'SELECT a, b FROM t WHERE x = 1;' has 12 tokens and about 13 nodes (root, RawStatement, Select, 2 targets, 3 columnrefs, From, RangeVar, Where, Binary, Literal) at 56-72 B each. That is about 70 B/token for nodes, plus 16 B TokenData and about 6 B of lists, roughly 90 B/token.

**fix**:

Set the target from the M2 measurement. Consider token-only leaves (names and literals as SyntaxToken slots), or dropping _tree from nodes.

#### defects [19]

**severity**: minor

**issue**:

Membership in 'any active terminator' is a scan over the terminator stack, O(depth) per probe. Roslyn's TerminatorState is a flags word.

**counterexample**: A SkipUntil over 10^5 junk tokens at paren depth 9 000 performs about 9·10^8 KindSet probes.

**fix**: Maintain per-kind active counters (ushort[]) updated on push/pop, or a per-level union bitset.

#### defects [20]

**severity**: minor

**issue**: The design contains factual inaccuracies.

**counterexample**:

(a) §0.9: Roslyn's StackGuard does not throw once depth exceeds 20. Above MaxUncheckedRecursionDepth=20 it calls RuntimeHelpers.EnsureSufficientExecutionStack, which throws only when stack is short. (b) §0.3 says the error target is 'independent of the automaton'. In fact it is the viable-prefix set of the precedence-resolved LALR automaton (181 explicit errors, merged-state decisions such as SET-as-alias), not of the CFG. (c) §3.8 says 'seven parser_yyerror sites', but there are six textual sites. check_indirection alone is reached from at least 7 productions, and each needs its own trigger policy.

**fix**:

Correct the text. Make GrammarTools compute viable prefixes from gram.output. Enumerate check sites per (production × helper call).

#### defects [21]

**severity**: minor

**issue**:

default(SyntaxToken) has _parent=null and _handle=0, which aliases raw token 0. Every member must special-case it, or Kind/Span will NRE or misreport.

**counterexample**:

default(SyntaxToken).Kind dereferences a null parent to reach the tree. 'new SyntaxNodeOrToken(default(SyntaxToken))' silently becomes HasValue=false.

**fix**:

Encode handles so that 0 means None (e.g. raw index + 1), or guard every member on _parent is null and document the default semantics.


### wrongTestVectors (2)

#### wrongTestVectors [1]

**input**: "SELECT 1 SELECT 2"

**correctExpected**:

FirstError = 42601 'syntax error at or near "2"', cursor 17. There is one RawStatement without ';': a Select whose only target is 1 with the bare-label alias token SelectKeyword (ValueText 'select'). '2' is SkippedTokensTrivia in EOF's leading trivia. Exactly 1 diagnostic. A usable missing-';' vector is 'SELECT 1 CREATE TABLE t (a int)', which gives 'syntax error at or near "CREATE"', cursor 10, because CREATE is AS_LABEL.

**why**:

In REL_19 kwlist.h:408 SELECT is RESERVED_KEYWORD, BARE_LABEL, and gram.y's bare_label_keyword includes SELECT (line 18878). target_el has 'a_expr BareColLabel' (line 17557). Bison 3.8.2's automaton shows 'SELECT shift' in the 'target_el: a_expr • BareColLabel' state, so 'SELECT 1 SELECT' is a valid prefix.

#### wrongTestVectors [2]

**input**: "SELECT 1 NOT 'abc"

**correctExpected**:

Exactly 1 diagnostic: 42601 'unterminated quoted string at or near "'abc"', cursor 14, raised during base_yylex's read-ahead for NOT. There is no secondary 'syntax error at or near "NOT"'.

**why**:

NOT stays plain NOT because the next token is SCONST, not BETWEEN/IN/LIKE/ILIKE/SIMILAR. NOT is RESERVED_KEYWORD, BARE_LABEL (kwlist.h:303; bare_label_keyword at gram.y:18783), and the target_el state has 'NOT shift', so '1 NOT' is a valid alias. The next token carries the LexError flag, so suppression rule 4 applies.


### missing (10)

- Default-reduction alignment on erroneous lookaheads. In a multi-reduce state, the construct the RD completes must be bison's $default. State 952 has $default select_no_parens, with opt_sort_clause only on FETCH/FOR/LIMIT/OFFSET; this decides whether insertSelectOptions runs before the syntax error. State 4312 has $default qualified_name (check_qualified_name), with func_name only on '('. GrammarTools should list every multi-reduce state whose rules carry checks.
- Vectors to add: 'SELECT '+9994×'('+'1'+9994×')' gives 'memory exhausted at or near ")"', cursor 10003, and 9993 parens are accepted. '(SELECT 1 ORDER BY 1) ORDER BY 1 < 2 < 3' gives a syntax error at '<', cursor 38. 'CREATE TRIGGER t BEFORE INSERT OR INSERT ON' gives cursor 35 at INSERT. 'CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON' gives cursor 42 at ON. 'SELECT 1::float(0)[' gives 22023, cursor 17. 'SELECT 1 U&'x' UESCAPE 'abc' gives the unterminated string error, cursor 24. '(SELECT 1 ORDER BY 1) ORDER BY 1'+100000×'+1' gives cursor 32 with no stack overflow. 'SELECT 1 CREATE TABLE t (a int)' exercises missing-';' recovery. The psql backslash-semicolon script segment.
- An out-of-domain class for 'PG crashes': exprLocation's unguarded recursion segfaults PG on extremely deep left chains inside a duplicate ORDER BY. Define our result as the iterative exprLocation answer and exclude these inputs from oracle runs.
- Suppression rule 1 (one diagnostic per raw position) must apply only to recovery syntax errors. It must never suppress checks, WARNINGs, NOTICEs or anything keyed earlier.
- The large-stack retry must start from a pristine token table (clear Skipped flags, the missing-token table and diagnostics), or re-lex.
- ValueStack truncation on Reset must null out the dropped node references, so discarded speculative subtrees are not kept alive.
- The speculation whitelist rule must be transitive over nested bracket groups, because speculating an outer group re-examines the inner ones. The 4n budget validator must run on the deep-nesting generators.
- SqlState catalog completeness: scan.l uses 22025 (ERRCODE_INVALID_ESCAPE_SEQUENCE) for 'invalid Unicode escape' in E'' strings. pg_verifymbstr after E'' unescaping raises 22021 with no cursor (e.g. E'\x00').
- Semantics of Lines/LineMap and GetTokens() for segment trees: whole text or segment, and whether zero-width missing tokens are enumerated.
- A platform matrix (win-x64, linux-x64/arm64, osx-arm64, 32-bit, NativeAOT, browser-wasm) for TryEnsureSufficientExecutionStack, Thread(maxStackSize) and the degrade path.

### planChanges (18)

- Fix the two wrong vectors (SELECT and NOT are BARE_LABEL) and add the vectors listed under missing.
- §4.2: replace 'RD naturally runs a completed construct's checks…' with the explicit-error/no-default-reduction rule. Report %nonassoc violations at detection, inside the operator loop. GrammarTools emits the 181 explicit-error (state, token) entries and the check-bearing productions above each one.
- §3.7/§3.8: use one trigger analysis (LastShifted/Lookahead), keyed by (production, state of the last shift), for checks, parser_yyerror, WARNINGs and ε-push LR overflow. Include the 34 consistent ε-reduction states (e.g. 3387 'c_expr: (' a_expr ')' • opt_indirection').
- §3.8: run checks at their production's reduction point and skip them only if that production's RHS contains missing or skipped tokens. Drop node-level ContainsMissing gating.
- Verification: promote the YYDEBUG oracle variant to a gate. For every corpus statement and probe, record the max bison stack height between shifts and diff it against the RD's _lr trace; this catches miscounts without deep inputs. Add per-production innermost-peak probes, because any production can be the innermost element at the limit.
- §5: extend the stack proof to all recursion. PgLocation and any CST walk inside the parser are iterative. Bracket-group decisions are computed iteratively in the lexer's bracket pass, or the plan's no-scan-ahead ParseParen is kept. Replace the GrammarTools-cycle test with a Roslyn-analyzer test: every recursive SCC in Parser/*.cs must call EnterRecursion. Add a hard depth cap and a stack probe at Parse entry.
- §5.1/§5.4: specify worker-thread behaviour: exception capture and rethrow on the caller, Start-failure degrade, a single retry, a cancellable semaphore wait, and parser-cache hygiene after exceptions.
- §2.3: replace computed SyntaxKind values with a checked-in append-only manifest. The generator validates it, reads nullability via NullableAnnotation, and projects nodes to a narrow equatable model before the aggregate Collect. Pin Microsoft.CodeAnalysis.CSharp to the SDK compiler version, which is needed for ClosedKeyword.
- §1.5/§1.6: add lazily built per-tree position tables so FullSpan, missing-token positions and Contains* become O(1) or O(log n). Define Contains* over the full-span raw range. Materialize trivia lists on indexed access.
- Scripting: a segment is the psql-transformed buffer plus an offset map (backslash-semicolon, variable interpolation, removed meta-commands). Use Parse(text, span) only for verbatim segments.
- §4.8: StopAtFirstError cuts at the earliest key among precomputed lexer diagnostics and parser errors. Document that lexing stays O(n).
- Diagnostics cap: use a bounded max-heap by key that never drops anything keyed ≤ FirstError, or restate contract 3. Compute cursor positions in one sorted sweep or from a surrogate block index.
- §3.7: document the LR base per list shape. Freeze accounting under _suppressAll. Re-base _lr at every top-level statement: 1 for the first, 3 afterwards, +1 in MODE parses.
- Reconcile the base plan explicitly: the merged UESCAPE token (the plan says three tree tokens), the ResetPoint whitelist (the plan says none in grammar code), memoized nested decisions (the plan says no scan-ahead), removal of the read horizon, and the name NameDataLength vs NamedataLen.
- Oracle build, per the user's note: configure REL_19 with readline (drop --without-readline) and ICU via pkg-config. Verified in Ubuntu-26.04: /usr/bin/pkg-config is pkgconf 2.5.1, icu-uc/icu-i18n are 78.2, readline is 8.3, and readline.h and zlib.h are present. Keep PATH sanitisation: the WSL PATH still carries /mnt/c/Program Files/PostgreSQL/18/bin and Strawberry Perl, after the Linux entries.
- §6: set the B/token target from the M2 measurement, or adopt token-only leaves. Replace wall-clock doubling tests with deterministic operation counters (tokens examined, trivia chars scanned, allocations), keeping wall-clock only as a smoke check.
- Terminators: replace stack scans with per-kind active counters.
- Optional: assign parent pointers in one iterative post-parse pass instead of constructor adoption. This removes last-writer-wins and speculation hazards and makes _parent effectively readonly; Roslyn red nodes likewise get their parent at creation.

### verdict

The design is strong, and its bison stack-limit, default-reduction and read-ahead facts check out against bison 3.8.2's automaton for REL_19, but it is not implementable as-is. Two test vectors are wrong because SELECT and NOT are bare labels. The error-ordering, LR-overflow-location, trigger-policy and check-gating rules each have verified counterexamples that change PostgreSQL's FIRST diagnostic. Unguarded CST recursion (PgLocation) and unmarshalled worker-thread exceptions break the no-crash guarantee.
