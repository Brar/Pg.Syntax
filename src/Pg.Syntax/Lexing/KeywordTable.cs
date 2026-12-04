using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// A list of keywords with PostgreSQL's lookup (<c>ScanKeywordLookup</c> in kwlookup.c): only <c>A</c> to <c>Z</c>
/// are folded, a character outside ASCII never matches, and the lookup allocates nothing. The lexer runs over any
/// such table (plan: M1): the SQL keywords of kwlist.h, or the keyword list of a procedural language.
/// </summary>
/// <remarks>
/// Internal until the host services of the procedural-language plugins make it public (pl-plugins.md §9).
/// </remarks>
internal sealed class KeywordTable
{
    private readonly string[] _words;
    private readonly ushort[] _slots;       // open addressing; 0 = empty, else index + 1
    private readonly int _mask;
    private readonly int _minLength;
    private readonly int _maxLength;

    private KeywordTable(string[] words)
    {
        _words = words;
        int size = 16;
        while (size < words.Length * 2)
        {
            size <<= 1;
        }

        _slots = new ushort[size];
        _mask = size - 1;
        _minLength = int.MaxValue;
        for (int i = 0; i < words.Length; i++)
        {
            string word = words[i];
            _minLength = Math.Min(_minLength, word.Length);
            _maxLength = Math.Max(_maxLength, word.Length);
            int slot = (int)Hash(word) & _mask;
            while (_slots[slot] != 0)
            {
                slot = (slot + 1) & _mask;
            }

            _slots[slot] = (ushort)(i + 1);
        }
    }

    /// <summary>The number of keywords.</summary>
    public int Count => _words.Length;

    /// <summary>The keyword at an index, in lower case.</summary>
    public string this[int index] => _words[index];

    /// <summary>
    /// Creates a table. The words must be distinct, non-empty, shorter than NAMEDATALEN (64) and made of ASCII
    /// letters in lower case, digits and underscores, as gen_keywordlist.pl requires.
    /// </summary>
    public static KeywordTable Create(params ReadOnlySpan<string> lowerCaseWords)
    {
        if (lowerCaseWords.Length >= ushort.MaxValue)
        {
            throw new ArgumentException("Too many keywords.", nameof(lowerCaseWords));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string word in lowerCaseWords)
        {
            ArgumentNullException.ThrowIfNull(word, nameof(lowerCaseWords));
            if (word.Length is 0 or >= 64 || word.AsSpan().ContainsAnyExcept(s_keywordChars) || !seen.Add(word))
            {
                throw new ArgumentException($"'{word}' is no keyword: empty, too long, repeated, or not lower-case ASCII.", nameof(lowerCaseWords));
            }
        }

        return new KeywordTable(lowerCaseWords.ToArray());
    }

    private static readonly System.Buffers.SearchValues<char> s_keywordChars = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>The index of a word in the table, or -1. The word may be in any case.</summary>
    /// <summary>The start value of the hash: FNV-1a over the characters with <c>A</c> to <c>Z</c> folded.</summary>
    public const uint HashSeed = 2166136261;

    /// <summary>The hash's multiplier: <c>hash = (hash ^ character) * HashPrime</c>.</summary>
    public const uint HashPrime = 16777619;

    public int Lookup(ReadOnlySpan<char> word)
    {
        if ((uint)(word.Length - _minLength) > (uint)(_maxLength - _minLength))
        {
            return -1;
        }

        // A character outside ASCII cannot be part of a keyword.
        uint hash = HashSeed;
        foreach (char raw in word)
        {
            uint c = raw;
            if (c - 'A' <= 'Z' - 'A')
            {
                c |= 0x20;
            }
            else if (c >= 0x80)
            {
                return -1;
            }

            hash = (hash ^ c) * HashPrime;
        }

        return Lookup(word, hash);
    }

