using System.Globalization;
using System.Runtime.InteropServices;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// Compares the shape of a tree with bison's parse of the same text. <c>tree-shape.txt</c> says which node stands for
/// which nonterminal; a node and the reduction it stands for cover the same tokens. So precedence, associativity and
/// what belongs to what are PostgreSQL's, or a span differs.
/// </summary>
/// <remarks>An instance has buffers, so each thread needs its own.</remarks>
internal sealed class TreeShape
{
    private const int FirstNodeKind = 3000;

    private static readonly Lazy<Rules> s_lazyRules = new(Rules.Read);

    private readonly Rules _rules = s_lazyRules.Value;
    private readonly Dictionary<(int First, int Last), SyntaxNode> _deepest = [];
    private readonly Dictionary<(int First, int Last), int> _reductions = [];      // the last reduction with this span
    private readonly List<int> _earlier = [];                                      // for each reduction, the one before it with its span
    private readonly List<(int First, int Last)> _unmodeled = [];

    /// <summary>The kinds of the nodes in the accepted texts so far.</summary>
    public HashSet<SyntaxKind> KindsOfAcceptedTexts { get; } = [];

    /// <summary>What <c>tree-shape.txt</c> says, by the numbers of the nonterminals and of the node kinds.</summary>
    private sealed record Rules(HashSet<SyntaxKind>?[] Required, HashSet<int>?[] Stands, HashSet<SyntaxKind> Free)
    {
        public static Rules Read()
        {
            Grammar grammar = GrammarData.Grammar;
            var required = new HashSet<SyntaxKind>?[grammar.Symbols.Count];
            var free = new HashSet<SyntaxKind>();
            var stands = new HashSet<int>?[Enum.GetValues<SyntaxKind>().Max(static kind => (int)kind) + 1 - FirstNodeKind];
            foreach (string line in File.ReadLines(RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Parsing", "tree-shape.txt")))
            {
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string[] parts = line.Split(':', StringSplitOptions.TrimEntries);
                SyntaxKind[] kinds = [.. parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(KindsOf)];
                if (parts[0] == "free")
                {
                    free.UnionWith(kinds);
                    continue;
                }

                int nonterminal = grammar.Symbol(parts[0].TrimStart('<', '>')).Number;
                if (parts[0][0] != '<')
                {
                    (required[nonterminal] ??= []).UnionWith(kinds);
                }

                foreach (SyntaxKind kind in parts[0][0] != '>' ? kinds : [])
                {
                    (stands[(int)kind - FirstNodeKind] ??= []).Add(nonterminal);
                }
            }

            return new Rules(required, stands, free);
        }

        private static IEnumerable<SyntaxKind> KindsOf(string name)
        {
            Type type = typeof(SyntaxNode).Assembly.GetType($"Pg.Syntax.Syntax.{name}Syntax") ?? throw new InvalidDataException($"There is no node {name}.");
            return NodeKinds.Where(kind => type.IsAssignableFrom(kind.Type)).Select(static kind => kind.Kind);
        }
    }

    /// <summary>Every node class that a text without errors can have, with its kind.</summary>
    public static IReadOnlyList<(Type Type, SyntaxKind Kind)> NodeKinds { get; } =
    [
        .. typeof(SyntaxNode).Assembly.GetTypes()
            .Where(static type => type.IsSealed && type.IsAssignableTo(typeof(SyntaxNode)) && !type.IsAssignableTo(typeof(StructuredTriviaSyntax))
                && !type.Name.StartsWith("Missing", StringComparison.Ordinal))
            .Select(static type => (type, Enum.Parse<SyntaxKind>(type.Name[..^"Syntax".Length]))),
    ];

    /// <summary>The kinds for which <c>tree-shape.txt</c> says nothing.</summary>
    public static IEnumerable<SyntaxKind> UnlistedKinds =>
        NodeKinds.Select(static node => node.Kind).Where(static kind => s_lazyRules.Value.Stands[(int)kind - FirstNodeKind] is null && !s_lazyRules.Value.Free.Contains(kind));

    /// <summary>
    /// Says where the tree and bison's parse differ; null if they do not. Of a text that PostgreSQL rejects, what
    /// bison reduced before the error must have its nodes.
    /// </summary>
    public string? Check(SyntaxTree tree, List<BisonReduction> reductions, bool isAccepted)
    {
        _deepest.Clear();
        _unmodeled.Clear();
        foreach (SyntaxNode node in tree.Root.DescendantNodesAndSelf())
        {
            (int first, int last) = SpanOf(node);
            if (node is UnmodeledStatementSyntax or BadStatementSyntax)
            {
                _unmodeled.Add((first, last));
            }

            if (ShortSpanOf(node, tree) is { } shorter)
            {
                _deepest[shorter] = node;
            }

            _deepest[(first, last)] = node;     // a node comes before those below it
        }

        _reductions.Clear();
        _earlier.Clear();
        Grammar grammar = GrammarData.Grammar;
        for (int i = 0; i < reductions.Count; i++)
        {
            BisonReduction reduction = reductions[i];
            ref int latest = ref CollectionsMarshal.GetValueRefOrAddDefault(_reductions, (reduction.First, reduction.Last), out bool exists);
            _earlier.Add(exists ? latest : -1);
            latest = i;
            int nonterminal = grammar.Rules[reduction.Rule].Lhs.Number;
            if (_rules.Required[nonterminal] is not { } kinds || IsUnmodeled(reduction.First, reduction.Last))
            {
                continue;
            }

            // Before a token that fits nothing, bison takes the BETWEEN of a window frame for a column.
            bool isFrameKeyword = !isAccepted && reduction.First == reduction.Last && tree.RawTokens[reduction.First].Kind == SyntaxKind.BetweenKeyword;
            if (!HasNode(reduction, kinds) && !isFrameKeyword)
            {
                return Say($"Bison reduces {grammar.Rules[reduction.Rule]} over {Text(tree, reduction.First, reduction.Last)}, but the tree has {Found(reduction)} there.");
            }
        }

        if (!isAccepted)
        {
            return null;
        }

        foreach (SyntaxNode node in tree.Root.DescendantNodesAndSelf())
        {
            KindsOfAcceptedTexts.Add(node.Kind);

            // '(' a_expr ')', PARAM and select_with_parens are one rule with the indirection behind them.
            if (_rules.Free.Contains(node.Kind)
                || (node.Parent is IndirectionExpressionSyntax && node is ParenthesizedExpressionSyntax or ParameterExpressionSyntax or ScalarSubqueryExpressionSyntax))
            {
                continue;
            }

            HashSet<int>? nonterminals = _rules.Stands[(int)node.Kind - FirstNodeKind];
            if (nonterminals is null || !(HasReduction(SpanOf(node)) || (ShortSpanOf(node, tree) is { } shorter && HasReduction(shorter))))
            {
                (int first, int last) = SpanOf(node);
                return Say($"The tree has {node.Kind} over {Text(tree, first, last)}, but bison reduces nothing there that it can stand for.");
            }

            bool HasReduction((int First, int Last) span)
            {
                if (_reductions.TryGetValue(span, out int i))
                {
                    for (; i >= 0; i = _earlier[i])
                    {
                        if (nonterminals.Contains(grammar.Rules[reductions[i].Rule].Lhs.Number))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        return null;
    }

    private static (int First, int Last) SpanOf(SyntaxNode node) => (TokenHandle.RawIndex(node.FirstHandle), TokenHandle.RawIndex(node.LastHandle));

    /// <summary>
    /// For a node that has more than its nonterminal: the span of that. VARIADIC and ARRAY stand before it, and the
    /// modifiers of a type before a string stand behind its func_name.
    /// </summary>
    private static (int First, int Last)? ShortSpanOf(SyntaxNode node, SyntaxTree tree) => node switch
    {
        FunctionArgumentSyntax { VariadicKeyword: not null } or ArrayExpressionSyntax { ArrayKeyword: not null } when node.FirstHandle > 0 =>
            (TokenHandle.RawIndex(tree.GetNeighbour(node.FirstHandle, forward: true, includeMissing: false).Handle), TokenHandle.RawIndex(node.LastHandle)),
        GenericTypeNameSyntax { Modifiers: { } modifiers } when modifiers.FirstHandle > 0 =>
            (TokenHandle.RawIndex(node.FirstHandle), TokenHandle.RawIndex(tree.GetNeighbour(modifiers.FirstHandle, forward: false, includeMissing: false).Handle)),
        _ => null,
    };

    private bool HasNode(BisonReduction reduction, HashSet<SyntaxKind> kinds)
    {
        (int, int) span = (reduction.First, reduction.Last);
        for (SyntaxNode? node = _deepest.GetValueOrDefault(span); node is not null; node = node.Parent)
        {
            if (kinds.Contains(node.Kind))
            {
                return true;
            }

            if (node.Parent is null || SpanOf(node.Parent) != span)
            {
                break;
            }
        }

        return false;
    }

    private bool IsUnmodeled(int first, int last)
    {
        // They come in the order of the text.
        int low = 0;
        int high = _unmodeled.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (_unmodeled[middle].Last < first)
            {
                low = middle + 1;
            }
            else if (_unmodeled[middle].First > first)
            {
                high = middle - 1;
            }
            else
            {
                return last <= _unmodeled[middle].Last;
            }
        }

        return false;
    }

    private string Found(BisonReduction reduction)
    {
        var kinds = new List<SyntaxKind>();
        for (SyntaxNode? node = _deepest.GetValueOrDefault((reduction.First, reduction.Last)); node is not null; node = node.Parent)
        {
            if (kinds.Count > 0 && SpanOf(node) != (reduction.First, reduction.Last))
            {
                break;
            }

            kinds.Add(node.Kind);
        }

        return kinds.Count == 0 ? "no node" : string.Join(", ", kinds);
    }

    private static string Text(SyntaxTree tree, int first, int last)
    {
        ReadOnlySpan<TokenData> tokens = tree.RawTokens;
        int start = tokens[first].Start;
        string text = tree.Text.AsSpan()[start..Math.Max(start, tokens[last].End)].ToString();
        return $"'{(text.Length > 200 ? text[..200] + "..." : text)}'";
    }

    private static string Say(FormattableString message) => message.ToString(CultureInfo.InvariantCulture);
}
