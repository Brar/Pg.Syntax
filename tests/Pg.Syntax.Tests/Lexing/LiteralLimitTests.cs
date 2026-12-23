using System.Runtime.CompilerServices;
using System.Text;
using Pg.Syntax.Lexing;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// A-01 (lexer.md §5.2): PostgreSQL fails with <c>invalid memory alloc request size 1073741824</c> once the bytes it
/// has collected for one literal reach 2^29. Every row here was asked of PostgreSQL 19.0 at the real size on
/// 2026-12-04 (the inputs are 512 MiB each, too large for the golden files); the tests run the same inputs with a
/// lowered limit, and one of them at the real size.
/// </summary>
public class LiteralLimitTests
{
    private const int N = 96;

    /// <summary>The input with <c>{n-k}</c> replaced by that many repetitions of the character before it.</summary>
    private static string Expand(string pattern, int n)
    {
        var text = new StringBuilder();
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '{')
            {
                int close = pattern.AsSpan(i).IndexOf('}') + i;
                string count = pattern[(i + 1)..close];
                int repeat = count == "n" ? n : count == "n/2" ? n / 2 : n - int.Parse(count[2..], System.Globalization.CultureInfo.InvariantCulture);
                text.Append(text[^1], repeat - 1);
                i = close;
            }
            else
            {
                text.Append(pattern[i]);
            }
        }

        return text.ToString();
    }

    private static LexedText Lex(string text, int limit, BackslashQuoteMode backslashQuote = BackslashQuoteMode.SafeEncoding) =>
        LexedText.Lex(text, default(SqlKeywords), backslashQuote, filter: true, literalLimit: limit);

    [Theory]
    // Plain strings: 2^29 - 1 bytes pass, 2^29 fail; the error comes before the end of an unterminated string.
    [InlineData("SELECT 'a{n-1}'", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT 'a{n}'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT 'a{n}", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // A doubled quote is one byte; the segments of a continued string count together.
    [InlineData("SELECT 'a{n-2}'''", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT 'a{n-1}'''", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT 'a{n/2}'\n'a{n/2}'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // Bytes, not characters: U+20AC has three.
    [InlineData("SELECT '€{n/2}'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // A bit string has its leading letter in the buffer.
    [InlineData("SELECT B'0{n-2}'", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT B'0{n-1}'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT X'0{n-1}'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // Quoted identifiers and dollar-quoted strings.
    [InlineData("SELECT \"a{n}\"", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT U&\"a{n}", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT $$a{n-1}$$", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT $$a{n}$$", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT $q$a{n}$q", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // Escape strings: an escape counts as the bytes it stands for.
    [InlineData("SELECT E'a{n-2}\\x41'", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT E'a{n-1}\\x41'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT E'z{n-5}\\ud83d\\ude00'", nameof(LexDiagnosticCode.None))]
    [InlineData("SELECT E'z{n-4}\\ud83d\\ude00'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    // Whichever PostgreSQL meets first: the error of an escape, or the limit. An escape with an error adds nothing.
    [InlineData("SELECT E'\\u12z{n}'", nameof(LexDiagnosticCode.InvalidUnicodeEscape))]
    [InlineData("SELECT E'z{n}\\u12'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT E'z{n-1}\\u12'", nameof(LexDiagnosticCode.InvalidUnicodeEscape))]
    [InlineData("SELECT E'z{n-1}\\ud800z'", nameof(LexDiagnosticCode.InvalidSurrogatePair))]
    // The check of the bytes comes at the end of the string, so the limit comes first.
    [InlineData("SELECT E'z{n-1}\\xff'", nameof(LexDiagnosticCode.LiteralTooLarge))]
    [InlineData("SELECT E'\\xffz{n-2}'", nameof(LexDiagnosticCode.InvalidByteSequence))]
    public void A_literal_fails_where_PostgreSQLs_buffer_cannot_grow(string pattern, string expectedCode)
    {
        LexDiagnosticCode expected = Enum.Parse<LexDiagnosticCode>(expectedCode);
        foreach (int n in new[] { N, 30 })
        {
            LexedText lexed = Lex(Expand(pattern, n), n);
            LexDiagnostic[] errors = [.. lexed.Diagnostics.Where(static d => d.IsError)];
            if (expected == LexDiagnosticCode.None)
            {
                Assert.Empty(errors);
            }
            else
            {
                // One error for the literal, and with A-01 nothing that PostgreSQL would say later.
                Assert.Equal(expected, Assert.Single(errors).Code);
                Assert.True(expected != LexDiagnosticCode.LiteralTooLarge || lexed.Diagnostics.Length == 1);
                Assert.True((lexed.Tokens[1].Flags & TokenFlags.HasLexError) != 0);
            }
        }
    }

    [Fact]
    public void An_unsafe_backslash_quote_at_the_limit_is_reported_first()
    {
        LexedText lexed = Lex(Expand("SELECT E'z{n-1}\\''", N), N, BackslashQuoteMode.Off);
        Assert.Equal(LexDiagnosticCode.UnsafeBackslashQuote, Assert.Single(lexed.Diagnostics).Code);
        Assert.Equal(LexDiagnosticCode.LiteralTooLarge, Assert.Single(Lex(Expand("SELECT E'z{n}\\''", N), N, BackslashQuoteMode.Off).Diagnostics).Code);
    }

    [Fact]
    public void The_error_is_PostgreSQLs_without_a_position_and_the_lexer_goes_on()
    {
        LexedText lexed = Lex(Expand("SELECT 'a{n}', \"b{n-1}\", 2", 70), 70);
        Assert.Equal(
            [LexDiagnosticCode.LiteralTooLarge, LexDiagnosticCode.IdentifierTruncated],
            lexed.Diagnostics.Select(static d => d.Code));
        RenderedDiagnostic rendered = LexMessages.Render(lexed, lexed.FirstError!.Value);
        Assert.Equal(
            ("ERROR", "XX000", "invalid memory alloc request size 1073741824", (string?)null, 0),
            (rendered.Severity, rendered.SqlState, rendered.Message, rendered.Hint, rendered.CursorPosition));
        Assert.Equal(7, lexed.Tokens.Length);

        // An identifier that is too large gets no truncation notice: PostgreSQL does not come that far.
        Assert.Equal(LexDiagnosticCode.LiteralTooLarge, Assert.Single(Lex(Expand("SELECT \"b{n}\"", 70), 70).Diagnostics).Code);
    }

    [Fact]
    public void The_limit_is_2_to_the_29th_bytes()
    {
        Assert.Equal(536_870_912, Lexer<SqlKeywords>.LiteralByteLimit);
        Assert.Equal("SELECT 0 6\n!ERROR XX000 0 invalid memory alloc request size 1073741824\n", DumpTooLarge());
        Assert.Equal((3, 0, (1 << 29) + 8), LexLargest());

        // Each text is 1 GiB of memory. Their own methods, so that the first is garbage before the second is made.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string DumpTooLarge() => CanonicalLexerDump.Core(Select(1 << 29));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (int Tokens, int Diagnostics, int End) LexLargest()
        {
            LexedText lexed = LexedText.Lex(Select((1 << 29) - 1));
            return (lexed.Tokens.Length, lexed.Diagnostics.Length, lexed.Tokens[^1].Start);
        }

        static string Select(int bytes) => string.Create(bytes + 9, 0, static (span, _) =>
        {
            span.Fill('a');
            "SELECT '".CopyTo(span);
            span[^1] = '\'';
        });
    }

    [Fact]
    public void Long_texts_reach_the_sinks_in_parts()
    {
        // More than one part, a surrogate pair across the border of two, and lone halves.
        string text = new string('€', TextParts.MaxLength - 1) + "😀" + new string('a', 10) + "\uD800" + new string('é', TextParts.MaxLength) + "\uDC00";
        var bytes = new Utf8Sink(16);
        bytes.Text(text, 0);
        Assert.False(bytes.Overflowed);
        Assert.True(bytes.Bytes.SequenceEqual(Encoding.UTF8.GetBytes(text)));
        bytes.Dispose();
        var characters = new Utf16Sink(text.Length);
        characters.Text(text, 0);
        Assert.Equal(LexedText.ReplaceLoneSurrogates(text), characters.GetValue());
        characters.Dispose();

        int total = Encoding.UTF8.GetByteCount(text);
        var exact = new LimitSink(total);
        exact.Text(text, 7);
        Assert.Equal(7, exact.CrossingOffset);
        var more = new LimitSink(total + 1);
        more.Text(text, 7);
        Assert.Equal(-1, more.CrossingOffset);
        more.Byte(0, 9, 1);
        Assert.Equal(9, more.CrossingOffset);
    }
}
