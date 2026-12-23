using System.Collections;
using System.Reflection;
using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// The trees of some texts, written out in <c>tree-examples.txt</c>: what the nodes and their properties look like.
/// </summary>
/// <remarks>
/// A text begins with <c>### </c>; in front of it can stand a parse mode in brackets. Below it is its tree: a line for
/// each part of a node, with the name of the property, and the kind of a token only where the property's name does not
/// say it. To write the trees again after a change, set <c>PGSYNTAX_UPDATE_EXAMPLES=1</c>, and review the difference.
/// </remarks>
public class TreeExamplesTests
{
    private static readonly string s_path = RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Syntax", "tree-examples.txt");

    [Fact]
    public void The_trees_of_the_examples_are_as_written()
    {
        string expected = File.ReadAllText(s_path);
        var actual = new StringBuilder();
        foreach (string line in expected.Split('\n'))
        {
            if (line.StartsWith("#", StringComparison.Ordinal))
            {
                if (line.StartsWith("### ", StringComparison.Ordinal))
                {
                    actual.Append(actual[^2] == '\n' ? "" : "\n").Append(line).Append('\n');
                    AppendTree(actual, line[4..]);
                    actual.Append('\n');
                }
                else
                {
                    actual.Append(actual.Length > 0 && actual[^2] != '\n' ? "\n" : "").Append(line).Append('\n');
                }
            }
        }

        actual.Length--;
        if (Environment.GetEnvironmentVariable("PGSYNTAX_UPDATE_EXAMPLES") == "1")
        {
            File.WriteAllText(s_path, actual.ToString());
            return;
        }

        Assert.Equal(expected, actual.ToString());
    }

    private static void AppendTree(StringBuilder output, string text)
    {
        SqlParseMode mode = SqlParseMode.Default;
        if (text[0] == '[')
        {
            int end = text.IndexOf("] ", StringComparison.Ordinal);
            mode = Enum.Parse<SqlParseMode>(text[1..end]);
            text = text[(end + 2)..];
        }

        SyntaxTree tree = SyntaxTree.Parse(text, mode);
        Assert.Null(TreeValidator.Check(tree, text));
        foreach (Diagnostics.Diagnostic diagnostic in tree.Diagnostics)
        {
            output.Append("! ").Append(diagnostic).Append('\n');
        }

        // The statement alone, if there is just one.
        SyntaxNode root = tree.Root is StatementListSyntax { Statements: [{ Statement: { } statement, SemicolonToken: null }] } ? statement : tree.Root;
        AppendNode(output, "", root, 0);
        foreach (SyntaxTrivia trivia in tree.Root.GetLastToken().LeadingTrivia)
        {
            if (trivia.Kind == SyntaxKind.SkippedTokensTrivia)
            {
                output.Append("skipped '").Append(trivia).Append("'\n");
            }
        }
    }

    private static void AppendNode(StringBuilder output, string label, SyntaxNode node, int depth)
    {
        output.Append(' ', depth * 2).Append(label).Append(node.Kind).Append('\n');
        foreach (PropertyInfo property in SlotsOf(node.GetType()))
        {
            switch (property.GetValue(node))
            {
                case null:
                    break;
                case SyntaxNode child:
                    AppendNode(output, property.Name + ": ", child, depth + 1);
                    break;
                case SyntaxToken token:
                    string kind = token.Kind.ToString();
                    output.Append(' ', (depth + 1) * 2).Append(property.Name).Append(": ")
                        .Append(token.IsMissing ? "missing " + kind : $"'{token.Text}'" + (kind == property.Name ? "" : " " + kind)).Append('\n');
                    break;
                case IEnumerable list:
                    int index = 0;
                    foreach (object item in list)
                    {
                        if (item is SyntaxNode element)
                        {
                            AppendNode(output, $"{property.Name}[{index}]: ", element, depth + 1);
                        }
                        else
                        {
                            output.Append(' ', (depth + 1) * 2).Append(property.Name).Append('[').Append(index).Append("]: '").Append(item).Append("'\n");
                        }

                        index++;
                    }

                    break;
            }
        }
    }

    /// <summary>The declared parts of a node class, in the order of their declaration, which is that of the text.</summary>
    private static IEnumerable<PropertyInfo> SlotsOf(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(static property => property.MetadataToken);
}
