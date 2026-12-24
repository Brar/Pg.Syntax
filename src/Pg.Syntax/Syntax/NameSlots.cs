namespace Pg.Syntax.Syntax;

/// <summary>
/// Which words fit into a place for a name without quotes (syntax-tree.md §1.11). Mostly the slot's declaration says it
/// (<c>[NameSlot]</c>); this is the one place that knows the slots where it depends on what stands next to the name.
/// </summary>
internal static class NameSlots
{
    /// <summary>The category of a declared slot of a node; <see cref="NameCategory.None"/> if it holds no name.</summary>
    /// <remarks>
    /// Two places need quotes for words that their category accepts, because the words begin something else there. In a
    /// window specification <c>partition</c>, <c>range</c>, <c>rows</c> and <c>groups</c> begin its clauses
    /// (<see cref="WindowSpecificationSyntax.ExistingWindow"/>), and at the beginning of an expression
    /// <c>operator(</c> begins an operator, not a call.
    /// </remarks>
    public static NameCategory GetCategory(SyntaxNode node, int slot)
    {
        NameCategory declared = node.GetDeclaredNameCategory(slot);
        return declared == NameCategory.None ? NameCategory.None : node switch
        {
            // func_name: type_function_name | ColId indirection
            FunctionNameSyntax { Indirection.Count: > 0 } => NameCategory.ColId,

            // AexprConst: func_name Sconst. Everywhere else a type is a GenericType: type_function_name attrs.
            GenericTypeNameSyntax { Indirection.Count: > 0, Parent: TypedLiteralExpressionSyntax } => NameCategory.ColId,

            // target_el: a_expr AS ColLabel | a_expr BareColLabel
            ExpressionTargetSyntax { AsKeyword: null } => NameCategory.BareColLabel,
            _ => declared,
        };
    }

    /// <summary>
    /// Whether a place for a name takes a keyword without quotes (syntax-tree.md §1.11). A word that depends on its neighbours
    /// can be read as something else all the same.
    /// </summary>
    public static bool Accepts(NameCategory place, SyntaxKind keyword) => (place, SyntaxFacts.GetKeywordCategory(keyword)) switch
    {
        (NameCategory.ColLabel, _) => true,
        (NameCategory.BareColLabel, _) => SyntaxFacts.IsBareLabelKeyword(keyword),
        (_, KeywordCategory.Unreserved) => true,
        (NameCategory.ColId, KeywordCategory.ColumnName) => true,
        (NameCategory.TypeFunctionName, KeywordCategory.TypeFunctionName) => true,
        (NameCategory.NonReservedWord or NameCategory.RoleSpec, KeywordCategory.ColumnName or KeywordCategory.TypeFunctionName) => true,
        _ => false,
    };

    /// <summary>
    /// The keywords that a place accepts as names, and that can be read as something else there because of what stands beside
    /// them. A test tries every keyword in many places, and in random queries of the corpus.
    /// </summary>
    public static bool DependsOnNeighbours(NameCategory place, SyntaxKind keyword) => keyword switch
    {
        // Before a parenthesis; behind a U& literal; in a window specification; and before FIRST, JSON, TIME and the like, where
        // the lookahead filter changes them.
        SyntaxKind.OperatorKeyword or SyntaxKind.UescapeKeyword
            or SyntaxKind.PartitionKeyword or SyntaxKind.RangeKeyword or SyntaxKind.RowsKeyword or SyntaxKind.GroupsKeyword or SyntaxKind.UnboundedKeyword
            or SyntaxKind.NullsKeyword or SyntaxKind.FormatKeyword or SyntaxKind.WithoutKeyword or SyntaxKind.BetweenKeyword => true,

        // The alias of the target of UPDATE, DELETE and MERGE before SET; a column of JSON_TABLE before a type called path.
        SyntaxKind.SetKeyword or SyntaxKind.NestedKeyword => place == NameCategory.ColId,

        // GROUP BY cube(a); a type behind a column called nested.
        SyntaxKind.CubeKeyword or SyntaxKind.RollupKeyword or SyntaxKind.PathKeyword => place == NameCategory.TypeFunctionName,

        // A field before an operator: t.not LIKE 'x'; t.with time.
        SyntaxKind.NotKeyword or SyntaxKind.WithKeyword => place == NameCategory.ColLabel,

        // Behind BETWEEN in a window frame, ROWS BETWEEN like(1) PRECEDING, and as a label behind an expression.
        SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword or SyntaxKind.IsKeyword => place is NameCategory.TypeFunctionName or NameCategory.BareColLabel,
        SyntaxKind.IsnullKeyword or SyntaxKind.NotnullKeyword => place == NameCategory.TypeFunctionName,

        // A label behind an expression that could go on: a + b at, a LIKE b escape, a IS JSON value.
        SyntaxKind.AndKeyword or SyntaxKind.AtKeyword or SyntaxKind.CollateKeyword or SyntaxKind.EscapeKeyword or SyntaxKind.InKeyword
            or SyntaxKind.ObjectKeyword or SyntaxKind.ScalarKeyword or SyntaxKind.ValueKeyword or SyntaxKind.KeysKeyword => place == NameCategory.BareColLabel,
        _ => false,
    };

    /// <summary>The category of the place where a token stands; <see cref="NameCategory.None"/> if the token is no name.</summary>
    public static NameCategory GetCategory(SyntaxToken token)
    {
        if (token.Kind != SyntaxKind.IdentifierToken || token.Parent is not { } parent)
        {
            return NameCategory.None;
        }

        for (int i = 0; i < parent.DeclaredSlotCount; i++)
        {
            Slot slot = parent.GetDeclaredSlot(i);
            if (slot.Count == 1 && slot.GetChild(0, out int handle) is null && handle == token.Handle)
            {
                return GetCategory(parent, i);
            }
        }

        return NameCategory.None;
    }
}
