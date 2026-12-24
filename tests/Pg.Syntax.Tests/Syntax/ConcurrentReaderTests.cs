using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// Many readers of a tree that nobody has asked anything before (syntax-tree.md §7, TV-054): what is made on first use is made
/// once, or everyone gets the same all the same.
/// </summary>
public class ConcurrentReaderTests
{
    private const string Script = "SELECT Aa, \"b\"\"c\", U&'d!0061' UESCAPE '!' FROM t WHERE ) x = ;\n\nSELECT 'e\U0001F600' 1 2;\r\nDELETE FROM u WHERE (a";

    /// <summary>Everything that is lazy, each as a question of its own. Objects are compared by reference.</summary>
    private static readonly Func<SyntaxTree, object>[] s_questions =
    [
        static tree => tree.Text.Lines,
        static tree => tree.Text.ToString(),
        static tree => string.Join(' ', Enumerable.Range(0, tree.Span.Length + 1).Select(offset => tree.ToPostgresPosition(tree.Span.Start + offset))),
        static tree => string.Join(' ', Enumerable.Range(0, tree.Text.Length + 1).Select(offset => tree.Text.Lines.GetLinePosition(offset, PositionEncoding.Utf8))),
        static tree => string.Join(' ', tree.GetTokens(includeMissing: true).Select(static token => $"{token.Kind}{token.FullSpan}{token.Parent!.Kind}")),
        static tree => string.Join(' ', tree.Root.DescendantNodes().Select(static node => $"{node.Kind}{node.FullSpan}{node.ContainsSkippedText}{node.GetDiagnostics().Length}")),
        static tree => tree.GetTokens().ElementAt(3).ValueText,
        static tree => tree.GetTokens().ElementAt(5).ValueText,
        static tree => tree.Root.DescendantTrivia().First(static trivia => trivia.Kind == SyntaxKind.UescapeClauseTrivia).GetStructure()!,
        static tree => tree.Root.DescendantTrivia().First(static trivia => trivia.Kind == SyntaxKind.SkippedTokensTrivia).GetStructure()!,
        static tree => string.Join(' ', tree.GetTokens().Select(static token => token.LeadingTrivia.Count + token.TrailingTrivia.Count)),
        static tree => string.Join(' ', Enumerable.Range(0, tree.Span.Length + 1).Select(offset => tree.Root.FindToken(tree.Span.Start + offset).Text)),
    ];

    [Fact]
    public void Everyone_gets_the_same_from_a_fresh_tree()
    {
        const int Readers = 4;
        object[] expected = [.. s_questions.Select(static question => question(NewTree()))];
        for (int round = 0; round < 300; round++)
        {
            SyntaxTree tree = NewTree();
            object[][] answers = new object[Readers][];
            using var start = new Barrier(Readers);
            Thread[] threads =
            [
                .. Enumerable.Range(0, Readers).Select(reader => new Thread(() =>
                {
                    object[] mine = new object[s_questions.Length];
                    start.SignalAndWait();
                    for (int i = 0; i < s_questions.Length; i++)
                    {
                        // Every second round all ask in the same order, so that they meet at the same question.
                        int question = round % 2 == 0 ? i : (i + (reader * 3)) % s_questions.Length;
                        mine[question] = s_questions[question](tree);
                    }

                    answers[reader] = mine;
                })),
            ];
            foreach (Thread thread in threads)
            {
                thread.Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }

            for (int question = 0; question < s_questions.Length; question++)
            {
                object first = answers[0][question];
                bool isMade = question is 2 or 3 or 4 or 5 or 10 or 11;         // a text put together for this test
                Assert.All(answers, answer => Assert.True(isMade ? Equals(first, answer[question]) : ReferenceEquals(first, answer[question]), $"question {question}"));
                Assert.True(first is not string || Equals(first, expected[question]), $"question {question}: {first}");
            }
        }
    }

    /// <summary>The parser makes the string of a window itself, so this needs one that nobody has parsed.</summary>
    [Fact]
    public void Everyone_gets_the_same_from_a_fresh_window()
    {
        SourceText text = SourceText.From(new string('a', 200_000));
        for (int round = 0; round < 300; round++)
        {
            SourceText window = text.Window(new TextSpan(1, 199_000));
            string[] strings = new string[4];
            using var start = new Barrier(strings.Length);
            Thread[] threads = [.. Enumerable.Range(0, strings.Length).Select(reader => new Thread(() =>
            {
                start.SignalAndWait();
                strings[reader] = window.ToString();
            }))];
            Array.ForEach(threads, static thread => thread.Start());
            Array.ForEach(threads, static thread => thread.Join());
            Assert.All(strings, found => Assert.Same(strings[0], found));
        }
    }

    /// <summary>A part of a window, so that the text, its lines and its characters are all made on first use.</summary>
    private static SyntaxTree NewTree() => SyntaxTree.Parse(SourceText.From("  " + Script + "  ").Window(new TextSpan(1, Script.Length + 2)), new TextSpan(1, Script.Length));
}
