using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Flex;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// Reference-model fuzzing (plan: Verification, fuzzing; lexer.md §10.2): on random inputs the lexer's core token
/// stream must be the one of the scan.l model, which is flex's matching on PostgreSQL's own patterns. No oracle is
/// needed, so this runs everywhere; <c>OracleRunner fuzz lexer</c> asks PostgreSQL itself about the same inputs.
/// </summary>
/// <remarks>
/// <c>PGSYNTAX_FUZZ_SEED</c> and <c>PGSYNTAX_FUZZ_COUNT</c> choose another campaign; the default one is fixed, so a
/// failure is the same on every machine.
/// </remarks>
public class LexerFuzzTests
{
    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    private static string Show(string text) => string.Concat(text.Select(static c => c is < ' ' or > '~' ? $"\\u{(int)c:X4}" : c.ToString()));

    [Fact]
    public void The_lexer_agrees_with_the_scan_l_model_on_random_inputs()
    {
        ScanLModel model = GrammarData.ScanLModel;
        var differences = new List<string>();
        int errors = 0;
        int withTokens = 0;
        for (int i = 0; i < s_count && differences.Count < 5; i++)
        {
            // Lone surrogates are in: the lexer must treat one as PostgreSQL treats U+FFFD (lexer.md §1.4).
            string text = LexerFuzzInputs.Generate(s_seed, i, loneSurrogates: true);
            bool off = i % 4 == 0;
            string expected;
            string actual;
            try
            {
                expected = model.CoreDump(Encoding.UTF8.GetBytes(text), off ? ModelBackslashQuote.Off : ModelBackslashQuote.SafeEncoding);
                actual = CanonicalLexerDump.Core(text, off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                differences.Add($"input {i}: {Show(text)}\n  {e.GetType().Name}: {e.Message}");
                continue;
            }

            if (expected != actual)
            {
                differences.Add($"input {i}{(off ? " (backslash_quote off)" : "")}: {Show(text)}\n  the model:\n{expected}  the lexer:\n{actual}");
            }

            errors += expected.Contains("\n!ERROR ", StringComparison.Ordinal) || expected.StartsWith("!ERROR ", StringComparison.Ordinal) ? 1 : 0;
            withTokens += expected.AsSpan().Count('\n') > 2 ? 1 : 0;
        }

        Assert.True(differences.Count == 0, $"Seed {s_seed}: the lexer and the scan.l model differ.\n" + string.Join("\n", differences));

        // The campaign is worth its time: both lexer errors and plain token streams are common in it.
        Assert.InRange(errors, s_count / 10, s_count * 9 / 10);
        Assert.InRange(withTokens, s_count / 2, s_count);
    }

    [Fact]
    public void Over_PLpgSQLs_reserved_keywords_the_lexer_gives_PostgreSQLs_tokens()
    {
        // What PostgreSQL 19.0 says (OracleRunner parse --plpgsql): its core lexer as pl_scanner.c runs it, with
        // the 22 reserved keywords of PL/pgSQL in place of SQL's. SELECT and NCHAR are identifiers there, and N'a'
        // is the identifier n and a string.
        const string Text = "BEGIN x := N'a' || nchar; IF NOT null THEN select into y; END LOOP foreach";
        const string Expected =
            "K_BEGIN 0 5\nIDENT 6 7 s:x\nCOLON_EQUALS 8 10\nIDENT 11 12 s:n\nSCONST 12 15 s:a\nOp 16 18 s:||\nIDENT 19 24 s:nchar\n';' 24 25\n" +
            "K_IF 26 28\nK_NOT 29 32\nK_NULL 33 37\nK_THEN 38 42\nIDENT 43 49 s:select\nK_INTO 50 54\nIDENT 55 56 s:y\n';' 56 57\n" +
            "K_END 58 61\nK_LOOP 62 66\nK_FOREACH 67 74\n$end 74 74\n";
        var keywords = new LexerKeywordList(GrammarData.PlpgsqlReservedKeywords);
        Assert.Equal(22, GrammarData.PlpgsqlReservedKeywords.Count);
        Assert.Equal(Expected, CanonicalLexerDump.Core(Text, keywords));
        Assert.Equal(Expected, GrammarData.PlpgsqlScanLModel.CoreDump(Encoding.UTF8.GetBytes(Text)));
    }

    [Fact]
    public void The_lexer_agrees_with_the_scan_l_model_over_another_keyword_list()
    {
        // The token oracle for PL/pgSQL's keyword list (plan: M1), without an oracle: the model over that list.
        // OracleRunner fuzz lexer --keywords plpgsql asks PostgreSQL about the same inputs.
        var keywords = new LexerKeywordList(GrammarData.PlpgsqlReservedKeywords);
        string[] words = [.. GrammarData.PlpgsqlReservedKeywords.Select(static keyword => keyword.Key)];
        ScanLModel model = GrammarData.PlpgsqlScanLModel;
        var differences = new List<string>();
        int withKeywords = 0;
        for (int i = 0; i < s_count / 4 && differences.Count < 5; i++)
        {
            string text = LexerFuzzInputs.GenerateWithWords(s_seed, i, words, loneSurrogates: true);
            bool off = i % 4 == 0;
            string expected = model.CoreDump(Encoding.UTF8.GetBytes(text), off ? ModelBackslashQuote.Off : ModelBackslashQuote.SafeEncoding);
            string actual = CanonicalLexerDump.Core(text, keywords, off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding);
            if (expected != actual)
            {
                differences.Add($"input {i}: {Show(text)}\n  the model:\n{expected}  the lexer:\n{actual}");
            }

            withKeywords += expected.Contains("\nK_", StringComparison.Ordinal) || expected.StartsWith("K_", StringComparison.Ordinal) ? 1 : 0;
        }

        Assert.True(differences.Count == 0, $"Seed {s_seed}: the lexer and the scan.l model differ over PL/pgSQL's keywords.\n" + string.Join("\n", differences));
        Assert.InRange(withKeywords, s_count / 4 / 4, s_count / 4);
    }

    [Fact]
    public void Every_random_input_gives_a_well_formed_token_array()
    {
        for (int i = 0; i < s_count / 4; i++)
        {
            string text = LexerFuzzInputs.Generate(s_seed + 1, i, loneSurrogates: true);
            if (i % 16 == 0)
            {
                text = text.Insert(text.Length / 2, "\0");
            }

            LexedText lexed = LexedText.Lex(text);
            TokenData[] tokens = lexed.Tokens;

            // The tokens lie in the visible text, in order and without overlap; the last one is the end.
            int end = 0;
            for (int k = 0; k < tokens.Length; k++)
            {
                TokenData token = tokens[k];
                if (token.Start < end || token.Length < 0 || token.End > lexed.VisibleLength || (token.Length == 0) != (k == tokens.Length - 1))
                {
                    Assert.Fail($"input {i}: token {k} ({token.Kind} at {token.Start}+{token.Length}) is out of place in {Show(text)}");
                }

                end = token.End;
            }

            Assert.Equal(SyntaxKind.EndOfFileToken, tokens[^1].Kind);
            Assert.Equal(lexed.VisibleLength, tokens[^1].Start);

            // The diagnostics are in the order of their keys, and every position is in the text.
            for (int d = 0; d < lexed.Diagnostics.Length; d++)
            {
                LexDiagnostic diagnostic = lexed.Diagnostics[d];
                Assert.True(d == 0 || LexDiagnostic.CompareKeys(lexed.Diagnostics[d - 1], diagnostic) < 0, $"input {i}: diagnostics out of order in {Show(text)}");
                Assert.InRange(diagnostic.Position, -1, lexed.Text.Length);
                Assert.InRange(LexMessages.Render(lexed, diagnostic).CursorPosition, 0, lexed.VisibleLength + 1);
            }

            // Every value can be asked for, and both dumps can be written.
            for (int k = 0; k < tokens.Length; k++)
            {
                _ = lexed.CoreValueOf(k);
                _ = lexed.FilteredValueOf(k);
            }

            _ = CanonicalLexerDump.Both(text);
        }
    }
}
