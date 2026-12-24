using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// The name categories (syntax-tree.md §1.11) against the parser: every keyword of PostgreSQL in every place for a name.
/// A word fits if the text has no syntax error and the word is a name in the same slot; the category of the slot must say
/// exactly that.
/// </summary>
public class NameSlotTests
{
    /// <summary>The name in the texts for which the keywords are put in.</summary>
    private const string Name = "zz";

    private static readonly ParseOptions s_options = new() { Recovery = ErrorRecovery.StopAtFirstError };

    /// <summary>Every slot that holds a name stands in at least one of these texts, with each of its categories.</summary>
    private static readonly string[] s_texts =
    [
        // Names, and the steps behind them
        "SELECT zz",
        "SELECT zz.a",
        "SELECT zz[1]",
        "SELECT a.zz",
        "SELECT (a).zz",
        "SELECT a.zz(1)",
        "SELECT CAST(a AS b.zz)",
        "SELECT 1 OPERATOR(zz.+) 2",
        "SELECT a COLLATE zz",
        "SELECT a COLLATE zz.a",
        "TABLE zz",
        "SELECT 1 FROM zz",
        "SELECT 1 FROM zz.a",
        "SELECT 1 FROM a.zz",
        "SELECT 1 INTO zz",
        "SELECT 1 FROM a FOR UPDATE OF zz",
        "SELECT 1 FROM a AS b (zz)",
        "SELECT 1 FROM a JOIN b USING (zz)",

        // Functions
        "SELECT zz(1)",
        "SELECT zz.f(1)",
        "SELECT 1 FROM zz(1)",
        "SELECT 1 FROM zz.f(1)",
        "SELECT 1 FROM a TABLESAMPLE zz (1)",
        "SELECT 1 FROM a TABLESAMPLE zz.b (1)",
        "SELECT f(zz => 1)",
        "SELECT f(1, zz := 1)",
        "SELECT f(1) OVER zz",
        "SELECT f(1) OVER (zz)",
        "SELECT f(1) OVER (zz ORDER BY a)",
        "SELECT 1 WINDOW zz AS ()",

        // Types
        "SELECT CAST(a AS zz)",
        "SELECT CAST(a AS zz.a)",
        "SELECT CAST(a AS zz(1))",
        "SELECT a::zz",
        "SELECT zz 'x'",
        "SELECT zz(1) 'x'",
        "SELECT zz.a 'x'",
        "SELECT zz.a(1) 'x'",
        "[TypeName] zz",

        // Labels and aliases
        "SELECT a AS zz",
        "SELECT a zz",
        "SELECT 1 FROM a AS zz",
        "SELECT 1 FROM a zz",
        "SELECT 1 FROM a zz (b)",
        "SELECT 1 FROM f(1) AS zz (a int)",
        "SELECT 1 FROM f(1) zz (a int)",
        "SELECT 1 FROM f(1) AS (zz int)",
        "SELECT 1 FROM a JOIN b USING (c) AS zz",

        // WITH
        "WITH zz AS (SELECT 1) SELECT 1",
        "WITH a (zz) AS (SELECT 1) SELECT 1",
        "WITH a AS (SELECT 1) SEARCH DEPTH FIRST BY zz SET b SELECT 1",
        "WITH a AS (SELECT 1) SEARCH DEPTH FIRST BY b SET zz SELECT 1",
        "WITH a AS (SELECT 1) CYCLE zz SET b USING c SELECT 1",
        "WITH a AS (SELECT 1) CYCLE b SET zz USING c SELECT 1",
        "WITH a AS (SELECT 1) CYCLE b SET c USING zz SELECT 1",

        // XML
        "SELECT XMLELEMENT(NAME zz)",
        "SELECT XMLELEMENT(NAME a, XMLATTRIBUTES(b AS zz))",
        "SELECT XMLFOREST(a AS zz)",
        "SELECT XMLPI(NAME zz)",
        "SELECT 1 FROM XMLTABLE(XMLNAMESPACES('u' AS zz), '/a' PASSING b COLUMNS c int)",
        "SELECT 1 FROM XMLTABLE('/a' PASSING b COLUMNS zz FOR ORDINALITY)",
        "SELECT 1 FROM XMLTABLE('/a' PASSING b COLUMNS zz int)",

        // JSON
        "SELECT JSON(a FORMAT JSON ENCODING zz)",
        "SELECT JSON_VALUE(a, '$' PASSING b AS zz)",
        "SELECT 1 FROM JSON_TABLE(a, '$' AS zz COLUMNS (b int))",
        "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (zz FOR ORDINALITY))",
        "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (zz int))",
        "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (zz int EXISTS))",
        "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (NESTED '$' AS zz COLUMNS (b int)))",

        // PL/pgSQL
        "[PlpgsqlAssignment1] zz := 1",
        "[PlpgsqlAssignment2] zz.a := 1",
    ];

