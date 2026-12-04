using System.Text;

namespace Pg.Syntax.Testing;

/// <summary>
/// Random inputs for the lexer (plan: Verification, fuzzing; lexer.md §10.2). An input is a run of fragments that
/// are chosen to meet scan.l's rules at their edges: quotes and their prefixes, backslash escapes, dollar tags,
/// digits next to <c>_</c>, <c>$</c>, <c>e</c> and <c>.</c>, runs of operator characters with signs and comment
/// starts, line breaks, <c>U&amp;</c> literals with and without UESCAPE, characters outside ASCII, and long runs
/// around the length limits. Each input depends only on the seed and its index.
/// </summary>
public static class LexerFuzzInputs
{
    /// <summary>Raised when a change gives other inputs for the same seed. Recorded campaigns name it.</summary>
    public const int GeneratorVersion = 1;

    private static readonly string[] s_numberParts =
    [
        "0", "1", "7", "9", "12", "007", "_", "_", "$", "$", ".", ".", "..", "e", "E", "e+", "e-", "E+1", "x", "X", "o", "b", "B", "0x", "0X", "0o", "0b",
        "0x_", "0b2", "0o8", "a", "f", "g", "é", "2147483647", "2147483648", "9999999999", "0x7fffffff", "0x80000000", "0xFFFFFFFFF",
        "0o17777777777", "0o20000000000", "0b1111111111111111111111111111111", "0b10000000000000000000000000000000", "1_000", "1__0", "1_", "_1", "+", "-",
    ];

    private static readonly string[] s_operatorParts =
    [
        "+", "-", "*", "/", "%", "^", "<", ">", "=", "~", "!", "@", "#", "&", "|", "`", "?", "+", "-", "--", "/*", "*/", "<=", ">=", "<>", "!=", "=>",
        "::", ":=", ":", ".", "..", ",", "(", ")", "[", "]", ";", "@-", "?-", "=-", "-+",
    ];

    private static readonly string[] s_quoteParts =
    [
        "'", "'", "''", "\"", "\"\"", "E'", "e'", "B'", "b'", "X'", "x'", "N'", "n'", "U&'", "u&'", "U&\"", "u&\"", "U&", "u&", "U", "E", "B", "X", "N",
    ];

    private static readonly string[] s_escapeParts =
    [
        "\\", "\\\\", "\\'", "\\\"", "\\n", "\\t", "\\b", "\\q", "\\é", "\\😀", "\\\n", "\\0", "\\7", "\\8", "\\101", "\\377", "\\400", "\\777", "\\1234",
        "\\x", "\\x4", "\\x41", "\\x414", "\\xff", "\\xC3", "\\xA9", "\\xE2", "\\x82", "\\xAC", "\\x00", "\\xg",
        "\\u", "\\u0", "\\u00e", "\\u00e9", "\\u0041", "\\u0000", "\\uD83D", "\\uDE00", "\\ud800", "\\udfff", "\\uFFFF",
        "\\U", "\\U0001F60", "\\U0001F600", "\\U00000041", "\\U00000000", "\\U00110000", "\\UFFFFFFFF", "\\U0000D83D", "\\U0000DE00",
    ];

    private static readonly string[] s_unicodeParts =
    [
        "\\0041", "\\00e9", "\\0000", "\\D83D", "\\DE00", "\\d800", "\\+000041", "\\+01F600", "\\+110000", "\\+00D83D", "\\+00DE00", "\\+000000", "\\\\", "\\",
        "\\004", "\\+00004", "\\+", "!0041", "!!", "!", "!+01F600", "#0041", "é", "€", "😀", "a", "''", "\"\"",
    ];

    private static readonly string[] s_uescapeParts =
    [
        " UESCAPE '!'", " uescape '#'", "UESCAPE'!'", " UESCAPE '\\'", " UESCAPE ''", " UESCAPE '!!'", " UESCAPE '+'", " UESCAPE ' '", " UESCAPE 'a'",
        " UESCAPE '0'", " UESCAPE ''''", " UESCAPE '\"'", " UESCAPE 'é'", " UESCAPE E'!'", " UESCAPE U&'!'", " UESCAPE $$!$$", " UESCAPE !", " UESCAPE",
        " UESCAPE '!' UESCAPE '!'", " UESCAPE '!'\n'!'", " UESCAPE 'x", " UESCAPE /* c */ '!'", " UESCAPE -- c\n '!'", " UESCAPE\n'!'",
    ];

    private static readonly string[] s_dollarParts =
    [
        "$", "$", "$$", "$a$", "$a", "$ab$", "$_$", "$é$", "$a1$", "$1", "$1$", "$1a", "$01", "$2147483647", "$2147483648", "$a$b$a$", "$b$", "$$$", "a$", "a$b",
    ];

