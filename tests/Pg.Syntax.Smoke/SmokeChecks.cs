using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Smoke;

/// <summary>The outcome of one smoke check.</summary>
public readonly record struct SmokeResult(string Name, bool Passed, string Detail);

/// <summary>
/// The language smoke checks (plan: M0 steps 3 and 4). They cover the C# 15 features the design relies on, in
/// hand-written and in generated code, and a typed language on the kernel of Pg.Syntax.Abstractions. They run under
/// JIT (the xunit tests) and under NativeAOT (Pg.Syntax.Smoke.Aot).
/// </summary>
public static class SmokeChecks
{
    private static readonly (string Name, Func<string?> Check)[] s_checks =
    [
        (nameof(GeneratedNodes), GeneratedNodes),
        (nameof(OptionalSlots), OptionalSlots),
        (nameof(KindsFromManifest), KindsFromManifest),
        (nameof(ClosedHierarchies), ClosedHierarchies),
        (nameof(MissingNodes), MissingNodes),
        (nameof(UnionPatterns), UnionPatterns),
        (nameof(UnionDoesNotBox), UnionDoesNotBox),
        (nameof(CollectionArguments), CollectionArguments),
        (nameof(ExtensionIndexers), ExtensionIndexers),
        (nameof(LabeledBreakAndContinue), LabeledBreakAndContinue),
        (nameof(KernelNavigation), KernelNavigation),
        (nameof(KernelTokens), KernelTokens),
        (nameof(CovariantOverridesAndTypedNew), CovariantOverridesAndTypedNew),
    ];

    public static IReadOnlyList<string> Names { get; } = [.. s_checks.Select(static check => check.Name)];

    public static IReadOnlyList<SmokeResult> RunAll() => [.. Names.Select(Run)];

    /// <summary>Runs one check. Never throws: an exception is a failed check.</summary>
    public static SmokeResult Run(string name)
    {
        foreach ((string checkName, Func<string?> check) in s_checks)
        {
            if (checkName == name)
            {
                try
                {
                    string? failure = check();
                    return new SmokeResult(name, failure is null, failure ?? "ok");
                }
                catch (Exception exception)
                {
                    return new SmokeResult(name, false, $"{exception.GetType().Name}: {exception.Message}");
                }
            }
        }

        return new SmokeResult(name, false, "unknown check");
    }

    // Each check returns null when it passes, else what went wrong.

    /// <summary>Generator: partial properties, constructors, parent wiring.</summary>
    private static string? GeneratedNodes()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + 2 * (3 + 4);", out int errors);
        if (errors != 0)
        {
            return $"{errors} errors";
        }

        if (root.Expression is not BinaryExpressionSyntax
            {
                Left: NumberExpressionSyntax { Value: 1 },
                Operator.Kind: SmokeSyntaxKind.PlusToken,
                Right: BinaryExpressionSyntax { Operator.Kind: SmokeSyntaxKind.StarToken, Right: ParenthesizedExpressionSyntax } product,
            } sum)
        {
            return "unexpected tree shape";
        }

        if (sum.Parent != root || product.Parent != sum || sum.Left.Parent != sum || root.Parent is not null)
        {
            return "parents are not wired";
        }