    /// <summary>
    /// Where the grammar says something else than the category, and why. json_object, overlay and substring are called
    /// through rules of their own (func_expr_common_subexpr), though alone they are no type_function_name. Where an
    /// expression can begin, <c>operator(</c> begins an operator. In a window specification four words of ColId begin
    /// its clauses.
    /// </summary>
    private static readonly string[] s_exceptions =
    [
        "SELECT zz(1): json_object, operator, overlay, substring",
        "SELECT 1 FROM zz(1): json_object, overlay, substring",
        "SELECT f(1) OVER (zz): groups, partition, range, rows",
        "SELECT f(1) OVER (zz ORDER BY a): groups, partition, range, rows",
        "SELECT zz(1) 'x': operator",
    ];

    [Fact]
    public void The_category_of_a_slot_says_which_keywords_fit()
    {
        SyntaxKind[] keywords = [.. Enum.GetValues<SyntaxKind>().Where(SyntaxFacts.IsKeyword)];
        Assert.Equal(499, keywords.Length);
        var differences = new List<string>();
        foreach (string line in s_texts)
        {
            (string text, SqlParseMode mode) = Read(line);
            int position = text.IndexOf(Name, StringComparison.Ordinal);
            SyntaxToken name = SyntaxTree.Parse(text, mode, s_options).FindToken(position);
            (Type Node, int Slot) slot = SlotOf(name);
            NameCategory category = NameSlots.GetCategory(name);
            Assert.True(category != NameCategory.None, $"'{line}' has no name there.");

            var differing = new List<string>();
            foreach (SyntaxKind keyword in keywords)
            {
                string word = SyntaxFacts.GetKeywordText(keyword)!;
                SyntaxTree tree = SyntaxTree.Parse(text.Replace(Name, word, StringComparison.Ordinal), mode, s_options);
                SyntaxToken token = tree.FindToken(position);
                bool fits = tree.FirstError?.Id != "SyntaxError" && token.Kind == SyntaxKind.IdentifierToken && SlotOf(token) == slot;
                Assert.True(!fits || (token.LexicalKind == keyword && NameSlots.GetCategory(token) == category), $"'{line}' with {word}");
                if (fits != NameSlots.Accepts(category, keyword))
                {
                    differing.Add(word);
                }
            }

            if (differing.Count > 0)
            {
                differences.Add($"{line}: {string.Join(", ", differing.Order(StringComparer.Ordinal))}");
            }
        }

        Assert.True(s_exceptions.SequenceEqual(differences), "The grammar differs from the categories here:\n" + string.Join('\n', differences));
    }

    [Fact]
    public void Every_slot_for_a_name_is_tested_with_each_of_its_categories()
    {
        // The declared category is a constant of the class, so that an empty object can say it.
        var untested = new HashSet<(Type Node, int Slot)>();
        foreach (Type type in typeof(SyntaxNode).Assembly.GetTypes().Where(static type => type.IsSealed && type.IsAssignableTo(typeof(SyntaxNode))))
        {
            var node = (SyntaxNode)RuntimeHelpers.GetUninitializedObject(type);
            for (int i = 0; i < node.DeclaredSlotCount; i++)
            {
                if (node.GetDeclaredNameCategory(i) != NameCategory.None)
                {
                    untested.Add((type, i));
                }
            }
        }

        Assert.True(untested.Count > 30);
        var categories = new HashSet<(Type Node, NameCategory Category)>();
        foreach (string line in s_texts)
        {
            (string text, SqlParseMode mode) = Read(line);
            SyntaxToken name = SyntaxTree.Parse(text, mode, s_options).FindToken(text.IndexOf(Name, StringComparison.Ordinal));
            untested.Remove(SlotOf(name));
            categories.Add((name.Parent!.GetType(), NameSlots.GetCategory(name)));
        }

        Assert.Empty(untested);

        // Those that depend on what stands next to the name.
        Assert.Superset(
            new HashSet<(Type, NameCategory)>
            {
                (typeof(FunctionNameSyntax), NameCategory.TypeFunctionName),
                (typeof(FunctionNameSyntax), NameCategory.ColId),
                (typeof(GenericTypeNameSyntax), NameCategory.TypeFunctionName),
                (typeof(GenericTypeNameSyntax), NameCategory.ColId),
                (typeof(ExpressionTargetSyntax), NameCategory.ColLabel),
                (typeof(ExpressionTargetSyntax), NameCategory.BareColLabel),
            },
            categories);
    }

