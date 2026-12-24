using Pg.Syntax.Lexing;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>A parse that is cancelled ends soon, and with nothing but an <see cref="OperationCanceledException"/> (syntax-tree.md §5.3).</summary>
public class CancellationTests
{
    [Fact]
    public void A_token_that_is_cancelled_already_ends_the_parse()
    {
        var cancelled = new CancellationToken(canceled: true);

        foreach (string text in new[] { "", "SELECT 1", "SELECT 'a" })
        {
            Assert.Equal(cancelled, Assert.Throws<OperationCanceledException>(() => SyntaxTree.Parse(text, cancellationToken: cancelled)).CancellationToken);
        }

    }

    /// <summary>
    /// The steps between the lexer and the parser. For a text of a few megabytes each of them goes through a hundred megabytes, also
    /// if there is nothing for it to do: this text has no token that the filter looks at.
    /// </summary>
    [Fact]
    public void The_steps_between_the_lexer_and_the_parser_can_be_cancelled()
    {
        var cancelled = new CancellationToken(canceled: true);
        LexedText lexed = LexedText.Lex("a b c");
        LexDiagnostic[] errors = [.. LexedText.Lex("1a 1b").Diagnostics];
        List<LexDiagnostic>? diagnostics = null;

        Assert.Throws<OperationCanceledException>(() => TokenFilter.Run(lexed.Text, lexed.Tokens, ref diagnostics, cancelled));
        Assert.Throws<OperationCanceledException>(() => LongArrays.Copy<TokenData>(lexed.Tokens, new TokenData[lexed.Tokens.Length], cancelled));
        byte[] target = new byte[LongArrays.PieceBytes + 1];
        Assert.Throws<OperationCanceledException>(() => LongArrays.Copy<byte>([.. Enumerable.Repeat((byte)1, target.Length)], target, cancelled));
        Assert.DoesNotContain((byte)1, target);         // it looks before each piece, not only at the end
        Assert.Throws<OperationCanceledException>(() => LexedText.Merge(errors, errors, cancelled));
        Assert.Throws<OperationCanceledException>(() => LexedText.Merge(errors, [], cancelled));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(LongArrays.PieceBytes / sizeof(int))]
    [InlineData((LongArrays.PieceBytes / sizeof(int)) + 1)]
    [InlineData((3 * LongArrays.PieceBytes / sizeof(int)) + 7)]
    public void A_copy_in_pieces_is_the_whole_array(int length)
    {
        int[] source = [.. Enumerable.Range(1, length)];
        int[] target = new int[length + 1];

        LongArrays.Copy<int>(source, target, CancellationToken.None);

        Assert.Equal([.. source, 0], target);
    }

    /// <summary>The errors of the lexer and those of the filter, in the order in which PostgreSQL would find them.</summary>
    [Theory]
    [InlineData("", "U&'\\zz' 1a ", "")]
    [InlineData("1a ", "U&'\\zz' ", "")]
    [InlineData("U&'\\zz' ", "1a ", "")]
    [InlineData("", "U&'\\zz' ", "1a")]
    [InlineData("", "1a ", "/* open")]
    public void Many_errors_stay_in_order(string start, string piece, string end)
    {
        const int Count = 40_000;
        LexedText lexed = LexedText.Lex(start + string.Concat(Enumerable.Repeat(piece, Count)) + end);

        int errors = (piece.Length > 8 ? 2 : 1) * Count;
        Assert.Equal(errors + (start.Length > 0 ? 1 : 0) + (end.Length > 0 ? 1 : 0), lexed.Diagnostics.Length);
        for (int i = 1; i < lexed.Diagnostics.Length; i++)
        {
            Assert.True(LexDiagnostic.CompareKeys(lexed.Diagnostics[i - 1], lexed.Diagnostics[i]) < 0, $"The error {i} comes before the one in front of it.");
        }

        Assert.Equal(end.StartsWith("/*", StringComparison.Ordinal), lexed.HasOpenComment);
    }

    /// <summary>The lexer alone, because it would be the first to see a cancellation: long rows of tokens, and one row of signs.</summary>
    [Theory]
    [InlineData("SELECT a, 'b' || c FROM t WHERE d = 1;\n", 100_000)]
    [InlineData("+", 5_000_000)]
    public void A_long_text_can_be_cancelled_in_the_lexer(string piece, int count)
    {
        SourceText text = SourceText.From(string.Concat(Enumerable.Repeat(piece, count)));

        AssertCancelled(token => LexedText.Lex(text, new TextSpan(0, text.Length), BackslashQuoteMode.SafeEncoding, cancellationToken: token));
    }