    private static readonly string[] s_spaceParts = [" ", " ", " ", "\n", "\n", "\r", "\r\n", "\t", "\f", "\v", "  \n  ", " -- c\n", "-- c", "/* c */", "/*", "*/", "/* /* */ */"];

    private static readonly string[] s_words =
    [
        "select", "SELECT", "Select", "x", "a1", "_a", "a_$1", "NOT", "not", "IN", "BETWEEN", "LIKE", "ILIKE", "SIMILAR", "NULLS", "FIRST", "LAST", "WITH",
        "TIME", "ORDINALITY", "WITHOUT", "FORMAT", "JSON", "UESCAPE", "uescape", "nchar", "NCHAR", "and", "is", "null", "é", "Ünï", "ÄBC", "ſ", "İ", "😀a", "ab'x'",
    ];

    private static readonly string[] s_otherCharacters = ["é", "€", "😀", "\u00A0", "\uFEFF", "\u2028", "\u0085", "\u3000", "ß", "\u00FF", "\uFFFD"];

    /// <summary>The input with an index in the campaign of a seed.</summary>
    /// <param name="loneSurrogates">
    /// Whether an input may hold a surrogate without its partner. PostgreSQL cannot receive one, so the campaigns
    /// against PostgreSQL leave them out.
    /// </param>
    public static string Generate(ulong seed, long index, bool loneSurrogates = false)
    {
        var random = new SplitMix(seed ^ ((ulong)index * 0xD1B54A32D192ED03UL));
        var text = new StringBuilder();
        int mode = random.Next(10);
        int parts = 1 + random.Next(mode == 0 ? 30 : 12);
        switch (mode)
        {
            case 0:
                // Anything next to anything.
                for (int i = 0; i < parts; i++)
                {
                    AppendAny(text, ref random, loneSurrogates);
                }

                break;
            case 1:
                // An escape string.
                text.Append(Pick(ref random, "E'", "e'", "SELECT E'", "E'a", "'a' E'"));
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(5) switch
                    {
                        0 => Pick(ref random, "a", "é", "😀", "''", " ", "0", "f", "\n"),
                        _ => Pick(ref random, s_escapeParts),
                    });
                }

                text.Append(Pick(ref random, "'", "'", "'", "", "' x", "'\n'", "'\n'\\u0041'", "' -- c\n'\\"));
                break;
            case 2:
                // A Unicode string or identifier, with or without an escape clause.
                char quote = random.Next(3) == 0 ? '"' : '\'';
                text.Append(Pick(ref random, "U&", "u&", "SELECT U&", "x U&")).Append(quote);
                for (int i = 0; i < parts; i++)
                {
                    text.Append(Pick(ref random, s_unicodeParts));
                }

                text.Append(random.Next(8) == 0 ? "" : quote.ToString());
                if (random.Next(4) == 0)
                {
                    text.Append(Pick(ref random, "\n'\\0041'", " \n '!0041'", "\n'"));
                }

                if (random.Next(2) == 0)
                {
                    text.Append(Pick(ref random, s_uescapeParts));
                }

