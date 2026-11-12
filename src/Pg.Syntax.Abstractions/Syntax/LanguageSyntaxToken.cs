using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>A token of any language. It is opaque: its members ask the tree that owns it.</summary>
/// <remarks>
/// <c>default</c> is "no token". M0 skeleton (pl-plugins.md §5): value text and trivia arrive with M1 and M2.
/// </remarks>
public readonly struct LanguageSyntaxToken : IEquatable<LanguageSyntaxToken>
{
    private readonly LanguageSyntaxNode? _parent;
    private readonly int _handle;

    internal LanguageSyntaxToken(LanguageSyntaxNode parent, int handle)
    {
        _parent = parent;
        _handle = handle;
    }

    /// <summary>The node the token belongs to; null for the default token.</summary>
    public LanguageSyntaxNode? Parent => _parent;

#pragma warning disable PGPL001 // The kernel itself asks the tree through the implementer-tier members.

    /// <summary>The token's kind as a number of its language; 0 for the default token.</summary>
    public ushort RawKind => _parent is null ? (ushort)0 : _parent.SyntaxTree.GetTokenRawKind(_handle);

    /// <summary>The name of the token's kind.</summary>
    public string KindName => _parent is null ? "" : _parent.SyntaxTree.Facts.GetKindName(RawKind);

    /// <summary>Whether error recovery inserted the token; it then has no text.</summary>
    public bool IsMissing => _parent is not null && _parent.SyntaxTree.IsTokenMissing(_handle);

    /// <summary>The token's span, without trivia.</summary>
    public TextSpan Span => _parent is null ? default : _parent.SyntaxTree.GetTokenSpan(_handle);

    /// <summary>The token's span, including its trivia.</summary>
    public TextSpan FullSpan => _parent is null ? default : _parent.SyntaxTree.GetTokenFullSpan(_handle);

#pragma warning restore PGPL001

    /// <summary>The token's text as written.</summary>
    public string Text => _parent is null ? "" : _parent.SyntaxTree.Text.AsSpan(Span).ToString();

    /// <summary>Whether two tokens are the same token of the same tree.</summary>
    public static bool operator ==(LanguageSyntaxToken left, LanguageSyntaxToken right) => left.Equals(right);

    /// <summary>Whether two tokens differ.</summary>
    public static bool operator !=(LanguageSyntaxToken left, LanguageSyntaxToken right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(LanguageSyntaxToken other) => ReferenceEquals(_parent, other._parent) && _handle == other._handle;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is LanguageSyntaxToken other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_parent, _handle);

    /// <inheritdoc/>
    public override string ToString() => Text;
}
