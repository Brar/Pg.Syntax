# editable-tree-design / review:api-usecases

> Verbatim rendering of agent `ac0d68114b16f2477` (phase: Review) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`04-review-api-usecases.json`](04-review-api-usecases.json). Review fixes from later agents are NOT applied here.

### verdict

Not ready to freeze at the M2 API review. The parsing and incremental core holds up for IDE reparse: clean boundaries, per-statement parse info and the trust rule. The editing and SQL-generation contract does not. There are two critical gaps. (1) Nothing forces a finalize step between a tree edit and text. Lint fixes, code actions and renames all turn into text through GetChanges on the exact ToFullString, so zero-width elastic gaps fuse tokens or turn code into comments. (2) The design claims G7 for exact-tier factories and for edits, but checks structure nowhere: not precedence, b_expr/c_expr slots, bare labels, cross-slot requirements or the gram.y action checks. ToSql only verifies lexing. There are seven major issues: indirection treated as precedence; builder literals and names that change type or meaning; replace APIs that drop comments; path-copy edits with no slot validation; formatter constraints that miss N'', case folding and psql script mode; closed-hierarchy versioning against a [19.0, 20.0) plugin range; and no incremental reparse in the default editor mode until M11. Most fixes are additive and fit M2: a generated NeedsParentheses table and slot validators, one mandatory Finalize pipeline modeled on Roslyn's CodeAction cleanup, typed builder descriptors with ruleutils-style literal labels, and a written versioning policy.

### defects (17)

#### defects [1]

**severity**: critical

**issue**:

Edits reach text without a required finalize step. §4.6/§12.1: factory and builder tokens carry zero-width elastic markers. ToFullString, ToString and GetText are exact. Only ToSql resolves elastic gaps, applies NeedsSeparator and re-lexes for _LA/UESCAPE hazards; SyntaxEditor.GetChangedRoot(ensureLexicalSafety: true) re-lexes too, but it is optional. The documented consumer paths skip both: §13.3 says 'a fix is a tree edit, converted to minimal TextChanges by GetChanges'; §14 sends codeAction and rename through GetChanges; and the generated With{Flag}, Insert*, InsertTrivia* and RemoveNode(KeepNoTrivia) all synthesize or delete gaps. GetChanges diffs the exact text, so synthesized tokens fuse, comments swallow code and filter hazards ship unfixed. Roslyn avoids this: CodeAction_Cleanup.cs:56-72 formats elastic trivia and runs the Simplifier before it computes document changes.

**counterexample**:

1) SELECT a FROM t + InsertNodesAfter(a, Sql.Col("b").As("c")) produces the GetChanges text 'SELECT a,bASc FROM t'. That is valid SQL selecting column basc. 2) A fix replaces 'a - b' with Sql.Col("a").Sub(Sql.Lit(-1)); the tokens a,-,-,1 print as 'a--1'. The rest of the line becomes a comment, e.g. 'WHERE x = a--1 AND tenant_id = 5' drops the tenant filter. The same happens with $"... WHERE {expr} AND ..." via expr.ToString(). 3) The lint fix between.WithIsNegated(true) produces 'x NOTBETWEEN a AND b'. 4) A lint fix that changes the column type in 'CREATE TABLE t (format text)' to json yields 'format json'. FORMAT followed by JSON becomes FORMAT_LA, and the result is a syntax error that only ToSql's re-lex would have fixed. 5) InsertTriviaBefore(selectToken, LineComment("-- TODO")) without an EOL comments out the statement.

**fix**:

