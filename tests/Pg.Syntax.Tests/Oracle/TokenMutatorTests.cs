using System.Globalization;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>
/// The token mutator behind the committed mutant gate set (oracle.md 6.7). The mutants must be the same on every
/// machine and runtime, so the random numbers and each operator's effect are pinned here.
/// </summary>
public class TokenMutatorTests
{
    private const string Text = "SELECT  a,b FROM /* c */ t";
    private const string Dump = "SELECT 0 6\nIDENT 8 9 s:a\n',' 9 10\nIDENT 10 11 s:b\nFROM 12 16\nIDENT 25 26 s:t\n$end 26 26\n";
    private const string Donor = "VALUES (1)";
    private const string DonorDump = "VALUES 0 6\n'(' 7 8\nICONST 8 9 i:1\n')' 9 10\n$end 10 10\n";

    [Fact]
    public void The_random_numbers_are_SplitMix64()
    {
        // The reference outputs of SplitMix64 for the seed 0.
        var random = new DeterministicRandom(0);
        Assert.Equal(0xE220A8397B1DCDAFUL, random.NextUInt64());
        Assert.Equal(0x6E789E6AA1B965F4UL, random.NextUInt64());
        Assert.Equal(0x06C45D188009454FUL, random.NextUInt64());

        var bounded = new DeterministicRandom(19);
        Assert.All(Enumerable.Range(0, 1000), _ => Assert.InRange(bounded.Next(7), 0, 6));
    }

    [Fact]
    public void Token_ranges_come_from_the_dump_in_code_points()
    {
        Assert.Equal([(0, 6), (8, 9), (9, 10), (10, 11), (12, 16), (25, 26)], TokenMutator.TokenRanges(Text, Dump));

        // A character outside the BMP is one code point in the dump and two chars in the string.
        Assert.Equal([(0, 6), (7, 11), (12, 13)], TokenMutator.TokenRanges("SELECT '😀' x", "SELECT 0 6\nSCONST 7 10 s:😀\nIDENT 11 12 s:x\n$end 12 12\n"));
    }

    [Fact]
    public void Each_operator_changes_the_tokens_and_keeps_the_text_between_them()
    {
        var mutator = new TokenMutator(["select", "from", "null"]);
        List<(int Start, int End)> tokens = TokenMutator.TokenRanges(Text, Dump);
        List<(int Start, int End)> donorTokens = TokenMutator.TokenRanges(Donor, DonorDump);
        string[] words = [.. tokens.Select(static token => Text[token.Start..token.End])];
        var seen = new HashSet<string>();
        for (ulong seed = 0; seed < 400; seed++)
        {
            if (mutator.Mutate(Text, tokens, Donor, donorTokens, new DeterministicRandom(seed)) is not (string mutant, string description))
            {
                continue;
            }

            string[] parts = description.Split(' ');
            string name = parts[0];
            seen.Add(name);
            if (name == "splice")
            {
                // "splice 1-3 with 0-2": tokens 1 to 3 give way to the donor's tokens 0 to 2, with the donor's own text between them.
                int[] range = [.. parts[1].Split('-').Select(static n => int.Parse(n, CultureInfo.InvariantCulture))];
                int[] donorRange = [.. parts[3].Split('-').Select(static n => int.Parse(n, CultureInfo.InvariantCulture))];
                Assert.Equal(Text[..tokens[range[0]].Start] + Donor[donorTokens[donorRange[0]].Start..donorTokens[donorRange[1]].End] + Text[tokens[range[1]].End..], mutant);
                continue;
            }

            int i = int.Parse(parts[1], CultureInfo.InvariantCulture);
            (int start, int end) = tokens[i];
            string word = string.Join(' ', parts.Skip(2));
            string expected = name switch
            {
                "delete" => Text[..start] + Text[end..],
                "duplicate" => Text[..end] + " " + words[i] + Text[end..],
                "swap" => Text[..start] + words[i + 1] + Text[end..tokens[i + 1].Start] + words[i] + Text[tokens[i + 1].End..],
                "replace" => Text[..start] + word + Text[end..],
                "insert" or "paren" => Text[..start] + word + " " + Text[start..],
                "truncate" => Text[..end],
                "long" => Text[..start] + new string('a', 64) + " " + Text[start..],
                _ => throw new InvalidOperationException(name),
            };
            Assert.Equal(expected, mutant);
            if (name is "replace" or "insert")
            {
                Assert.Contains(word, mutator.Vocabulary);
            }
        }

        Assert.Equal(TokenMutator.Operators.Order(), seen.Order());
    }

    [Fact]
    public void An_operator_that_does_not_apply_gives_no_mutant()
    {
        var mutator = new TokenMutator(["select"]);
        Assert.All(
            Enumerable.Range(0, 50),
            seed => Assert.Null(mutator.Mutate("", [], Donor, TokenMutator.TokenRanges(Donor, DonorDump), new DeterministicRandom((ulong)seed))));

        // With one token there is nothing to swap with and nothing to cut off.
        List<(int Start, int End)> one = [(0, 6)];
        for (ulong seed = 0; seed < 200; seed++)
        {
            if (mutator.Mutate("SELECT", one, "", [], new DeterministicRandom(seed)) is (_, string description))
            {
                Assert.DoesNotContain(description.Split(' ')[0], (string[])["swap", "truncate", "splice"]);
            }
        }
    }

    [Fact]
    public void The_vocabulary_holds_every_keyword_and_every_form_of_literal()
    {
        var mutator = new TokenMutator(Pg.Syntax.GrammarTools.GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        Assert.Equal(499, mutator.Vocabulary.Count(word => word.All(static c => c is (>= 'a' and <= 'z') or '_')));
        Assert.Superset(new HashSet<string> { "(", ")", ";", "::", "'s'", "E'\\n'", "B'1'", "X'1F'", "U&'d\\0061t'", "$1", "$$s$$", "\"Q\"", "1.5", "0x1F", "~~~" }, mutator.Vocabulary.ToHashSet());
        Assert.Equal(64, TokenMutator.LongIdentifier.Length);
    }
}