    [Theory]
    [InlineData("SELECT 1", 7)]                                     // no name
    [InlineData("SELECT a", 0)]                                     // a keyword
    [InlineData("[PlpgsqlAssignment1] $1 := 1", 0)]                 // a parameter where a name can stand
    [InlineData("SELECT 1 FROM XMLTABLE('/a' PASSING b COLUMNS c int \"path\" 'd')", 52)]
    [InlineData("SELECT EXTRACT(a FROM b)", 15)]
    public void Other_tokens_have_no_category(string line, int position)
    {
        (string text, SqlParseMode mode) = Read(line);

        Assert.Equal(NameCategory.None, NameSlots.GetCategory(SyntaxTree.Parse(text, mode, s_options).FindToken(position)));
        Assert.Equal(NameCategory.None, NameSlots.GetCategory(default(SyntaxToken)));
    }

    /// <summary>More neighbours of a name: what can stand before and behind it.</summary>
    private static readonly string[] s_neighbours =
    [
        "SELECT zz FROM t", "SELECT 1 zz", "SELECT U&'x' zz", "SELECT U&\"x\" zz", "SELECT zz first FROM t", "SELECT zz last FROM t", "SELECT zz json FROM t", "SELECT zz time FROM t",
        "SELECT 1 FROM a zz", "SELECT 1 FROM zz first", "SELECT 1 FROM zz json", "SELECT 1 FROM zz time", "SELECT 1 FROM zz ordinality", "SELECT (zz).a", "SELECT zz::int", "SELECT - zz + 1",
        "SELECT 1 FROM a ORDER BY zz", "SELECT 1 FROM a ORDER BY zz DESC", "SELECT 1 FROM a ORDER BY zz NULLS FIRST", "SELECT 1 GROUP BY zz", "SELECT 1 GROUP BY zz, a", "SELECT f(zz)", "SELECT f(zz, 1)",
        "SELECT CASE zz WHEN 1 THEN 2 END", "SELECT 1 LIMIT zz", "SELECT 1 FROM a WHERE zz", "SELECT 1 FROM a WHERE zz = 1", "SELECT 1 FROM a WHERE NOT zz", "SELECT 1 FROM a WHERE a IS NOT NULL AND zz",
        "SELECT 1 WHERE a BETWEEN zz AND 1", "SELECT 1 WHERE zz BETWEEN 1 AND 2", "SELECT 1 WHERE zz NOT BETWEEN 1 AND 2", "SELECT a AT TIME ZONE zz", "SELECT ALL zz", "SELECT DISTINCT zz",
        "SELECT a IS DISTINCT FROM zz", "SELECT a + zz", "SELECT ARRAY[zz]", "SELECT ROW(zz)", "SELECT (zz, 1)", "SELECT zz IN (1)", "SELECT zz NOT IN (1)", "SELECT zz IS NULL", "SELECT zz LIKE 'a'",
        "SELECT zz COLLATE b", "SELECT zz AT LOCAL", "SELECT EXTRACT(day FROM zz)", "SELECT sum(zz) FILTER (WHERE zz)", "SELECT sum(a) OVER (ORDER BY zz ROWS 1 PRECEDING)",
        "SELECT sum(a) OVER (PARTITION BY zz ORDER BY b)", "SELECT sum(a) OVER (ORDER BY b ROWS zz PRECEDING)", "SELECT sum(a) OVER (zz RANGE UNBOUNDED PRECEDING)", "SELECT 1 OFFSET zz ROWS",
        "SELECT zz ->> 'a'", "SELECT 1 FROM zz TABLESAMPLE b (1)", "SELECT 1 FROM a, zz", "SELECT 1 FROM ONLY zz", "SELECT 1 FROM a NATURAL JOIN zz", "SELECT 1 FROM f(1) WITH ORDINALITY zz",
        "SELECT a + b zz", "SELECT a = b zz", "SELECT a < b zz", "SELECT a || b zz", "SELECT a AND b zz", "SELECT a OR b zz", "SELECT NOT a zz", "SELECT a LIKE b zz", "SELECT a IN (b) zz", "SELECT a IS NULL zz",
        "SELECT a IS JSON zz", "SELECT a IS JSON OBJECT zz", "SELECT a IS JSON WITH UNIQUE zz", "SELECT a IS NOT DISTINCT FROM b zz", "SELECT a::int zz", "SELECT a::time zz", "SELECT a::timestamp(3) zz", "SELECT f(a) zz",
        "SELECT CASE WHEN a THEN b END zz", "SELECT a COLLATE b zz", "SELECT a AT TIME ZONE b zz", "SELECT a BETWEEN b AND c zz", "SELECT - a zz", "SELECT (a) zz", "SELECT a[1] zz", "SELECT interval '1' zz", "SELECT 'x' zz",
        "SELECT t.zz LIKE 'x'", "SELECT t.zz IN (1)", "SELECT t.zz BETWEEN 1 AND 2", "SELECT t.zz time", "SELECT t.zz ordinality", "SELECT t.zz first", "SELECT t.zz json", "SELECT t.zz IS NULL", "SELECT t.zz = 1", "SELECT t.zz a",
        "SELECT 1 GROUP BY zz(a)", "SELECT 1 GROUP BY zz (a), b", "SELECT 1 GROUP BY zz.f(a)", "SELECT 1 ORDER BY zz(a)", "SELECT 1 WHERE zz(a)", "SELECT f(1) OVER (ROWS zz(1) PRECEDING)", "SELECT f(1) OVER (ROWS BETWEEN zz(1) PRECEDING AND CURRENT ROW)",
        "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (zz path))", "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (nested zz))", "SELECT 1 FROM JSON_TABLE(a, '$' COLUMNS (a zz PATH '$'))", "SELECT 1 FROM XMLTABLE('/a' PASSING b COLUMNS a zz)",
        "SELECT zz operator(+) 1", "SELECT a AS zz, 1", "SELECT a AS zz FROM b", "SELECT a AS zz UNION SELECT 1", "SELECT a zz UNION SELECT 1",
    ];