    /// <summary>
    /// The lookup for a caller that has the hash already: the lexer computes it while it finds the end of a word.
    /// </summary>
    /// <param name="foldedHash">The hash of the word as above; the word is ASCII.</param>
    public int Lookup(ReadOnlySpan<char> word, uint foldedHash)
    {
        if ((uint)(word.Length - _minLength) > (uint)(_maxLength - _minLength))
        {
            return -1;
        }

        uint hash = foldedHash;
        for (int slot = (int)hash & _mask; ; slot = (slot + 1) & _mask)
        {
            int entry = _slots[slot];
            if (entry == 0)
            {
                return -1;
            }

            string candidate = _words[entry - 1];
            if (candidate.Length == word.Length && EqualsFolded(word, candidate))
            {
                return entry - 1;
            }
        }
    }

    private static uint Hash(string lowerCaseWord)
    {
        uint hash = HashSeed;
        foreach (char c in lowerCaseWord)
        {
            hash = (hash ^ c) * HashPrime;
        }

        return hash;
    }

    private static bool EqualsFolded(ReadOnlySpan<char> word, string lowerCaseWord)
    {
        for (int i = 0; i < word.Length; i++)
        {
            uint c = word[i];
            if (c - 'A' <= 'Z' - 'A')
            {
                c |= 0x20;
            }

            if (c != lowerCaseWord[i])
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// How the lexer finds keywords. It is a struct type parameter of the lexer, so the SQL lexer pays for no
/// indirection (pl-plugins.md §6).
/// </summary>
internal interface IKeywordLookup
{
    /// <summary>The token kind of a keyword, or <see cref="SyntaxKind.None"/> if the word is none.</summary>
    SyntaxKind Lookup(ReadOnlySpan<char> word);

    /// <summary>The lookup of an ASCII word whose hash (<see cref="KeywordTable.HashSeed"/>) is known.</summary>
    SyntaxKind Lookup(ReadOnlySpan<char> word, uint foldedHash);
}

/// <summary>The 499 keywords of PostgreSQL's kwlist.h. Their kinds are consecutive, in the order of that file.</summary>
internal readonly struct SqlKeywords : IKeywordLookup
{
    /// <summary>The kind of the first keyword of kwlist.h.</summary>
    public const SyntaxKind First = SyntaxKind.AbortKeyword;

    /// <summary>The table of the SQL keywords; the index of a keyword is its kind minus <see cref="First"/>.</summary>
    public static readonly KeywordTable Table = CreateTable();

    public SyntaxKind Lookup(ReadOnlySpan<char> word)
    {
        int index = Table.Lookup(word);
        return index < 0 ? SyntaxKind.None : First + (ushort)index;
    }

    public SyntaxKind Lookup(ReadOnlySpan<char> word, uint foldedHash)
    {
        int index = Table.Lookup(word, foldedHash);
        return index < 0 ? SyntaxKind.None : First + (ushort)index;
    }

    private static KeywordTable CreateTable()
    {
        string[] words = new string[SyntaxFacts.KeywordCount];
        for (int i = 0; i < words.Length; i++)
        {
            words[i] = SyntaxFacts.GetKeywordText(First + (ushort)i)
                ?? throw new InvalidOperationException("The keyword kinds are not consecutive.");
        }

        return KeywordTable.Create(words);
    }
}

/// <summary>
/// The keywords of another language. A keyword's token kind is <see cref="FirstKind"/> plus its index in the
/// table; these kinds are outside the kinds of SQL and never appear in a SQL tree.
/// </summary>
internal readonly struct TableKeywords(KeywordTable table) : IKeywordLookup
{
    /// <summary>The first of the kinds that stand for "keyword n of the table".</summary>
    public const ushort FirstKind = 0xC000;

    public KeywordTable Table { get; } = table;

    public SyntaxKind Lookup(ReadOnlySpan<char> word)
    {
        int index = Table.Lookup(word);
        return index < 0 ? SyntaxKind.None : (SyntaxKind)(FirstKind + index);
    }

    public SyntaxKind Lookup(ReadOnlySpan<char> word, uint foldedHash)
    {
        int index = Table.Lookup(word, foldedHash);
        return index < 0 ? SyntaxKind.None : (SyntaxKind)(FirstKind + index);
    }
}