Add one public Finalize/CleanupForApply(root, options) step. It runs, in order: slot validation; structural checks (see the next two defects); formatter rules on elastic and synthesized gaps only; the hard constraints, including an EOL after '--'; the separator table; and a re-lex of edited regions with _LA/UESCAPE fix-ups. Make it mandatory in LintDriver fixes and FixAll, code actions, RenameLocal and the BodyEncoder HostUpdate. Turn it on by default in SyntaxEditor.GetChangedRoot. GetChanges should throw, or finalize implicitly, when the new tree still has an unresolved elastic boundary that NeedsSeparator flags. Builder output should use width-1 elastic spaces (Roslyn's ElasticSpace) between word-like tokens, or return a SqlFragment whose ToString() is ToSql(); DebuggerDisplay should use ToSql. Gate: apply every fix and refactoring test to the text via GetChanges and reparse. The result must have no new diagnostics and be Semantic-equal to the edited tree.

#### defects [2]

**severity**: critical

**issue**:

G7 promises that SQL built through SyntaxFactory, Sql or edits 'reparses without diagnostics into a Semantic-equivalent tree'. Nothing enforces structure. The exact tier is 'validation only' (§12.4): token kinds, required slots, slot node types, MinCount, separators and NameCategory. ToSql verification is lexical (§12.6). Nothing checks precedence or associativity, ExprContext (b_expr/c_expr) slots, bare-label validity (which depends on the preceding expression: 'SELECT 1+2 at FROM t' errors), conditional requiredness, or the 96 gram.y action checks. ReplaceNode into parsed templates and RemoveNode have the same hole. The FactoryRebuilder gate rebuilds parsed trees, which already contain every needed parenthesis and pass every check, so no gate can detect any of this.

**counterexample**:

1) SyntaxFactory.BinaryExpression(Multiply, x, BinaryExpression(Add, b, c)).ToSql() gives 'x * b + c', which reparses as (x*b)+c. 2) Template 'SELECT * FROM t WHERE x = $1' with ReplaceNode($1, Sql.Or(a, b)) gives 'WHERE x = a OR b', i.e. (x = a) OR b. 3) A column DEFAULT (a b_expr slot) holding NOT b gives 'DEFAULT NOT b', a syntax error. 4) TargetElement(1 + 2, bare label at) gives 'SELECT 1 + 2 at FROM t', a syntax error. 5) RemoveNode(orderBy) on '... ORDER BY a FETCH FIRST 1 ROW WITH TIES' raises 'WITH TIES cannot be specified without ORDER BY clause' (gram.y 17967, 19466). RemoveNode(joinQual) on 'a JOIN b ON p' gives 'a JOIN b', a syntax error, which contradicts §11.4's claim that removal always leaves grammatical text.

**fix**:

Generate NeedsParentheses(parentSlot, child) from gram.y: precedence, associativity and %nonassoc; ExprContext; the indirection-operand rules from the next defect; and the bare-label 'ends in an operand at the keyword's level' rule. The exact-tier factory throws an ArgumentException naming the required ParenthesizedExpression, or offers an auto-parenthesizing mode. Edits auto-parenthesize with a removable annotation, like Roslyn's Parenthesize() plus Simplifier.Annotation, or throw. Model conditional requiredness as separate node types (QualifiedJoin, NaturalJoin, CrossJoin) or as SlotInfo constraints. Run the parser's gram.y action-check implementations over greens in the factories and in Finalize. Restate G7 as holding after Finalize. Add a strip-and-rebuild gate stratum: rebuild every corpus expression with all ParenthesizedExpressions removed, auto-parenthesize, and compare the parenthesis-agnostic oracle nodeToString. Add a random-edit stratum through Finalize.

#### defects [3]

**severity**: major

**issue**:

The Parenthesizer models indirection ('[ ]', '.') as precedence levels ('[ ] < ( ) < TYPECAST < .', plus 'CExpr slot: child not primary'). In gram.y, subscripts and field selection are not operators. Indirection attaches only to columnref (where '.name' merges into the qualified name), PARAM, '(' a_expr ')' and select_with_parens (gram.y 15880-15952, 17315-17366). A Typename absorbs any following '[ ]' or '[Iconst]' (opt_array_bounds, 14854-14861). Function calls, constants, ARRAY[...], CASE, ROW and typecasts are all 'primary', or rank higher than '[', so they are never parenthesized.

**counterexample**:

FieldAccess(Col("c"), "f") prints 'c.f', which is ColumnRef(c,f) (table c, column f) instead of '(c).f'. ruleutils.c 9685-9688 says 'it would be WRONG to not parenthesize a Var argument'. Subscript(Cast(x, text[]), 1) prints 'x::text[][1]', which silently becomes a cast to text[][1] with no subscript. FieldAccess(Cast(x, comp), "f") prints 'x::comp.f', a cast to type comp.f. Subscript(Call(f, x), 1) prints 'f(x)[1]'; 'ARRAY[1,2][1]' and 'ROW(1,2).f' fail the same way, all with syntax errors.

**fix**:

Add a separate IndirectionOperand rule. Leave unparenthesized only PARAM, ParenthesizedExpression, a scalar subquery, and a ColumnRef followed by a subscript. Parenthesize everything else, and always parenthesize a ColumnRef before '.field' or '.*'. Add an 'indirection operand' slot role crossed with every expression form to the builder fuzz, compared against the oracle.

#### defects [4]

**severity**: major

**issue**:

The Sql builder maps C# values and names to SQL that has a different type or meaning. §12.3 prints a long that fits int32 as ICONST (int4) and a double as its shortest round-trip text with no cast. Names go through quote_identifier, and ORDER BY/GROUP BY items print verbatim. ruleutils get_const_expr (11552-11637) labels such constants for exactly this reason. make_const (parse_node.c 380-413) types unlabeled numbers as int4, int8 or numeric.

**counterexample**:

Sql.Lit(7.0).Div(Sql.Lit(2.0)) prints '7 / 2', which is integer division and returns 3. Sql.Lit(0.1) is numeric, not float8. Sql.Lit(2_000_000_000L).Add(Sql.Lit(2_000_000_000L)) fails with 'integer out of range'. Sql.Call("coalesce", a, b) prints '"coalesce"(a, b)', and the function does not exist; greatest, least and nullif behave the same. Sql.Type("integer") prints '"integer"', and the type does not exist. Sql.Type("char") prints '"char"', the internal 1-byte type, not character(1). .OrderBy(Sql.Lit(1)) sorts by output column 1, and .OrderBy(Sql.Lit("x")) fails with 'non-integer constant in ORDER BY' (parse_clause.c 2116-2150). .GroupBy(Sql.Call("cube", x)) becomes a CUBE grouping set (gram.y 13756-13789; ruleutils.c 6587-6591 adds parentheses to prevent this). OrderBy(Col("a")) binds to an output alias a under the SQL92 rule. A one-element Sql.Row(x) prints '(x)', so 'UPDATE t SET (a) = (1)' fails.

**fix**:

Port get_const_expr's labeling: emit an unlabeled literal only when it has the C# type, otherwise add a cast (7::double precision, 5::bigint, 1::numeric). Sql.Call rejects col_name and reserved keywords that have dedicated syntax and points to dedicated builders (Coalesce, Greatest, Least, NullIf, Extract, Trim, ...). Sql.Type takes a typed descriptor (SqlType.Integer, VarChar(n), TimestampTz, Named(schema, name)) and never quotes SQL-standard type keywords. For ORDER BY, GROUP BY and DISTINCT ON items: label constants, parenthesize non-ColumnRef GROUP BY expressions, and table-qualify bare names that collide with output aliases. Row() emits ROW(...) when it has fewer than 2 elements. Add a gate that checks pg_typeof of literal builders on the oracle server.

#### defects [5]

**severity**: major

**issue**:

The replace APIs drop the exterior trivia, including comments, of the node they replace, and Roslyn's trivia-transfer helpers are missing. ReplaceNode, ReplaceToken, With* and Update follow Roslyn semantics: the replacement's trivia wins. Builder and factory nodes carry only elastic trivia, so the leading and trailing comments and line breaks of the replaced node vanish. KeepComments exists only for RemoveNode; WithTriviaFrom, WithoutTrivia and GetCurrentNodes are absent from §11.2; G9's comment guarantee covers only the formatter.

**counterexample**:

'WHERE x = NULL -- legacy check, see #123\n  AND y > 0'. The lint fix 'use IS NULL' calls ReplaceNode(eq, Sql.Col("x").IsNull()). The comment and newline live in the trailing trivia of NULL, so after finalize the text is 'WHERE x IS NULL AND y > 0' and the comment is silently deleted. Likewise 'SELECT a /* keep */ FROM t' with ReplaceNode(a, Sql.Col("b")) loses '/* keep */'.

**fix**:

Add WithTriviaFrom, WithoutTrivia, WithoutLeadingTrivia/WithoutTrailingTrivia and GetCurrentNodes. Give ReplaceNode, ReplaceToken and SyntaxEditor.Replace a TriviaTransfer option, defaulting to KeepExterior when the replacement's edge trivia is elastic-only. Gate: for every fix and refactoring test, the multiset of comments outside the replaced spans is unchanged.

#### defects [6]

**severity**: major

**issue**:

Path-copying edits bypass slot validation. Replace, Insert and Remove rebuild through the untyped WithSlots(ReadOnlySpan<GreenNode?>); only the generated Update and the factories validate. Wrong node categories, wrong token kinds, NameCategory violations and list-position constraints are accepted. The failure shows up later, as an InvalidCastException in a typed property getter (including inside library walkers, which breaks G5) or as unparseable text. Roslyn's rewriter-based replacer fails at the call through its cast.

**counterexample**:

root.ReplaceNode(someExpression, someSelectStatement) puts a statement green in an expression slot, and parent.Right throws later. ReplaceToken(tableAliasToken /*ColId*/, the 'select' token from 'SELECT 1 AS select') gives 'FROM t AS select', a syntax error; ToSql's lexical re-lex passes because SELECT re-lexes as SELECT. Inserting a RawStatement without ';' before another statement gives 'SELECT 1 SELECT 2'.

**fix**:

Generate per-slot validators from SlotInfo: node category, token kinds, NameCategory, MinCount, and 'a statement without ;' only last. Run them on every changed slot during path copying, which costs O(changed slots), and throw an ArgumentException at the edit call. Add a ReplaceToken overload that re-quotes for the target slot: Identifier(token.ValueText, targetCategory).

#### defects [7]

**severity**: major

**issue**:

The formatter and NormalizeWhitespace hard constraints (§13.2) miss real lexical and psql hazards. (a) A 'must not separate' pair: N'...' lexes as NCHAR (a 1-char token via yyless(1)) followed by SCONST (scan.l 515-539); the regress corpus has no N'' literal, so the G9 gates never exercise it. (b) Case mapping: IdentifierCase.Lower must fold ASCII only, as downcase_identifier does in UTF-8 (scansup.c); KeywordCase must be ordinal. (c) psql script mode, the editor default: meta-command arguments run to the end of the line, COPY FROM STDIN data is verbatim, and ':name', ':'name'' and ':"name"' are interpolated (psqlscan.l 717-771). (d) G9's Semantic check conflicts with FormatEmbeddedBodies, which changes the literal's value. (e) '-- pglint-disable-line' suppressions move to other lines under reflow.

**counterexample**:

(a) N'abc' with a gap becomes "N 'abc'": IDENT n plus a string, a typed literal of type n that fails with 'type n does not exist'. (b) ToLowerInvariant turns ÄRGER (value Ärger) into ärger, a different column. With culture-sensitive ToUpper() under tr-TR, limit becomes LİMİT, which is not a keyword: 'FROM t LİMİT 5' becomes an alias plus a syntax error. (c) Joining '\set x 1' with the next line feeds 'SELECT ...' to \set as arguments. 'a[1: n]' compacted to 'a[1:n]' is replaced by psql when n is set. (d) A plpgsql body reformatted under FormatEmbeddedBodies is not Semantic-equivalent, and a PL/Python body loses meaning.

**fix**:

Add a generated MustNotSeparate table, starting with the NCHAR token from xnstart plus its string. Use ordinal ASCII-only case mapping and add a gate stratum with tr-TR culture and non-ASCII uppercase identifiers. Add script-mode rules: meta-command lines and COPY data are opaque, a line break is forced after a meta-command, and ':' followed by an identifier or quote needs a separator. Restate G9 as comparing embedded trees, and allow body formatting only through a plugin formatter. Anchor line suppressions to tokens.

#### defects [8]

**severity**: major

**issue**:

Closed hierarchies turn every added node type into a runtime break for compiled consumers, while plugins accept any 19.x core. C# closed types record their derived types in metadata (IsClosedTypeAttribute.DerivedTypes; ERR_ClosedBadDerivedTypesProperty, ErrorCode.cs 2507). Consumers write exhaustive switches without '_'. The plan pins providers to [19.0, 20.0). After 1.0, any node-catalogue fix or node split that adds a subtype to a closed category means old binaries throw SwitchExpressionException from switch expressions, and switch statements silently skip the node: linters miss findings and rewriters lose handling.

**counterexample**:

The PL/pgSQL plugin, built against core 19.0, contains 'expr switch { ..., ExtensionSyntaxNode e => ... }' over core ExpressionSyntax for embedded SQL fragments. Core 19.2 splits a node to satisfy the node-catalogue rule. The plugin passes the version check and then throws inside the host on the first such fragment.

**fix**:

Write the policy down: closed categories and their DerivedTypes are frozen per library major, which is aligned with the PostgreSQL major. Additive fixes use new optional slots plus new factory overloads, never new subtypes. Configure package validation/ApiCompat to flag new derived types of closed classes. Either pin plugins to a minor, or record a 'syntax shape version' in the core that is checked at plugin registration. Document that libraries use visitors (DefaultVisit) or '_' arms.

#### defects [9]

**severity**: major

**issue**:

The IDE's default mode has no incremental reparse until M11. §14 makes psql script mode the default for .sql editors, and M9 ships the LSP host and claims the keystroke targets are 'met at M9'. But §10.1 returns Parse(newText) whenever Mode is not Default, and segment-level reuse is deferred to M11 (§10.5).

**counterexample**:

A 10 MB migration script in the M9 reference LSP host: every keystroke re-runs the psql splitter (about 30 ms at 300 MB/s) and a full parse (about 200 ms at 50 MB/s), against a p50 target of 0.5 ms.

**fix**:

Move segment-granular reuse to M9. Resume the psql splitter at the last segment boundary before the change whose psql state is normal, reuse segment trees whose sent buffer and entry state are unchanged, and call WithChangedText inside the edited segment. Alternatively, make the M9 host default to Default mode until M11 and state the latency targets per mode.

#### defects [10]

**severity**: minor

**issue**:

The NeedsSeparator rule list (§12.6) is incomplete, and its kind-based representative texts miss text-dependent fusions. Hazard detection is also keyed on token pairs rather than on what the grammar accepts in each slot.

**counterexample**:

1) SELECT "a" "b" (a quoted bare alias) compacts to '"a""b"', one identifier a"b (xddouble, scan.l 794); rule 5 covers only '. 2) In 'a - -- note\n b', closing the gap gives '--- note': the comment rule beats the operator rule and the '-' disappears. '@-' followed by a '--' comment becomes '@' (operator cut, scan.l 868-881). 3) FCONST '1.' followed by IDENT 'e5' (SELECT 1. e5) becomes '1.e5' = 100000. 4) In script mode, ':' followed by a name is interpolated by psql. 5) 'WITH ordinality AS (...)' is listed as a hazard but is valid through 'with_clause: WITH_LA cte_list' (gram.y 13285-13301), so the verifier rewrites valid SQL, while 'CREATE TABLE t (format json)' is a real hazard.

**fix**:

Key the table by the last-character class of the left lexeme and the first-two-character class of the right lexeme, with comments counted as lexemes. Add '"'+'"' and 'operator ending in -' + '--'. Generate representatives per character class, not per kind. Derive _LA hazards from per-slot acceptance of the filtered kind.

#### defects [11]

**severity**: minor

**issue**:

Identifier(name, category) under PostgresCompatible ignores the category (§12.2), and there is no RoleId category. Bare-label sites therefore get an unquoted AS_LABEL keyword that the node factory itself rejects. RoleId positions reject public (gram.y 17857-17862).

**counterexample**:

FactoryRebuilder on 'SELECT 1 "year"': Identifier("year", BareColLabel) returns a bare 'year', the factory throws, and the gate crashes. RenameLocal of output alias x to year in 'SELECT a x FROM t ORDER BY x' gives 'SELECT a year ...', a syntax error. 'CREATE ROLE "public"' fails at parse time even when quoted.

**fix**:

Define PostgresCompatible as quote_identifier plus any quoting the category requires. Add RoleId, which throws for public and none. Document qualification-dependent categories, e.g. the first part of func_name is ColId.

#### defects [12]

**severity**: minor

**issue**:

BodyEncoder gaps (§15.3). First, the claim 'replacing one string constant with another never changes base_yylex classification' is false: UESCAPE is consumed only after USCONST/UIDENT (parser.c 253-319). Second, the E'' hazard list misses the zero-digit '\x' unit (xeescape). Third, U& escapes can span continuation gaps, because str_udeescape runs on the concatenated value. Fourth, B' values containing U+0000 or lone surrogates cannot be represented, yet are reported as an 'internal error'. Isolated-token verification cannot see the first problem.

**counterexample**:

A U& body with "UESCAPE '!'" under the Dollar policy, or the dollar fallback, gives "$f$...$f$ UESCAPE '!'", a syntax error, because the clause stays in the trailing trivia. In E'\xg' (decoded 'xg'), inserting '1' at decoded position 1 gives raw '\x1g' = U+0001 followed by g. U&'\00'\n'61' decodes to 'a', so its units are not contiguous raw ranges.

