using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// The parser must not overflow the stack on any input (plan: "Stability"). Its procedures recurse as the grammar
/// does, so every cycle of calls among them has to pass through a procedure that asks whether the stack still
/// suffices (<c>EnterRecursion</c>, syntax-tree.md §5.1). This reads the parser's source and checks that.
/// </summary>
/// <remarks>
/// A procedure counts as guarded if it calls <c>EnterRecursion</c> anywhere in its body: the test does not check
/// that the call comes before every recursive call of that procedure. Calls are matched by name.
/// </remarks>
public class ParserRecursionTests
{
    /// <summary>
    /// Procedures that call themselves to a depth the grammar bounds, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> s_bounded = new(StringComparer.Ordinal)
    {
        ["ParseSetOperations"] = "calls itself for the right operand with a higher level, and there are two levels",
    };

    private static Dictionary<string, (HashSet<string> Calls, bool Guarded)> ReadParser()
    {
        var methods = new Dictionary<string, (HashSet<string> Calls, bool Guarded)>(StringComparer.Ordinal);
        foreach (string path in Directory.GetFiles(RepositoryRoot.Combine("src", "Pg.Syntax", "Parsing"), "Parser*.cs"))
        {
            foreach (MethodDeclarationSyntax method in CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (method.Parent is not ClassDeclarationSyntax { Identifier.ValueText: "Parser" })
                {
                    continue;
                }

                string name = method.Identifier.ValueText;
                if (!methods.TryGetValue(name, out (HashSet<string> Calls, bool Guarded) entry))
                {
                    entry = ([], false);
                }

                foreach (InvocationExpressionSyntax call in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is IdentifierNameSyntax callee)
                    {
                        entry.Calls.Add(callee.Identifier.ValueText);
                    }
                }

                entry.Guarded |= entry.Calls.Contains("EnterRecursion");
                methods[name] = entry;
            }
        }

        return methods;
    }

    [Fact]
    public void Every_cycle_of_parser_procedures_passes_through_the_stack_guard()
    {
        Dictionary<string, (HashSet<string> Calls, bool Guarded)> methods = ReadParser();
        Assert.True(methods.Count > 50, "The parser's procedures were not found.");
        Assert.Contains(methods, static method => method.Value.Guarded);

        // Without the guarded procedures no cycle may be left. A depth-first search finds one if there is one.
        var state = new Dictionary<string, int>(StringComparer.Ordinal);     // 1 = on the path, 2 = done
        var path = new List<string>();
        foreach (string start in methods.Keys.Order(StringComparer.Ordinal))
        {
            Assert.True(Visit(start) is null, "These parser procedures call each other in a cycle without EnterRecursion: " + string.Join(" -> ", path));
        }

        string? Visit(string name)
        {
            if (!methods.TryGetValue(name, out (HashSet<string> Calls, bool Guarded) method) || method.Guarded)
            {
                return null;
            }

            if (state.TryGetValue(name, out int seen))
            {
                if (seen == 2)
                {
                    return null;
                }

                path.Add(name);
                return name;
            }

            state[name] = 1;
            path.Add(name);
            foreach (string callee in method.Calls.Order(StringComparer.Ordinal))
            {
                if (callee == name && s_bounded.ContainsKey(name))
                {
                    continue;
                }

                if (Visit(callee) is string cycle)
                {
                    return cycle;
                }
            }

            path.RemoveAt(path.Count - 1);
            state[name] = 2;
            return null;
        }
    }

    [Fact]
    public void The_exceptions_are_procedures_of_the_parser()
    {
        Dictionary<string, (HashSet<string> Calls, bool Guarded)> methods = ReadParser();
        foreach (string name in s_bounded.Keys)
        {
            Assert.True(methods.ContainsKey(name) && methods[name].Calls.Contains(name), $"{name} is no procedure of the parser that calls itself.");
        }
    }
}
