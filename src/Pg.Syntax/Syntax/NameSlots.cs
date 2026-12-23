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
