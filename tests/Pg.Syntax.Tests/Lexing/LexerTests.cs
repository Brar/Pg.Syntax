using System.Runtime.CompilerServices;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// What the oracle cannot say about the lexer: the storage, the inputs PostgreSQL cannot receive (U+0000, lone
/// surrogates), what the lexer does after PostgreSQL would have stopped, and the notes the filter leaves on the
/// tokens. Everything PostgreSQL can say is in <see cref="LexerOracleTests"/>.
/// </summary>
public class LexerTests
{
    private static SyntaxKind[] Kinds(LexedText lexed) => [.. lexed.Tokens.Select(static token => token.Kind)];

    [Fact]
    public void A_token_takes_16_bytes() => Assert.Equal(16, Unsafe.SizeOf<TokenData>());

    [Fact]
    public void The_empty_text_is_one_end_of_file_token()
    {
        LexedText lexed = LexedText.Lex("");
        TokenData end = Assert.Single(lexed.Tokens);
        Assert.Equal((SyntaxKind.EndOfFileToken, 0, 0), (end.Kind, end.Start, end.Length));
        Assert.Empty(lexed.Diagnostics);
    }

    [Fact]
    public void The_text_from_the_first_NUL_on_is_ignored_with_a_library_warning()
    {
        // PostgreSQL takes its input as a C string (lexer.md §1.3): nothing after the NUL can be an error.
        LexedText lexed = LexedText.Lex("SELECT 1\0 'unterminated /* \0");
        Assert.Equal(8, lexed.VisibleEnd);
        Assert.Equal([SyntaxKind.SelectKeyword, SyntaxKind.IntegerLiteralToken, SyntaxKind.EndOfFileToken], Kinds(lexed));
        Assert.Equal(8, lexed.Tokens[^1].Start);
        LexDiagnostic warning = Assert.Single(lexed.Diagnostics);
        Assert.Equal(LexDiagnosticCode.TextAfterNul, warning.Code);
        Assert.True(warning.IsLibraryWarning);
        Assert.Equal(8, warning.Position);
        Assert.Null(lexed.FirstError);
        Assert.Equal("SELECT 0 6\nICONST 7 8 i:1\n$end 8 8\n", CanonicalLexerDump.Core("SELECT 1\0 'unterminated"));
    }

    [Fact]
    public void A_lone_surrogate_is_an_identifier_character_and_reads_as_U_FFFD()
    {
        // lexer.md §1.4. Three bytes in UTF-8, as U+FFFD has; one character for positions.
        LexedText lexed = LexedText.Lex("SELECT a\uD800b, '\uDC00' x");
        Assert.Equal(
            [SyntaxKind.SelectKeyword, SyntaxKind.IdentifierToken, SyntaxKind.CommaToken, SyntaxKind.StringLiteralToken, SyntaxKind.IdentifierToken, SyntaxKind.EndOfFileToken],
            Kinds(lexed));
        Assert.True(lexed.HasLoneSurrogate);
        Assert.Equal("a\uFFFDb", lexed.CoreValueOf(1));
        Assert.Equal("\uFFFD", lexed.CoreValueOf(3));
        LexDiagnostic warning = Assert.Single(lexed.Diagnostics);
        Assert.Equal((LexDiagnosticCode.LoneSurrogate, 8), (warning.Code, warning.Position));
        Assert.Null(lexed.FirstError);

        // 21 lone surrogates are 63 bytes: no truncation. 22 are 66: cut to 21.
        Assert.DoesNotContain(LexedText.Lex(new string('\uD800', 21)).Diagnostics, static d => d.IsNotice);
        LexedText truncated = LexedText.Lex(new string('\uD800', 22));
        Assert.Contains(truncated.Diagnostics, static d => d.Code == LexDiagnosticCode.IdentifierTruncated);
        Assert.Equal(new string('\uFFFD', 21), truncated.CoreValueOf(0));
    }

