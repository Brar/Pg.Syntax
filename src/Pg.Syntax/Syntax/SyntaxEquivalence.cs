using Pg.Syntax.Lexing;

namespace Pg.Syntax.Syntax;

/// <summary>What has to be the same for two nodes or tokens to be equivalent (syntax-tree.md §1.11, no. 5).</summary>
public enum EquivalenceMode : byte
{
    /// <summary>Everything: the nodes, and the text with its blanks and comments.</summary>
    Exact,

    /// <summary>
    /// What PostgreSQL's parser makes of it. Blanks and comments do not count, nor do the case of keywords and the way a name
    /// or a literal is written: <c>foo</c> is <c>"foo"</c>, <c>1_000</c> is <c>0x3E8</c>, <c>'a'</c> is <c>$$a$$</c>, and
    /// <c>!=</c> is <c>&lt;&gt;</c>. Numbers with a point or an exponent and operators have to have the same text.
    /// </summary>
    /// <remarks>
    /// If two texts are equivalent, PostgreSQL's raw parser makes the same of them apart from the positions, or it rejects both.
    /// The reverse does not hold: another way to say the same is something else. <c>(a)</c> is not <c>a</c>, <c>a AS b</c> not
    /// <c>a b</c>, <c>CAST(x AS int)</c> not <c>x::int</c>, <c>int</c> not <c>integer</c>, and <c>SELECT 1;</c> not
    /// <c>SELECT 1</c>. To leave the semicolon out, compare <see cref="RawStatementSyntax.Statement"/>, and see that
    /// <see cref="RawStatementSyntax.HasErrors"/> is false for both: what was skipped before the semicolon is no part of the
    /// statement. In a statement without nodes of its own (<see cref="UnmodeledStatementSyntax"/>) a keyword that is used as a
    /// name is still a keyword, and there <c>name</c> is not <c>"name"</c>.
    /// </remarks>
    Semantic,
}

/// <summary>
/// Compares two nodes or tokens, of one tree or of two. Neither the options of the trees nor their diagnostics count. The raw
/// tokens of both are compared in step, which covers what recovery skipped, and then the nodes. Nothing calls itself.
/// </summary>
internal static class SyntaxEquivalence
{
    private const TokenFlags Errors = TokenFlags.HasLexError | TokenFlags.HasFilterError;

    public static bool AreEquivalent(SyntaxNode a, SyntaxNode b, EquivalenceMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((byte)mode, (byte)EquivalenceMode.Semantic, nameof(mode));
        return ReferenceEquals(a, b) || (HaveSameTokens(a.SyntaxTree, a.FirstHandle, a.LastHandle, b.SyntaxTree, b.FirstHandle, b.LastHandle, mode) && HaveSameNodes(a, b, mode));
    }

    public static bool AreEquivalent(SyntaxToken a, SyntaxToken b, EquivalenceMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((byte)mode, (byte)EquivalenceMode.Semantic, nameof(mode));
        if (a.Parent is null || b.Parent is null)
        {
            return a.Parent == b.Parent;
        }

        return a == b || (a.IsMissing == b.IsMissing && a.Kind == b.Kind
            && HaveSameTokens(a.SyntaxTree!, a.Handle, a.Handle, b.SyntaxTree!, b.Handle, b.Handle, mode)
            && (a.LexicalKind == b.LexicalKind || mode == EquivalenceMode.Exact || IsMeantAsName(a.Parent, a.NameCategory, a.LexicalKind) == IsMeantAsName(b.Parent, b.NameCategory, b.LexicalKind)));
    }

