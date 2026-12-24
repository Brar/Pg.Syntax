using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>
/// A syntax tree of any language: the storage-free kernel that generic tools navigate. Each language derives its
/// own typed tree and keeps its token storage internal to its assembly.
/// </summary>
/// <remarks>
/// M2 draft (pl-plugins.md §5). Trivia and embedding are still missing.
/// The API is not frozen before the M2 review.
/// </remarks>
public abstract class LanguageSyntaxTree
{
    /// <summary>Initializes the tree with its language facts and its text.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    protected LanguageSyntaxTree(LanguageSyntaxFacts facts, SourceText text)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(text);
        Facts = facts;
        Text = text;
    }

    /// <summary>The facts of the tree's language.</summary>
    public LanguageSyntaxFacts Facts { get; }

    /// <summary>The text the tree was parsed from. All spans and positions are those of this text.</summary>
    public SourceText Text { get; }

    /// <summary>The part of the text that the tree covers: the full span of its root. Mostly that is the whole text.</summary>
    public virtual TextSpan Span => new(0, Text.Length);

    /// <summary>The root node. Languages override it with their own node type.</summary>
    public abstract LanguageSyntaxNode Root { get; }

    /// <summary>What the language's parser reports for the text, in its order.</summary>
    public abstract ImmutableArray<Diagnostic> Diagnostics { get; }

    /// <summary>
    /// The token whose full span contains <paramref name="position"/>; where no full span does, because the language keeps
    /// no trivia, the nearest token after it; the last token at the end of <see cref="Span"/>.
    /// </summary>
    /// <remarks>
    /// A token is a struct, so a language cannot override this with its own token type. It declares a typed
    /// <c>new FindToken</c> instead and implements <see cref="FindTokenCore"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside of <see cref="Span"/>.</exception>
    public LanguageSyntaxToken FindToken(int position)
    {
        TextSpan span = Span;
        ArgumentOutOfRangeException.ThrowIfLessThan(position, span.Start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, span.End);
        return FindTokenCore(position);
    }

    /// <summary>Implements <see cref="FindToken"/>. The position is inside of <see cref="Span"/> or at its end.</summary>
    protected abstract LanguageSyntaxToken FindTokenCore(int position);

    // Implementer tier. A token is (parent, handle). The handle is opaque to everyone but the tree that made it, and
    // every token member asks the tree through the members below.

    /// <summary>Makes a token of this tree from its parent node and the tree's own handle for it.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="parent"/> is null.</exception>
    [Experimental("PGPL001")]
    protected static LanguageSyntaxToken CreateToken(LanguageSyntaxNode parent, int handle)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return new LanguageSyntaxToken(parent, handle);
    }

    /// <summary>The raw kind of the token with this handle.</summary>
    [Experimental("PGPL001")]
    protected internal abstract ushort GetTokenRawKind(int handle);

    /// <summary>The span of the token with this handle, without trivia.</summary>
    [Experimental("PGPL001")]
    protected internal abstract TextSpan GetTokenSpan(int handle);

    /// <summary>The span of the token with this handle, including its trivia.</summary>
    [Experimental("PGPL001")]
    protected internal abstract TextSpan GetTokenFullSpan(int handle);

    /// <summary>Whether error recovery inserted the token with this handle; it then has no text.</summary>
    [Experimental("PGPL001")]
    protected internal abstract bool IsTokenMissing(int handle);
}