    [Fact]
    public void A_surrogate_pair_is_one_character_and_four_bytes()
    {
        // 16 pairs are 64 bytes: truncated to 15 characters, 60 bytes.
        string name = string.Concat(Enumerable.Repeat("😀", 16));
        LexedText lexed = LexedText.Lex("SELECT " + name + " +");
        Assert.False(lexed.HasLoneSurrogate);
        Assert.Equal(string.Concat(Enumerable.Repeat("😀", 15)), lexed.CoreValueOf(1));
        Assert.Equal(7 + 32 + 1, lexed.Tokens[2].Start);
        Assert.Equal(7 + 16 + 1 + 1, lexed.CursorPosition(lexed.Tokens[2].Start));
    }

    [Fact]
    public void Cursor_positions_count_characters_in_long_texts()
    {
        // More than one block of the position map, with pairs across block borders and lone halves.
        var random = new Random(4711);
        var text = new System.Text.StringBuilder();
        while (text.Length < 20_000)
        {
            text.Append(random.Next(8) switch
            {
                0 or 1 => "😀",
                2 => "\uD83D",
                3 => "\uDE00",
                4 => "é",
                _ => "a",
            });
        }

        string s = text.ToString();
        LexedText lexed = LexedText.Lex(s);
        int characters = 0;
        for (int offset = 0; offset <= s.Length; offset++)
        {
            if (offset % 7 == 0 || (offset & 4095) is 0 or 1 or 4095)
            {
                Assert.Equal(characters + 1, lexed.CursorPosition(offset));
            }

            // A pair counts with its second half: a place inside of it is its start.
            if (offset < s.Length && !(offset + 1 < s.Length && char.IsSurrogatePair(s[offset], s[offset + 1])))
            {
                characters++;
            }
        }

        Assert.Equal(0, lexed.CursorPosition(-1));
        Assert.Equal(6, LexedText.Lex("a + b").CursorPosition(5));
    }

    [Fact]
    public void The_lexer_goes_on_after_an_error_and_keeps_every_diagnostic_in_order()
    {
        // PostgreSQL stops at "1x". The lexer records what it would have said at each later place, too.
        LexedText lexed = LexedText.Lex("SELECT 1x, $1a, \"\", 'abc");
        Assert.Equal(
            [
                LexDiagnosticCode.TrailingJunkAfterNumber,
                LexDiagnosticCode.TrailingJunkAfterParameter,
                LexDiagnosticCode.ZeroLengthIdentifier,
                LexDiagnosticCode.UnterminatedString,
            ],
            lexed.Diagnostics.Select(static d => d.Code));
        Assert.Equal(LexDiagnosticCode.TrailingJunkAfterNumber, lexed.FirstError!.Value.Code);
        // A malformed number is a numeric literal: its value is its text, where an integer token needs a number.
        Assert.Equal(
            [SyntaxKind.SelectKeyword, SyntaxKind.NumericLiteralToken, SyntaxKind.CommaToken, SyntaxKind.ParameterToken, SyntaxKind.CommaToken,
                SyntaxKind.IdentifierToken, SyntaxKind.CommaToken, SyntaxKind.StringLiteralToken, SyntaxKind.EndOfFileToken],
            Kinds(lexed));

        // Every token with an error is marked, the tokens cover the text without overlap, and the last string
        // runs to the end.
        Assert.All(new[] { 1, 3, 5, 7 }, index => Assert.True((lexed.Tokens[index].Flags & TokenFlags.HasLexError) != 0));
        Assert.Equal("abc", lexed.CoreValueOf(7));
        Assert.Equal("", lexed.CoreValueOf(5));
        Assert.Equal(lexed.Text.Length, lexed.Tokens[7].End);

        RenderedDiagnostic first = LexMessages.Render(lexed, lexed.Diagnostics[0]);
        Assert.Equal(("ERROR", "42601", "trailing junk after numeric literal at or near \"1x\"", 8), (first.Severity, first.SqlState, first.Message, first.CursorPosition));
    }

