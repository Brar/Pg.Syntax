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

        return lexed.VisibleLength != text.Length || lexed.Diagnostics.Any(static diagnostic => diagnostic.Code == LexDiagnosticCode.UnterminatedComment);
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
    public void Going_on_is_linear(string name, string unit, string prefix, string suffix)
    {
        const int Size = 1 << 20;
        string text = prefix + string.Concat(Enumerable.Repeat(unit, Size / unit.Length)) + suffix;
        var watch = Stopwatch.StartNew();
        SyntaxTree tree = SyntaxTree.Parse(text);
        watch.Stop();

        // At most two seconds in a debug build; quadratic work would take minutes.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{name}: {watch.Elapsed.TotalSeconds:F1} s");
        Assert.Null(TreeValidator.Check(tree, text));
        Assert.True(tree.HasErrors);
        Assert.InRange(tree.Diagnostics.Length, 1, 1001);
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