**fix**:

Encode the token and its clause as one unit, dropping or keeping the clause by output style. Verify by re-lexing the host context: previous token, literal, clause, next token. Add the '\x' + hex-digit hazard. Allow multi-range units for U&. Validate B' up front with an ArgumentException.

#### defects [13]

**severity**: minor

**issue**:

GetChanges trims each change to the common character prefix and suffix in UTF-16 (§11.7), which can split surrogate pairs or a CR from its LF. LSP position conversion then clamps to the start of the pair (§9), so the client applies a corrupt edit.

**counterexample**:

Changing the literal '😀' to '😁' shares the high surrogate. The TextChange replaces only the low surrogate. In UTF-8 or UTF-32 position encoding the range clamps, and the client inserts a lone surrogate or duplicates the character.

**fix**:

Snap trimmed boundaries to code-point boundaries and never between CR and LF. Gate with non-BMP edits under all three PositionEncodings.

#### defects [14]

**severity**: minor

**issue**:

Two statement-blender edge cases (§10.1). First, a change that lies only inside EOF's leading trivia, more than two characters after the last statement, yields an empty dirty set, so EOF and TailParseInfo are never re-lexed. Second, multiple change ranges are not collapsed; Roslyn collapses them at Blender.cs:56.

**counterexample**:

Typing '/*' in the middle of 100 trailing comment lines must produce 'unterminated /* comment' and new trivia, but the old EOF is kept and G1/G3 fail. An LSP didChange with edits at the start and end of the file arrives as two ranges.

**fix**: Treat EOF as pseudo-statement m when computing dirtiness. Collapse change ranges before blending.

#### defects [15]

**severity**: minor

**issue**:

The embedded cache is keyed by the identity of the green body token (§15.1). Any edit in a CREATE FUNCTION statement reparses that statement and creates a new StringToken, so the PL body is fully reparsed. This contradicts 'Unchanged bodies are never reparsed' and 'identical bodies share one parse': only tier-1 tokens of at most 42 characters are deduplicated.

**counterexample**:

Renaming a parameter in the header of a function with a 1 MB plpgsql body triggers a full plpgsql reparse on every keystroke.

**fix**:

Add a content-keyed secondary cache (hash plus ordinal comparison of raw text, language and options), or reuse the old body token green when its raw text is unchanged during the statement reparse.

#### defects [16]

**severity**: minor

**issue**:

Plugin raw-kind blocks are 'assigned at registration' (§15.4), so a plugin's RawKind changes between processes and between ParseOptions with a different registration order.

**counterexample**:

Persisted lint configuration, LSP semantic-token legends and cross-tree IsEquivalentTo all key on RawKind. The same PL/pgSQL node gets 0x8400|k in one host and 0x8800|k in another.

**fix**: Have plugins declare a stable language id and derive the block from it, or expose kinds as (LanguageId, LocalKind).

#### defects [17]

**severity**: minor

**issue**: Missing or inconsistent APIs for the five use cases.

**counterexample**:

1) There is no public SyntaxFactory.ParseExpression/ParseStatement/ParseTypeName for template-based generation; §7.6 uses ParseExpression only internally. 2) There is no SyntaxTree.FilePath and no GetLocation/GetLineSpan mapped to document coordinates for script segments, and GetChanges is not expressed in document coordinates; edits that overlap interpolated text should be rejected. 3) There is no Parenthesize() or RemoveRedundantParentheses(); Roslyn has ExpressionSyntaxExtensions.Parenthesize plus Simplifier.Annotation. 4) SyntaxList and SeparatedSyntaxList have no Add/Insert/RemoveAt/Replace. 5) The lint severity model mixes PostgreSQL levels (Error/Warning/Notice) with Info (PGL9999), and there is no per-rule configuration and no diagnostic properties for fixes. 6) There are no comment-association helpers, e.g. a statement's leading doc comment. 7) Completion has no replacement span or filter prefix. Expected tokens must be collected at every decision point that read the virtual EOF, because an accepted prefix such as 'SELECT a FROM t WHERE x = 1' has no Bison error state. 8) ToSql ignores its options (Comments.Strip) and Error diagnostics on verified trees, but throws on missing tokens in unverified trees.

**fix**:

Add these to the M2 API review checklist. In particular, make ToSql consistent: apply the options for every tree, and throw on Error diagnostics unless allowErrors is passed.