    private static bool HaveSameTokens(SyntaxTree a, int firstOfA, int lastOfA, SyntaxTree b, int firstOfB, int lastOfB, EquivalenceMode mode)
    {
        (int i, int endOfA) = a.GetRawRange(firstOfA, lastOfA);
        (int j, int endOfB) = b.GetRawRange(firstOfB, lastOfB);
        ReadOnlySpan<TokenData> tokensOfA = a.RawTokens;
        ReadOnlySpan<TokenData> tokensOfB = b.RawTokens;
        if (mode == EquivalenceMode.Exact)
        {
            int startOfA = a.GetFullSpan(firstOfA).Start;
            int startOfB = b.GetFullSpan(firstOfB).Start;
            int length = Math.Max(0, a.GetFullSpan(lastOfA).End - startOfA);
            if (endOfA - i != endOfB - j || length != Math.Max(0, b.GetFullSpan(lastOfB).End - startOfB)
                || !a.Lexed.Text.AsSpan(startOfA, length).SequenceEqual(b.Lexed.Text.AsSpan(startOfB, length)))
            {
                return false;
            }

            for (; i < endOfA; i++, j++)
            {
                const TokenFlags Role = TokenFlags.Skipped | TokenFlags.UescapeClause | Errors;
                ref readonly TokenData x = ref tokensOfA[i];
                ref readonly TokenData y = ref tokensOfB[j];
                if (x.Kind != y.Kind || x.Start - startOfA != y.Start - startOfB || x.Length != y.Length || (x.Flags & Role) != (y.Flags & Role))
                {
                    return false;
                }
            }

            return true;
        }

        // The clause of a U& token is a part of its value. Only the range of the clause itself, or of a token of it, begins with one.
        bool isClause = i < endOfA && (tokensOfA[i].Flags & TokenFlags.UescapeClause) != 0;
        if (isClause != (j < endOfB && (tokensOfB[j].Flags & TokenFlags.UescapeClause) != 0))
        {
            return false;
        }

        while (true)
        {
            for (; !isClause && i < endOfA && (tokensOfA[i].Flags & TokenFlags.UescapeClause) != 0; i++)
            {
            }

            for (; !isClause && j < endOfB && (tokensOfB[j].Flags & TokenFlags.UescapeClause) != 0; j++)
            {
            }

            if (i == endOfA || j == endOfB)
            {
                return i == endOfA && j == endOfB;
            }

            if (!MeanTheSame(a, i++, b, j++))
            {
                return false;
            }
        }
    }

    private static bool MeanTheSame(SyntaxTree a, int i, SyntaxTree b, int j)
    {
        ref readonly TokenData x = ref a.RawTokens[i];
        ref readonly TokenData y = ref b.RawTokens[j];
        if ((x.Flags & TokenFlags.Skipped) != (y.Flags & TokenFlags.Skipped) || ((x.Flags & Errors) != 0) != ((y.Flags & Errors) != 0))
        {
            return false;
        }

        ReadOnlySpan<char> textOfA = a.Lexed.TextOf(i);
        ReadOnlySpan<char> textOfB = b.Lexed.TextOf(j);
        if ((x.Flags & Errors) != 0)
        {
            // What is wrong is compared as it is written, and for a U& token with its clause.
            return x.Kind == y.Kind && textOfA.SequenceEqual(textOfB) && ClauseOf(a, i).SequenceEqual(ClauseOf(b, j));
        }

        SyntaxKind kind = KindOf(a, i);
        if (kind != KindOf(b, j))
        {
            return false;
        }

        return kind switch
        {
            SyntaxKind.IntegerLiteralToken or SyntaxKind.ParameterToken => x.Aux == y.Aux,
            SyntaxKind.NumericLiteralToken or SyntaxKind.OperatorToken or SyntaxKind.OtherCharacterToken => textOfA.SequenceEqual(textOfB),
            SyntaxKind.IdentifierToken or SyntaxKind.StringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken =>
                (x.Kind == y.Kind && x.Aux == y.Aux && textOfA.SequenceEqual(textOfB)) || ValueOf(a, i) == ValueOf(b, j),
            SyntaxKind.EndOfFileToken => a.Lexed.HasOpenComment == b.Lexed.HasOpenComment,
            _ => true,
        };
    }

    /// <summary>The kind to the grammar. A skipped token has none, so there it is the lexer's.</summary>
    private static SyntaxKind KindOf(SyntaxTree tree, int raw)
    {
        ref readonly TokenData token = ref tree.RawTokens[raw];
        return (token.Flags & TokenFlags.Skipped) == 0 ? tree.GetKind(TokenHandle.FromRaw(raw)) : token.Kind switch
        {
            SyntaxKind.UnicodeIdentifierToken => SyntaxKind.IdentifierToken,
            SyntaxKind.UnicodeStringLiteralToken => SyntaxKind.StringLiteralToken,
            _ => token.Kind,
        };
    }

