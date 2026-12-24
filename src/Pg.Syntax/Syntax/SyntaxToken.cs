using System.Collections.Immutable;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>
/// A token of the SQL syntax tree: a word, a literal, an operator or a punctuation mark. It is a small value that
/// refers to its tree; <c>default</c> is "no token".
/// </summary>
public readonly struct SyntaxToken : IEquatable<SyntaxToken>
{
    private readonly SyntaxNode? _parent;
    private readonly int _handle;

    internal SyntaxToken(SyntaxNode parent, int handle)
    {
        _parent = parent;
        _handle = handle;
    }

    /// <summary>The node that has the token; null for the default token.</summary>
    public SyntaxNode? Parent => _parent;

    /// <summary>The tree the token belongs to; null for the default token.</summary>
    public SyntaxTree? SyntaxTree => _parent?.SyntaxTree;

    internal int Handle => _handle;

    /// <summary>
    /// What the token is to the grammar. A keyword that is used as a name is an
    /// <see cref="SyntaxKind.IdentifierToken"/>; <see cref="LexicalKind"/> says which keyword it is. In a statement without nodes
    /// of its own (<see cref="UnmodeledStatementSyntax"/>, <see cref="BadStatementSyntax"/>) nobody knows that, and it stays a
    /// keyword.
    /// </summary>
    public SyntaxKind Kind => _parent is null ? SyntaxKind.None : _parent.SyntaxTree.GetKind(_handle);

    /// <summary>What PostgreSQL's lexer calls the token: a keyword is a keyword also where it is used as a name.</summary>
    public SyntaxKind LexicalKind => _parent is null ? SyntaxKind.None : _parent.SyntaxTree.GetLexicalKind(_handle);

    /// <summary>Whether the token is not in the text: the grammar requires it there.</summary>
    public bool IsMissing => _handle < 0;

    /// <summary>Whether the token is a keyword to the grammar, not a name.</summary>
    public bool IsKeyword => SyntaxFacts.IsKeyword(Kind);

    /// <summary>For a word that is a keyword, also where it is used as a name: its category.</summary>
    public KeywordCategory KeywordCategory => SyntaxFacts.GetKeywordCategory(LexicalKind);

    /// <summary>Where the token starts.</summary>
    public int SpanStart => Span.Start;

    /// <summary>The token's span, without trivia.</summary>
    public TextSpan Span => _parent is null ? default : _parent.SyntaxTree.GetSpan(_handle);

    /// <summary>The token's span with its leading and trailing trivia.</summary>
    public TextSpan FullSpan => _parent is null ? default : _parent.SyntaxTree.GetFullSpan(_handle);

    /// <summary>The token's text as written. A U&amp; literal's UESCAPE clause is trivia behind it.</summary>
    public string Text => TextAsSpan.ToString();

    /// <summary>The token's text as written.</summary>
    public ReadOnlySpan<char> TextAsSpan => _parent is null ? default : _parent.SyntaxTree.Text.AsSpan(Span);

    /// <summary>
    /// The value PostgreSQL's lexer gives the token: a keyword or an unquoted identifier in lower case, a quoted
    /// identifier or a string without its quotes and escapes, a bit or hexadecimal string with its leading <c>b</c>
    /// or <c>x</c>. For any other token it is the text.
    /// </summary>
    public string ValueText => _parent is null ? "" : _parent.SyntaxTree.GetValueText(_handle);

    /// <summary>
    /// Whether <see cref="ValueText"/> is a certain text, without making a string of it where the token has the value as it is
    /// written, or only in other case. An unquoted name is compared as PostgreSQL folds it: <c>Total</c> has the value
    /// <c>total</c>.
    /// </summary>
    public bool ValueTextEquals(ReadOnlySpan<char> text) => _parent is null ? text.IsEmpty : _parent.SyntaxTree.ValueTextEquals(_handle, text);

    /// <summary>
    /// What a literal or a parameter stands for; null for any other token, whose <see cref="ValueText"/> says all. A string
    /// with an error has the value that could be read. A number or a parameter with one has none, and neither has a missing
    /// token.
    /// </summary>
    public TokenValue? Value => _parent is null ? null : _parent.SyntaxTree.GetValue(_handle);

    /// <summary>
    /// For a token in the place of a name: what gram.y takes there. <see cref="NameCategory.None"/> for any other token, and for
    /// all tokens of a statement without nodes of its own (<see cref="UnmodeledStatementSyntax"/>).
    /// </summary>
    public NameCategory NameCategory => NameSlots.GetCategory(this);

    /// <summary>
    /// Whether there is trivia before the token that belongs to it. A blank behind the token before on the same line belongs to
    /// that one: compare the spans to see whether two tokens touch.
    /// </summary>
    public bool HasLeadingTrivia => LeadingTrivia.Any();

    /// <summary>Whether there is trivia behind the token that belongs to it.</summary>
    public bool HasTrailingTrivia => TrailingTrivia.Any();

    /// <summary>The trivia before the token: what the token before it did not take.</summary>
    public SyntaxTriviaList LeadingTrivia => _parent is null ? default : _parent.SyntaxTree.GetTrivia(this, trailing: false);

    /// <summary>The trivia behind the token, up to the end of its line or the next token.</summary>
    public SyntaxTriviaList TrailingTrivia => _parent is null ? default : _parent.SyntaxTree.GetTrivia(this, trailing: true);

    /// <summary>Whether two tokens are the same token of the same tree.</summary>
    public static bool operator ==(SyntaxToken left, SyntaxToken right) => left.Equals(right);

    /// <summary>Whether two tokens differ.</summary>
    public static bool operator !=(SyntaxToken left, SyntaxToken right) => !left.Equals(right);

    /// <summary>The token as tools for any language see it.</summary>
    public static implicit operator LanguageSyntaxToken(SyntaxToken token) => token.ToLanguageSyntaxToken();

    /// <summary>The token as tools for any language see it.</summary>
    public LanguageSyntaxToken ToLanguageSyntaxToken() => _parent is null ? default : _parent.SyntaxTree.ToKernelToken(_parent, _handle);

    /// <summary>
    /// The next token of the tree; the default token behind the last one. From a token in trivia it is the one behind that
    /// trivia.
    /// </summary>
    /// <param name="includeMissing">
    /// Whether to stop at missing tokens. They come before what recovery skipped at the same place. Going on like this from the
    /// first token gives the same as <see cref="SyntaxTree.GetTokens"/>.
    /// </param>
    public SyntaxToken GetNextToken(bool includeMissing = false) => _parent is null ? default : _parent.SyntaxTree.GetNeighbour(_handle, forward: true, includeMissing);

    /// <summary>
    /// The token of the tree before this one; the default token before the first one. From a token in trivia it is the one
    /// before that trivia.
    /// </summary>
    /// <param name="includeMissing">Whether to stop at missing tokens.</param>
    public SyntaxToken GetPreviousToken(bool includeMissing = false) => _parent is null ? default : _parent.SyntaxTree.GetNeighbour(_handle, forward: false, includeMissing);

    /// <summary>Whether a diagnostic points at a place in the full span of the token.</summary>
    public bool ContainsDiagnostics => _parent is not null && _parent.SyntaxTree.HasDiagnostics(FullSpan, Kind == SyntaxKind.EndOfFileToken);

    /// <summary>The diagnostics that point at a place in the full span of the token.</summary>
    public ImmutableArray<Diagnostic> GetDiagnostics() => _parent is null ? [] : _parent.SyntaxTree.GetDiagnostics(FullSpan, Kind == SyntaxKind.EndOfFileToken);

    /// <summary>
    /// Whether another token is the same as far as the mode says. It is compared like a node that has only this token:
    /// <see cref="EquivalenceMode.Exact"/> with its trivia, <see cref="EquivalenceMode.Semantic"/> with the tokens that were
    /// skipped before it. The default token is equivalent to the default token alone.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is no mode.</exception>
    public bool IsEquivalentTo(SyntaxToken other, EquivalenceMode mode) => SyntaxEquivalence.AreEquivalent(this, other, mode);

    /// <inheritdoc/>
    public bool Equals(SyntaxToken other) => ReferenceEquals(_parent, other._parent) && _handle == other._handle;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SyntaxToken other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_parent, _handle);

    /// <inheritdoc/>
    public override string ToString() => Text;

    /// <summary>The token's text with its leading and trailing trivia.</summary>
    public string ToFullString() => _parent is null ? "" : _parent.SyntaxTree.Text.AsSpan(FullSpan).ToString();
}
