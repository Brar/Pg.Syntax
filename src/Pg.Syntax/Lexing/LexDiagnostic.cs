namespace Pg.Syntax.Lexing;

/// <summary>Who raises a diagnostic; the second part of its ordering key (lexer.md §8.3).</summary>
internal enum LexStage : byte
{
    /// <summary>The core lexer, while it reads a token.</summary>
    Lexer = 0,

    /// <summary>The filter, while it handles a U&amp; token.</summary>
    Filter = 1,

    /// <summary>The parser.</summary>
    Parser = 2,
}

/// <summary>The errors and notices of the lexer and the filter, by their ids in lexer.md §5.2.</summary>
internal enum LexDiagnosticCode : byte
{
    None,

    /// <summary>L-01 <c>unterminated /* comment</c>.</summary>
    UnterminatedComment,

    /// <summary>L-02 <c>unterminated bit string literal</c>.</summary>
    UnterminatedBitString,

    /// <summary>L-03 <c>unterminated hexadecimal string literal</c>.</summary>
    UnterminatedHexString,

    /// <summary>L-04 <c>unterminated quoted string</c>.</summary>
    UnterminatedString,

    /// <summary>L-05 <c>unterminated dollar-quoted string</c>.</summary>
    UnterminatedDollarString,

    /// <summary>L-06 <c>unterminated quoted identifier</c>.</summary>
    UnterminatedIdentifier,

    /// <summary>L-07 <c>zero-length delimited identifier</c>.</summary>
    ZeroLengthIdentifier,

    /// <summary>L-08 and L-09 <c>invalid Unicode surrogate pair</c> in an escape string.</summary>
    InvalidSurrogatePair,

    /// <summary>L-10 <c>invalid Unicode escape</c> in an escape string (22025, with a hint).</summary>
    InvalidUnicodeEscape,

    /// <summary>L-11 <c>invalid Unicode escape value</c> in an escape string.</summary>
    InvalidUnicodeEscapeValue,

    /// <summary>L-12 <c>unsafe use of \' in a string literal</c> (22P06, with a hint).</summary>
    UnsafeBackslashQuote,

    /// <summary>L-13 <c>invalid byte sequence for encoding "UTF8"</c> in an escape string (22021, no position).</summary>
    InvalidByteSequence,

    /// <summary>L-14 <c>operator too long</c>.</summary>
    OperatorTooLong,

    /// <summary>L-15 <c>parameter number too large</c>.</summary>
    ParameterTooLarge,

    /// <summary>L-16 <c>trailing junk after parameter</c>.</summary>
    TrailingJunkAfterParameter,

    /// <summary>L-17 <c>invalid hexadecimal integer</c>.</summary>
    InvalidHexInteger,

    /// <summary>L-17 <c>invalid octal integer</c>.</summary>
    InvalidOctalInteger,

    /// <summary>L-17 <c>invalid binary integer</c>.</summary>
    InvalidBinaryInteger,

    /// <summary>L-18 <c>trailing junk after numeric literal</c>.</summary>
    TrailingJunkAfterNumber,

    /// <summary>N-01 and N-02: the NOTICE that an identifier will be truncated (42622).</summary>
    IdentifierTruncated,

    /// <summary>F-01 <c>UESCAPE must be followed by a simple string literal</c>.</summary>
    UescapeNotString,

    /// <summary>F-02 <c>invalid Unicode escape character</c>.</summary>
    InvalidUescapeCharacter,

    /// <summary>F-03 <c>invalid Unicode escape</c> in a U&amp; literal (42601, with a hint).</summary>
    InvalidUnicodeEscapeInUnicodeLiteral,

    /// <summary>F-04 <c>invalid Unicode escape value</c> in a U&amp; literal.</summary>
    InvalidUnicodeEscapeValueInUnicodeLiteral,

    /// <summary>F-05 <c>invalid Unicode surrogate pair</c> in a U&amp; literal.</summary>
    InvalidSurrogatePairInUnicodeLiteral,

    /// <summary>A-01 <c>invalid memory alloc request size 1073741824</c>: a literal of 512 MiB or more (XX000).</summary>
    LiteralTooLarge,

    /// <summary>Library warning: the text from the first U+0000 on is invisible to PostgreSQL.</summary>
    TextAfterNul,

    /// <summary>Library warning: a lone surrogate, which no client can send; it is treated as U+FFFD.</summary>
    LoneSurrogate,
}

/// <summary>How a diagnostic's "at or near" text is taken from the source.</summary>
internal enum NearKind : byte
{
    /// <summary>The message has no "at or near" part.</summary>
    None,

    /// <summary>The source text of <see cref="LexDiagnostic.NearStart"/> and <see cref="LexDiagnostic.NearLength"/>.</summary>
    Text,

    /// <summary>The message ends with "at end of input".</summary>
    EndOfInput,

    /// <summary>
    /// The first UTF-8 byte of the character at <see cref="LexDiagnostic.NearStart"/>: PostgreSQL matched one byte
    /// of a multibyte character, which a client sees as an invalid byte (U+FFFD).
    /// </summary>
    FirstByte,
}

/// <summary>
/// A diagnostic of the lexer or the filter, without its text: a code, where it points, and the key that orders it
/// in PostgreSQL's time (lexer.md §8.3, §9.1). The message is rendered on demand (<see cref="LexMessages"/>).
/// </summary>
/// <param name="RaiseIndex">The index of the core token PostgreSQL was reading when it raised this.</param>
/// <param name="Sequence">The order of raising among diagnostics with the same index and stage.</param>
/// <param name="Position">The UTF-16 offset of the cursor position, or -1 if PostgreSQL reports none.</param>
/// <param name="Token">The token the diagnostic is about (for a truncation notice, the identifier).</param>
/// <param name="Bytes">
/// For an invalid byte sequence: the bytes PostgreSQL lists, the first in the low byte, and their number in bits 32 to 35.
/// </param>
internal readonly record struct LexDiagnostic(
    LexDiagnosticCode Code, int RaiseIndex, LexStage Stage, int Sequence, int Position, NearKind Near, int NearStart, int NearLength, int Token, long Bytes = 0)
{
    /// <summary>Whether PostgreSQL reports this as a NOTICE and goes on.</summary>
    public bool IsNotice => Code == LexDiagnosticCode.IdentifierTruncated;

    /// <summary>Whether this is a warning of this library that PostgreSQL does not have.</summary>
    public bool IsLibraryWarning => Code is LexDiagnosticCode.TextAfterNul or LexDiagnosticCode.LoneSurrogate;

    /// <summary>Whether PostgreSQL stops at this.</summary>
    public bool IsError => !IsNotice && !IsLibraryWarning;

    /// <summary>Compares by the ordering key: raise index, stage, sequence.</summary>
    public static int CompareKeys(LexDiagnostic a, LexDiagnostic b)
    {
        int byIndex = a.RaiseIndex.CompareTo(b.RaiseIndex);
        if (byIndex != 0)
        {
            return byIndex;
        }

        int byStage = a.Stage.CompareTo(b.Stage);
        return byStage != 0 ? byStage : a.Sequence.CompareTo(b.Sequence);
    }

    public static long PackBytes(ReadOnlySpan<byte> bytes)
    {
        long packed = (long)bytes.Length << 32;
        for (int i = 0; i < bytes.Length; i++)
        {
            packed |= (long)bytes[i] << (8 * i);
        }

        return packed;
    }
}