                text.Append(Pick(ref random, "", "", " x", ";", " NOT IN", "\n"));
                break;
            case 3:
                // Numbers and what may not follow them.
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(8) == 0 ? Pick(ref random, " ", "(", ",", "'") : Pick(ref random, s_numberParts));
                }

                break;
            case 4:
                // Runs of operator characters.
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(10) == 0 ? Pick(ref random, " ", "a", "1", "\n") : Pick(ref random, s_operatorParts));
                }

                break;
            case 5:
                // Dollar signs.
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(3) == 0 ? Pick(ref random, " ", "a", "1", "x y", "\n", "é") : Pick(ref random, s_dollarParts));
                }

                break;
            case 6:
                // Strings and what stands between their segments.
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(3) switch
                    {
                        0 => Pick(ref random, s_quoteParts),
                        1 => Pick(ref random, s_spaceParts),
                        _ => Pick(ref random, "a", "01", "1F", "g", "''", "-", "- -", "é", "\\"),
                    });
                }

                break;
            case 7:
                // Words: keywords before the tokens the filter looks at, identifiers at the length limit.
                for (int i = 0; i < parts; i++)
                {
                    text.Append(random.Next(6) switch
                    {
                        0 => LongRun(ref random),
                        1 => Pick(ref random, s_spaceParts),
                        _ => Pick(ref random, s_words),
                    });
                    text.Append(random.Next(4) == 0 ? "" : " ");
                }

                break;
            case 8:
                // Random characters from a small alphabet.
                const string Alphabet = "aeEuUxXbBnN_$0189.+-*/<>=!~@#%^&|`?'\"\\:;,()[] \n\ré";
                for (int i = 0; i < parts * 2; i++)
                {
                    text.Append(Alphabet[random.Next(Alphabet.Length)]);
                }

                break;
            default:
                // Random printable and control characters.
                for (int i = 0; i < parts * 2; i++)
                {
                    int c = random.Next(140);
                    text.Append(c < 127 ? (char)(c + 1) : Pick(ref random, s_otherCharacters)[0]);
                }

                break;
        }

        string result = text.ToString();
        return loneSurrogates ? result : Repair(result);
    }

    /// <summary>
    /// The input of <see cref="Generate"/> with some words of a list put in at random places, in either case:
    /// for a lexer that runs over another keyword list. The input without the words is unchanged, so the
    /// campaigns of <see cref="Generate"/> stay what they are.
    /// </summary>
    public static string GenerateWithWords(ulong seed, long index, IReadOnlyList<string> words, bool loneSurrogates = false)
    {
        ArgumentNullException.ThrowIfNull(words);
        var text = new StringBuilder(Generate(seed, index, loneSurrogates));
        var random = new SplitMix(~seed ^ ((ulong)index * 0x9E3779B97F4A7C15UL));
        for (int count = random.Next(5); count > 0; count--)
        {
            string word = words[random.Next(words.Count)];
            word = random.Next(3) switch
            {
                0 => word.ToUpperInvariant(),
                1 => char.ToUpperInvariant(word[0]) + word[1..],
                _ => word,
            };

            // Not between the halves of a surrogate pair.
            int at = random.Next(text.Length + 1);
            if (at > 0 && at < text.Length && char.IsHighSurrogate(text[at - 1]) && char.IsLowSurrogate(text[at]))
            {
                at--;
            }

            text.Insert(at, random.Next(3) == 0 ? word : " " + word + " ");
        }

        return text.ToString();
    }

    private static void AppendAny(StringBuilder text, ref SplitMix random, bool loneSurrogates)
    {
        switch (random.Next(13))
        {
            case 0:
                text.Append(Pick(ref random, s_numberParts));
                break;
            case 1:
                text.Append(Pick(ref random, s_operatorParts));
                break;
            case 2 or 3:
                text.Append(Pick(ref random, s_quoteParts));
                break;
            case 4:
                text.Append(Pick(ref random, s_escapeParts));
                break;
            case 5:
                text.Append(Pick(ref random, s_unicodeParts));
                break;
            case 6:
                text.Append(Pick(ref random, s_uescapeParts));
                break;
            case 7:
                text.Append(Pick(ref random, s_dollarParts));
                break;
            case 8 or 9:
                text.Append(Pick(ref random, s_spaceParts));
                break;
            case 10:
                text.Append(Pick(ref random, s_words));
                break;
            case 11:
                text.Append(random.Next(6) == 0 ? LongRun(ref random) : Pick(ref random, s_otherCharacters));
                break;
            default:
                if (loneSurrogates && random.Next(3) == 0)
                {
                    text.Append(Pick(ref random, "\uD800", "\uDBFF", "\uDC00", "\uDFFF", "\uD83D", "\uDE00"));
                }
                else
                {
                    text.Append((char)(1 + random.Next(126)));
                }

                break;
        }
    }

    /// <summary>A run around a length limit: 63 and 64 bytes for identifiers, 63 and 64 characters for operators.</summary>
    private static string LongRun(ref SplitMix random)
    {
        int length = 60 + random.Next(8);
        return random.Next(7) switch
        {
            0 => new string('<', length),
            1 => new string('+', length) + "~",
            2 => new string('a', length),
            3 => "\"" + new string('b', length) + "\"",
            4 => new string('a', length - 3) + Pick(ref random, "é", "€", "😀", "éé") + "z",
            5 => "U&\"" + new string('c', length - 2) + Pick(ref random, "\\0041", "\\+01F600", "é", "\"\"") + "\"",
            _ => new string('é', (length / 2) - 1) + Pick(ref random, "", "a", "€", "aa"),
        };
    }

    /// <summary>Makes a text one that PostgreSQL can receive: no U+0000, and no surrogate without its partner.</summary>
    private static string Repair(string text)
    {
        StringBuilder? repaired = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c) || c == '\0')
            {
                (repaired ??= new StringBuilder(text))[i] = '?';
            }
        }

        return repaired?.ToString() ?? text;
    }

    private static string Pick(ref SplitMix random, params ReadOnlySpan<string> choices) => choices[random.Next(choices.Length)];

    /// <summary>SplitMix64: the same numbers on every runtime.</summary>
    private struct SplitMix(ulong seed)
    {
        private ulong _state = seed;

        public int Next(int bound)
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (int)((z ^ (z >> 31)) % (ulong)bound);
        }
    }
}
