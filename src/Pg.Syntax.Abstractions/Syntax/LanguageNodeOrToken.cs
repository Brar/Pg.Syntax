using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Pg.Syntax.Syntax;

/// <summary>A node or a token of any language: a union with a non-boxing access path.</summary>
/// <remarks><c>default</c> has no value; <c>is null</c> tests for that.</remarks>
[Union]
public readonly struct LanguageNodeOrToken : IUnion, IEquatable<LanguageNodeOrToken>
{
    private readonly LanguageSyntaxNode? _node;
    private readonly LanguageSyntaxToken _token;

    // The two public one-parameter constructors are the union's case types. There must be no others.

    /// <summary>Wraps a node.</summary>
    public LanguageNodeOrToken(LanguageSyntaxNode node)
    {
        _node = node;
        _token = default;
    }

    /// <summary>Wraps a token.</summary>
    public LanguageNodeOrToken(LanguageSyntaxToken token)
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

    /// <summary>Whether two values wrap the same node or token.</summary>
    public static bool operator ==(LanguageNodeOrToken left, LanguageNodeOrToken right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(LanguageNodeOrToken left, LanguageNodeOrToken right) => !left.Equals(right);

    /// <summary>Gets the node, if this is one.</summary>
    public bool TryGetValue([MaybeNullWhen(false)] out LanguageSyntaxNode node)
    {
        node = _node;
        return node is not null;
    }

    /// <summary>Gets the token, if this is one.</summary>
    public bool TryGetValue(out LanguageSyntaxToken token)
    {
        token = _token;
        return IsToken;
    }

    /// <inheritdoc/>
    public bool Equals(LanguageNodeOrToken other) => ReferenceEquals(_node, other._node) && _token == other._token;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is LanguageNodeOrToken other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_node, _token);
}
