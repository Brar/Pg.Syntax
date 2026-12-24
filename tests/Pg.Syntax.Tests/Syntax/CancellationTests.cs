using Pg.Syntax.Syntax;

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
    /// Long texts that keep one part of the library busy: the lexer, the filter, the parser, the corrections, the search for a
    /// missing quote, and the notices. Each takes much longer than the time until it is cancelled, so a part without a check
    /// would end without the exception.
    /// </summary>
    [Theory]
    [InlineData("SELECT a, 'b' || c FROM t WHERE d = 1;\n", 600_000, "")]
    [InlineData("+", 20_000_000, "")]
    [InlineData("1a ", 4_000_000, "")]
    [InlineData("(a + 1) * b + ", 1_500_000, "1")]
    [InlineData("SELECT a b c d FROM t WHERE x y;\n", 300_000, "")]
    [InlineData("SELECT 'a, b FROM t WHERE c = 'd' e f g;\n", 300_000, "")]
    [InlineData("SELECT aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa;\n", 200_000, "")]
    [InlineData("U&'\\0061' ", 2_000_000, "")]
    public void A_long_parse_ends_soon(string piece, int count, string end)
    {
        string text = (piece[0] == '(' ? "SELECT " : "") + string.Concat(Enumerable.Repeat(piece, count)) + end;
        using var source = new CancellationTokenSource();
        CancelAfter(source, 150);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => SyntaxTree.Parse(text, cancellationToken: source.Token));

        Assert.Equal(source.Token, exception.CancellationToken);
    }

    [Fact]
    public void A_parse_on_the_large_stack_can_be_cancelled()
    {
        // Deep enough for the second run on the large stack, and then long.
        string text = "SELECT " + new string('(', 4000) + "1" + new string(')', 4000) + string.Concat(Enumerable.Repeat(", a + 1", 2_000_000));
        using var source = new CancellationTokenSource();
        CancelAfter(source, 400);
        Exception? caught = null;
        var small = new Thread(
            () => caught = Record.Exception(() => { SyntaxTree.Parse(text, cancellationToken: source.Token); }), 512 * 1024);
        small.Start();
        small.Join();

        Assert.IsType<OperationCanceledException>(caught);
    }

    /// <summary>With a thread of its own: a timer waits for the thread pool, which other tests keep busy for seconds.</summary>
    private static void CancelAfter(CancellationTokenSource source, int milliseconds)
    {
        var thread = new Thread(() =>
        {
            Thread.Sleep(milliseconds);
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The test is over, and has failed.
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
        thread.Start();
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
