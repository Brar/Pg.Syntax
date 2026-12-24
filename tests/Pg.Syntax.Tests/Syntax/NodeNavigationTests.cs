using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// Finding one's way in a tree (syntax-tree.md §1.6): each member against its rule, looked up in the slowest way, on random
/// texts with mistakes.
/// </summary>
public class NodeNavigationTests
{
    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    private static readonly string[] s_pieces =
        [" ", ")", " ) ", " ,", ";", ";\n", " U&'d!0061' UESCAPE '!'", " UESCAPE ", " U&'\\zz'", "\0", " 1x ", " FROM", " (", " /* a */ ", "/* ", " 'a", "'", " x y z", "SELECT", " INTO"];

    private static readonly Lazy<string[]> s_texts = new(static () => [.. CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal)
        .SelectMany(static file => file.Value.Texts).Where(static text => text is { Length: > 0 and < 250 }).Select(static text => text!)]);

    private static string RandomText(DeterministicRandom random)
    {
        string text = s_texts.Value[random.Next(s_texts.Value.Length)];
        text = random.Next(3) == 0 ? text + ";\n" + s_texts.Value[random.Next(s_texts.Value.Length)] : text;
        for (int changes = random.Next(4); changes > 0; changes--)
        {
            int place = random.Next(text.Length + 1);
            text = random.Next(3) == 0 ? text[..place] + text[Math.Min(text.Length, place + 1 + random.Next(6))..] : text.Insert(place, s_pieces[random.Next(s_pieces.Length)]);
        }

        return text;
    }

    private static void ForRandomTexts(int count, Func<string, DeterministicRandom, string?> check)
    {
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, count, 200), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 100; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_207UL) + (ulong)i);
                string text = RandomText(random);
                if (check(text, random) is { } problem)
                {
                    problems.Add(text.ReplaceLineEndings("\\n") + "\n    " + problem);
                }
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(8)));
    }

    [Fact]
    public void Each_member_does_what_its_rule_says() => ForRandomTexts(s_count / 20, static (text, random) =>
    {
        SyntaxTree tree = SyntaxTree.Parse(text);
        SyntaxTrivia[] skipped = [.. tree.Root.DescendantTrivia().Where(static trivia => trivia.Kind == SyntaxKind.SkippedTokensTrivia)];
        foreach (SyntaxNode node in tree.Root.DescendantNodesAndSelf())
        {
            TextSpan full = node.FullSpan;
            if (node.GetText().ToString() != node.ToFullString())
            {
                return $"{node.Kind}: the text";
            }

            if (node.ContainsSkippedText != skipped.Any(trivia => full.Contains(trivia.Span)))
            {
                return $"{node.Kind} at {full}: ContainsSkippedText is {node.ContainsSkippedText}";
            }

            Diagnostic[] diagnostics = [.. tree.Diagnostics.Where(diagnostic => node is RootSyntax || (diagnostic.Location is SourceLocation location && full.Contains(location.Span.Start)))];
            if (!node.GetDiagnostics().SequenceEqual(diagnostics) || node.ContainsDiagnostics != diagnostics.Length > 0)
            {
                return $"{node.Kind} at {full}: {node.GetDiagnostics().Length} diagnostics, not {diagnostics.Length}";
            }

            SyntaxToken[] tokens = [.. node.DescendantTokens()];
            for (int k = 0; k < 4; k++)
            {
                int position = full.Start + random.Next(full.Length + 1);
                SyntaxToken expected = tokens.FirstOrDefault(token => !token.IsMissing && token.FullSpan.Contains(position));
                expected = expected != default ? expected
                    : node is RootSyntax ? tokens[^1]
                    : tokens.LastOrDefault(static token => !token.IsMissing);
                expected = expected != default ? expected : tokens[0];
                if (node.FindToken(position) != expected)
                {
                    return $"{node.Kind} at {full}: at {position} there is '{node.FindToken(position)}', not '{expected}'";
                }

                var span = TextSpan.FromBounds(position, position + random.Next(full.End - position + 1));
                SyntaxNode[] candidates = [.. expected.Parent!.AncestorsAndSelf().TakeWhile(above => above != node.Parent)];
                SyntaxNode innermost = candidates.FirstOrDefault(candidate => candidate.FullSpan.Contains(span)) ?? node;
                SyntaxNode outermost = candidates.SkipWhile(candidate => candidate != innermost).TakeWhile(candidate => candidate == innermost || (candidate.FullSpan == innermost.FullSpan && candidate is not RootSyntax)).Last();
                if (node.FindNode(span, getInnermostNodeForTie: true) != innermost || node.FindNode(span) != outermost)
                {
                    return $"{node.Kind} at {full}: {span} is {node.FindNode(span, true).Kind} or {node.FindNode(span).Kind}, not {innermost.Kind} or {outermost.Kind}";
                }
            }
        }

        foreach (SyntaxToken token in tree.GetTokens(includeMissing: true))
        {
            bool isEnd = token.Kind == SyntaxKind.EndOfFileToken;
            Diagnostic[] diagnostics = [.. tree.Diagnostics.Where(diagnostic => diagnostic.Location is SourceLocation location
                && (token.FullSpan.Contains(location.Span.Start) || (isEnd && location.Span.Start == token.FullSpan.End)))];
            if (!token.GetDiagnostics().SequenceEqual(diagnostics) || token.ContainsDiagnostics != diagnostics.Length > 0)
            {
                return $"{token.Kind} at {token.FullSpan}: {token.GetDiagnostics().Length} diagnostics, not {diagnostics.Length}";
            }
        }

        return null;
    });

    [Fact]
    public void A_traversal_enters_and_leaves_every_node() => ForRandomTexts(s_count / 10, static (text, random) =>
    {
        SyntaxNode root = SyntaxTree.Parse(text).Root;
        int skip = random.Next(4) == 0 ? 2 + random.Next(3) : 0;
        Func<SyntaxNode, bool>? descend = skip == 0 ? null : node => node.Span.Start % skip != 0 || node is RootSyntax;
        var open = new Stack<SyntaxNode>();
        var items = new List<SyntaxNodeOrToken>();
        foreach (TraversalEvent step in root.Traverse(descend))
        {
            switch (step.Step)
            {
                case TraversalStep.Enter:
                    items.Add(step.Item);
                    open.Push(step.Item.AsNode()!);
                    break;
                case TraversalStep.Token:
                    items.Add(step.Item);
                    if (step.Item.AsToken().Parent != open.Peek())
                    {
                        return $"The {step.Item.Kind} comes in the wrong node.";
                    }

                    break;
                default:
                    if (open.Pop() != step.Item.AsNode())
                    {
                        return $"The walk leaves {step.Item.Kind} out of order.";
                    }

                    break;
            }
        }

        return open.Count > 0 ? "A node was not left." : items.SequenceEqual(root.DescendantNodesAndTokens(descend).Prepend(root)) ? null : "The walk is not in the order of the descendants.";
    });

    /// <summary>
    /// A statement has an error if PostgreSQL rejects it alone. A semicolon that is missing before another statement is an error
    /// of the statement that should have it.
    /// </summary>
    [Fact]
    public void A_statement_knows_whether_it_has_an_error() => ForRandomTexts(s_count / 4, static (text, random) =>
    {
        ParseOptions options = random.Next(2) == 0 ? ParseOptions.Default : new ParseOptions { MaxDiagnostics = 1 };
        SyntaxTree tree = SyntaxTree.Parse(text, options);
        SyntaxList<RawStatementSyntax> statements = ((StatementListSyntax)tree.Root).Statements;
        for (int i = 0; i < statements.Count; i++)
        {
            RawStatementSyntax raw = statements[i];
            bool isLast = i == statements.Count - 1;
            int end = raw.SemicolonToken is { IsMissing: false } ? raw.Span.End : isLast ? tree.Span.End : -1;

            // What was skipped before it is its own mistake, unless the statement before lacks its semicolon: then either can
            // have it.
            bool isShared = i > 0 && statements[i - 1].SemicolonToken is not { IsMissing: false } && raw.GetLeadingTrivia().Any(SyntaxKind.SkippedTokensTrivia);
            bool expected = end < 0 || SyntaxTree.Parse(text[raw.FullSpan.Start..end]).HasErrors;
            if (isShared && raw.HasErrors == SyntaxTree.Parse(text[raw.Span.Start..Math.Max(raw.Span.Start, end)]).HasErrors)
            {
                continue;
            }

            if (raw.HasErrors != expected)
            {
                return $"'{raw}' {(expected ? "has an error" : "has none")}, but says something else.";
            }
        }

        return !tree.HasErrors && statements.AsSpan().ToArray().Any(static raw => raw.HasErrors) ? "PostgreSQL accepts the text." : null;
    });

    /// <summary>
    /// With <see cref="ErrorRecovery.StopAtFirstError"/> the last statement is the one with the error, unless its first token is
    /// the error: then the tree ends before it.
    /// </summary>
    [Theory]
    [InlineData("SELECT 1; SELECT 2 3; SELECT 4", "SELECT 1;|SELECT 2!")]
    [InlineData("SELECT 1; SELECT 'a", "SELECT 1;|SELECT!")]
    [InlineData("SELECT 1; SELECT 2 /* a", "SELECT 1;|SELECT 2!")]
    [InlineData("SELECT 1; /* a", "SELECT 1;")]
    [InlineData("SELECT 1; foo; SELECT 2", "SELECT 1;")]
    [InlineData("SELECT 1; )", "SELECT 1;")]
    [InlineData("foo", "")]
    [InlineData("SELECT 1; SELECT U&'\\zz'; SELECT 2", "SELECT 1;|SELECT!")]
    public void Also_if_the_parse_stops_there(string text, string expected)
    {
        SyntaxTree tree = SyntaxTree.Parse(text, new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError });

        Assert.True(tree.HasErrors);
        Assert.Equal(expected, string.Join('|', ((StatementListSyntax)tree.Root).Statements.Select(static raw => raw + (raw.HasErrors ? "!" : ""))));
    }

    /// <summary>The error points at the next statement or at the end of the text. The statement that has it is another one.</summary>
    [Theory]
    [InlineData("SELECT * FROM t WHERE", "SELECT * FROM t WHERE!")]
    [InlineData("SELECT 1 +\nSELECT 2;", "SELECT 1 +\n!|SELECT 2;")]
    [InlineData("SELECT a FROM t ) ;SELECT 2", "SELECT a FROM t ) ;!|SELECT 2")]
    [InlineData("INSERT INTO t (a, b", "INSERT INTO t (a, b!")]
    [InlineData("SELECT 'a;\nSELECT 'b';\nSELECT 1;", "SELECT 'a;!|SELECT 'b';|SELECT 1;")]
    [InlineData("SELECT 1; /* a", "SELECT 1;")]
    [InlineData("SELECT 1 /* a", "SELECT 1!")]
    public void The_statement_at_fault_is_known(string text, string expected) =>
        Assert.Equal(expected, string.Join('|', ((StatementListSyntax)SyntaxTree.Parse(text).Root).Statements.Select(static raw => raw + (raw.HasErrors ? "!" : ""))));

    [Fact]
    public void A_place_outside_of_the_node_is_an_argument_out_of_range()
    {
        SyntaxNode literal = SyntaxTree.Parse("SELECT 12 , 3").Root.DescendantNodes().OfType<LiteralExpressionSyntax>().First();
        Assert.Equal(new TextSpan(7, 3), literal.FullSpan);

        foreach (int position in new[] { 6, 11, -1, int.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("position", () => literal.FindToken(position));
        }

        foreach (TextSpan span in new TextSpan[] { new(6, 1), new(7, 4), new(8, -1), new(11, 0), new(-1, 0), new(7, int.MaxValue), new(8, int.MaxValue), new(20, int.MaxValue), new(int.MaxValue, 1) })
        {
            Assert.Throws<ArgumentOutOfRangeException>("span", () => literal.FindNode(span));
        }

        // The node itself is the last that is found, though the target above it has the same span.
        Assert.Equal(literal, literal.FindNode(literal.FullSpan));
        Assert.IsType<ExpressionTargetSyntax>(literal.SyntaxTree.Root.FindNode(literal.FullSpan));
        Assert.Equal(literal, literal.SyntaxTree.Root.FindNode(literal.FullSpan, getInnermostNodeForTie: true));
    }

    /// <summary>A walk that does not go below its first node is over when it leaves that one.</summary>
    [Fact]
    public void A_traversal_can_stay_at_the_top()
    {
        SyntaxNode root = SyntaxTree.Parse("SELECT 1").Root;

        Assert.Equal([TraversalStep.Enter, TraversalStep.Leave], root.Traverse(static _ => false).Select(static step => step.Step));
    }

    /// <summary>Asking a node of which nothing is in the text finds the innermost of these; from any other node none is found.</summary>
    [Fact]
    public void A_missing_node_is_only_found_from_a_missing_node()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT ,1");
        SyntaxNode missing = tree.Root.DescendantNodes().OfType<ExpressionTargetSyntax>().First();
        Assert.True(missing.IsMissing);

        Assert.Equal(missing, missing.FindNode(missing.FullSpan));
        Assert.IsType<MissingExpressionSyntax>(missing.FindNode(missing.FullSpan, getInnermostNodeForTie: true));
        Assert.False(tree.Root.FindNode(missing.FullSpan, getInnermostNodeForTie: true).IsMissing);
    }

    /// <summary>In other modes a node of which nothing is in the text can be all there is.</summary>
    [Fact]
    public void A_tree_without_tokens_can_be_asked_everything()
    {
        foreach (SqlParseMode mode in Enum.GetValues<SqlParseMode>())
        {
            foreach (string text in new[] { "", ")", ") (", " /* a */ " })
            {
                SyntaxTree tree = SyntaxTree.Parse(text, mode);
                Assert.Null(TokenApiChecks.Check(tree));
                SyntaxTrivia[] skipped = [.. tree.Root.DescendantTrivia().Where(static trivia => trivia.Kind == SyntaxKind.SkippedTokensTrivia)];
                foreach (SyntaxNode node in tree.Root.DescendantNodesAndSelf())
                {
                    Assert.Equal(skipped.Any(trivia => node.FullSpan.Contains(trivia.Span)), node.ContainsSkippedText);
                    Assert.True(node.IsEquivalentTo(node, EquivalenceMode.Exact));
                    Assert.NotEqual(default, node.FindToken(node.FullSpan.End));
                }
            }
        }
    }

    [Fact]
    public void Tokens_in_trivia_are_found_through_its_structure()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT U&'d!0061' UESCAPE /* a */ '!' x )");
        StructuredTriviaSyntax clause = tree.Root.DescendantTrivia().Select(static trivia => trivia.GetStructure()).OfType<UescapeClauseTriviaSyntax>().Single();
        StructuredTriviaSyntax skipped = tree.Root.DescendantTrivia().Select(static trivia => trivia.GetStructure()).OfType<SkippedTokensTriviaSyntax>().Single();

        Assert.Equal("UESCAPE", clause.FindToken(clause.SpanStart).Text);
        Assert.Equal("UESCAPE", clause.FindToken(clause.SpanStart + 10).Text);
        Assert.Equal("'!'", clause.FindToken(clause.Span.End).Text);
        Assert.Equal(clause, clause.FindNode(new TextSpan(clause.Span.End - 1, 1)));
        Assert.Equal(3, clause.DescendantTrivia().Count());
        Assert.False(clause.ContainsSkippedText);
        Assert.False(clause.ContainsDiagnostics);
        Assert.True(skipped.ContainsSkippedText);
        Assert.Equal(")", Assert.Single(skipped.DescendantTokens()).Text);
        Assert.Equal(tree.Diagnostics, skipped.GetDiagnostics());
        Assert.Equal(tree.Diagnostics, skipped.GetFirstToken().GetDiagnostics());
    }

    /// <summary>
    /// A chain of a million operators and a list as long: nothing calls itself, and nothing costs the length of the tree for
    /// each node.
    /// </summary>
    [Theory]
    [InlineData("1+", "1 )")]
    [InlineData("a, ", "b )")]
    public void Deep_and_long_trees_are_linear(string piece, string end)
    {
        const int Count = 300_000;
        string text = "SELECT " + string.Concat(Enumerable.Repeat(piece, Count)) + end;
        SyntaxNode root = SyntaxTree.Parse(text).Root;
        SyntaxNode other = SyntaxTree.Parse(text.Replace("+", " + ", StringComparison.Ordinal).Replace(", ", ",", StringComparison.Ordinal)).Root;
        var watch = Stopwatch.StartNew();
        int skipped = 0;
        int diagnostics = 0;
        int nodes = 0;
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            nodes++;
            skipped += node.ContainsSkippedText ? 1 : 0;
            diagnostics += node.ContainsDiagnostics ? 1 : 0;
        }

        Assert.InRange(nodes, Count, 3 * Count);
        Assert.Equal(0, skipped);       // the parenthesis is a part of the end-of-file token
        Assert.Equal(0, diagnostics);
        Assert.True(root.ContainsSkippedText && root.ContainsDiagnostics);
        Assert.Equal(nodes + 1, root.Traverse().Count(static step => step.Step == TraversalStep.Leave));
        Assert.True(root.IsEquivalentTo(other, EquivalenceMode.Semantic));
        Assert.False(root.IsEquivalentTo(other, EquivalenceMode.Exact));
        Assert.Equal("a1"[piece[0] == '1' ? 1 : 0], root.FindNode(new TextSpan(7, 1), getInnermostNodeForTie: true).ToString()[0]);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"{watch.Elapsed.TotalSeconds:F1} s");
    }

    /// <summary>A walk remembers eight bytes for each level, and nothing for the length of a list.</summary>
    [Fact]
    public void A_walk_costs_little()
    {
        SyntaxNode deep = SyntaxTree.Parse("SELECT 1" + string.Concat(Enumerable.Repeat("+1", 100_000))).Root;
        SyntaxNode wide = SyntaxTree.Parse("SELECT 1" + string.Concat(Enumerable.Repeat(",1", 100_000))).Root;
        _ = Walk(deep) + Walk(wide);

        Assert.InRange(Walk(deep), 800_000, 8 * 2 * 262_144 + 1000);
        Assert.InRange(Walk(wide), 0, 1000);

        static long Walk(SyntaxNode node)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (TraversalEvent step in node.Traverse())
            {
                _ = step.Item;
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void The_default_traversal_is_empty()
    {
        Assert.Empty(default(SyntaxTraversal));
        Assert.Equal(TraversalStep.None, default(TraversalEvent).Step);
        using IEnumerator<TraversalEvent> walk = ((IEnumerable<TraversalEvent>)SyntaxTree.Parse("").Root.Traverse()).GetEnumerator();
        Assert.Equal(default, walk.Current);
        int steps = 0;
        while (walk.MoveNext())
        {
            steps++;
        }

        Assert.Equal(3, steps);     // into the root, the end of the text, and out again
        Assert.False(walk.MoveNext());
        Assert.Equal(default, walk.Current);
        walk.Reset();
        Assert.True(walk.MoveNext());
    }
}
