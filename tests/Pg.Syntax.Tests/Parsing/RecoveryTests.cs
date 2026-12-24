using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Tests.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// Going on after errors (syntax-tree.md §4). <c>recovery-examples.txt</c> shows what it does to single statements; these
/// tests hold for whole scripts. That the first error stays PostgreSQL's is part of the gate and of the random walks
/// (<see cref="RecoveryChecks"/>).
/// </summary>
public class RecoveryTests
{
    private const string Separator = "\n;\n";

    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    /// <summary>Texts of the default mode with errors that end with the text: nothing open that would go on behind it.</summary>
    private static readonly Lazy<string[]> s_faulty = new(static () => [.. Texts(PgoOutcome.Error).Where(static text => !StaysOpen(text))]);

    private static readonly Lazy<string[]> s_accepted = new(static () => [.. Texts(PgoOutcome.Ok)]);

    private static IEnumerable<string> Texts(PgoOutcome outcome)
    {
        foreach ((string _, CorpusInputFile file) in CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal))
        {
            for (int i = 0; i < file.Texts.Length; i++)
            {
                PgoRecord record = file.File.Records[i];
                if (record.Mode == RawParseMode.Default && record.Outcome == outcome && record.BackslashQuote == BackslashQuote.Profile
                    && file.Texts[i].Length <= 2000)
                {
                    yield return file.Texts[i];
                }
            }
        }
    }

    /// <summary>
    /// Whether what follows a text could still belong to it: a literal or a comment without an end, a parenthesis that the
    /// next text could close or the other way round, or the body of a function, whose statements have semicolons too.
    /// </summary>
    private static bool StaysOpen(string text)
    {
        LexedText lexed = LexedText.Lex(text);
        foreach (TokenData token in lexed.Tokens)
        {
            if (token.Kind == SyntaxKind.AtomicKeyword || (token.Flags & TokenFlags.Unterminated) != 0
                || (token.Kind is SyntaxKind.OpenParenToken or SyntaxKind.CloseParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.CloseBracketToken && token.Aux < 0))
            {
                return true;
            }
        }

        return lexed.VisibleEnd != text.Length || lexed.Diagnostics.Any(static diagnostic => diagnostic.Code == LexDiagnosticCode.UnterminatedComment);
    }

    private static string[] Statements(SyntaxTree tree) =>
        [.. ((StatementListSyntax)tree.Root).Statements.Select(static statement => TreeText.Of(statement))];

    private static string Describe(Diagnostic diagnostic, int offset) =>
        string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Message} ({diagnostic.SqlState}) at {(diagnostic.PostgresPosition.Position == 0 ? 0 : diagnostic.PostgresPosition.Position + offset)}");

    /// <summary>Runs a check for every faulty text of the corpus, each with another text beside it.</summary>
    private static void ForEachFaultyText(string[] others, Func<string, string, string?> check)
    {
        string[] faulty = s_faulty.Value;
        Assert.InRange(faulty.Length, 50_000, int.MaxValue);
        var problems = new ConcurrentBag<string>();
        Parallel.For(0, faulty.Length, i =>
        {
            // Any other text will do, as long as it is another one from time to time.
            string other = others[(int)((uint)i * 2654435761u % (uint)others.Length)];
            if (problems.Count < 1000 && check(faulty[i], other) is { } problem)
            {
                problems.Add($"{faulty[i]}\n  with {other}\n    {problem}");
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
    }

    /// <summary>The plan's rule: in <c>S_bad; S_ok</c> the tree of S_ok is that of S_ok alone.</summary>
    [Fact]
    public void An_error_does_not_change_the_statements_behind_it() => ForEachFaultyText(s_accepted.Value, static (faulty, accepted) =>
    {
        string first = faulty + Separator;
        SyntaxTree alone = SyntaxTree.Parse(first);
        SyntaxTree both = SyntaxTree.Parse(first + accepted);
        string[] expected = [.. Statements(alone), .. Statements(SyntaxTree.Parse(accepted))];
        string[] actual = Statements(both);
        return !expected.SequenceEqual(actual) ? $"expected {string.Join(" || ", expected)}\n    actual   {string.Join(" || ", actual)}"
            : both.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                != alone.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) ? "The accepted text has errors now."
            : null;
    });

    /// <summary>The first error of every statement is the one that PostgreSQL reports for that statement alone.</summary>
    [Fact]
    public void Every_statement_has_its_own_first_error() => ForEachFaultyText(s_faulty.Value, static (faulty, other) =>
    {
        string first = faulty + Separator;
        SyntaxTree both = SyntaxTree.Parse(first + other + Separator);
        Diagnostic error = SyntaxTree.Parse(other + Separator, new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError }).FirstError!;
        int offset = LexedText.Lex(first).CursorPosition(first.Length) - 1;
        string expected = Describe(error, offset);

        // The checks of a publication's objects point to the start of the text, wherever the statement is.
        string absolute = Describe(error, 0);
        return both.Diagnostics.Any(diagnostic => Describe(diagnostic, 0) == expected || (error.PostgresPosition.Position == 1 && Describe(diagnostic, 0) == absolute)) ? null
            : $"missing: {expected}\n    found: {string.Join(", ", both.Diagnostics.Select(static diagnostic => Describe(diagnostic, 0)))}";
    });

    /// <summary>
    /// What recovery notes on the tokens of a statement ends with it: each of several faulty texts has the trees and the
    /// errors in a script that it has alone.
    /// </summary>
    [Fact]
    public void Faulty_statements_do_not_change_each_other()
    {
        var mutator = new TokenMutator(GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        string[] texts = [.. s_accepted.Value.Where(static text => text.Length < 400)];
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 998_244_353UL) + (ulong)i);
                string[] parts = [.. Enumerable.Range(0, 3).Select(_ => Mutate(random)).Where(static text => !StaysOpen(text)).Select(static text => text + Separator)];
                SyntaxTree script = SyntaxTree.Parse(string.Concat(parts));
                SyntaxTree[] alone = [.. parts.Select(static text => SyntaxTree.Parse(text))];
                string[] expected = [.. alone.SelectMany(Statements)];
                string[] actual = Statements(script);
                if (!expected.SequenceEqual(actual))
                {
                    problems.Add($"{string.Concat(parts)}\n    alone  {string.Join(" || ", expected)}\n    script {string.Join(" || ", actual)}");
                }
                else if (Errors(script) != alone.Sum(Errors))
                {
                    problems.Add($"{string.Concat(parts)}\n    The script has {Errors(script)} errors, its parts {alone.Sum(Errors)}.");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));

        // Behind the first error PostgreSQL gives no notices any more.
        static int Errors(SyntaxTree tree) => tree.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        string Mutate(DeterministicRandom random)
        {
            string text = texts[random.Next(texts.Length)];
            string donor = texts[random.Next(texts.Length)];
            for (int k = random.Next(3); k >= 0; k--)
            {
                text = mutator.Mutate(text, Ranges(text), donor, Ranges(donor), random)?.Text ?? text;
            }

            return text;
        }
    }

    private static List<(int Start, int End)> Ranges(string text) =>
        [.. LexedText.Lex(text).Tokens.SkipLast(1).Select(static token => (token.Start, token.End))];

    /// <summary>
    /// Scripts of a few statements with mistakes in them: nothing throws, the tree is whole, and the first error is that of
    /// the parse that stops there. <c>PGSYNTAX_FUZZ_SEED</c> and <c>PGSYNTAX_FUZZ_COUNT</c> choose another campaign.
    /// </summary>
    [Fact]
    public void Scripts_with_random_mistakes_have_whole_trees()
    {
        var mutator = new TokenMutator(GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        string[] texts = [.. s_accepted.Value.Where(static text => text.Length < 400)];
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, s_count, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_007UL) + (ulong)i);
                string text = string.Join(random.Next(4) == 0 ? "\n" : ";\n", Enumerable.Range(0, 1 + random.Next(3)).Select(_ => texts[random.Next(texts.Length)]));
                string donor = texts[random.Next(texts.Length)];
                for (int k = random.Next(4); k >= 0; k--)
                {
                    text = mutator.Mutate(text, Ranges(text), donor, Ranges(donor), random)?.Text ?? text;
                }

                LexedText lexed = LexedText.Lex(text);
                _ = Parser.Parse(lexed, SqlParseMode.Default, null, out SyntaxTree stopped);
                if ((TreeValidator.Check(stopped, text) ?? RecoveryChecks.Compare(text, stopped)) is { } problem)
                {
                    problems.Add($"{text}\n    {problem}");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
    }

    /// <summary>What an error costs may not grow with what is around it: each of these texts has a million characters.</summary>
    [Theory]
    [InlineData("many statements with errors", "SELECT 1 +;\n", "", "")]
    [InlineData("many errors in a list", "a b c, ", "SELECT ", "1")]
    [InlineData("a long run of junk", "=> ", "SELECT a ", " FROM t")]
    [InlineData("junk before every clause", " WHERE x y", "SELECT 1", "")]
    [InlineData("junk that never ends", ") ", "SELECT ", "")]
    [InlineData("open parentheses", "(", "SELECT ", "")]
    [InlineData("open parentheses with errors", "(a b ", "SELECT ", "")]
    [InlineData("nested queries that do not end", "(SELECT a b c FROM ", "SELECT ", "")]
    [InlineData("nested queries with junk far behind", "(SELECT ", "", "a b c x := y")]
    [InlineData("groups with errors", "f(a b, c := ) , ", "SELECT ", "1")]
    [InlineData("missing semicolons", "SELECT 1\n", "", "")]
    [InlineData("CASE without END", "CASE WHEN a ", "SELECT ", "")]
    [InlineData("numbers with junk", "1x, ", "SELECT ", "1")]
    [InlineData("bodies without END", "CREATE FUNCTION f() BEGIN ATOMIC SELECT 1 +; ", "", "")]
    [InlineData("words that begin statements", "UPDATE\n", "SELECT 1 1 ", "")]
    [InlineData("a comment before every word", "/* c */ x ", "SELECT ", "")]
    [InlineData("checks that fail", "1::float(0), ", "SELECT ", "1 1")]
    [InlineData("windows without their parenthesis", "f() OVER PARTITION BY a), ", "SELECT ", "1")]
    [InlineData("errors that the lexer has reported", "WITH a AS ( \"\" LIMIT ", "", "")]
    [InlineData("queries that are never closed, with errors", "(SELECT 1 WHERE a b OR ", "SELECT 1 GROUP BY ", "")]
    [InlineData("queries that are never closed, in a list", "(SELECT 1 FROM t WHERE a b, ", "SELECT ", "1")]
    [InlineData("queries that are never closed, as operands", "(SELECT 1 FROM t + ", "SELECT ", "1")]
    [InlineData("queries that are never closed, behind commas", ", (SELECT ", "VALUES (", "x y z")]
    [InlineData("table expressions that are never closed", "a AS (SELECT 1 WHERE a b, ", "WITH ", "")]
    [InlineData("a name with many parts", ".a", "SELECT * FROM a", "")]
    [InlineData("missing commas", "a.x b.y ", "SELECT ", "")]
    [InlineData("missing operators", "a = 1\n", "SELECT 1 WHERE ", "")]
    [InlineData("one error far behind", "(1, 2), ", "VALUES ", "(1 2 3")]
    [InlineData("words that begin statements and are names", "SELECT a show b, c d e\n", "", "")]
    [InlineData("table expressions with errors", "a AS (INSERT INTO t VALUES (1 2)), ", "WITH ", "b AS (SELECT 1) SELECT 1")]
    [InlineData("a quote left over, errors beside strings", "SELECT 1 1 'a\nb';\n", "", "'")]
    [InlineData("a quote left over, no semicolons", "SELECT 'a\nb' c d\n", "", "'")]
    [InlineData("a quote left over, one statement", "'a\nb' x y, ", "SELECT ", "'")]
    [InlineData("a quote missing at the end of a long list", "('a', 1),\n", "INSERT INTO t VALUES ", "('a, 1);\nSELECT 'b';")]
    [InlineData("a quote missing at the beginning", "SELECT 'a', b FROM t WHERE c = 'd';\n", "SELECT 'a;\n", "")]
    [InlineData("a quote of each kind missing", "SELECT 'a', \"b\" FROM t WHERE c = 'd';\n", "SELECT 'a;\nSELECT \"b;\n", "")]
    [InlineData("a quote left over, escape strings", "E'\\'\n", "SELECT ", "")]
    [InlineData("a quote left over, doubled ones", "''\n", "SELECT 'a", "")]
    [InlineData("a quote left over, lines without a string", "a b c, d\n", "SELECT 'a", "")]
    [InlineData("a quote left over, faulty statements before a string continued over many lines", "'a'\n", "SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT 1 1; SELECT ", "; '")]
    [InlineData("a quote left over, strings with many lines like statements", "SELECT 1 1; SELECT 1 1; SELECT 'DO\nDO\nDO\nDO\nDO\nDO\nDO\nDO\n';\n", "", "'")]
    [InlineData("a quote left over, statements without strings", "DELETE a b,c,d,e,f\n", "", "'")]
    [InlineData("a quote left over, parentheses inside of strings", "SELECT 'a\n((((((((((((((((((((' 1 1\n", "", "'")]
    [InlineData("a quote left over, junk", "'1 1\nSELECT VALUES \nSELECT WHERE SELECT WHERE [CASE .\nx y z x y z y z \nx y ", "", "'")]
    public void Going_on_is_linear(string name, string unit, string prefix, string suffix)
    {
        const int Size = 1 << 20;
        string text = prefix + string.Concat(Enumerable.Repeat(unit, Size / unit.Length)) + suffix;
        var watch = Stopwatch.StartNew();
        SyntaxTree tree = SyntaxTree.Parse(text);
        watch.Stop();

        // Some of them take five seconds in a debug build; quadratic work would take minutes.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{name}: {watch.Elapsed.TotalSeconds:F1} s");
        Assert.Null(TreeValidator.Check(tree, text));
        Assert.True(tree.HasErrors);
        Assert.InRange(tree.Diagnostics.Length, 1, 1001);
    }

    /// <summary>
    /// A thousand faulty statements stand before the same long string, one continued over lines or one with many lines that
    /// begin like statements, and each of them asks where it could end.
    /// </summary>
    [Theory]
    [InlineData("'a'\n", 1 << 18)]
    [InlineData("DO\n", 6000)]
    public void Many_faulty_statements_before_a_long_string_are_linear(string line, int lines)
    {
        string text = string.Concat(Enumerable.Repeat("a;", 990)) + "SELECT " + (line[0] == '\'' ? "" : "'") + string.Concat(Enumerable.Repeat(line, lines)) + (line[0] == '\'' ? "; '" : "' '");
        var watch = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed.TotalSeconds:F1} s");
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, 200_000_000);
        Assert.True(tree.HasErrors);
    }

    /// <summary>
    /// The same for literals whose quotes touch words: one long line, where the place of the missing quote is looked for in all
    /// of it, and two strings of many lines that take turns.
    /// </summary>
    [Theory]
    [InlineData("x", 1 << 20, "", 40_000_000)]
    [InlineData("set x\n", 3000, "' b '", 60_000_000)]
    public void Many_faulty_statements_before_literals_that_touch_words_are_linear(string line, int lines, string between, int bytes)
    {
        string content = string.Concat(Enumerable.Repeat(line, lines));
        string text = string.Concat(Enumerable.Repeat("a;", 990)) + "a '" + content + (between.Length == 0 ? "" : between + content) + "'y'";
        var watch = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        SyntaxTree tree = SyntaxTree.Parse(text);
        // Alone it takes a third of a second, but the other tests want the processors too.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed.TotalSeconds:F1} s");
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, bytes);
        Assert.True(tree.HasErrors);
    }

    /// <summary>
    /// Lines that begin with words such as "set" or "values" are tried as statements. However many a string has, that takes
    /// nothing from the comparison of the readings: the quote is found, and the statements behind it keep their nodes.
    /// </summary>
    [Theory]
    [InlineData("INSERT INTO config VALUES (1, '", "set interfaces ethernet eth0 address 10.0.0.1/24\n", "', 'b);")]
    [InlineData("insert into log values ('a, 1);\n", "insert into t (a, b)\nvalues (1, 2);\n", "")]
    [InlineData("insert into files values ('x', 'some text\n", "table 1,4,north\n", ");\n")]
    public void Many_lines_like_statements_do_not_hide_the_missing_quote(string start, string lines, string end)
    {
        foreach (int count in (int[])[20, 100, 160, 200, 300, 400])
        {
            string text = start + string.Concat(Enumerable.Repeat(lines, count)) + end + "\nselect 'x';\nselect 2;\n";
            SyntaxTree tree = SyntaxTree.Parse(text);
            Assert.Contains(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
            Assert.Equal(["SelectQuery[ select 'x' ] ;", "SelectQuery[ select 2 ] ;"], Statements(tree)[^2..]);
        }
    }

    /// <summary>
    /// The search for the END of a function's body reads semicolons too. Each of these functions has none, and a million
    /// semicolons follow.
    /// </summary>
    [Fact]
    public void Bodies_without_END_before_many_semicolons_are_linear()
    {
        string text = string.Concat(Enumerable.Repeat("CREATE FUNCTION x BEGIN;", 1600)) + new string(';', 1_000_000);
        var watch = Stopwatch.StartNew();
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed.TotalSeconds:F1} s");
        Assert.True(tree.HasErrors);
    }

    /// <summary>TV-071: a caller whose stack is nearly used up gets a tree, not the end of its process.</summary>
    [Theory]
    [InlineData("(", ")")]
    [InlineData("f(1) OVER (ORDER BY ", ")")]
    [InlineData("XMLELEMENT(NAME x, ", ")")]
    [InlineData("CASE WHEN ", " THEN 1 END")]
    [InlineData("(SELECT ", ")")]
    public void Little_stack_is_enough(string open, string close)
    {
        foreach (int depth in (int[])[1, 5, 19, 40, 300])
        {
            string text = "SELECT " + string.Concat(Enumerable.Repeat(open, depth)) + "1" + string.Concat(Enumerable.Repeat(close, depth)) + "; SELECT 1 1";
            SyntaxTree expected = SyntaxTree.Parse(text);
            SyntaxTree? tree = null;
            var thread = new Thread(() => UseUp(() => tree = SyntaxTree.Parse(text)), 512 * 1024);
            thread.Start();
            thread.Join();
            Assert.Equal(TreeText.Statements(expected), TreeText.Statements(tree!));
            Assert.Single(tree!.Diagnostics);
        }

        // Calls itself until .NET says that the stack is nearly used up, and then does the work.
        static void UseUp(Action work)
        {
            Span<byte> space = stackalloc byte[512];
            space.Clear();
            if (System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                UseUp(work);
            }
            else
            {
                work();
            }

            GC.KeepAlive(space[0]);
        }
    }

    /// <summary>
    /// How much stack the caller has left changes nothing in the result. Here the stack runs out behind a statement for
    /// which the parentheses were matched again.
    /// </summary>
    [Fact]
    public void A_faulty_script_has_the_same_tree_on_a_small_stack()
    {
        foreach (int depth in (int[])[60, 150, 400, 900])
        {
            string text = "SELECT 1 2, (a), f(b c d) FROM t WHERE;\nSELECT (a) b c, " + new string('(', depth) + "a";
            SyntaxTree expected = SyntaxTree.Parse(text);
            foreach (int stack in (int[])[256, 320, 384, 512, 768])
            {
                SyntaxTree? tree = null;
                var thread = new Thread(() => tree = SyntaxTree.Parse(text), stack * 1024);
                thread.Start();
                thread.Join();
                Assert.Equal(TreeText.Statements(expected), TreeText.Statements(tree!));
                Assert.Equal(expected.Diagnostics.Length, tree!.Diagnostics.Length);
            }
        }
    }

    [Theory]
    [InlineData("selct", "select", true)]
    [InlineData("SELCET", "select", true)]
    [InlineData("sellect", "select", true)]
    [InlineData("zelect", "select", true)]
    [InlineData("selectt", "select", true)]
    [InlineData("elect", "select", true)]
    [InlineData("slct", "select", false)]
    [InlineData("form", "from", true)]
    [InlineData("frm", "from", true)]
    [InlineData("fram", "from", true)]
    [InlineData("no", "on", true)]
    [InlineData("o", "on", false)]
    [InlineData("in", "on", false)]
    [InlineData("adn", "and", true)]
    [InlineData("ant", "and", false)]
    [InlineData("ann", "and", false)]
    public void Misspelled_keywords_are_known(string word, string keyword, bool expected) =>
        Assert.Equal(expected, Parser.IsMisspelled(word, keyword));

    [Fact]
    public void Stopping_at_the_first_error_skips_the_rest()
    {
        var options = new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError };
        SyntaxTree tree = SyntaxTree.Parse("SELEC 1; SELEC 2;", options);
        Assert.Equal("syntax error at or near \"SELEC\"", Assert.Single(tree.Diagnostics).Message);
        Assert.Empty(Assert.IsType<StatementListSyntax>(tree.Root).Statements);

        // The lexer's error comes while PostgreSQL reads on behind NOT, so the grammar never sees that (TV-066).
        tree = SyntaxTree.Parse("SELECT NOT 123abc, 1 2", options);
        Assert.Equal("trailing junk after numeric literal at or near \"123abc\"", Assert.Single(tree.Diagnostics).Message);
        Assert.Equal("SELECT {NOT} {123abc} {,} {1} {2}", TreeText.Statements(tree));

        // The same behind a statement that is complete.
        tree = SyntaxTree.Parse("SELECT 1; SELECT 123abc, 2; SELECT 3 3", options);
        Assert.Equal("SelectQuery[ SELECT 1 ] ; || SELECT {123abc} {,} {2} {;} {SELECT} {3} {3}", TreeText.Statements(tree));
    }

    /// <summary>
    /// What is parsed to compare readings of a text has a budget, also for what the corrections read there: a small text with
    /// an error in every line and a quote left over took more than a second before that. The memory shows it better than the
    /// time: up to 34,000 bytes for each character in a debug build, and 290,000 to 620,000 without the budget.
    /// </summary>
    [Theory]
    [InlineData("SELECT 'a\nb' x y z\n", 1000)]
    [InlineData("SELECT 'a\n((((((((((((((((((((' 1 1\n", 2000)]
    [InlineData(".,:= ;END ('.\"ON ]'\nSELECT ')'\nSELECT ''\nSELECT ''a'.))))'\nSELECT ''a''\n')'a'' AS (x  ORDER BY x y z x y z x y z a ORDER BY x y z x y z x y z", 8000)]
    public void A_small_text_does_not_cost_much(string unit, int size)
    {
        string text = string.Concat(Enumerable.Repeat(unit, size / unit.Length));
        text += LexedText.Lex(text).Tokens is [.., { Flags: var flags }, _] && (flags & TokenFlags.Unterminated) != 0 ? "" : "'";
        _ = SyntaxTree.Parse(text);
        long before = GC.GetAllocatedBytesForCurrentThread();
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / text.Length, 1, 80_000);
        Assert.True(tree.HasErrors);
    }

    /// <summary>
    /// A literal that is made to end at its line (syntax-tree.md §4.9) leaves the tokens that the text has with a quote put
    /// there: checked for literals of several lines, taken at random from scripts in which a quote is missing.
    /// </summary>
    [Fact]
    public void A_literal_that_ends_at_its_line_is_read_as_if_the_quote_were_there()
    {
        string[] texts = [.. s_accepted.Value.Where(static text => text.Length < 400 && text.AsSpan().ContainsAny('\'', '"'))];
        var problems = new ConcurrentBag<string>();
        int compared = 0;
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_009UL) + (ulong)i);
                string text = WithoutAQuote(string.Join(";\n", Enumerable.Range(0, 1 + random.Next(3)).Select(_ => texts[random.Next(texts.Length)])), random);
                text = random.Next(4) switch { 0 => text.ReplaceLineEndings("\r\n"), 1 => text.ReplaceLineEndings("\r"), _ => text };
                TokenData[] tokens = LexedText.Lex(text).Tokens;
                int[] candidates = [.. Enumerable.Range(0, tokens.Length).Where(k => tokens[k].Kind is not SyntaxKind.EndOfFileToken && HasQuotes(text, tokens[k]) && LineEnd(text, tokens[k].Start) < tokens[k].End)];
                if (candidates.Length == 0)
                {
                    continue;
                }

                TokenData literal = tokens[candidates[random.Next(candidates.Length)]];
                int start = literal.Start;
                int line = random.Next(3) > 0 ? start : start + random.Next(literal.Length);        // where it may end at the earliest
                TokenData[] actual = LexedText.Lex(text, repairs: [new QuoteRepair(start, line)]).Tokens;
                TokenData ended = actual.Single(token => token.Start == start && token.Length > 0);
                if ((ended.Flags & TokenFlags.Unterminated) == 0)
                {
                    // Every line of it has its quotes: 'a' and on the next line 'b'. Then nothing is changed.
                    bool isClosed = line > start || ((literal.Flags & TokenFlags.Continued) != 0
                        && text.Substring(start, literal.Length).Split('\r', '\n').Where(static line => line.Contains('\'', StringComparison.Ordinal)).All(static line => line.Count(static c => c == '\'') % 2 == 0 || line.Contains('\\', StringComparison.Ordinal)));
                    if (!isClosed || !Same(actual, tokens, static position => position))
                    {
                        problems.Add($"{text}\n    The literal at {start} is whole, but the tokens have changed, or it is not whole.");
                    }

                    continue;
                }

                // The quote would mean something else behind a backslash, or if a string follows on the next line.
                int end = ended.End;
                char quote = text[start] is '"' || text.AsSpan(start).StartsWith("U&\"", StringComparison.OrdinalIgnoreCase) ? '"' : '\'';
                TokenData[] expected = LexedText.Lex(text.Insert(end, quote.ToString())).Tokens;
                TokenData closed = expected.Single(token => token.Start == start && token.Length > 0);
                if (closed.End != end + 1)
                {
                    continue;
                }

                Interlocked.Increment(ref compared);
                if (end < line || LineEnd(text, end) != end || !Same(actual, expected, position => position > end ? position - 1 : position))
                {
                    problems.Add($"{text}\n    The literal at {start} ends at {end}, and the tokens are not those with a quote there.");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
        Assert.InRange(compared, s_count / 20, int.MaxValue);

        static bool HasQuotes(string text, TokenData token) => text[token.Start] is '\'' or '"'
            || (token.Kind is SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken or SyntaxKind.BitStringLiteralToken
                or SyntaxKind.HexStringLiteralToken or SyntaxKind.UnicodeIdentifierToken && text[token.Start] != '$');

        static int LineEnd(string text, int from) => text.AsSpan(from).IndexOfAny('\r', '\n') is >= 0 and int length ? from + length : text.Length;

        // The place and the kind of every token; what is noted on them differs where one is not whole.
        static bool Same(TokenData[] actual, TokenData[] expected, Func<int, int> place) => actual.Length == expected.Length
            && actual.Zip(expected).All(pair => pair.First.Kind == pair.Second.Kind && pair.First.Start == place(pair.Second.Start) && pair.First.End == place(pair.Second.End));
    }

    /// <summary>
    /// The same for the repairs in a line: a literal that ends at a place has the tokens of the text with a quote there, and a
    /// quote that is passed over those of the text with another character that fits nothing in its place.
    /// </summary>
    [Fact]
    public void Repairs_in_a_line_are_read_as_if_the_text_were_like_that()
    {
        string[] texts = [.. s_accepted.Value.Where(static text => text.Length < 400 && text.AsSpan().ContainsAny('\'', '"'))];
        var problems = new ConcurrentBag<string>();
        int ended = 0;
        int passedOver = 0;
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_087UL) + (ulong)i);
                string text = WithoutAQuote(texts[random.Next(texts.Length)] + ";\n" + texts[random.Next(texts.Length)], random);
                TokenData[] tokens = LexedText.Lex(text).Tokens;
                TokenData[] literals = [.. tokens.Where(token => token.Length > 1 && token.Kind is SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken
                    or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken or SyntaxKind.IdentifierToken && text.AsSpan(token.Start, token.Length).ContainsAny('\'', '"') && text[token.Start] != '$')];
                if (literals.Length == 0)
                {
                    continue;
                }

                TokenData literal = literals[random.Next(literals.Length)];
                int opening = literal.Start + text.AsSpan(literal.Start).IndexOfAny('\'', '"');
                bool isEnd = random.Next(2) == 0 && literal.End > opening + 1;
                int place = isEnd ? opening + 1 + random.Next(literal.End - opening - 1) : opening;
                QuoteRepair repair = isEnd ? new QuoteRepair(literal.Start, place, QuoteRepairKind.EndAtPlace) : new QuoteRepair(opening, opening, QuoteRepairKind.PassOver);
                TokenData[] actual = LexedText.Lex(text, repairs: [repair]).Tokens;
                TokenData[] expected = LexedText.Lex(isEnd ? text.Insert(place, text[opening].ToString()) : text.Remove(opening, 1).Insert(opening, "{")).Tokens;
                if (isEnd)
                {
                    // The quote would mean something else behind a backslash or beside another one, or if a string follows on the next line.
                    if (!expected.Any(token => token.Start == literal.Start && token.End == place + 1) || text[place - 1] == text[opening] && place > opening + 1)
                    {
                        continue;
                    }

                    Interlocked.Increment(ref ended);
                }
                else
                {
                    Interlocked.Increment(ref passedOver);
                }

                Func<int, int> at = isEnd ? position => position > place ? position - 1 : position : static position => position;
                if (actual.Length != expected.Length
                    || !actual.Zip(expected).All(pair => pair.First.Kind == pair.Second.Kind && pair.First.Start == at(pair.Second.Start) && pair.First.End == at(pair.Second.End)
                        && (pair.First.Flags & TokenFlags.NeedsDowncase) == (pair.Second.Flags & TokenFlags.NeedsDowncase)))
                {
                    problems.Add($"{text}\n    {repair}: the tokens are not those of the other text.");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
        Assert.InRange(ended, s_count / 40, int.MaxValue);
        Assert.InRange(passedOver, s_count / 40, int.MaxValue);
    }

    /// <summary>A text without one of its quotes.</summary>
    private static string WithoutAQuote(string text, DeterministicRandom random)
    {
        int[] quotes = [.. Enumerable.Range(0, text.Length).Where(i => text[i] is '\'' or '"')];
        return quotes.Length == 0 ? text : text.Remove(quotes[random.Next(quotes.Length)], 1);
    }

    /// <summary>
    /// Scripts in which one or two quotes are missing: nothing throws, the tree is whole, the first error is that of the
    /// parse that stops there, and only a text with a quote left over is read again.
    /// </summary>
    [Fact]
    public void Scripts_with_missing_quotes_have_whole_trees()
    {
        string[] texts = [.. s_accepted.Value.Where(static text => text.Length < 400 && text.AsSpan().ContainsAny('\'', '"'))];
        var problems = new ConcurrentBag<string>();
        int readAgain = 0;
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_021UL) + (ulong)i);
                string text = string.Join(random.Next(4) == 0 ? "\n" : ";\n", Enumerable.Range(0, 1 + random.Next(3)).Select(_ => texts[random.Next(texts.Length)]));
                for (int k = random.Next(2); k >= 0; k--)
                {
                    text = WithoutAQuote(text, random);
                }

                LexedText lexed = LexedText.Lex(text);
                bool isLeftOver = lexed.Tokens.Any(static token => (token.Flags & TokenFlags.Unterminated) != 0);
                _ = Parser.Parse(lexed, SqlParseMode.Default, null, out SyntaxTree stopped);
                string? problem = RecoveryChecks.Compare(text, stopped);
                bool hasWarning = SyntaxTree.Parse(text).Diagnostics.Any(static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
                if (hasWarning)
                {
                    Interlocked.Increment(ref readAgain);
                }

                if (problem is not null || (hasWarning && !isLeftOver))
                {
                    problems.Add($"{text}\n    {problem ?? "Every quote has its partner, and the text was read again."}");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
        Assert.InRange(readAgain, s_count / 20, int.MaxValue);
    }

    private static readonly string[] s_fragments =
    [
        "SELECT", "SELECT 1", "SELECT 1,", "SELECT 1 1,", "SELECT f(),", "SELEC f()", "UPDATE", "UPDATE t SET a =", "DELETE FROM t", "INSERT INTO t VALUES (1)",
        "TRUNCATE", "ROLLBACK", "COMMENT ON TABLE t IS", "CREATE TABLE t (a text DEFAULT", "CREATE FUNCTION f() RETURNS int AS", "FROM t", "WHERE a =", "a", "b c", "1::float(0)",
        ",", "(", ")", ";", ";\n", "\n", "\n", "\r\n", "\r", "\n\n", " ", "'", "'", "'", "\"", "\"", "'a'", "\"b\"", "E'", "B'1'", "U&'", "U&\"", "''", "\"\"", "\\", "\\'", "-- c\n", "/* c */",
        "$$", "x'", "UESCAPE '!'", "123abc", "E'\\xff'", "GLOBAL", "\0",
    ];

    /// <summary>
    /// Texts put together from small pieces, many of them quotes and line ends, in every mode: what the other generators
    /// hardly ever meet, such as statements without semicolons and strings that change places more than once.
    /// </summary>
    [Fact]
    public void Texts_of_quotes_and_pieces_have_whole_trees()
    {
        var problems = new ConcurrentBag<string>();
        int readAgain = 0;
        Parallel.ForEach(Partitioner.Create(0, s_count, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 1000; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_033UL) + (ulong)i);
                string text = string.Join(random.Next(3) == 0 ? "" : " ", Enumerable.Range(0, 2 + random.Next(14)).Select(_ => s_fragments[random.Next(s_fragments.Length)]));
                SqlParseMode mode = random.Next(4) == 0 ? (SqlParseMode)random.Next(6) : SqlParseMode.Default;
                _ = Parser.Parse(LexedText.Lex(text), mode, null, out SyntaxTree stopped);
                if ((TreeValidator.Check(stopped, text) ?? RecoveryChecks.Compare(text, stopped)) is { } problem)
                {
                    problems.Add($"{mode}: {text}\n    {problem}");
                }
                else if (SyntaxTree.Parse(text, mode).Diagnostics.Any(static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote"))
                {
                    Interlocked.Increment(ref readAgain);
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(10)));
        Assert.InRange(readAgain, s_count / 100, int.MaxValue);
    }

    /// <summary>
    /// A string of several lines that is right stays whole when its statement has another mistake and a quote is missing in a
    /// later one. In the bodies of functions that is hard, because they look like a literal that has swallowed statements.
    /// </summary>
    [Theory]
    [InlineData("CREATE FUNCTION f() RETURNS void AS '\nBEGIN\n  DELETE FROM a;\nEND;\n' LANGUAGE plpgsql IMMUTABLE,;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql AS '\nINSERT INTO t VALUES (1);\nUPDATE t SET a = 1;\nSELECT 1;\n' STABEL;")]
    [InlineData("DO 'BEGIN\nDELETE FROM a;\nDELETE FROM b;\nEND' LANGUAGE plpgsql x;")]
    [InlineData("SELECT f('\nDELETE FROM a;\nDELETE FROM b;\n') +;")]
    [InlineData("INSERT INTO t VALUES ('two\nlines' 5);")]
    [InlineData("SELECT 1 1, 'a text\nwith; a semicolon\nand more';")]
    [InlineData("INSERT INTO t VALUES ('{\n  \"a\": 1\n}', 2 3);")]
    public void A_right_string_of_several_lines_stays_whole(string faulty)
    {
        string text = faulty + "\nSELECT 'c;\nSELECT 'd';\nSELECT 1;";
        SyntaxTree tree = SyntaxTree.Parse(text);
        SyntaxTree alone = SyntaxTree.Parse(faulty);
        Assert.Equal([.. Statements(alone), "SelectQuery[ SELECT 'c; ]", "SelectQuery[ SELECT 'd' ] ;", "SelectQuery[ SELECT 1 ] ;"], Statements(tree));
        Diagnostic warning = Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
        Assert.Equal(text.IndexOf("'c;", StringComparison.Ordinal), ((SourceLocation)warning.Location).Span.Start);
    }

    /// <summary>
    /// A literal without its quote ends the statement before the next one. With a correction in it the parentheses were matched
    /// again, up to the end of the text: one that belongs to the next statement closed a group of this one, and was skipped too.
    /// </summary>
    [Theory]
    [InlineData("selec r(select(t);)\"\ninsert T)")]
    [InlineData("ELECT JSON_EXISTS(,E 1;)\"\nALTER TABLE)")]
    [InlineData("y[f((''''order by\nSELECT M t)''x'\nDELETE FROM]")]
    public void A_group_is_not_closed_behind_its_statement(string text) => Assert.Null(TreeValidator.Check(SyntaxTree.Parse(text), text));

    /// <summary>An error says where it is, also inside of a token or in a comment.</summary>
    [Theory]
    [InlineData("SELECT 1 /* open", 9, 7)]
    [InlineData("SELECT U&'a\\zz'", 11, 1)]
    [InlineData("SELECT E'\\u00'", 9, 1)]
    [InlineData("SELECT 'a", 7, 2)]
    [InlineData("SELECT 1 +", 10, 0)]
    public void An_error_has_a_place_that_can_be_seen(string text, int start, int length) =>
        Assert.Equal(new TextSpan(start, length), ((SourceLocation)SyntaxTree.Parse(text).FirstError!.Location).Span);

    /// <summary>What is found in the first reading of a text is taken back with it, or it stays as it is: each once.</summary>
    [Fact]
    public void Nothing_of_the_first_reading_is_left()
    {
        // A literal that has its quotes on every line is read once more, and its errors are listed once.
        Assert.Single(LexedText.Lex("SELECT E'\\ud800'", repairs: [new QuoteRepair(7, 7)]).Diagnostics);

        // PostgreSQL's error is at the literal, and only the literal is shown.
        SyntaxTree tree = SyntaxTree.Parse("SELECT 'a;\nSELECT 1;");
        Assert.Equal(new TextSpan(7, 3), ((SourceLocation)tree.FirstError!.Location).Span);

        // The second reading has an error of its own.
        tree = SyntaxTree.Parse("SELECT 'a;\nSELECT 1 1;");
        Assert.Equal(["UnterminatedString", "SyntaxError"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id));
        tree = SyntaxTree.Parse("MOVE ,;\nSELECT to_timestamp(05 Dec 2000', 'DD Mon YYYY');\nSHOW FOR;");
        Assert.Contains(tree.Diagnostics, static diagnostic => diagnostic.Message == "syntax error at or near \"Dec\"");

        // The error of an earlier statement stood where the second reading has other tokens.
        tree = SyntaxTree.Parse("SELECT 1,\nUPDATE \"x\n\", a) \"");
        Assert.Null(TreeValidator.Check(tree, "SELECT 1,\nUPDATE \"x\n\", a) \""));

        // The quote that is passed over stands behind the prefix of its literal, and an earlier error stays.
        tree = SyntaxTree.Parse("SELECT 1 1;\nSELECT 2 2;\nSELECT f(b', 'c');");
        Assert.Equal([9, 21], tree.Diagnostics.Where(static diagnostic => diagnostic.Id == "SyntaxError").Take(2).Select(static diagnostic => ((SourceLocation)diagnostic.Location).Span.Start));

        // A quote that was passed over is a part of a quoted identifier when the text is read for the other kind of quote.
        tree = SyntaxTree.Parse("ELECT a\"\n\"y'AND'd';\nSELECT\"");
        Assert.Equal(new TextSpan(7, 1), ((SourceLocation)Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote").Location).Span);

        // The quote stands between the tokens of a type that is compared with another one.
        foreach (string type in (string[])["numeric(1')", "numeric(1', 2)", "numeric(a' + 1)", "int[3'][4]", "s.t'[]", "interval day' to second", "double' precision"])
        {
            string right = type.Replace("'", "", StringComparison.Ordinal);
            foreach ((string direct, string ordered) in ((string, string)[])[(type, right), (right, type)])
            {
                tree = SyntaxTree.Parse($"CREATE AGGREGATE a(VARIADIC x {direct} ORDER BY VARIADIC x {ordered}) (sfunc = 'f');\nSELECT 1;");
                Assert.Equal(["MissingOpeningQuote"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id).Skip(1));
            }
        }

        // An error without a position is known by its token, which has another number then.
        tree = SyntaxTree.Parse("SELECT \"a;\nSELECT b -- \"\n, E'\\xff', \"c");
        Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id == "InvalidByteSequence");

        // That there were more errors than are listed was only true for the first reading.
        tree = SyntaxTree.Parse("SELECT 1 2;\nSELECT 'a;\nSELECT 'd', 'e';\nSELECT 1;", new ParseOptions { MaxDiagnostics = 1 });
        Assert.Equal(["SyntaxError", "MissingClosingQuote"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id));

        // What ended an earlier statement does not count for this one.
        tree = SyntaxTree.Parse("SELECT " + new string('(', 12_000) + "1" + new string(')', 12_000) + ";\nSELECT 'a;\nSELECT 'b' FROM t;\nSELECT 1;");
        Assert.Equal(4, ((StatementListSyntax)tree.Root).Statements.Count);

        // A long string that is being typed ends behind the part that is compared as a rule.
        string typed = "COMMENT ON TABLE t IS 'One\n" + string.Concat(Enumerable.Repeat("and one more line of this text\n", 100));
        Assert.Equal(["SelectQuery[ SELECT 'a' ] ;", "SelectQuery[ SELECT 2 ] ;"], Statements(SyntaxTree.Parse(typed + "\nSELECT 'a';\nSELECT 2;")).Skip(1));
        Assert.Equal(["SelectQuery[ SELECT 1 ] ;", "SelectQuery[ SELECT 2 ] ;"], Statements(SyntaxTree.Parse(typed + "\nSELECT 1;\nSELECT 2;")).Skip(1));

        // The end of a line is not the end of the input.
        tree = SyntaxTree.Parse("SELECT 1 1;\nSELECT E'a\\ud83d\nSELECT 'b';\nSELECT 2;");
        Assert.Equal(["SyntaxError", "MissingClosingQuote"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id));

        // Any end of a line is one.
        foreach (string line in (string[])["\n", "\r", "\r\n"])
        {
            Assert.Equal(3, ((StatementListSyntax)SyntaxTree.Parse($"SELECT 'a;{line}SELECT 'b';{line}SELECT 1;").Root).Statements.Count);
        }
    }

    /// <summary>In a very long statement the readings are not compared. The literal at the error is the one, as a rule.</summary>
    [Fact]
    public void The_literal_without_its_quote_is_found_in_a_long_statement()
    {
        foreach (int rows in (int[])[10, 57, 100, 200, 400, 1000, 3000, 20_000])
        {
            string values = string.Concat(Enumerable.Repeat("('a', 1),\n", rows));
            SyntaxTree tree = SyntaxTree.Parse("INSERT INTO t VALUES " + values + "('b, 1);\nSELECT 'c' FROM t;\nSELECT 1;");
            Assert.Equal(["SelectQuery[ SELECT 'c' FromClause[ FROM t ] ] ;", "SelectQuery[ SELECT 1 ] ;"], Statements(tree).Skip(1));

            // So is the one among many strings of several lines that are right.
            values = string.Concat(Enumerable.Repeat("(1, 'some words\nand more words of a text'),", rows));
            tree = SyntaxTree.Parse("INSERT INTO t VALUES " + values + "(2, 'some words);\nSELECT 'c' FROM t;\nSELECT 1;");
            Assert.Equal(["SelectQuery[ SELECT 'c' FromClause[ FROM t ] ] ;", "SelectQuery[ SELECT 1 ] ;"], Statements(tree).Skip(1));

            // Some faulty statements before long bodies leave enough to compare the readings of the last one.
            string body = "CREATE FUNCTION f() RETURNS int LANGUAGE plpgsql AS '\nBEGIN\n" + string.Concat(Enumerable.Repeat("  UPDATE t SET a = 1;\n", Math.Min(rows, 700))) + "END;\n";
            tree = SyntaxTree.Parse("GO\n" + body + "';\n\nGO\n" + body + "';\n\nGO\n" + body + "';\n\n" + body + "\nSELECT 'c' FROM t;\nSELECT 1;");
            Assert.Equal(["SelectQuery[ SELECT 'c' FromClause[ FROM t ] ] ;", "SelectQuery[ SELECT 1 ] ;"], Statements(tree).TakeLast(2));
            Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");

            // A long string that is right uses up nothing of what later comparisons may read.
            string lines = string.Concat(Enumerable.Repeat("a line of a long text\n", rows));
            tree = SyntaxTree.Parse("SELECT 1 1, 'x\n" + lines + "';\nSELECT 'b;\nSELECT 'c' FROM t;\nSELECT 1;");
            Assert.Equal(["SelectQuery[ SELECT 'b; ]", "SelectQuery[ SELECT 'c' FromClause[ FROM t ] ] ;", "SelectQuery[ SELECT 1 ] ;"], Statements(tree).Skip(1));
        }
    }

    /// <summary>A missing quote costs its line. PostgreSQL's error stays where PostgreSQL finds it, and a warning shows the line.</summary>
    [Fact]
    public void A_missing_quote_is_shown_where_it_is_missing()
    {
        const string Text = "SELECT a FROM t WHERE b = 'c;\nSELECT 'd', 'e';\nSELECT 1;";
        SyntaxTree tree = SyntaxTree.Parse(Text);
        Assert.Equal(2, tree.Diagnostics.Length);
        Assert.Equal("syntax error at or near \"d\"", tree.Diagnostics[0].Message);
        Assert.Equal(
            Assert.Single(SyntaxTree.Parse(Text, new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError }).Diagnostics).PostgresPosition,
            tree.Diagnostics[0].PostgresPosition);
        Diagnostic warning = tree.Diagnostics[1];
        Assert.Equal("MissingClosingQuote", warning.Id);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.False(warning.IsPostgresCompatible);
        Assert.Equal(new TextSpan(Text.IndexOf("'c;", StringComparison.Ordinal), 3), ((SourceLocation)warning.Location).Span);
        Assert.Equal(3, ((StatementListSyntax)tree.Root).Statements.Count);

        // PostgreSQL's error says it already.
        tree = SyntaxTree.Parse("SELECT 'a;\nSELECT 1;");
        Assert.Equal("unterminated quoted string at or near \"'a;\nSELECT 1;\"", Assert.Single(tree.Diagnostics).Message);
        Assert.Equal(2, ((StatementListSyntax)tree.Root).Statements.Count);

        // Without a quote left over a string of several lines is one, whatever is wrong around it.
        tree = SyntaxTree.Parse("SELECT 1 1 'a;\nSELECT ';\nSELECT 'b';");
        Assert.DoesNotContain(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
        Assert.Equal(2, ((StatementListSyntax)tree.Root).Statements.Count);
    }

    /// <summary>The parse with little stack is done again on a larger one, also if the text was read again before.</summary>
    [Fact]
    public void A_missing_quote_has_the_same_tree_on_a_small_stack()
    {
        foreach (int depth in (int[])[60, 400, 900])
        {
            string text = "SELECT 1 'a;\nSELECT 'b' c d;\nSELECT 'e', " + new string('(', depth) + "a" + new string(')', depth) + ";\nSELECT \"x;\nSELECT 1;";
            SyntaxTree expected = SyntaxTree.Parse(text);
            Assert.Contains(expected.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
            foreach (int stack in (int[])[256, 384, 768])
            {
                SyntaxTree? tree = null;
                var thread = new Thread(() => tree = SyntaxTree.Parse(text), stack * 1024);
                thread.Start();
                thread.Join();
                Assert.Null(TreeValidator.Check(tree!, text));
                Assert.Equal(TreeText.Statements(expected), TreeText.Statements(tree!));
                Assert.Equal(expected.Diagnostics.Select(static diagnostic => diagnostic.ToString()), tree!.Diagnostics.Select(static diagnostic => diagnostic.ToString()));
            }
        }
    }

    /// <summary>TV-048 and TV-067: the cap leaves out only what is behind the first error, and says so.</summary>
    [Fact]
    public void There_are_not_more_diagnostics_than_asked_for()
    {
        SyntaxTree tree = SyntaxTree.Parse(string.Concat(Enumerable.Repeat("x;", 5000)));
        Assert.Equal(1001, tree.Diagnostics.Length);
        Assert.Equal(1000, tree.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Equal("TooManyErrors", tree.Diagnostics[^1].Id);
        Assert.False(tree.Diagnostics[^1].IsPostgresCompatible);
        Assert.All(((StatementListSyntax)tree.Root).Statements, static statement => Assert.IsType<BadStatementSyntax>(statement.Statement));

        // What PostgreSQL says before its first error is never left out, and then nothing is dropped here.
        string text = "SELECT " + string.Concat(Enumerable.Repeat(new string('a', 64) + ", ", 1001)) + "1 2";
        tree = SyntaxTree.Parse(text);
        Assert.Equal(1002, tree.Diagnostics.Length);
        Assert.Equal("syntax error at or near \"2\"", tree.Diagnostics[^1].Message);
        Assert.Equal(3, SyntaxTree.Parse("x; y; z; a;", new ParseOptions { MaxDiagnostics = 2 }).Diagnostics.Length);
    }

    /// <summary>TV-036 and TV-037: where bison's stack runs out, the rest of the statement is skipped, and the next one is parsed.</summary>
    [Fact]
    public void Behind_a_statement_that_is_too_deep_the_next_one_is_parsed()
    {
        string deep = "SELECT " + new string('(', 10_000) + "1" + new string(')', 10_000);
        SyntaxTree tree = SyntaxTree.Parse(deep + "; SELECT 1");
        Diagnostic error = Assert.Single(tree.Diagnostics);
        Assert.Equal("memory exhausted at or near \"(\"", error.Message);
        Assert.Equal(10_004, error.PostgresPosition.Position);
        StatementListSyntax root = Assert.IsType<StatementListSyntax>(tree.Root);
        Assert.Equal(2, root.Statements.Count);
        Assert.Equal("SelectQuery[ SELECT 1 ]", TreeText.Of(root.Statements[1]));
        Assert.Null(TreeValidator.Check(tree, deep + "; SELECT 1"));

        error = Assert.Single(SyntaxTree.Parse("SELECT 1; " + deep).Diagnostics);
        Assert.Equal(10_012, error.PostgresPosition.Position);
    }

    [Theory]
    [InlineData(SqlParseMode.TypeName, "int,", "syntax error at or near \",\"", "int {,}")]
    [InlineData(SqlParseMode.TypeName, "numeric(10 2) x", "syntax error at or near \"2\"", "NumericTypeName[ numeric TypeModifiers[ ( 10 ~CommaToken 2 ) ] ] {x}")]
    [InlineData(SqlParseMode.PlpgsqlExpression, "a b c FROM t", "syntax error at or near \"c\"", "PlpgsqlExpression[ ExpressionTarget[ a b ] ~CommaToken c FromClause[ FROM t ] ]")]
    [InlineData(SqlParseMode.PlpgsqlAssignment1, "x = = 1", "syntax error at or near \"=\"", "PlpgsqlAssignment[ x = {=} 1 ]")]
    [InlineData(SqlParseMode.PlpgsqlAssignment1, "order.a := a + 1", "syntax error at or near \"order\"", "PlpgsqlAssignment[ order FieldSelection[ . a ] := BinaryExpression[ a + 1 ] ]")]
    [InlineData(SqlParseMode.PlpgsqlExpression, "desc = 1 AND b", "syntax error at or near \"desc\"", "BinaryExpression[ BinaryExpression[ desc = 1 ] AND b ]")]
    [InlineData(SqlParseMode.TypeName, "order(3)", "syntax error at or near \"order\"", "GenericTypeName[ order TypeModifiers[ ( 3 ) ] ]")]
    [InlineData(SqlParseMode.PlpgsqlAssignment1, "a := , UNION", "syntax error at or near \",\"", "PlpgsqlAssignment[ a := ] {,} {UNION}")]
    [InlineData(SqlParseMode.PlpgsqlExpression, "= UNION", "syntax error at or near \"=\"", "{=} {UNION}")]
    [InlineData(SqlParseMode.PlpgsqlExpression, ") UNION SELECT 1", "syntax error at or near \")\"", "{)} {UNION} {SELECT} {1}")]
    [InlineData(SqlParseMode.PlpgsqlAssignment1, "x := 1; y", "syntax error at or near \";\"", "PlpgsqlAssignment[ x := 1 ] {;} {y}")]
    [InlineData(SqlParseMode.PlpgsqlExpression, "a = 'b\nAND c = 1", "unterminated quoted string at or near \"'b\nAND c = 1\"", "BinaryExpression[ BinaryExpression[ a = 'b ] AND BinaryExpression[ c = 1 ] ]")]
    [InlineData(SqlParseMode.PlpgsqlAssignment1, "x := 'b\n|| c || d", "unterminated quoted string at or near \"'b\n|| c || d\"", "PlpgsqlAssignment[ x := BinaryExpression[ BinaryExpression[ 'b || c ] || d ] ]")]
    [InlineData(SqlParseMode.TypeName, "\"a\n(1)", "unterminated quoted identifier at or near \"\"a\n(1)\"", "GenericTypeName[ \"a TypeModifiers[ ( 1 ) ] ]")]
    public void The_other_modes_go_on_too(SqlParseMode mode, string text, string error, string expected)
    {
        SyntaxTree tree = SyntaxTree.Parse(text, mode);
        Assert.Equal(error, tree.FirstError!.Message);
        string content = TreeText.Of(tree.Root);
        int start = content.IndexOf("[ ", StringComparison.Ordinal);
        Assert.Equal(expected, (start < 0 ? content : content[(start + 2)..^1]).TrimEnd());
        Assert.Null(TreeValidator.Check(tree, text));
    }
}
