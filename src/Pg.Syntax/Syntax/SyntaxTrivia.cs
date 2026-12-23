using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>A piece of the text between tokens: whitespace, a line break, a comment, or something PostgreSQL does not see.</summary>
public readonly struct SyntaxTrivia : IEquatable<SyntaxTrivia>
{
    private readonly int _start;
    private readonly int _length;

    internal SyntaxTrivia(SyntaxToken token, SyntaxKind kind, int start, int length)
    {
        Token = token;
        Kind = kind;
        _start = start;
        _length = length;
    }

    /// <summary>The token that has the trivia before or behind it.</summary>
    public SyntaxToken Token { get; }

    /// <summary>The kind of trivia.</summary>
    public SyntaxKind Kind { get; }

    /// <summary>Where the trivia is.</summary>
    public TextSpan Span => new(_start, _length);

    /// <summary>Whether two values are the same piece of the same tree.</summary>
    public static bool operator ==(SyntaxTrivia left, SyntaxTrivia right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(SyntaxTrivia left, SyntaxTrivia right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(SyntaxTrivia other) => Token == other.Token && Kind == other.Kind && _start == other._start && _length == other._length;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SyntaxTrivia other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Token, _start);

    /// <summary>The text of the trivia.</summary>
    public override string ToString() => Token.SyntaxTree?.Text.AsSpan(Span).ToString() ?? "";
}