    [Theory]
    [InlineData("SELECT E'\\u12'", "22025", "invalid Unicode escape", "Unicode escapes must be \\uXXXX or \\UXXXXXXXX.", 10)]
    [InlineData("SELECT U&'\\12'", "42601", "invalid Unicode escape", "Unicode escapes must be \\XXXX or \\+XXXXXX.", 11)]
    public void Errors_carry_PostgreSQLs_hint(string sql, string sqlState, string message, string hint, int position)
    {
        LexedText lexed = LexedText.Lex(sql);
        RenderedDiagnostic rendered = LexMessages.Render(lexed, lexed.FirstError!.Value);
        Assert.Equal((sqlState, message, hint, position), (rendered.SqlState, rendered.Message, rendered.Hint, rendered.CursorPosition));
    }

    [Theory]
    [InlineData(@"SELECT E'\UFFFFFFFF'")]
    [InlineData(@"SELECT E'\U80000000'")]
    [InlineData(@"SELECT E'\U00110000'")]
    public void An_escape_beyond_the_code_points_is_an_error_and_its_value_can_still_be_read(string sql)
    {
        // Found by fuzzing against the scan.l model: eight digits do not fit a signed 32-bit number, so the value
        // looked negative, the error was missed and decoding threw.
        LexedText lexed = LexedText.Lex(sql);
        RenderedDiagnostic rendered = LexMessages.Render(lexed, Assert.Single(lexed.Diagnostics));
        Assert.Equal(("42601", "invalid Unicode escape value at or near \"" + sql[9..^1] + "\"", 10), (rendered.SqlState, rendered.Message, rendered.CursorPosition));
        Assert.Equal("\uFFFD", lexed.CoreValueOf(1));
    }

    [Fact]
    public void The_backslash_quote_setting_decides_about_an_escaped_quote()
    {
        Assert.Null(LexedText.Lex("SELECT E'a\\'b'").FirstError);
        Assert.Null(LexedText.Lex("SELECT E'a\\'b'", BackslashQuoteMode.On).FirstError);
        LexedText off = LexedText.Lex("SELECT E'a\\'b'", BackslashQuoteMode.Off);
        RenderedDiagnostic rendered = LexMessages.Render(off, off.FirstError!.Value);
        Assert.Equal(("22P06", "unsafe use of \\' in a string literal"), (rendered.SqlState, rendered.Message));
        Assert.Equal("Use '' to write quotes in strings. \\' is insecure in client-only encodings.", rendered.Hint);
        Assert.Equal("a'b", off.CoreValueOf(1));
    }

    [Fact]
    public void The_filter_marks_lookahead_keywords_and_keeps_the_core_tokens()
    {
        LexedText lexed = LexedText.Lex("a NOT IN b NOT c NULLS FIRST WITH TIME WITH x WITHOUT TIME FORMAT JSON FORMAT y");
        TokenData[] marked = [.. lexed.Tokens.Where(static token => (token.Flags & TokenFlags.Lookahead) != 0)];
        Assert.Equal(
            [SyntaxKind.NotKeyword, SyntaxKind.NullsKeyword, SyntaxKind.WithKeyword, SyntaxKind.WithoutKeyword, SyntaxKind.FormatKeyword],
            marked.Select(static token => token.Kind));
        Assert.Equal([2, 17, 29, 46, 59], marked.Select(static token => token.Start));

        // Without the filter nothing is marked.
        LexedText core = LexedText.Lex("a NOT IN b", default(SqlKeywords), BackslashQuoteMode.SafeEncoding, filter: false);
        Assert.DoesNotContain(core.Tokens, static token => token.Flags != TokenFlags.None);
    }

    [Fact]
    public void A_UESCAPE_clause_stays_two_tokens_that_belong_to_the_literal()
    {
        LexedText lexed = LexedText.Lex("SELECT U&'d!0061t!+000061' UESCAPE '!', U&\"x\\0041\"");
        Assert.Equal(
            [SyntaxKind.SelectKeyword, SyntaxKind.UnicodeStringLiteralToken, SyntaxKind.UescapeKeyword, SyntaxKind.StringLiteralToken,
                SyntaxKind.CommaToken, SyntaxKind.UnicodeIdentifierToken, SyntaxKind.EndOfFileToken],
            Kinds(lexed));
        Assert.Equal(TokenFlags.UescapeClause, lexed.Tokens[2].Flags & TokenFlags.UescapeClause);
        Assert.Equal(TokenFlags.UescapeClause, lexed.Tokens[3].Flags & TokenFlags.UescapeClause);
        Assert.Equal('!', lexed.Tokens[1].Aux);
        Assert.Equal("d!0061t!+000061", lexed.CoreValueOf(1));
        Assert.Equal("data", lexed.FilteredValueOf(1));
        Assert.Equal("xA", lexed.FilteredValueOf(5));
        Assert.Empty(lexed.Diagnostics);
    }