    /// <summary>
    /// The parser alone, on a text that the lexer has read before. Each text keeps one part of it busy: shifting tokens, passing
    /// over junk, the corrections, the comparison of readings where a quote is missing, the notices, and the errors.
    /// </summary>
    [Theory]
    [InlineData("SELECT a, 'b' || c FROM t WHERE d = 1;\n", 30_000, "")]
    [InlineData("+", 5_000_000, "")]
    [InlineData("a.x b.y ", 400_000, "SELECT ")]
    [InlineData(") ", 2_000_000, "SELECT ")]
    [InlineData(".a", 1_000_000, "SELECT * FROM a")]
    [InlineData("(a + 1) * b + ", 100_000, "SELECT ")]
    [InlineData("SELECT a b c d FROM t WHERE x y;\n", 20_000, "")]
    [InlineData("SELECT 'a, b FROM t WHERE c = 'd' e f g;\n", 20_000, "SELECT 'a;\n")]
    [InlineData("SELECT aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa;\n", 40_000, "")]
    [InlineData("1a ", 300_000, "")]
    public void A_long_text_can_be_cancelled_in_the_parser(string piece, int count, string start)
    {
        string text = start + string.Concat(Enumerable.Repeat(piece, count));
        var options = new ParseOptions { MaxDiagnostics = int.MaxValue };

        AssertCancelled(() => LexedText.Lex(text), (lexed, token) => Parser.ParseTree(lexed, SqlParseMode.Default, options, token));
    }

    [Fact]
    public void A_parse_on_the_large_stack_can_be_cancelled()
    {
        // Too deep for the small stack, so that the parse begins again on a large one, and then long.
        string text = "SELECT " + new string('(', 4000) + "1" + new string(')', 4000) + string.Concat(Enumerable.Repeat(", a + 1", 250_000));

        AssertCancelled(() => LexedText.Lex(text), static (lexed, token) =>
        {
            Exception? caught = null;
            var small = new Thread(() => caught = Record.Exception(() => { Parser.ParseTree(lexed, SqlParseMode.Default, ParseOptions.Default, token); }), 512 * 1024);
            small.Start();
            small.Join();
            if (caught is not null)
            {
                throw caught;
            }
        });
    }

    private static void AssertCancelled(Action<CancellationToken> run) => AssertCancelled(static () => LexedText.Lex(""), (_, token) => run(token));

    /// <summary>
    /// Cancels a run at several moments, from a third of its time on. A part that never looks would go on to its end each time.
    /// One time out of a few has to do, because a busy machine can let the thread that cancels wait. It can also make the first run
    /// many times longer than the others, so each run that ends says anew how long one takes.
    /// </summary>
    private static void AssertCancelled(Func<LexedText> prepare, Action<LexedText, CancellationToken> run)
    {
        LexedText lexed = prepare();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        run(lexed, CancellationToken.None);
        TimeSpan whole = watch.Elapsed;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            using var source = new CancellationTokenSource();
            using var started = new ManualResetEventSlim();
            TimeSpan delay = whole * (0.35 + (0.05 * (attempt % 6)));
            var thread = new Thread(() =>
            {
                started.Wait();
                Thread.Sleep(delay);
                source.Cancel();
            })
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
            lexed = prepare();
            thread.Start();
            started.Set();
            watch.Restart();
            try
            {
                run(lexed, source.Token);
                whole = watch.Elapsed < whole ? watch.Elapsed : whole;
            }
            catch (OperationCanceledException exception)
            {
                Assert.Equal(source.Token, exception.CancellationToken);
                thread.Join();
                return;
            }

            thread.Join();
        }

        Assert.Fail($"It was never cancelled. The whole run takes {whole.TotalMilliseconds:F0} ms.");
    }

    /// <summary>The checks do not change a tree, wherever they fall.</summary>
    [Fact]
    public void A_token_that_is_never_cancelled_changes_nothing()
    {
        using var source = new CancellationTokenSource();
        string text = string.Concat(Enumerable.Repeat("SELECT a b, f(c d), 'e FROM t;\nSELECT 'g';\n", 1500));

        SyntaxTree expected = SyntaxTree.Parse(text);
        SyntaxTree actual = SyntaxTree.Parse(text, cancellationToken: source.Token);

        Assert.Equal(TreeText.Statements(expected), TreeText.Statements(actual));
        Assert.Equal(expected.Diagnostics.Select(static diagnostic => diagnostic.ToString()), actual.Diagnostics.Select(static diagnostic => diagnostic.ToString()));
    }
}
