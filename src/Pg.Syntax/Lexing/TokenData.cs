using System.Runtime.InteropServices;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// What the lexer, the filter and the parser note on a token (lexer.md §2; syntax-tree.md §1.2). The bit positions
/// are fixed since M1.
/// </summary>
[Flags]
internal enum TokenFlags : ushort
{
    None = 0,

    /// <summary>Filter: the parser sees NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA or FORMAT_LA (lexer.md §7.1).</summary>
    Lookahead = 1 << 0,

    /// <summary>Lexer: the token was produced by an error rule; PostgreSQL stops here.</summary>
    HasLexError = 1 << 1,

    /// <summary>Lexer: an identifier of 64 bytes or more, cut to at most 63.</summary>
    Truncated = 1 << 2,

    /// <summary>Lexer: a string of several segments joined across a line break.</summary>
    Continued = 1 << 3,

    /// <summary>Filter: the UESCAPE keyword or the escape string of a U&amp; token's clause (lexer.md §7.6).</summary>
    UescapeClause = 1 << 4,

    /// <summary>Parser: skipped by error recovery.</summary>
    Skipped = 1 << 5,

    /// <summary>Parser: a keyword used as a name.</summary>
    AsName = 1 << 6,

    /// <summary>Lexer: the literal contains a doubled quote, so its value is not a slice of the text.</summary>
    DoubledQuote = 1 << 7,

    /// <summary>Lexer: an unquoted identifier with an upper-case ASCII letter.</summary>
    NeedsDowncase = 1 << 8,

    /// <summary>Lexer: a literal or comment that runs to the end of the text.</summary>
    Unterminated = 1 << 9,

    /// <summary>Lexer: an integer that does not fit in 32 bits, so the token is a numeric literal (FCONST).</summary>
    IntegerOverflow = 1 << 10,

    /// <summary>Lexer: an escape string with at least one backslash escape.</summary>
    HasEscapes = 1 << 11,

    /// <summary>Lexer: an escape string whose escapes produced a NUL or a byte above 0x7F (scan.l's saw_non_ascii).</summary>
    SawNonAsciiEscape = 1 << 12,

    /// <summary>Parser: while a faulty statement is parsed again, a reserved word that it reads as an identifier.</summary>
    ReadAsName = 1 << 13,

    /// <summary>
    /// Filter: a U&amp; token whose escapes or whose UESCAPE clause has an error. Not <see cref="HasLexError"/>, because
    /// PostgreSQL finds it later, with the tokens behind it.
    /// </summary>
    HasFilterError = 1 << 14,
}

/// <summary>
/// One token of PostgreSQL's core lexer (lexer.md §9.1; syntax-tree.md §1.2): 16 bytes, no object. The last token of
/// a text is the end-of-file token.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TokenData
{
    /// <summary>The UTF-16 offset of the token's text.</summary>
    public int Start;

    /// <summary>The UTF-16 length of the token's text; 0 for the end of the file.</summary>
    public int Length;

    /// <summary>The kind the core lexer gives the token. The parser's view of it is derived (lexer.md §7).</summary>
    public SyntaxKind Kind;

    public TokenFlags Flags;

    /// <summary>
    /// For an integer literal or a parameter its value; for a bracket the index of its partner, or -1; for a U&amp;
    /// token with a UESCAPE clause the escape character; otherwise 0.
    /// </summary>
    public int Aux;

    public readonly int End => Start + Length;
}
