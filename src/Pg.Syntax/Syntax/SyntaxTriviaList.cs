using System.Collections;
using Pg.Syntax.Lexing;
using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>
/// The trivia before or behind a token. Nothing is stored for it: enumerating the list reads the text between the
/// tokens again. So <c>foreach</c> is the best way to go through it; <see cref="Count"/> and the index read it too, or for a
/// longer list keep what they found.
/// </summary>
public readonly struct SyntaxTriviaList : IReadOnlyList<SyntaxTrivia>
{
    /// <summary>Up to this length the text is read for each question. That is a constant cost.</summary>
    private const int ShortLength = 64;

    private readonly SyntaxToken _token;
    private readonly int _start;
    private readonly int _end;
    private readonly int _firstInside;      // the first raw token at or behind the start: a skipped one or a clause's

    internal SyntaxTriviaList(SyntaxToken token, int start, int end, int firstInside)
    {
        _token = token;
        _start = start;
        _end = end;
        _firstInside = firstInside;
    }

    /// <summary>The text that the trivia covers.</summary>
    public TextSpan FullSpan => TextSpan.FromBounds(_start, _end);

    /// <inheritdoc/>
    public int Count
    {
        get
        {
            if (_end - _start > ShortLength)
            {
                return Items.Length;
            }

            int count = 0;
            for (Enumerator items = GetEnumerator(); items.MoveNext();)
            {
                count++;
            }

            return count;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">There is no such trivia.</exception>
    public SyntaxTrivia this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            if (_end - _start > ShortLength)
            {
                SyntaxTrivia[] all = Items;
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, all.Length);
                return all[index];
            }

            int rest = index;
            foreach (SyntaxTrivia item in this)
            {
                if (rest-- == 0)
                {
                    return item;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(index), index, "There is no such trivia.");
        }
    }

    private SyntaxTrivia[] Items => _token.SyntaxTree!.GetTriviaItems(this);

    /// <summary>Whether there is any trivia.</summary>
    public bool Any() => _end > _start;

    /// <summary>Whether there is trivia of the kind.</summary>
    public bool Any(SyntaxKind kind)
    {
        foreach (SyntaxTrivia trivia in this)
        {
            if (trivia.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Enumerates the trivia.</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <inheritdoc/>
    IEnumerator<SyntaxTrivia> IEnumerable<SyntaxTrivia>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The text of the trivia.</summary>
    public override string ToString() => _token.SyntaxTree?.Text.AsSpan(FullSpan).ToString() ?? "";

    /// <summary>Enumerates trivia by reading the text (syntax-tree.md §1.5).</summary>
    public struct Enumerator : IEnumerator<SyntaxTrivia>
    {
        private readonly SyntaxTriviaList _list;
        private int _position;
        private int _raw;
        private SyntaxTrivia _current;

        internal Enumerator(SyntaxTriviaList list)
        {
            _list = list;
            _position = list._start;
            _raw = list._firstInside;
        }

        /// <inheritdoc/>
        public readonly SyntaxTrivia Current => _current;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => _current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_position >= _list._end)
            {
                return false;
            }

            SyntaxTree tree = _list._token.SyntaxTree!;
            ReadOnlySpan<char> text = tree.Text.AsSpan();
            ReadOnlySpan<TokenData> tokens = tree.RawTokens;
            int start = _position;
            int end = _list._end;
            int inside = -1;
            SyntaxKind kind;
            if (start >= tree.VisibleEnd)
            {
                // What PostgreSQL never sees: from the first U+0000 on.
                kind = SyntaxKind.NulTailTrivia;
                _position = end;
            }
            else if (_raw < tokens.Length - 1 && tokens[_raw].Start == start)
            {
                // A token that is no token of the tree.
                inside = _raw;
                if ((tokens[_raw].Flags & TokenFlags.UescapeClause) != 0)
                {
                    kind = SyntaxKind.UescapeClauseTrivia;
                    while ((tokens[_raw].Flags & TokenFlags.UescapeClause) != 0)
                    {
                        _position = tokens[_raw++].End;
                    }
                }
                else
                {
                    kind = SyntaxKind.SkippedTokensTrivia;
                    _position = tokens[_raw++].End;
                }
            }
            else
            {
                kind = Scan(text[..end], start, out _position);
            }

            _current = new SyntaxTrivia(_list._token, kind, start, _position - start, inside);
            return true;
        }

        /// <inheritdoc/>
        public void Reset() => this = new Enumerator(_list);

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }

    /// <summary>
    /// Reads one piece of trivia as scan.l does: a run of blanks, one line break, a comment to the end of its line,
    /// or a comment in <c>/* */</c>, which can hold others and ends with the text if it is not closed.
    /// </summary>
    internal static SyntaxKind Scan(ReadOnlySpan<char> text, int start, out int end)
    {
        int i = start;
        switch (text[i])
        {
            case '\r':
                end = i + 1 < text.Length && text[i + 1] == '\n' ? i + 2 : i + 1;
                return SyntaxKind.EndOfLineTrivia;
            case '\n':
                end = i + 1;
                return SyntaxKind.EndOfLineTrivia;
            case '-':
                int newline = text[i..].IndexOfAny('\r', '\n');
                end = newline < 0 ? text.Length : i + newline;
                return SyntaxKind.SingleLineCommentTrivia;
            case '/':
                int depth = 0;
                do
                {
                    if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
                    {
                        depth++;
                        i += 2;
                    }
                    else if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '/')
                    {
                        depth--;
                        i += 2;
                    }
                    else
                    {
                        i++;
                    }
                }
                while (depth > 0 && i < text.Length);
                end = Math.Min(i, text.Length);
                return SyntaxKind.MultiLineCommentTrivia;
            default:
                do
                {
                    i++;
                }
                while (i < text.Length && text[i] is ' ' or '\t' or '\f' or '\v');
                end = i;
                return SyntaxKind.WhitespaceTrivia;
        }
    }
}
