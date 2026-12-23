using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>A list of tokens that follow each other in the text.</summary>
public readonly struct SyntaxTokenList : IReadOnlyList<SyntaxToken>
{
    private readonly SyntaxNode? _parent;
    private readonly TokenRange _tokens;

    internal SyntaxTokenList(SyntaxNode parent, TokenRange tokens)
    {
        _parent = parent;
        _tokens = tokens;
    }

    /// <inheritdoc/>
    public int Count => _parent is null ? 0 : _parent.SyntaxTree.CountTokens(_tokens.First, _tokens.Last);

    /// <inheritdoc/>
    public SyntaxToken this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return new SyntaxToken(_parent!, _parent!.SyntaxTree.GetTokenOf(_tokens.First, index));
        }
    }

    /// <summary>Enumerates the tokens.</summary>
    public IEnumerator<SyntaxToken> GetEnumerator()
    {
        int count = Count;
        for (int i = 0; i < count; i++)
        {
            yield return this[i];
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
