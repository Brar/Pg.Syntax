using System.Buffers;
using System.Runtime.CompilerServices;

namespace Pg.Syntax.Lexing;

/// <summary>What an ASCII character means at the start of a token (lexer.md §3, §4.0).</summary>
internal enum CharClass : byte
{
    /// <summary>A character that starts no token: <c>\ { }</c>, most control characters and DEL.</summary>
    Other,

    /// <summary>Space, tab, line feed, vertical tab, form feed, carriage return: scan.l's <c>{space}</c>.</summary>
    Space,

    /// <summary>A letter or an underscore that starts an identifier and nothing else.</summary>
    Ident,

    /// <summary><c>b B</c>: a bit string if a quote follows.</summary>
    PrefixB,

    /// <summary><c>e E</c>: an escape string if a quote follows.</summary>
    PrefixE,

    /// <summary><c>n N</c>: the NCHAR keyword if a quote follows.</summary>
    PrefixN,

    /// <summary><c>u U</c>: a Unicode literal if <c>&amp;'</c> or <c>&amp;"</c> follows.</summary>
    PrefixU,

    /// <summary><c>x X</c>: a hexadecimal string if a quote follows.</summary>
    PrefixX,

    Digit,
    Dot,
    Dollar,
    Quote,
    DoubleQuote,
    Colon,

    /// <summary><c>, ( ) [ ] ;</c>: always a token of one character.</summary>
    Punct,

    /// <summary>One of scan.l's <c>op_chars</c>: <c>~ ! @ # ^ &amp; | ` ? + - * / % &lt; &gt; =</c>.</summary>
    Operator,
}

/// <summary>The character tables of the lexer.</summary>
internal static class CharClasses
{
    private static readonly CharClass[] s_ascii = CreateAscii();
    private static readonly byte[] s_identifierPart = CreateIdentifierParts();

    /// <summary>scan.l's <c>{space}</c>.</summary>
    public static readonly SearchValues<char> Space = SearchValues.Create(" \t\n\r\f\v");

    /// <summary>scan.l's <c>op_chars</c>.</summary>
    public static readonly SearchValues<char> OperatorChars = SearchValues.Create("~!@#^&|`?+-*/%<>=");

    /// <summary>
    /// Every ASCII character that cannot continue an identifier: all but letters, digits, <c>_</c> and <c>$</c>.
    /// A character from U+0080 on always continues one (lexer.md §1.1).
    /// </summary>
    public static readonly SearchValues<char> IdentifierStop = SearchValues.Create(AsciiExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_$"));

    /// <summary>Like <see cref="IdentifierStop"/>, for the tag of a dollar quote, which cannot contain <c>$</c>.</summary>
    public static readonly SearchValues<char> DollarTagStop = SearchValues.Create(AsciiExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_"));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CharClass Of(char c) => c < 128 ? s_ascii[c] : CharClass.Ident;

    /// <summary><c>ident_start</c>: a letter, an underscore, or any character from U+0080 on.</summary>
    /// <summary>
    /// What an ASCII character is inside an identifier: 0 for none of its characters, 2 for <c>A</c> to <c>Z</c>
    /// (which fold), 1 for the others: small letters, digits, <c>_</c> and <c>$</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte IdentifierPart(char asciiCharacter) => s_identifierPart[asciiCharacter];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsIdentifierStart(char c) => (uint)((c | 0x20) - 'a') <= 'z' - 'a' || c == '_' || c >= 0x80;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDigit(char c) => (uint)(c - '0') <= 9;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsHexDigit(char c) => (uint)(c - '0') <= 9 || (uint)((c | 0x20) - 'a') <= 5;

    /// <summary>The value of a hexadecimal digit.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    private static string AsciiExcept(string kept)
    {
        Span<char> rest = stackalloc char[128];
        int count = 0;
        for (char c = '\0'; c < 128; c++)
        {
            if (!kept.Contains(c, StringComparison.Ordinal))
            {
                rest[count++] = c;
            }
        }

        return new string(rest[..count]);
    }

    private static byte[] CreateIdentifierParts()
    {
        byte[] parts = new byte[128];
        foreach (char c in "abcdefghijklmnopqrstuvwxyz0123456789_$")
        {
            parts[c] = 1;
        }

        for (char c = 'A'; c <= 'Z'; c++)
        {
            parts[c] = 2;
        }

        return parts;
    }

    private static CharClass[] CreateAscii()
    {
        var classes = new CharClass[128];       // everything not set below is Other
        foreach (char c in " \t\n\r\f\v")
        {
            classes[c] = CharClass.Space;
        }

        for (char c = 'a'; c <= 'z'; c++)
        {
            classes[c] = classes[c - 32] = c switch
            {
                'b' => CharClass.PrefixB,
                'e' => CharClass.PrefixE,
                'n' => CharClass.PrefixN,
                'u' => CharClass.PrefixU,
                'x' => CharClass.PrefixX,
                _ => CharClass.Ident,
            };
        }

        classes['_'] = CharClass.Ident;
        for (char c = '0'; c <= '9'; c++)
        {
            classes[c] = CharClass.Digit;
        }

        classes['.'] = CharClass.Dot;
        classes['$'] = CharClass.Dollar;
        classes['\''] = CharClass.Quote;
        classes['"'] = CharClass.DoubleQuote;
        classes[':'] = CharClass.Colon;
        foreach (char c in ",()[];")
        {
            classes[c] = CharClass.Punct;
        }

        foreach (char c in "~!@#^&|`?+-*/%<>=")
        {
            classes[c] = CharClass.Operator;
        }

        return classes;
    }
}
