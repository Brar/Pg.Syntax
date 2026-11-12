using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Smoke;

// A miniature of the designed syntax tree (docs/design/syntax-tree.md §1.6–§1.9, §2.1): a closed root, a closed
// category, nodes declared through partial properties, and a custom union for "node or token".

public enum SmokeTokenKind : ushort
{
    None,
    Number,
    Plus,
    Minus,
    Star,
    Slash,
    OpenParen,
    CloseParen,
    Semicolon,
    EndOfFile,
    Bad,
}

/// <summary>A token. <c>default</c> is "no token".</summary>
public readonly record struct SmokeToken(SmokeTokenKind Kind, string Text, int Position, bool IsMissing = false);

/// <summary>The root of the node hierarchy. It is closed: no type outside this assembly can derive from it.</summary>
public closed class SmokeNode
{
    private SmokeNode? _parent;

    private protected SmokeNode()
    {
    }

    public SmokeNode? Parent => _parent;

    public abstract int SlotCount { get; }

    /// <summary>The child in a slot; <c>default</c> (no value) when the slot is absent or out of range.</summary>
    public abstract SmokeNodeOrToken GetSlot(int index);

    /// <summary>Called by the generated constructors: makes this node the parent of a child.</summary>
    [return: NotNullIfNotNull(nameof(child))]
    private protected T Adopt<T>(T child)
        where T : SmokeNode?
    {
        child?._parent = this;
        return child;
    }
}

/// <summary>A node or a token: a C# 15 custom union with a non-boxing access path (syntax-tree.md §1.8).</summary>
[Union]
public readonly struct SmokeNodeOrToken : IUnion, IEquatable<SmokeNodeOrToken>
{
    private readonly SmokeNode? _node;
    private readonly SmokeToken _token;

    // The two public one-parameter constructors are the union's case types. There must be no others.
    public SmokeNodeOrToken(SmokeNode node)
    {
        _node = node;
        _token = default;
    }

    public SmokeNodeOrToken(SmokeToken token)
    {
        _node = null;
        _token = token;
    }

    public bool HasValue => _node is not null || _token.Kind != SmokeTokenKind.None;

    /// <summary>The union contract. It boxes tokens; patterns use <c>TryGetValue</c> instead.</summary>
    public object? Value => _node is not null ? _node : _token.Kind != SmokeTokenKind.None ? _token : null;

    public bool IsNode => _node is not null;

    public bool IsToken => _node is null && _token.Kind != SmokeTokenKind.None;

    public bool TryGetValue([MaybeNullWhen(false)] out SmokeNode node)
    {
        node = _node;
        return node is not null;
    }

    public bool TryGetValue(out SmokeToken token)
    {
        token = _token;
        return IsToken;
    }

    public bool Equals(SmokeNodeOrToken other) => ReferenceEquals(_node, other._node) && _token == other._token;

    public override bool Equals(object? obj) => obj is SmokeNodeOrToken other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_node, _token);

    public static bool operator ==(SmokeNodeOrToken left, SmokeNodeOrToken right) => left.Equals(right);

    public static bool operator !=(SmokeNodeOrToken left, SmokeNodeOrToken right) => !left.Equals(right);
}

/// <summary>The root: an optional expression, an optional semicolon and the end of input.</summary>
[SyntaxNode]
public sealed partial class SmokeRootSyntax : SmokeNode
{
    public partial SmokeExpressionSyntax? Expression { get; }

    public partial SmokeToken? SemicolonToken { get; }

    public partial SmokeToken EndOfFileToken { get; }
}

/// <summary>The expression category. The generator adds its constructor and <c>MissingSmokeExpressionSyntax</c>.</summary>
[SyntaxCategory]
public closed partial class SmokeExpressionSyntax : SmokeNode;

[SyntaxNode]
public sealed partial class NumberExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeToken NumberToken { get; }

    public long Value => long.Parse(NumberToken.Text, CultureInfo.InvariantCulture);
}

[SyntaxNode]
public sealed partial class BinaryExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeExpressionSyntax Left { get; }

    // "operator" is a C# keyword: the generated constructor parameter must be escaped.
    public partial SmokeToken Operator { get; }

    public partial SmokeExpressionSyntax Right { get; }
}

[SyntaxNode]
public sealed partial class ParenthesizedExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeToken OpenParenToken { get; }

    public partial SmokeExpressionSyntax Expression { get; }

    public partial SmokeToken CloseParenToken { get; }
}

/// <summary>A hand-written extension indexer next to the generated one: slots counted from the end.</summary>
public static class SmokeNodeExtensions
{
    extension(SmokeNode node)
    {
        public SmokeNodeOrToken this[Index slot] => node.GetSlot(slot.GetOffset(node.SlotCount));
    }
}
