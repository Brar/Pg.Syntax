using System.Globalization;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Recording;

/// <summary>
/// A small deterministic random number generator (SplitMix64). The mutants are a committed gate set, so the same
/// seed must give the same mutants on every runtime; <see cref="Random"/> does not promise that.
/// </summary>
public sealed class DeterministicRandom(ulong seed)
{
    private ulong _state = seed;

    public ulong NextUInt64()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A number from 0 up to, but not including, <paramref name="bound"/>.</summary>
    public int Next(int bound) => (int)(NextUInt64() % (ulong)bound);
}

/// <summary>
/// Token mutants (oracle.md 6.7): one small change to the token sequence of an accepted input. The original text
/// between the tokens is kept, and an inserted token gets single spaces. What PostgreSQL says about the result is
/// recorded; nothing is predicted here.
/// </summary>
public sealed class TokenMutator
{
    public const int GeneratorVersion = 1;

    /// <summary>The operators, in the order in which a random number selects them.</summary>
    public static readonly IReadOnlyList<string> Operators = ["delete", "duplicate", "swap", "replace", "insert", "truncate", "splice", "paren", "long"];

    /// <summary>What replaces or joins a token: every keyword, the punctuation, operators and every form of literal.</summary>
    public IReadOnlyList<string> Vocabulary { get; }

    public TokenMutator(IEnumerable<string> keywords)
    {
        Vocabulary =
        [
            .. keywords.Order(StringComparer.Ordinal),
            "(", ")", "[", "]", ",", ";", ".", ":", "::", ":=", "=>", "..", "=", "<", ">", "<=", ">=", "<>", "!=", "+", "-", "*", "/", "%", "^",
            "||", "~~~", "@>", "->>", "!", "&&",
            "x1", "\"Q\"", "U&\"d\\0061t\"", "1", "1.5", "1e3", "0x1F", "1_000", "$1",
            "'s'", "E'\\n'", "E'\\''", "B'1'", "X'1F'", "N's'", "U&'d\\0061t'", "U&'x' UESCAPE '!'", "$$s$$", "$q$s$q$", "/* c */",
        ];
    }

    /// <summary>The identifier of the "long" operator: 64 bytes, one more than PostgreSQL keeps, so it draws a NOTICE.</summary>
    public static string LongIdentifier { get; } = new('a', 64);

    /// <summary>The UTF-16 ranges of the tokens of a canonical dump, without the end marker.</summary>
    public static List<(int Start, int End)> TokenRanges(string text, string dump)
    {
        // The dump counts code points.
        var offsets = new List<int>(text.Length + 1);
        for (int i = 0; i < text.Length; i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1)
        {
            offsets.Add(i);
        }

        offsets.Add(text.Length);
        return [.. LexerDump.Parse(dump).Tokens.Where(static token => token.Name != "$end").Select(token => (offsets[token.Start], offsets[token.End]))];
    }

    /// <summary>
    /// One mutant of <paramref name="text"/>, or null if the chosen operator does not apply (too few tokens).
    /// </summary>
    /// <param name="donor">Another input and its tokens, for the splice operator.</param>
    /// <returns>The mutant and a short description of what was done.</returns>
    public (string Text, string Description)? Mutate(
        string text, IReadOnlyList<(int Start, int End)> tokens, string donor, IReadOnlyList<(int Start, int End)> donorTokens, DeterministicRandom random)
    {
        string name = Operators[random.Next(Operators.Count)];
        if (tokens.Count == 0)
        {
            return null;
        }

        int i = random.Next(tokens.Count);
        (int start, int end) = tokens[i];
        string word = Vocabulary[random.Next(Vocabulary.Count)];
        string Described(string detail) => string.Create(CultureInfo.InvariantCulture, $"{name} {i}{detail}");
        switch (name)
        {
            case "delete":
                return (text[..start] + text[end..], Described(""));
            case "duplicate":
                return (text[..end] + " " + text[start..end] + text[end..], Described(""));
            case "swap":
                if (i + 1 == tokens.Count)
                {
                    return null;
                }

                (int nextStart, int nextEnd) = tokens[i + 1];
                return (text[..start] + text[nextStart..nextEnd] + text[end..nextStart] + text[start..end] + text[nextEnd..], Described(""));
            case "replace":
                return (text[..start] + word + text[end..], Described(" " + word));
            case "insert":
                return (text[..start] + word + " " + text[start..], Described(" " + word));
            case "truncate":
                return i + 1 == tokens.Count ? null : (text[..end], Described(""));
            case "splice":
                if (donorTokens.Count == 0)
                {
                    return null;
                }

                // A run of up to eight tokens of the donor replaces a run of up to eight tokens here.
                int last = Math.Min(tokens.Count - 1, i + random.Next(8));
                int donorFirst = random.Next(donorTokens.Count);
                int donorLast = Math.Min(donorTokens.Count - 1, donorFirst + random.Next(8));
                return (text[..start] + donor[donorTokens[donorFirst].Start..donorTokens[donorLast].End] + text[tokens[last].End..],
                    string.Create(CultureInfo.InvariantCulture, $"splice {i}-{last} with {donorFirst}-{donorLast}"));
            case "paren":
                string paren = random.Next(2) == 0 ? "(" : ")";
                return (text[..start] + paren + " " + text[start..], Described(" " + paren));
            default:
                return (text[..start] + LongIdentifier + " " + text[start..], Described(""));
        }
    }
}
