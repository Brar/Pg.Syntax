using System.Collections.Concurrent;
using System.Globalization;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>A part of a text that is parsed in place (syntax-tree.md §1.1, §1.10).</summary>
public class SegmentTests
{
    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    /// <summary>What can stand at the edge of a part, or make a difference there.</summary>
    private static readonly string[] s_pieces =
        [" ", "\n", "\r\n", "'", "\"", "''", "E'", "U&'", "$$", "/*", "*/", "--", ";", ";\n", ",", "(", ")", "\U0001F600", "\uD83D", "\uDE00", "\u00E9", "\0", "a", "1", "+", " UESCAPE '!' "];

    /// <summary>
    /// The tree of a part of a text is the tree of a copy of this part: the same nodes, tokens, trivia and diagnostics, only at
    /// other places. The parts begin and end anywhere, also inside of tokens, of line breaks and of surrogate pairs.
    /// </summary>
    [Fact]
    public void A_part_gives_the_tree_of_its_copy()
    {
        string[] texts = [.. CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal)
            .SelectMany(static file => file.Value.Texts).Where(static text => text is { Length: > 0 and < 300 }).Select(static text => text!)];
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, s_count / 4, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 100; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_123UL) + (ulong)i);
                string whole = string.Concat(Enumerable.Range(0, 1 + random.Next(6)).Select(_ => random.Next(2) == 0 ? texts[random.Next(texts.Length)] : s_pieces[random.Next(s_pieces.Length)]));
                int start = random.Next(whole.Length + 1);
                int end = start + random.Next(whole.Length + 1 - start);
                var mode = (SqlParseMode)(random.Next(4) == 0 ? random.Next(6) : 0);
                if (Compare(whole, TextSpan.FromBounds(start, end), mode) is { } problem)
                {
                    problems.Add($"{mode} [{start}..{end}) of {whole.ReplaceLineEndings("\\n")}\n    {problem}");
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(8)));
    }

    /// <summary>A text of pairs, cut at every place: half of a pair is a character of its own, at the start and at the end.</summary>
    [Fact]
    public void A_part_can_begin_and_end_inside_of_a_character()
    {
        const string Text = "(\U0001F600 'a\U0001F600' \U0001F600)";
        for (int start = 0; start <= Text.Length; start++)
        {
            for (int end = start; end <= Text.Length; end++)
            {
                Assert.Null(Compare(Text, TextSpan.FromBounds(start, end), SqlParseMode.Default));
                SyntaxTree part = SyntaxTree.Parse(SourceText.From(Text), TextSpan.FromBounds(start, end));
                SyntaxTree copy = SyntaxTree.Parse(Text[start..end]);
                for (int offset = start; offset <= end; offset++)
                {
                    int position = part.ToPostgresPosition(offset);
                    Assert.Equal(copy.ToPostgresPosition(offset - start), position);
                    Assert.Equal(start + copy.FromPostgresPosition(position), part.FromPostgresPosition(position));
                    Assert.Equal(position, part.ToPostgresPosition(part.FromPostgresPosition(position)));
                }
            }
        }
    }

    /// <summary>
    /// What recovery may spend is measured by the part, not by the text around it: five thousand faulty parts of a long script
    /// would otherwise take as long as five thousand scripts.
    /// </summary>
    [Fact]
    public void Many_faulty_parts_of_a_long_text_are_linear()
    {
        const string Statement = "SELECT 'a, b FROM t WHERE c = 'd' e f g;\n";
        SourceText text = SourceText.From(string.Concat(Enumerable.Repeat(Statement, 5_000)));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5_000; i++)
        {
            Assert.True(SyntaxTree.Parse(text, new TextSpan(i * Statement.Length, Statement.Length)).HasErrors);
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, 5_000L * 200_000);
    }

    /// <summary>
    /// A part that uses up what recovery may spend costs the same however much stands around it. (The statement above does not
    /// come near the limit.)
    /// </summary>
    [Fact]
    public void The_budget_of_recovery_is_that_of_the_part()
    {
        var random = new DeterministicRandom(5);        // with an odd number of quotes, or nothing is compared
        string part = string.Concat(Enumerable.Range(0, 1100).Select(_ => random.Next(2) == 0 ? "select a from b\n" : "select 1, 'a\n"));
        long alone = Measure(SourceText.From(part));
        long inside = Measure(SourceText.From(part + new string(' ', 10_000_000)));

        Assert.InRange(alone, 10_000_000, long.MaxValue);
        Assert.InRange(inside, 1, 2 * alone);

        long Measure(SourceText text)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.True(SyntaxTree.Parse(text, new TextSpan(0, part.Length)).HasErrors);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void The_places_in_the_tree_are_those_of_the_whole_text()
    {
        SourceText script = SourceText.From("SELECT 1;\nSELECT \U0001F600 +\n  ;\nSELECT 3;");
        SyntaxTree tree = SyntaxTree.Parse(script, new TextSpan(10, 15));

        Assert.Same(script, tree.Text);
        Assert.Equal(new TextSpan(10, 15), tree.Span);
        Assert.Equal(tree.Span, tree.Root.FullSpan);
        Assert.Equal("SELECT \U0001F600 +\n  ;", tree.Root.ToFullString());
        var location = (SourceLocation)tree.FirstError!.Location;
        Assert.Equal(new TextSpan(24, 1), location.Span);
        Assert.Equal(new LinePosition(2, 2), tree.Text.Lines.GetLinePosition(location.Span.Start));
        Assert.Equal(14, tree.FirstError.PostgresPosition.Position);        // PostgreSQL gets this statement alone
        Assert.Equal(";", tree.FindToken(24).Text);
        Assert.Equal(SyntaxKind.EndOfFileToken, tree.FindToken(25).Kind);
        Assert.Equal(";", ((LanguageSyntaxTree)tree).FindToken(24).Text);
        foreach (int position in new[] { 0, 9, 26, script.Length })
        {
            Assert.Throws<ArgumentOutOfRangeException>("position", () => tree.FindToken(position));
            Assert.Throws<ArgumentOutOfRangeException>("position", () => ((LanguageSyntaxTree)tree).FindToken(position));
        }

        foreach (TextSpan span in new TextSpan[] { new(-1, 2), new(0, script.Length + 1), new(script.Length + 1, 0), new(3, -1), new(1, int.MaxValue) })
        {
            Assert.Throws<ArgumentOutOfRangeException>("span", () => SyntaxTree.Parse(script, span));
        }
    }

    /// <summary>PostgreSQL reports no position for some errors, and it does not see what comes behind a U+0000.</summary>
    [Fact]
    public void Not_every_place_has_a_position()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT E'\\xff';\0 SELECT 1");

        Assert.Null(tree.FromPostgresPosition(tree.FirstError!.PostgresPosition));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => tree.FromPostgresPosition(0));
        Assert.Equal(16, tree.ToPostgresPosition(15));
        Assert.Equal(16, tree.ToPostgresPosition(tree.Text.Length));
        Assert.Equal(15, tree.FromPostgresPosition(16));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => tree.FromPostgresPosition(17));
        Assert.Throws<ArgumentOutOfRangeException>("offset", () => tree.ToPostgresPosition(tree.Text.Length + 1));
        Assert.Throws<ArgumentOutOfRangeException>("offset", () => tree.ToPostgresPosition(-1));
        SyntaxTree other = SyntaxTree.Parse("SELECT 1 1");
        Assert.Equal(9, other.FromPostgresPosition(other.FirstError!.PostgresPosition));
        Assert.Null(other.FromPostgresPosition(new PostgresPosition(PostgresPositionKind.Internal, 3, PostgresPositionBase.Fragment)));
    }

    private static string? Compare(string whole, TextSpan span, SqlParseMode mode)
    {
        SyntaxTree part = SyntaxTree.Parse(SourceText.From(whole), span, mode);
        SyntaxTree copy = SyntaxTree.Parse(whole.Substring(span.Start, span.Length), mode);
        if (TreeValidator.Check(part, whole) is { } problem)
        {
            return problem;
        }

        string expected = TreeText.Of(copy.Root);
        string actual = TreeText.Of(part.Root);
        if (expected != actual)
        {
            return $"{actual}\n    not {expected}";
        }

        return First(copy.GetTokens(), part.GetTokens(), Describe) ?? First(copy.Diagnostics, part.Diagnostics, DescribeDiagnostic);

        string Describe(SyntaxToken token)
        {
            int offset = token.SyntaxTree!.Span.Start;
            return $"{token.LexicalKind} {token.Kind} '{token.ValueText}' {At(token.Span)} {At(token.FullSpan)} "
                + string.Join(' ', token.LeadingTrivia.Concat(token.TrailingTrivia).Select(trivia => $"{trivia.Kind}{At(trivia.Span)}"));

            string At(TextSpan place) => $"[{place.Start - offset}..{place.End - offset})";
        }

        string DescribeDiagnostic(Diagnostic diagnostic)
        {
            string place = diagnostic.Location is SourceLocation location ? $"[{location.Span.Start - location.Tree.Span.Start}..{location.Span.End - location.Tree.Span.Start})" : "";
            return $"{diagnostic.Id} {diagnostic} {place} {diagnostic.PostgresPosition}";
        }

        static string? First<T>(IEnumerable<T> expected, IEnumerable<T> actual, Func<T, string> describe)
        {
            string[] right = [.. expected.Select(describe)];
            string[] left = [.. actual.Select(describe)];
            int i = right.AsSpan().CommonPrefixLength(left);
            return i == right.Length && i == left.Length ? null : $"{(i < left.Length ? left[i] : "nothing")}\n    not {(i < right.Length ? right[i] : "nothing")}";
        }
    }
}