        long value = SmokeParser.Evaluate(sum);
        return value == 15 ? null : $"evaluated to {value}";
    }

    /// <summary>Generator: optional slots (<c>T?</c> via NullableAnnotation, <c>SmokeToken?</c> via Nullable).</summary>
    private static string? OptionalSlots()
    {
        SmokeRootSyntax empty = SmokeParser.Parse("", out int errors);
        if (errors != 0 || empty.Expression is not null || empty.SemicolonToken is not null)
        {
            return "the empty input should have no expression and no semicolon";
        }

        if (empty[0] is not null || empty[1] is not null || empty[2] is not SmokeToken || empty[3] is not null)
        {
            return "absent slots should have no value";
        }

        // The kernel skips absent slots.
        if (empty.ChildNodesAndTokens().Count() != 1)
        {
            return "the kernel should see one child";
        }

        SmokeRootSyntax full = SmokeParser.Parse("7;", out _);
        return full is { Expression: NumberExpressionSyntax, SemicolonToken.Kind: SmokeSyntaxKind.SemicolonToken }
            && full[0] is SmokeNode && full[1] is SmokeToken && full.ChildNodesAndTokens().Count() == 3
            ? null
            : "present optional slots are wrong";
    }

    /// <summary>Generator: the kind enum has the manifest's explicit numbers, and the facts know the names.</summary>
    private static string? KindsFromManifest()
    {
        // Through a function: compared directly, the enum constants would be folded at compile time.
        if (Number(SmokeSyntaxKind.None) != 0 || Number(SmokeSyntaxKind.BadToken) != 10
            || Number(SmokeSyntaxKind.SmokeRoot) != 3000 || Number(SmokeSyntaxKind.MissingSmokeExpression) != 3004)
        {
            return "kind numbers differ from SmokeSyntaxKinds.manifest";
        }

        static int Number(SmokeSyntaxKind kind) => (ushort)kind;

        LanguageSyntaxFacts facts = SmokeSyntaxLanguageFacts.Instance;
        string names = $"{facts.LanguageName}/{facts.GetKindName(2)}/{facts.GetKindName(3002)}/{facts.GetKindName(999)}/{SmokeSyntaxFacts.GetKindName(SmokeSyntaxKind.EndOfFileToken)}";
        if (names != "smoke/PlusToken/BinaryExpression//EndOfFileToken")
        {
            return names;
        }

        SmokeRootSyntax root = SmokeParser.Parse("1 * 2", out _);
        return root.Kind == SmokeSyntaxKind.SmokeRoot && root.Expression!.Kind == SmokeSyntaxKind.BinaryExpression
            ? null
            : "nodes have the wrong kinds";
    }

    /// <summary>closed: exhaustive switches without a default arm, hand-written and generated.</summary>
    private static string? ClosedHierarchies()
    {
        SmokeRootSyntax root = SmokeParser.Parse("(1 + 2) * 3", out _);
        var product = (BinaryExpressionSyntax)root.Expression!;
        string kinds = string.Join(
            ",",
            SmokeNodeFacts.GetKindName(root),
            SmokeNodeFacts.GetKindName(product),
            SmokeNodeFacts.GetKindName(product.Left),
            SmokeNodeFacts.GetKindName(product.Right));
        if (kinds != "SmokeRoot,BinaryExpression,ParenthesizedExpression,NumberExpression")
        {
            return $"kind names: {kinds}";
        }

        // The generator runs on Roslyn 4.12 API and detects `closed` by its token text.
        if (SmokeNodeFacts.ClosedCategoryNames is not ["SmokeExpressionSyntax"])
        {
            return $"closed categories: {string.Join(",", SmokeNodeFacts.ClosedCategoryNames)}";
        }

        // Through the categories: SmokeNode is closed too, so its direct subtypes are exhaustive.
        string category = (SmokeNode)product switch
        {
            SmokeRootSyntax => "root",
            SmokeExpressionSyntax => "expression",
        };
        return category == "expression" && SmokeParser.Evaluate(product) == 9 ? null : "wrong switch result";
    }

    /// <summary>Recovery: a missing operand becomes the generated Missing node of its category.</summary>
    private static string? MissingNodes()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 +", out int errors);
        if (errors != 1 || root.Expression is not BinaryExpressionSyntax { Right: MissingSmokeExpressionSyntax missing })
        {
            return $"expected one error and a missing right operand, got {errors} errors";
        }

        return missing.Placeholder is { IsMissing: true, Kind: SmokeSyntaxKind.NumberToken }
            && missing.Kind == SmokeSyntaxKind.MissingSmokeExpression
            && missing.Parent == root.Expression
            && root.SyntaxTree.ErrorCount == 1
            ? null
            : "the missing node is wrong";
    }

    /// <summary>Custom union: built-in conversions, patterns over case types and their subtypes, null.</summary>
    private static string? UnionPatterns()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + (2);", out _);
        int tokens = 0, expressions = 0, otherNodes = 0;
        foreach (SmokeNodeOrToken item in SmokeNodeFacts.DescendantsAndSelf(root))
        {
            // Exhaustive without a default arm: the two case types cover the union.
            _ = item switch
            {
                SmokeToken => tokens++,
                SmokeExpressionSyntax => expressions++,
                SmokeNode => otherNodes++,
            };
        }

        if ((tokens, expressions, otherNodes) != (7, 4, 1))
        {
            return $"tokens={tokens} expressions={expressions} otherNodes={otherNodes}";
        }

        SmokeNodeOrToken fromToken = root.EndOfFileToken;       // built-in union conversions:
        SmokeNodeOrToken fromNode = root.Expression!;            // also from a subtype of a case type
        if (fromToken is not SmokeToken { Kind: SmokeSyntaxKind.EndOfFileToken } || fromNode is not BinaryExpressionSyntax)
        {
            return "union conversions are wrong";
        }

        SmokeNodeOrToken none = default;
        if (none is not null || none.HasValue || fromToken is null)
        {
            return "`is null` should mean \"no value\"";
        }

        // The compiler tracks "no value" like null: a switch over a value that may have none needs a null arm
        // (CS8655 otherwise).
        if (none switch { null => 0, SmokeToken => 1, SmokeNode => 2 } != 0)
        {
            return "the null arm should match the default union";
        }

        try
        {
            // Without a null arm, a union without a value matches nothing: SwitchExpressionException.
            _ = Classify(none);
            return "switching over the default union should throw";
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        static int Classify(SmokeNodeOrToken value) => value switch { SmokeToken => 1, SmokeNode => 2 };
    }

    /// <summary>Custom union: patterns over a token use TryGetValue and never box, typed and through the kernel.</summary>
    private static string? UnionDoesNotBox()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + 2", out _);
        SmokeNodeOrToken token = root.EndOfFileToken;
        SmokeNodeOrToken node = root;
        LanguageNodeOrToken kernelToken = ((LanguageSyntaxTree)root.SyntaxTree).FindToken(0);
        _ = CountTokens(token, node, kernelToken, 10);            // warm up

        // Boxing would allocate in every run. The runtime itself may allocate on this thread once in a while (seen
        // once in many runs while the code was being recompiled), so the best of three runs counts.
        int count = 0;
        long allocated = long.MaxValue;
        for (int run = 0; run < 3 && allocated != 0; run++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            count = CountTokens(token, node, kernelToken, 10_000);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return count == 20_000 && allocated == 0 ? null : $"count={count}, allocated {allocated} bytes";

        static int CountTokens(SmokeNodeOrToken token, SmokeNodeOrToken node, LanguageNodeOrToken kernelToken, int iterations)
        {
            int count = 0;
            for (int i = 0; i < iterations; i++)
            {
                count += token switch { SmokeToken t => t.Kind == SmokeSyntaxKind.EndOfFileToken ? 1 : 0, SmokeNode => 0 };
                count += node is SmokeToken ? 1 : 0;
                count += kernelToken switch { LanguageSyntaxToken t => t.RawKind == (ushort)SmokeSyntaxKind.NumberToken ? 1 : 0, LanguageSyntaxNode => 0, null => 0 };
            }

            return count;
        }
    }

    /// <summary>Collection arguments: <c>with(...)</c> passes constructor arguments.</summary>
    private static string? CollectionArguments()
    {
        List<int> list = [with(capacity: 64), 1, 2, 3];
        HashSet<string> set = [with(StringComparer.OrdinalIgnoreCase), "select", "SELECT", "Select"];
        return list is { Capacity: 64, Count: 3 } && set.Count == 1
            ? null
            : $"capacity={list.Capacity} count={list.Count} set={set.Count}";
    }

    /// <summary>Extension indexers: the generated <c>node[int]</c> and the hand-written <c>node[Index]</c>.</summary>
    private static string? ExtensionIndexers()
    {
        SmokeRootSyntax root = SmokeParser.Parse("4;", out _);
        return root[0] is NumberExpressionSyntax { Value: 4 }
            && root[1] is SmokeToken { Kind: SmokeSyntaxKind.SemicolonToken }
            && root[^1] is SmokeToken { Kind: SmokeSyntaxKind.EndOfFileToken }
            && root[5] is null
            ? null
            : "indexers return the wrong slots";
    }

    /// <summary>Labeled break/continue, in the generated iterative walks and in the hand-written lexer.</summary>
    private static string? LabeledBreakAndContinue()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + 2 * (3 + 4);", out _);
        List<SmokeNodeOrToken> all = SmokeNodeFacts.DescendantsAndSelf(root);

        // `continue descend` restarts the walk at each child node, so tokens come out in source order.
        int last = -1, tokens = 0;
        foreach (SmokeNodeOrToken item in all)
        {
            if (item is SmokeToken token)
            {
                if (token.Position < last)
                {
                    return "tokens are not in source order";
                }

                last = token.Position;
                tokens++;
            }
        }

        // `break scan` leaves the walk from inside a switch inside a for loop.
        return tokens == 11
            && SmokeNodeFacts.CountTokens(root, int.MaxValue) == 11
            && SmokeNodeFacts.CountTokens(root, 3) == 3
            ? null
            : $"tokens={tokens}";
    }

    /// <summary>Kernel: a generic tool navigates the typed tree through Pg.Syntax.Abstractions alone.</summary>
    private static string? KernelNavigation()
    {
        const string Text = "1 + (2);";
        LanguageSyntaxTree tree = SmokeParser.Parse(Text, out _).SyntaxTree;
        LanguageSyntaxNode root = tree.Root;
        if (tree.Facts.LanguageName != "smoke" || root.KindName != "SmokeRoot" || root.RawKind != 3000 || root.Parent is not null)
        {
            return "the root is wrong";
        }

        // Exhaustive over the kernel union, without a default arm.
        int nodes = 0;
        string tokenText = "";
        foreach (LanguageNodeOrToken item in root.DescendantNodesAndTokens())
        {
            _ = item switch
            {
                LanguageSyntaxToken token => (tokenText += token.Text).Length,
                LanguageSyntaxNode => nodes++,
            };
        }

        if (nodes != 4 || tokenText != "1+(2);")
        {
            return $"nodes={nodes} tokens='{tokenText}'";
        }

        LanguageSyntaxNode sum = root.ChildNodesAndTokens().First().Value as LanguageSyntaxNode ?? root;
        return root.ToString() == Text && root.ToFullString() == Text && root.Span == new TextSpan(0, Text.Length)
            && sum.KindName == "BinaryExpression" && sum.ToString() == "1 + (2)" && sum.Parent == root
            ? null
            : "spans or texts are wrong";
    }

    /// <summary>Kernel: tokens are opaque (parent + handle) and ask the tree that owns them.</summary>
    private static string? KernelTokens()
    {
        SmokeRootSyntax typedRoot = SmokeParser.Parse("1 + (2", out int errors);
        LanguageSyntaxTree tree = typedRoot.SyntaxTree;
        LanguageSyntaxToken paren = tree.FindToken(4);
        if (paren.Text != "(" || paren.KindName != "OpenParenToken" || paren.Span != new TextSpan(4, 1) || paren.IsMissing
            || paren.Parent?.KindName != "ParenthesizedExpression")
        {
            return $"found '{paren.Text}' ({paren.KindName})";
        }

        string ancestors = string.Join(">", paren.Parent.Ancestors().Select(static node => node.KindName));
        if (ancestors != "BinaryExpression>SmokeRoot")
        {
            return ancestors;
        }

        // The missing ')' is a token without text.
        LanguageSyntaxToken close = paren.Parent.ChildNodesAndTokens().Last().Value is LanguageSyntaxToken last ? last : default;
        LanguageSyntaxToken none = default;
        return errors == 1 && close is { IsMissing: true, KindName: "CloseParenToken", Text: "" }
            && none is { Parent: null, RawKind: 0, Text: "", KindName: "" } && none != paren && paren == tree.FindToken(4)
            ? null
            : "the missing or the default token is wrong";
    }

    /// <summary>
    /// The cross-assembly smoke test (plan: M0 step 4): a closed class deriving from an open base in another
    /// assembly, with sealed covariant overrides and a typed <c>new</c>.
    /// </summary>
    private static string? CovariantOverridesAndTypedNew()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + 2;", out _);
        LanguageSyntaxNode kernelNode = root.Expression!;
        LanguageSyntaxTree kernelTree = root.SyntaxTree;

        // Typed access needs no cast: the overrides are covariant.
        SmokeTree tree = root.SyntaxTree;
        SmokeNode? parent = root.Expression!.Parent;
        SmokeRootSyntax typedRoot = tree.Root;
        if (!ReferenceEquals(kernelNode.SyntaxTree, tree) || !ReferenceEquals(kernelNode.Parent, parent) || !ReferenceEquals(kernelTree.Root, typedRoot))
        {
            return "the kernel and the typed members disagree";
        }

        // The typed `new FindToken` returns the language's own token; the kernel's returns the opaque one.
        SmokeToken typed = tree.FindToken(2);
        LanguageSyntaxToken opaque = kernelTree.FindToken(2);
        if (typed.Kind != SmokeSyntaxKind.PlusToken || opaque.RawKind != (ushort)typed.Kind || opaque.Text != typed.Text)
        {
            return "FindToken disagrees";
        }

        // Closed still holds below the open base: the switch needs no default arm.
        return kernelNode is SmokeNode node && node switch { SmokeRootSyntax => false, SmokeExpressionSyntax => true }
            ? null
            : "the closed switch is wrong";
    }
}
