using System.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// The plan's stability rules for the lexer: linear time on every input, and no heap allocation per token.
/// </summary>
public class LexerScalingTests
{
    /// <summary>
    /// The size of each input in characters. Linear work on it takes some tens of milliseconds. Quadratic work
    /// takes minutes even where each step is a vectorized scan: a megabyte was too small to tell (the first
    /// version of this test let such a case pass on a fast machine; it failed only on a slower one).
    /// </summary>
    private const int Size = 1 << 22;

    private static string Repeat(string unit, string prefix = "", string suffix = "") =>
        prefix + string.Concat(Enumerable.Repeat(unit, Size / unit.Length)) + suffix;

    /// <summary>
    /// Inputs on which a scanner that looks at the same text again and again is quadratic: runs of operator
    /// characters with signs and comment starts, nested comments, dollar signs, and what stands between strings.
    /// </summary>
    private static readonly Dictionary<string, Func<string>> s_adversaries = new(StringComparer.Ordinal)
    {
        ["signs"] = () => Repeat("+"),
        ["signs before a blocking character"] = () => Repeat("+-", suffix: "~"),
        ["operators that end in signs"] = () => Repeat("=-"),
        ["an operator run with a comment start at its end"] = () => Repeat("<", suffix: "/*"),
        ["nested comment starts"] = () => Repeat("/*"),
        ["nested comments"] = () => Repeat("/*", suffix: Repeat("*/")),
        ["stars and slashes in a comment"] = () => Repeat("*/*", prefix: "/* /*"),
        ["operators between comments, all of operator characters"] = () => Repeat("+/**/"),
        ["operators before line comments"] = () => Repeat("<--\n"),
        ["stars before comments"] = () => Repeat("*/*x*/"),
        ["line comments"] = () => Repeat("--\n"),
        ["dollar signs"] = () => Repeat("$"),
        ["other delimiters in a dollar-quoted string"] = () => Repeat("$a$b", prefix: "$q$", suffix: "$q$"),
        ["failed delimiters in a dollar-quoted string"] = () => Repeat("$a ", prefix: "$q$"),
        ["a long tag that never closes"] = () => Repeat("a", prefix: "$"),
        ["string segments"] = () => Repeat("'a'\n"),
        ["comments after a string, and no next segment"] = () => Repeat("-- c\n", prefix: "'a' \n", suffix: "x"),
        ["strings, each before a long gap"] = () => Repeat("'a'" + new string(' ', 200) + "\n" + new string(' ', 200) + "x "),
        ["doubled quotes"] = () => Repeat("''", prefix: "'", suffix: "'"),
        ["escapes"] = () => Repeat("\\u0041\\x41\\101\\n", prefix: "E'", suffix: "'"),
        ["escapes with bytes to check"] = () => Repeat("\\xC3\\xA9", prefix: "E'", suffix: "'"),
        ["escapes with errors"] = () => Repeat("\\u12 ", prefix: "E'", suffix: "'"),
        ["Unicode escapes"] = () => Repeat("\\0041\\+01F600", prefix: "U&'", suffix: "'"),
        ["Unicode literals with escape clauses"] = () => Repeat("U&'d!0061' UESCAPE '!' "),
        ["Unicode literals with errors"] = () => Repeat("U&'\\12' U&'a' UESCAPE 'ab' U&\"\\D800\" "),
        ["doubled quotes in an identifier"] = () => Repeat("\"\"", prefix: "\"", suffix: "\""),
        ["an unterminated identifier"] = () => Repeat("a", prefix: "\""),
        ["one identifier"] = () => Repeat("a"),
        ["one identifier outside ASCII"] = () => Repeat("é"),
        ["digits"] = () => Repeat("1"),
        ["digits and underscores"] = () => Repeat("1_"),
        ["hexadecimal digits"] = () => Repeat("f", prefix: "0x"),
        ["numbers with junk"] = () => Repeat("1x "),
        ["parameters with junk"] = () => Repeat("$1a "),
        ["dots"] = () => Repeat("."),
        ["open brackets"] = () => Repeat("("),
        ["brackets of both kinds"] = () => Repeat("([)]"),
        ["keywords the filter looks behind"] = () => Repeat("NOT NULLS WITH WITHOUT FORMAT "),
        ["truncated identifiers"] = () => Repeat(new string('a', 70) + " "),
        ["surrogate pairs"] = () => Repeat("😀 "),
        ["lone surrogates"] = () => Repeat("\uD800 "),
        ["characters that are no token"] = () => Repeat("\\"),
        ["blanks"] = () => Repeat(" "),
    };

    /// <summary>The names only: a megabyte of text is no good as the name of a test.</summary>
    public static TheoryData<string> Adversaries() => [.. s_adversaries.Keys];

    [Theory]
    [MemberData(nameof(Adversaries))]
    public void The_lexer_is_linear(string name)
    {
        string text = s_adversaries[name]();
        var watch = Stopwatch.StartNew();
        LexedText lexed = LexedText.Lex(text);

        // Rendering the first error and asking for a position at the end are part of the promise.
        if (lexed.FirstError is LexDiagnostic error)
        {
            _ = LexMessages.Render(lexed, error);
        }

        _ = lexed.CursorPosition(lexed.VisibleLength);
        watch.Stop();

        // Four megabytes take some tens of milliseconds. The limit is far above that, for slow and busy machines,
        // and far below what quadratic work would need.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"{name}: {watch.Elapsed.TotalSeconds:F1} s for {text.Length} characters, {lexed.Tokens.Length} tokens");
    }

    [Fact]
    public void Positions_and_dumps_of_a_long_text_with_many_diagnostics_are_linear()
    {
        // 100,000 notices, each with a position to convert, in a text full of surrogate pairs.
        string text = Repeat("😀" + new string('a', 70) + " ");
        var watch = Stopwatch.StartNew();
        (string core, string filtered) = CanonicalLexerDump.Both(text);
        watch.Stop();
        Assert.Equal(core, filtered);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed.TotalSeconds:F1} s");
    }

    [Theory]
    [InlineData("SELECT a, b1, \"c\", 'd', 12, 1.5, $1 FROM t WHERE x <= y AND z NOT IN (1, 2) -- c\n")]
    [InlineData("INSERT INTO t (a) VALUES (E'a\\n', U&'d\\0061t' , $q$ body $q$, x'1F') /* c */ ;\n")]
    public void Lexing_allocates_the_token_array_and_nothing_per_token(string statement)
    {
        // 150 statements: some thousand tokens, and a result below the size at which arrays go to the large
        // object heap. Larger results cause full collections, after which the pool may drop its buffers; then
        // the working buffer would be counted too.
        string text = string.Concat(Enumerable.Repeat(statement, 150));
        LexedText warmUp = LexedText.Lex(text);
        int tokens = warmUp.Tokens.Length;
        Assert.Empty(warmUp.Diagnostics);

        // The result is the array of tokens, 16 bytes each, and one small object. The working buffer comes from
        // the pool; should the pool have to make a new one, another run does without: the best of the runs counts.
        long best = long.MaxValue;
        for (int run = 0; run < 50; run++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            LexedText lexed = LexedText.Lex(text);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(lexed);
            best = Math.Min(best, allocated);
        }

        Assert.InRange(tokens, 2_000, 5_000);
        Assert.InRange(best, 16L * tokens, (16L * tokens) + 256);
    }
}