    /// <summary>
    /// A name for which no quotes are asked is read as with quotes: in every place for a name, and with other neighbours. The
    /// other way round quotes can be asked where they are not needed, but only for the few words that depend on neighbours.
    /// </summary>
    [Fact]
    public void A_name_without_quotes_means_the_same_as_with_them()
    {
        var wrong = new List<string>();
        foreach (string line in s_texts.Concat(s_neighbours))
        {
            (string text, SqlParseMode mode) = Read(line);
            int position = text.IndexOf(Name, StringComparison.Ordinal);
            NameCategory place = SyntaxTree.Parse(text, mode, s_options).FindToken(position).NameCategory;
            Assert.NotEqual(NameCategory.None, place);
            foreach (SyntaxKind keyword in Enum.GetValues<SyntaxKind>().Where(SyntaxFacts.IsKeyword))
            {
                string word = SyntaxFacts.GetKeywordText(keyword)!;
                string plain = Tree(word);
                bool isSame = plain == Tree($"\"{word}\"");
                if (!isSame && !SyntaxFacts.NeedsQuotes(word, place))
                {
                    wrong.Add($"{line}: {word} needs quotes");
                }
                else if (isSame && !plain.StartsWith("ERROR", StringComparison.Ordinal) && SyntaxFacts.NeedsQuotes(word, place) && !NameSlots.DependsOnNeighbours(place, keyword)
                    && !(line.Contains("zz(", StringComparison.Ordinal) || line.Contains("zz (", StringComparison.Ordinal)
                        ? keyword is SyntaxKind.OverlayKeyword or SyntaxKind.SubstringKeyword : false))
                {
                    wrong.Add($"{line}: {word} needs none");
                }
            }

            string Tree(string name)
            {
                SyntaxTree tree = SyntaxTree.Parse(text.Replace(Name, name, StringComparison.Ordinal), mode, s_options);
                return tree.HasErrors ? tree.FirstError!.Id == "SyntaxError" ? "ERROR " + name : "ERROR"
                    : string.Join(' ', tree.Root.DescendantNodesAndTokens().Select(static item => item.AsNode() is { } node ? node.Kind + (node is FunctionCallExpressionSyntax { IsSystemFunction: true } ? "!" : "") : item.Kind + ":" + item.AsToken().ValueText));
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    /// <summary>
    /// The same in the queries of the corpus, whose names have neighbours that nobody thought of: a random name gets a random
    /// keyword, with quotes and without.
    /// </summary>
    [Fact]
    public void A_keyword_in_a_query_means_the_same_as_with_quotes()
    {
        string[] keywords = [.. Enum.GetValues<SyntaxKind>().Select(SyntaxFacts.GetKeywordText).OfType<string>()];
        string[] texts = [.. CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal).Where(static file => !file.Key.StartsWith("fuzz", StringComparison.Ordinal))
            .SelectMany(static file => file.Value.Texts).Where(static text => text is { Length: > 6 and < 300 })];
        ulong seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
        int count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);
        var wrong = new ConcurrentDictionary<string, string>();
        int tried = 0;
        Parallel.ForEach(Partitioner.Create(0, count / 2, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2; i++)
            {
                var random = new DeterministicRandom((seed * 1_000_000_241UL) + (ulong)i);
                string text = texts[random.Next(texts.Length)];
                SyntaxTree tree = SyntaxTree.Parse(text, s_options);
                SyntaxToken[] names = tree.HasErrors ? [] : [.. tree.GetTokens().Where(static token => token.NameCategory != NameCategory.None)];
                if (names.Length == 0)
                {
                    continue;
                }

                SyntaxToken name = names[random.Next(names.Length)];
                string word = keywords[random.Next(keywords.Length)];
                if (SyntaxFacts.NeedsQuotes(word, name.NameCategory))
                {
                    continue;
                }

                // Blanks, because a name must not touch its neighbours.
                Interlocked.Increment(ref tried);
                SyntaxTree plain = SyntaxTree.Parse(text[..name.SpanStart] + " " + word + " " + text[name.Span.End..], s_options);
                SyntaxTree quoted = SyntaxTree.Parse(text[..name.SpanStart] + " \"" + word + "\" " + text[name.Span.End..], s_options);
                if (!plain.Root.IsEquivalentTo(quoted.Root, EquivalenceMode.Semantic))
                {
                    wrong.TryAdd($"{word} as {name.NameCategory}", plain.Root.ToFullString().ReplaceLineEndings(" "));
                }
            }
        });
        Assert.True(wrong.IsEmpty, string.Join('\n', wrong.Take(20).Select(static pair => $"{pair.Key}: {pair.Value}")));
        Assert.InRange(tried, count / 40, count);
    }

