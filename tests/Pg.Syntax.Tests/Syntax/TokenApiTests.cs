using System.Collections.Concurrent;
using System.Globalization;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>Values, trivia with tokens in it, missing tokens and the lists (syntax-tree.md §1.4, §1.5, §1.7, §2.3).</summary>
public class TokenApiTests
{
    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    private static readonly string[] s_pieces =
        [" ", "\n", ")", " ) ", " ,", ";", " U&'d!0061' ", " UESCAPE '!' ", " uescape /* a */ -- b\n '!'", " UESCAPE ", " U&\"a\" ", "\0", " 1x ", " $1", " $99999999999", " x'1F'", " 1.5e3", " \"a\"\"b\"", " E'\\n'", " $$a$$ ", " /* */ ", " 'a", "\uD83D"];

    /// <summary>The members agree with each other on what the corpus has, and on broken texts made of it.</summary>
    [Fact]
    public void The_members_of_tokens_and_trivia_agree()
    {
        string[] texts = [.. CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal)
            .SelectMany(static file => file.Value.Texts).Where(static text => text is { Length: > 0 and < 400 }).Select(static text => text!)];
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 100; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_181UL) + (ulong)i);
                string text = texts[random.Next(texts.Length)];
                for (int changes = random.Next(4); changes > 0; changes--)
                {
                    int place = random.Next(text.Length + 1);
                    text = random.Next(3) == 0 ? text[..place] + text[Math.Min(text.Length, place + 1 + random.Next(6))..] : text.Insert(place, s_pieces[random.Next(s_pieces.Length)]);
                }

                if (TokenApiChecks.Check(SyntaxTree.Parse(text, (SqlParseMode)(random.Next(8) == 0 ? random.Next(6) : 0))) is { } problem)
                {
                    problems.Add(text.ReplaceLineEndings("\\n") + "\n    " + problem);
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(8)));
    }

    [Fact]
    public void A_literal_or_a_parameter_has_a_value()
    {
        SyntaxTree tree = SyntaxTree.Parse("""SELECT 1_000, 0x10, 99999999999, 1.50, 'a''b', E'a\n', $$c$$, U&'d!0061t' UESCAPE '!', B'01', X'1f', $12, a, "B", TRUE, 123abc, $99999999999""");
        Dictionary<string, TokenValue?> values = tree.GetTokens().Where(static token => token.Kind != SyntaxKind.CommaToken).ToDictionary(static token => token.Text, static token => token.Value);

        Assert.Equal(1000, Assert.IsType<int>(values["1_000"]!.Value.Value));
        Assert.True(values["0x10"] is 16);
        Assert.True(values["99999999999"] is NumericText { Text: "99999999999" });
        Assert.True(values["1.50"] is NumericText { Text: "1.50" });
        Assert.True(values["'a''b'"] is "a'b");
        Assert.True(values[@"E'a\n'"] is "a\n");
        Assert.True(values["$$c$$"] is "c");
        Assert.True(values["U&'d!0061t'"] is "dat");
        Assert.True(values["B'01'"] is BitString { Text: "b01" });
        Assert.True(values["X'1f'"] is BitString { Text: "x1f" });
        Assert.True(values["$12"] is 12);
        foreach (string text in new[] { "SELECT", "a", "\"B\"", "TRUE", "123abc", "$99999999999", "" })
        {
            Assert.Null(values[text]);
        }

        Assert.Null(default(SyntaxToken).Value);
    }

    [Fact]
    public void The_union_of_the_values_does_not_box_and_has_a_harmless_default()
    {
        TokenValue[] all = [1, new NumericText("1"), "1", new BitString("b1"), default];
        Assert.Equal(["int 1", "numeric 1", "string 1", "bits b1", "nothing"], all.Select(Say));
        Assert.Equal(["1", "1", "1", "b1", ""], all.Select(static value => value.ToString()));
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.NotEqual(new TokenValue("1"), new TokenValue(new NumericText("1")));
        Assert.NotEqual(new TokenValue("b1"), new TokenValue(new BitString("b1")));
        Assert.NotEqual(default, new TokenValue(0));
        Assert.Equal([1, new NumericText("1"), "1", new BitString("b1"), null], all.Select(static value => value.Value));
        Assert.False(new TokenValue((string)null!).HasValue);
        Assert.Equal("", default(NumericText).Text);
        Assert.Equal(new BitString(""), default);
        Assert.True(new NumericText("1.0") != new NumericText("1"));
        Assert.Throws<ArgumentNullException>("text", static () => new NumericText(null!));
        Assert.Throws<ArgumentNullException>("text", static () => new BitString(null!));

        SyntaxToken[] tokens = [.. SyntaxTree.Parse("SELECT 1, 2.5, 'a', B'1', b").GetTokens()];
        _ = Sum(tokens);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int sum = Sum(tokens);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1 + 3 + 1 + 2, sum);

        static string Say(TokenValue value) => value switch
        {
            int number => $"int {number}",
            NumericText number => $"numeric {number}",
            string text => $"string {text}",
            BitString bits => $"bits {bits}",
            null => "nothing",
        };

        static int Sum(SyntaxToken[] tokens)
        {
            int sum = 0;
            foreach (SyntaxToken token in tokens)
            {
                sum += token.Value switch { int number => number, NumericText number => number.Text.Length, string text => text.Length, BitString bits => bits.Text.Length, null => 0 };
            }

            return sum;
        }
    }

    [Theory]
    [InlineData("Total", "total", true)]
    [InlineData("Total", "Total", false)]
    [InlineData("\"Total\"", "Total", true)]
    [InlineData("\"a\"\"b\"", "a\"b", true)]
    [InlineData("\u00C4b", "\u00C4b", true)]
    [InlineData("SeLeCt", "select", true)]
    [InlineData("'x'", "x", true)]
    [InlineData("'x'", "'x'", false)]
    [InlineData("1_0", "1_0", true)]
    public void A_token_is_compared_by_its_value(string text, string value, bool expected)
    {
        SyntaxToken token = SyntaxTree.Parse(text).GetTokens().First();

        Assert.Equal(expected, token.ValueTextEquals(value));
        Assert.Equal(expected, token.ValueText == value);
        Assert.True(default(SyntaxToken).ValueTextEquals(""));
    }

    /// <summary>PostgreSQL would get U+FFFD for half of a surrogate pair. Whoever asks first gets the same answer.</summary>
    [Fact]
    public void Half_of_a_pair_is_compared_as_the_replacement_character()
    {
        SyntaxToken token = SyntaxTree.Parse("SELECT a\uD83D, 1\uD83D").GetTokens().ElementAt(1);
        SyntaxToken number = SyntaxTree.Parse("SELECT a\uD83D, 1\uD83D").GetTokens().ElementAt(3);

        Assert.True(token.ValueTextEquals("a\uFFFD"));
        Assert.False(token.ValueTextEquals("a\uD83D"));
        Assert.True(number.ValueTextEquals(new string(number.ValueText)));
    }

    [Fact]
    public void Comparing_a_value_as_written_allocates_nothing()
    {
        SyntaxToken[] tokens = [.. SyntaxTree.Parse("SELECT Total, \"Total\", 'total', 12, 1.5, + FROM total").GetTokens()];
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = 0;
        foreach (SyntaxToken token in tokens)
        {
            count += token.ValueTextEquals("total") ? 1 : 0;
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(3, count);
    }

    /// <summary>In a gap the missing tokens come first, then what was skipped.</summary>
    [Fact]
    public void Skipped_tokens_and_a_clause_are_reached_through_the_trivia()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT U&'d!0061' /* a */ UESCAPE\n -- b\n '!' FORM t");
        SyntaxToken literal = tree.GetTokens().ElementAt(1);

        SyntaxTrivia clause = Assert.Single(literal.TrailingTrivia, static trivia => trivia.HasStructure);
        var structure = Assert.IsType<UescapeClauseTriviaSyntax>(clause.GetStructure());
        Assert.Equal("UESCAPE", structure.UescapeKeyword.Text);
        Assert.Equal("'!'", structure.EscapeString!.Value.Text);
        Assert.Equal(5, structure.UescapeKeyword.TrailingTrivia.Count);
        Assert.Equal(literal, structure.UescapeKeyword.GetPreviousToken());
        Assert.Equal(literal, structure.EscapeString.Value.GetPreviousToken());
        Assert.Equal(clause.ToString(), structure.ToFullString());
        Assert.Null(literal.TrailingTrivia[0].GetStructure());

        tree = SyntaxTree.Parse("SELECT * FROM WHERE )");
        SyntaxToken end = tree.Root.GetLastToken();
        var skipped = Assert.IsType<SkippedTokensTriviaSyntax>(Assert.Single(end.LeadingTrivia, static trivia => trivia.HasStructure).GetStructure());
        SyntaxToken parenthesis = Assert.Single(skipped.Tokens);
        Assert.Equal(")", parenthesis.Text);
        Assert.Equal(end, parenthesis.GetNextToken(includeMissing: true));
        Assert.True(parenthesis.GetPreviousToken(includeMissing: true).IsMissing);
        Assert.Equal("WHERE", parenthesis.GetPreviousToken().Text);
    }

    [Theory]
    [InlineData("SELECT U&'a' UESCAPE 1", null)]
    [InlineData("SELECT U&'a' UESCAPE", null)]
    [InlineData("SELECT U&'a' UESCAPE 'xx'", "'xx'")]
    public void A_broken_clause_has_the_string_that_is_there(string text, string? expected)
    {
        SyntaxToken literal = SyntaxTree.Parse(text).GetTokens().ElementAt(1);

        var structure = (UescapeClauseTriviaSyntax)literal.TrailingTrivia.First(static trivia => trivia.HasStructure).GetStructure()!;

        Assert.Equal(expected, structure.EscapeString?.Text);
        Assert.True(literal.Value is "a");
    }

    /// <summary>Everyone gets the same node, or the tokens in it would not be equal.</summary>
    [Fact]
    public void All_threads_get_the_same_structure()
    {
        for (int round = 0; round < 200; round++)
        {
            SyntaxToken end = SyntaxTree.Parse("SELECT 1 ) ) )" + new string('\n', 100)).Root.GetLastToken();
            var found = new ConcurrentBag<(StructuredTriviaSyntax?, int)>();
            Parallel.For(0, 8, _ => found.Add((end.LeadingTrivia.First(static trivia => trivia.HasStructure).GetStructure(), end.LeadingTrivia.Count)));
            Assert.Single(found.Distinct());
        }
    }

    /// <summary>A gap can have millions of items. Asking for them one by one must not read it from the start each time.</summary>
    [Fact]
    public void A_long_list_of_trivia_can_be_indexed()
    {
        SyntaxTriviaList list = SyntaxTree.Parse(string.Concat(Enumerable.Repeat("\n ", 200_000)) + "SELECT 1").Root.GetFirstToken().LeadingTrivia;
        int breaks = 0;
        for (int i = 0; i < list.Count; i++)
        {
            breaks += list[i].Kind == SyntaxKind.EndOfLineTrivia ? 1 : 0;
        }

        Assert.Equal(200_000, breaks);
        Assert.Equal(400_000, list.Count);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => list[400_000]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => list[-1]);
        SyntaxTriviaList small = SyntaxTree.Parse(" SELECT 1").Root.GetFirstToken().LeadingTrivia;
        Assert.Throws<ArgumentOutOfRangeException>("index", () => small[1]);
        Assert.Throws<ArgumentOutOfRangeException>("index", static () => default(SyntaxTriviaList)[0]);
        Assert.Empty(default(SyntaxTriviaList));
    }

    [Fact]
    public void A_separated_list_can_be_read_with_its_separators()
    {
        SeparatedSyntaxList<TargetElementSyntax> targets = SyntaxTree.Parse("SELECT a, b , c").Root.DescendantNodes().OfType<SelectQuerySyntax>().Single().Targets;
        SyntaxNodeOrTokenList all = targets.GetWithSeparators();

        Assert.Equal(["a", ",", "b", ",", "c"], all.Select(static item => item.ToString()));
        Assert.Equal(5, all.Count);
        Assert.Equal(targets[1], all[2].AsNode());
        Assert.Equal(targets.GetSeparator(1), all[3].AsToken());
        Assert.Throws<ArgumentOutOfRangeException>("index", () => all[5]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => all[-1]);
        Assert.Empty(default(SyntaxNodeOrTokenList));
        Assert.Empty(default(SeparatedSyntaxList<TargetElementSyntax>).GetWithSeparators());
    }

    [Fact]
    public void Enumerating_the_tokens_allocates_nothing()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT a, b FROM t WHERE ; CREATE TABLE t (a int)");
        SyntaxTokenList tokens = tree.Root.DescendantNodes().OfType<UnmodeledStatementSyntax>().Single().Tokens;
        _ = Count();
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = Count();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal((2 * 16) + 1 + 7, count);        // one is missing
        Assert.Empty(default(SyntaxTokenEnumerable));

        int Count()
        {
            int count = 0;
            foreach (SyntaxToken token in tree.GetTokens())
            {
                count++;
            }

            foreach (SyntaxToken token in tree.GetTokens(includeMissing: true))
            {
                count++;
            }

            foreach (SyntaxToken token in tokens)
            {
                count++;
            }

            return count;
        }
    }

    [Fact]
    public void A_kind_with_one_text_has_it()
    {
        foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
        {
            if (SyntaxFacts.GetText(kind) is { } text)
            {
                Assert.Equal(kind, SyntaxTree.Parse(text).GetTokens().First().LexicalKind);
            }

            Type? type = SyntaxFacts.GetNodeType(kind);
            Assert.Equal(type?.Name, type is null ? null : SyntaxFacts.GetKindName(kind) + "Syntax");
        }

        Assert.Equal(typeof(SelectQuerySyntax), SyntaxFacts.GetNodeType(SyntaxKind.SelectQuery));
        Assert.Equal(typeof(SkippedTokensTriviaSyntax), SyntaxFacts.GetNodeType(SyntaxKind.SkippedTokensTrivia));
        Assert.Null(SyntaxFacts.GetNodeType(SyntaxKind.SelectKeyword));
        Assert.Null(SyntaxFacts.GetText(SyntaxKind.NotEqualsToken));
        Assert.Null(SyntaxFacts.GetText(SyntaxKind.IdentifierToken));
    }
}
