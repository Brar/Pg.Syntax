using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// What the parser makes of texts with errors, written out in <c>recovery-examples.txt</c>: the diagnostics and the tree
/// in one line (<see cref="TreeText"/>).
/// </summary>
/// <remarks>
/// A text begins with <c>&gt; </c>; <c>\n</c> stands for a line break, and <c>\r</c> for a carriage return, in it and in the results. To write the results again after a change, set
/// <c>PGSYNTAX_UPDATE_EXAMPLES=1</c>, and review the difference.
/// </remarks>
public class RecoveryExamplesTests
{
    [Fact]
    public void The_trees_of_faulty_texts_are_as_written()
    {
        string path = RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Syntax", "recovery-examples.txt");
        string expected = File.ReadAllText(path);
        var actual = new StringBuilder();
        foreach (string line in expected.Split('\n'))
        {
            if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                string text = line[2..].Replace("\\r", "\r", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal);
                SyntaxTree tree = SyntaxTree.Parse(text);
                Assert.Null(TreeValidator.Check(tree, text));
                actual.Append(line).Append('\n');
                foreach (Diagnostics.Diagnostic diagnostic in tree.Diagnostics)
                {
                    actual.Append("  ! ").Append(diagnostic.PostgresPosition.Position).Append(": ").Append(OnOneLine(diagnostic.Message)).Append('\n');
                }

                actual.Append("  ").Append(OnOneLine(TreeText.Statements(tree))).Append('\n');
            }
            else if (line.Length == 0 || line[0] == '#')
            {
                actual.Append(line).Append('\n');
            }
        }

        actual.Length--;
        if (Environment.GetEnvironmentVariable("PGSYNTAX_UPDATE_EXAMPLES") == "1")
        {
            File.WriteAllText(path, actual.ToString());
            return;
        }

        Assert.Equal(expected, actual.ToString());

        static string OnOneLine(string text) => text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
    }
}