    [Theory]
    [InlineData("abc", false)]
    [InlineData("_a1$", false)]
    [InlineData("gr\u00F6\u00DFe", false)]
    [InlineData("\u00C4", false)]
    [InlineData("", true)]
    [InlineData("Abc", true)]
    [InlineData("1a", true)]
    [InlineData("$a", true)]
    [InlineData("a b", true)]
    [InlineData("a-b", true)]
    [InlineData("a\"b", true)]
    [InlineData("a\0", true)]
    [InlineData("select", true)]
    [InlineData("rows", true)]
    [InlineData("action", false)]
    [InlineData("nested", true)]
    [InlineData("value", false)]
    public void Only_an_identifier_goes_without_quotes(string name, bool expected)
    {
        Assert.Equal(expected, SyntaxFacts.NeedsQuotes(name, NameCategory.ColId));
        Assert.Throws<ArgumentOutOfRangeException>("place", () => SyntaxFacts.NeedsQuotes(name, NameCategory.None));
        Assert.Throws<ArgumentOutOfRangeException>("place", () => SyntaxFacts.NeedsQuotes(name, (NameCategory)77));
    }

    private static (Type Node, int Slot) SlotOf(SyntaxToken token)
    {
        SyntaxNode parent = token.Parent!;
        for (int i = 0; i < parent.DeclaredSlotCount; i++)
        {
            Slot slot = parent.GetDeclaredSlot(i);
            for (int j = 0; j < slot.Count; j++)
            {
                if (slot.GetChild(j, out int handle) is null && handle == token.Handle)
                {
                    return (parent.GetType(), i);
                }
            }
        }

        throw new InvalidOperationException($"'{token}' is not in its parent.");
    }

    private static (string Text, SqlParseMode Mode) Read(string line)
    {
        if (line[0] != '[')
        {
            return (line, SqlParseMode.Default);
        }

        int end = line.IndexOf("] ", StringComparison.Ordinal);
        return (line[(end + 2)..], Enum.Parse<SqlParseMode>(line[1..end]));
    }
}