    [Fact]
    public void Brackets_know_their_partners()
    {
        //                               0 1 2 3 4 5 6 7 8 9 10 11 12 13
        LexedText lexed = LexedText.Lex("f ( a [ 1 ] , ( b ) )  )  (  ]");
        TokenData[] tokens = lexed.Tokens;
        Assert.Equal(10, tokens[1].Aux);
        Assert.Equal(1, tokens[10].Aux);
        Assert.Equal(5, tokens[3].Aux);
        Assert.Equal(3, tokens[5].Aux);
        Assert.Equal(9, tokens[7].Aux);
        Assert.Equal(7, tokens[9].Aux);
        Assert.Equal(-1, tokens[11].Aux);       // no partner
        Assert.Equal(-1, tokens[12].Aux);       // never closed
        Assert.Equal(-1, tokens[13].Aux);       // the wrong kind
        Assert.Equal(2, lexed.MaxBracketDepth);
    }

    [Theory]
    [InlineData("select")]
    [InlineData("SELECT")]
    [InlineData("sElEcT")]
    public void Keywords_fold_ASCII_only_whatever_the_culture(string word)
    {
        // The tests also run under tr-TR, where ToLower("I") is no "i".
        Assert.Equal(SyntaxKind.SelectKeyword, LexedText.Lex(word).Tokens[0].Kind);
        Assert.Equal(SyntaxKind.InsertKeyword, LexedText.Lex("INSERT").Tokens[0].Kind);
        Assert.Equal(SyntaxKind.IdentifierToken, LexedText.Lex("İNSERT").Tokens[0].Kind);        // İ
        Assert.Equal(SyntaxKind.IdentifierToken, LexedText.Lex("ınsert").Tokens[0].Kind);        // ı
        Assert.Equal(SyntaxKind.IdentifierToken, LexedText.Lex("ſelect").Tokens[0].Kind);        // ſ
        Assert.Equal("İnsert", LexedText.Lex("İNSERT").CoreValueOf(0));
    }

    [Fact]
    public void The_lexer_runs_over_another_keyword_list()
    {
        // What a procedural language does (plan: M1): its own keywords, PostgreSQL's token rules, no filter.
        KeywordTable table = KeywordTable.Create("begin", "end", "loop");
        LexedText lexed = LexedText.Lex("BEGIN select NOT IN n'x' End", new TableKeywords(table), BackslashQuoteMode.SafeEncoding, filter: false);
        Assert.Equal(
            [(SyntaxKind)TableKeywords.FirstKind, SyntaxKind.IdentifierToken, SyntaxKind.IdentifierToken, SyntaxKind.IdentifierToken,
                SyntaxKind.IdentifierToken, SyntaxKind.StringLiteralToken, (SyntaxKind)(TableKeywords.FirstKind + 1), SyntaxKind.EndOfFileToken],
            Kinds(lexed));
        Assert.Equal("select", lexed.CoreValueOf(1));
        Assert.Equal("n", lexed.CoreValueOf(4));        // no NCHAR in this list
    }

    [Fact]
    public void A_keyword_list_takes_lower_case_ASCII_words_once()
    {
        Assert.Throws<ArgumentException>(() => KeywordTable.Create("begin", "Begin"));
        Assert.Throws<ArgumentException>(() => KeywordTable.Create("begin", "begin"));
        Assert.Throws<ArgumentException>(() => KeywordTable.Create(""));
        Assert.Throws<ArgumentException>(() => KeywordTable.Create("straße"));
        KeywordTable table = KeywordTable.Create("a", "exception_when_others");
        Assert.Equal(1, table.Lookup("EXCEPTION_WHEN_OTHERS"));
        Assert.Equal(-1, table.Lookup("exception_when_other"));
        Assert.Equal(-1, table.Lookup(""));
    }
}

