namespace Pg.Syntax.Smoke;

/// <summary>The outcome of one smoke check.</summary>
public readonly record struct SmokeResult(string Name, bool Passed, string Detail);

/// <summary>
/// The language smoke checks (plan: M0 step 3). Each covers a C# 15 feature the design relies on, in hand-written
/// and in generated code. They run under JIT (the xunit tests) and under NativeAOT (Pg.Syntax.Smoke.Aot).
/// </summary>
public static class SmokeChecks
{
    private static readonly (string Name, Func<string?> Check)[] s_checks =
    [
        (nameof(GeneratedNodes), GeneratedNodes),
        (nameof(OptionalSlots), OptionalSlots),
        (nameof(ClosedHierarchies), ClosedHierarchies),
        (nameof(MissingNodes), MissingNodes),
        (nameof(UnionPatterns), UnionPatterns),
        (nameof(UnionDoesNotBox), UnionDoesNotBox),
        (nameof(CollectionArguments), CollectionArguments),
        (nameof(ExtensionIndexers), ExtensionIndexers),
        (nameof(LabeledBreakAndContinue), LabeledBreakAndContinue),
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

    /// <summary>Generator: partial properties, constructors, parent wiring, slots.</summary>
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
                Operator.Kind: SmokeTokenKind.Plus,
                Right: BinaryExpressionSyntax { Operator.Kind: SmokeTokenKind.Star, Right: ParenthesizedExpressionSyntax } product,
            } sum)
        {
            return "unexpected tree shape";
        }

        if (sum.Parent != root || product.Parent != sum || sum.Left.Parent != sum || root.Parent is not null)
        {
            return "parents are not wired";
        }

        if (root.SlotCount != 3 || sum.SlotCount != 3 || sum.Left.SlotCount != 1)
        {
            return "wrong slot counts";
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

        if (empty.GetSlot(0).HasValue || empty.GetSlot(1).HasValue || !empty.GetSlot(2).IsToken || empty.GetSlot(3).HasValue)
        {
            return "absent slots should have no value";
        }

        SmokeRootSyntax full = SmokeParser.Parse("7;", out _);
        return full is { Expression: NumberExpressionSyntax, SemicolonToken.Kind: SmokeTokenKind.Semicolon }
            && full.GetSlot(0).IsNode && full.GetSlot(1).IsToken
            ? null
            : "present optional slots are wrong";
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

        return missing.Placeholder is { IsMissing: true, Kind: SmokeTokenKind.Number }
            && SmokeNodeFacts.GetKindName(missing) == "MissingSmokeExpression"
            && missing.Parent == root.Expression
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
        if (fromToken is not SmokeToken { Kind: SmokeTokenKind.EndOfFile } || fromNode is not BinaryExpressionSyntax)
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

    /// <summary>Custom union: patterns over a token use TryGetValue and never box.</summary>
    private static string? UnionDoesNotBox()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1 + 2", out _);
        SmokeNodeOrToken token = root.EndOfFileToken;
        SmokeNodeOrToken node = root;
        _ = CountTokens(token, node, 10);                        // warm up
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = CountTokens(token, node, 10_000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return count == 10_000 && allocated == 0 ? null : $"count={count}, allocated {allocated} bytes";

        static int CountTokens(SmokeNodeOrToken token, SmokeNodeOrToken node, int iterations)
        {
            int count = 0;
            for (int i = 0; i < iterations; i++)
            {
                count += token switch { SmokeToken t => t.Kind == SmokeTokenKind.EndOfFile ? 1 : 0, SmokeNode => 0 };
                count += node is SmokeToken ? 1 : 0;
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
            && root[1] is SmokeToken { Kind: SmokeTokenKind.Semicolon }
            && root[^1] is SmokeToken { Kind: SmokeTokenKind.EndOfFile }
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
}
