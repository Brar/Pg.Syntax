using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>A node or a token of the SQL syntax tree: a union whose patterns do not box.</summary>
/// <remarks><c>default</c> has no value; <c>is null</c> tests for that. A switch over it needs an arm for <c>null</c>.</remarks>
[Union]
public readonly struct SyntaxNodeOrToken : IUnion, IEquatable<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _node;
    private readonly SyntaxToken _token;

    // The two public one-parameter constructors are the union's case types. There must be no others.

    /// <summary>Wraps a node.</summary>
    public SyntaxNodeOrToken(SyntaxNode node)
    {
        _node = node;
        _token = default;
    }

    /// <summary>Wraps a token. The default token gives no value.</summary>
    public SyntaxNodeOrToken(SyntaxToken token)
    {
        _node = null;
        _token = token;
    }

    /// <summary>Whether this is a node or a token, as opposed to nothing.</summary>
    public bool HasValue => _node is not null || _token.Parent is not null;

    /// <summary>The node or the token as an object. It boxes tokens; patterns use <c>TryGetValue</c> instead.</summary>
    public object? Value => _node is not null ? _node : _token.Parent is not null ? _token : null;

    /// <summary>Whether this is a node.</summary>
    public bool IsNode => _node is not null;

    /// <summary>Whether this is a token.</summary>
    public bool IsToken => _node is null && _token.Parent is not null;

    /// <summary>The kind of the node or token; <see cref="SyntaxKind.None"/> for nothing.</summary>
    public SyntaxKind Kind => _node?.Kind ?? _token.Kind;

    /// <summary>The span without trivia.</summary>
    public TextSpan Span => _node?.Span ?? _token.Span;

    /// <summary>The span with trivia.</summary>
    public TextSpan FullSpan => _node?.FullSpan ?? _token.FullSpan;

    /// <summary>The node above.</summary>
    public SyntaxNode? Parent => _node is not null ? _node.Parent : _token.Parent;

    /// <summary>Whether it is not in the text.</summary>
    public bool IsMissing => _node?.IsMissing ?? _token.IsMissing;

    /// <summary>Whether two values wrap the same node or token.</summary>
    public static bool operator ==(SyntaxNodeOrToken left, SyntaxNodeOrToken right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(SyntaxNodeOrToken left, SyntaxNodeOrToken right) => !left.Equals(right);

    /// <summary>The node, or null.</summary>
    public SyntaxNode? AsNode() => _node;

    /// <summary>The token, or the default token.</summary>
    public SyntaxToken AsToken() => _token;

    /// <summary>Gets the node, if this is one.</summary>
    public bool TryGetValue([MaybeNullWhen(false)] out SyntaxNode node)
    {
        node = _node;
        return node is not null;
    }

    /// <summary>Gets the token, if this is one.</summary>
    public bool TryGetValue(out SyntaxToken token)
    {
        token = _token;
        return IsToken;
    }

    /// <inheritdoc/>
    public bool Equals(SyntaxNodeOrToken other) => ReferenceEquals(_node, other._node) && _token == other._token;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SyntaxNodeOrToken other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_node, _token);

    /// <inheritdoc/>
    public override string ToString() => _node?.ToString() ?? _token.ToString();
}
