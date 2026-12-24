using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>fuzz equivalence</c>: whether <see cref="EquivalenceMode.Semantic"/> keeps its promise (syntax-tree.md §1.11): if two texts
/// are equivalent, PostgreSQL's raw parser makes the same tree of them apart from the positions, or it rejects both. An input
/// of the corpus is written in another way with one to three changes: other blanks and comments, other case, other quotes,
/// another form of a literal, or a token mutant, which mostly means something else. PostgreSQL's trees of both are compared.
/// </summary>
/// <remarks>
/// The other direction is no promise: PostgreSQL makes the same of <c>a AS b</c> and <c>a b</c>, and they are not equivalent. The
/// report counts these pairs by what was changed, so that one can see whether there are any that a user would not expect.
/// </remarks>
public static class FuzzEquivalenceCommand
{
    private const int ChunkSize = 25_000;
    private const int MaxSeedLength = 300;

    public static async Task<int> RunAsync(CommandContext context, ulong seed, int count)
    {
        PgoRecord[] seeds = [.. FuzzParserCommand.Seeds(context.RepoRoot, MaxSeedLength).Select(static seed => seed.Record)];
        var mutator = new TokenMutator(GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        var client = new OracleClient(context.Host, context.RepoRoot);
        var broken = new List<string>();
        var stricter = new SortedDictionary<string, (int Count, string Example)>(StringComparer.Ordinal);
        var byChange = new SortedDictionary<string, (int Equivalent, int Accepted)>(StringComparer.Ordinal);
        int equivalent = 0;
        int accepted = 0;
        int crashes = 0;
        for (int from = 0; from < count; from += ChunkSize)
        {
            int size = Math.Min(ChunkSize, count - from);
            var inputs = new OracleInput[2 * size];
            bool[] areEquivalent = new bool[size];
            string[] changes = new string[size];
            int first = from;
            Parallel.For(0, size, k =>
            {
                var random = new DeterministicRandom(seed * 0x9E3779B97F4A7C15UL ^ (uint)(first + k));
                PgoRecord record = seeds[random.Next(seeds.Length)];
                string text = random.Next(10) == 0 ? Change(record.Text!, mutator, seeds, random).Text : record.Text!;
                string variant = text;
                var names = new List<string>();
                for (int i = 1 + (random.Next(2) * random.Next(3)); i > 0; i--)
                {
                    (variant, string name) = Change(variant, mutator, seeds, random);
                    names.Add(name);
                }

                RawParseMode mode = record.Mode;
                RawParseMode other = mode >= RawParseMode.PlpgsqlAssign1 && random.Next(4) == 0 ? (RawParseMode)(3 + random.Next(3)) : mode;
                changes[k] = other == mode ? string.Join(" + ", names.Distinct().Order(StringComparer.Ordinal)) : "mode";
                inputs[2 * k] = new OracleInput(text, mode);
                inputs[(2 * k) + 1] = new OracleInput(variant, other);
                SyntaxNode ours = SyntaxTree.Parse(text, (SqlParseMode)mode).Root;
                SyntaxNode theirs = SyntaxTree.Parse(variant, (SqlParseMode)other).Root;
                areEquivalent[k] = ours.IsEquivalentTo(theirs, EquivalenceMode.Semantic);
                if (areEquivalent[k] != theirs.IsEquivalentTo(ours, EquivalenceMode.Semantic))
                {
                    changes[k] = "NOT SYMMETRIC";
                }
            });
            IReadOnlyList<ParseRow> rows = await client.ParseAsync(inputs, treeFormat: 1, cancellationToken: context.CancellationToken);
            for (int k = 0; k < size; k++)
            {
                (ParseRow a, ParseRow b) = (rows[2 * k], rows[(2 * k) + 1]);
                if (a.Ok is null || b.Ok is null || a.TreeError is not null || b.TreeError is not null || (a.Ok == true && a.Tree is null))
                {
                    crashes++;
                    continue;
                }

                bool isSame = a.Ok == b.Ok && (a.Ok == false || a.Tree == b.Tree);
                if (areEquivalent[k])
                {
                    // Of two texts that PostgreSQL rejects there are no trees to compare.
                    equivalent++;
                    accepted += a.Ok == true ? 1 : 0;
                    foreach (string change in changes[k].Split(" + "))
                    {
                        (int all, int withTree) = byChange.GetValueOrDefault(change);
                        byChange[change] = (all + 1, withTree + (a.Ok == true ? 1 : 0));
                    }
                }

                string pair = $"{CanonicalText.Escape(inputs[2 * k].Text)}\n    {CanonicalText.Escape(inputs[(2 * k) + 1].Text)}\n";
                if ((areEquivalent[k] && !isSame) || changes[k] == "NOT SYMMETRIC")
                {
                    broken.Add($"{changes[k]} (PostgreSQL: {(a.Ok == b.Ok ? "both accepted" : "one accepted")}):\n    {pair}");
                }
                else if (!areEquivalent[k] && isSame && a.Ok == true)
                {
                    (int soFar, string example) = stricter.GetValueOrDefault(changes[k], (0, pair));
                    stricter[changes[k]] = (soFar + 1, pair.Length < example.Length ? pair : example);
                }
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {from + size} pairs, {equivalent} equivalent, {broken.Count} of them wrongly"));
        }

        string directory = Path.Combine(context.RepoRoot, "artifacts", "oracle");
        Directory.CreateDirectory(directory);
        string summary = string.Create(
            CultureInfo.InvariantCulture,
            $"fuzz equivalence: seed {seed}, {count} pairs: {equivalent} equivalent ({accepted} of them accepted by PostgreSQL), {broken.Count} of them are not the same to PostgreSQL, {crashes} without an answer; {stricter.Values.Sum(static entry => entry.Count)} pairs are the same to PostgreSQL alone");
        File.WriteAllText(
            Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"fuzz-equivalence-{seed}.txt")),
            summary + "\n\nThe equivalent pairs by what was changed, and how many of them PostgreSQL accepts:\n"
                + string.Concat(byChange.OrderByDescending(static entry => entry.Value.Equivalent).Select(static entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Value.Equivalent,8} {entry.Value.Accepted,8}  {entry.Key}\n"))) + "\n"
                + string.Concat(broken.OrderBy(static text => text.Length)) + "\nThe same to PostgreSQL alone, by what was changed:\n"
                + string.Concat(stricter.OrderByDescending(static entry => entry.Value.Count).Select(static entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Value.Count,7}  {entry.Key}\n    {entry.Value.Example}"))),
            new UTF8Encoding(false));
        Console.WriteLine(summary);
        foreach (string pair in broken.OrderBy(static text => text.Length).Take(10))
        {
            Console.Write(pair);
        }

        return broken.Count == 0 && crashes == 0 && accepted > 0 ? 0 : 1;
    }

    /// <summary>One change, and its name.</summary>
    private static (string Text, string Name) Change(string text, TokenMutator mutator, PgoRecord[] seeds, DeterministicRandom random)
    {
        List<(int Start, int End)> tokens = TokenMutator.TokenRanges(text, CanonicalLexerDump.Core(text));
        if (tokens.Count == 0)
        {
            return (text + " ", "blank");
        }

        if (random.Next(5) == 0)
        {
            string donor = seeds[random.Next(seeds.Length)].Text!;
            return mutator.Mutate(text, tokens, donor, TokenMutator.TokenRanges(donor, CanonicalLexerDump.Core(donor)), random) is (string mutant, string description) && BatchFormat.IsRepresentable(mutant)
                ? (mutant, "mutant " + description.Split(' ')[0]) : (text, "nothing");
        }

        // A few tokens are looked at, because most of them can only be written in one way.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            (int start, int end) = tokens[random.Next(tokens.Count)];
            string token = text[start..end];
            bool isWord = char.IsAsciiLetter(token[0]) && token.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');
            bool isQuoted = token.Length > 2 && token[0] == '"' && !token.AsSpan(1, token.Length - 2).ContainsAny('"', '\\');
            bool isString = token.Length > 1 && token[0] == '\'' && token[^1] == '\'' && !token.AsSpan(1, token.Length - 2).ContainsAny("'\\!$");
            (string? changed, string name) = random.Next(12) switch
            {
                0 => (token + " ", "blank"),
                1 => ("\n" + token, "line"),
                2 => (token + " /* c */ ", "comment"),
                3 when isWord => (random.Next(2) == 0 ? token.ToUpperInvariant() : char.ToUpperInvariant(token[0]) + token[1..], "case"),
                4 when isWord => ("\"" + token.ToLowerInvariant() + "\"", "quote"),
                5 when isWord => ("U&\"" + token.ToLowerInvariant() + "\"", "U& name"),
                6 when isQuoted => (token[1..^1], "unquote"),
                7 when isString => (random.Next(5) switch
                {
                    0 => "$q$" + token[1..^1] + "$q$",
                    1 => "E" + token,
                    2 => "U&" + token,
                    3 => "U&" + token[..^1] + "!0061' UESCAPE '!'",
                    _ => "U&" + token + " UESCAPE '" + (random.Next(4) == 0 ? "a" : "!") + "'",
                }, "string form"),
                8 when token.All(char.IsAsciiDigit) && int.TryParse(token, CultureInfo.InvariantCulture, out int number) => (random.Next(4) switch
                {
                    0 => "0x" + number.ToString("X", CultureInfo.InvariantCulture),
                    1 => "0" + token,
                    2 => "0b" + number.ToString("B", CultureInfo.InvariantCulture),
                    _ => token + "_0",
                }, "integer form"),
                9 => (token switch { "<>" => "!=", "!=" => "<>", ":=" => "=>", "=>" => ":=", ";" => ";;", _ => null }, "operator"),
                10 when random.Next(4) == 0 => (token + " /* c", "open comment"),
                11 when isWord && random.Next(3) == 0 => (random.Next(3) switch { 0 => "json_object", 1 => "\"json_object\"", _ => "overlay" }, "function"),
                _ => (null, ""),
            };
            if (changed is not null)
            {
                return (text[..start] + changed + text[end..], name);
            }
        }

        return (text + " ", "blank");
    }
}