/// <summary>The literal routines hand each piece of a value to a sink together with its place in the source.</summary>
public class LiteralSinkTests
{
    /// <summary>Records the pieces: what a source map is built from later.</summary>
    private readonly struct RecordingSink(List<(string Value, int Offset, int Length, bool IsSource)> pieces) : ILiteralSink
    {
        public void Text(ReadOnlySpan<char> text, int sourceOffset) => pieces.Add((text.ToString(), sourceOffset, text.Length, true));

        public void CodePoint(int codePoint, int sourceOffset, int sourceLength) => pieces.Add((char.ConvertFromUtf32(codePoint), sourceOffset, sourceLength, false));

        public void Byte(byte value, int sourceOffset, int sourceLength) => pieces.Add((((char)value).ToString(), sourceOffset, sourceLength, false));
    }

    [Theory]
    [InlineData("'plain'", "plain")]
    [InlineData("'it''s'", "it|'|s")]
    [InlineData("'a' -- c\n  'b'", "a|b")]
    [InlineData(@"E'a\tb\x41\101\u00e9\ud83d\ude00\q\''", "a|\t|b|A|A|é|😀|q|'")]
    [InlineData("B'0101'", "b|0101")]
    [InlineData("x'1F'", "x|1F")]
    [InlineData(@"U&'d\0061''t'", @"d\0061|'|t")]
    [InlineData("$tag$ body $x$ $tag$", " body $x$ ")]
    [InlineData("$$$$", "")]
    public void A_string_reaches_the_sink_piece_by_piece(string token, string expectedPieces)
    {
        var pieces = new List<(string Value, int Offset, int Length, bool IsSource)>();
        var sink = new RecordingSink(pieces);
        switch (token[0])
        {
            case 'B':
                LiteralDecoder.DecodeQuoted(token, QuoteKind.Bit, ref sink);
                break;
            case 'x':
                LiteralDecoder.DecodeQuoted(token, QuoteKind.Hex, ref sink);
                break;
            case 'U':
                TokenValues.DecodeUnicodeLiteral(token, isIdentifier: false, ref sink);
                break;
            default:
                TokenValues.DecodeString(token, ref sink);
                break;
        }

        Assert.Equal(expectedPieces, string.Join('|', pieces.Select(static piece => piece.Value)));

        // The places are inside the token, in order, and never overlap; a piece of text is its source.
        int end = 0;
        foreach ((string value, int offset, int length, bool isSource) in pieces)
        {
            Assert.True(offset >= end && offset + length <= token.Length, $"piece '{value}' at {offset}+{length}");
            Assert.True(!isSource || token.Substring(offset, length) == value, $"piece '{value}' at {offset}+{length}");
            end = offset + length;
        }

        // And the value is the one the lexer gives the token.
        LexedText lexed = LexedText.Lex(token);
        Assert.Equal(string.Concat(pieces.Select(static piece => piece.Value)), lexed.CoreValueOf(0));
    }

    [Theory]
    [InlineData("\"a\"\"b\"", false, "a|\"|b")]
    [InlineData(@"U&""a\0062""", true, @"a\0062")]
    public void A_quoted_identifier_reaches_the_sink_piece_by_piece(string token, bool unicode, string expectedPieces)
    {
        var pieces = new List<(string Value, int Offset, int Length, bool IsSource)>();
        var sink = new RecordingSink(pieces);
        LiteralDecoder.DecodeQuotedIdentifier(token, unicode, ref sink);
        Assert.Equal(expectedPieces, string.Join('|', pieces.Select(static piece => piece.Value)));
        Assert.All(pieces, piece => Assert.True(piece.Offset >= (unicode ? 3 : 1) && piece.Offset + piece.Length < token.Length));
    }
}