    /// <summary>The value, without keeping it in the tree: that would hold on to a copy of every long string.</summary>
    private static string ValueOf(SyntaxTree tree, int raw) => SyntaxFacts.GetKeywordText(tree.RawTokens[raw].Kind) ?? tree.Lexed.FilteredValueOf(raw) ?? "";

    private static ReadOnlySpan<char> ClauseOf(SyntaxTree tree, int raw)
    {
        ReadOnlySpan<TokenData> tokens = tree.RawTokens;
        int last = raw;
        while (last + 1 < tokens.Length && (tokens[last + 1].Flags & TokenFlags.UescapeClause) != 0)
        {
            last++;
        }

        return tree.Lexed.Text.AsSpan(tokens[raw].End, tokens[last].End - tokens[raw].End);
    }

    /// <summary>
    /// Walks both trees in step: the kinds of the nodes, how many children each slot has, and which tokens are missing. The
    /// tokens that are there have been compared before, in the same order.
    /// </summary>
    private static bool HaveSameNodes(SyntaxNode a, SyntaxNode b, EquivalenceMode mode)
    {
        if (!HaveSameHead(a, b))
        {
            return false;
        }

        var x = new TreeCursor(a);
        var y = new TreeCursor(b);
        while (true)
        {
            bool hasChild = x.MoveNext(out SyntaxNode? childOfA, out int handleOfA);
            if (hasChild != y.MoveNext(out SyntaxNode? childOfB, out int handleOfB))
            {
                return false;
            }

            if (!hasChild)
            {
                if (!x.Leave())
                {
                    return true;
                }

                y.Leave();
                continue;
            }

            if (x.SlotIndex != y.SlotIndex || childOfA is null != childOfB is null)
            {
                return false;
            }

            if (childOfA is not null)
            {
                if (!HaveSameHead(childOfA, childOfB!))
                {
                    return false;
                }

                x.Enter(childOfA);
                y.Enter(childOfB!);
                continue;
            }

            SyntaxKind kindOfA = a.SyntaxTree.GetLexicalKind(handleOfA);
            SyntaxKind kindOfB = b.SyntaxTree.GetLexicalKind(handleOfB);
            if (handleOfA < 0 != handleOfB < 0 || (handleOfA < 0 && kindOfA != kindOfB))
            {
                return false;
            }

            if (kindOfA != kindOfB && mode == EquivalenceMode.Semantic
                && IsMeantAsName(x.Node, NameSlots.GetCategory(x.Node, x.SlotIndex), kindOfA) != IsMeantAsName(y.Node, NameSlots.GetCategory(y.Node, y.SlotIndex), kindOfB))
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The kind of a node; and for an assignment of PL/pgSQL also how many names belong to the variable, which only the mode of
    /// the tree says.
    /// </summary>
    private static bool HaveSameHead(SyntaxNode a, SyntaxNode b) =>
        a.Kind == b.Kind && (a.Kind is not (SyntaxKind.PlpgsqlAssignment or SyntaxKind.PlpgsqlAssignmentRoot) || a.SyntaxTree.Mode == b.SyntaxTree.Mode);

    /// <summary>
    /// For two names with the same value, one of them a keyword and the other in quotes: whether the keyword is a name to
    /// PostgreSQL as well. It is not where recovery has read a reserved word as a name, and <c>json_object(a, b)</c> calls
    /// another function than <c>"json_object"(a, b)</c>. OVERLAY and SUBSTRING have a rule of their own that makes the same
    /// call as for a name.
    /// </summary>
    private static bool IsMeantAsName(SyntaxNode parent, NameCategory place, SyntaxKind kind) =>
        !SyntaxFacts.IsKeyword(kind) || place == NameCategory.None || NameSlots.Accepts(place, kind)
            || (parent is FunctionNameSyntax && kind is SyntaxKind.OverlayKeyword or SyntaxKind.SubstringKeyword);
}
