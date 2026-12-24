using System.Collections.Concurrent;
using System.Text;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Tests.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// How good the recovery is, as a number: every query of <c>recovery-queries.txt</c> gets one mistake at a time, some
/// eleven thousand in all, and each token that is left of the query should be where it is in the tree of the right one.
/// </summary>
/// <remarks>
/// The limits are a ratchet: they stand a little below what was reached. No recovery can reach 100 %. Without a comma two
/// columns are one, and what a query is without its first word is a guess.
/// </remarks>
public class RecoveryQualityTests(ITestOutputHelper output)
{
    private const string Next = "SELECT z FROM nt WHERE z = 1;";

    /// <summary>
    /// The nodes that a mistake may change around a token without moving it to another place: a missing operator, or a
    /// parenthesis more or less.
    /// </summary>
    private static readonly HashSet<SyntaxKind> s_ignored =
    [
        SyntaxKind.BinaryExpression, SyntaxKind.PrefixUnaryExpression, SyntaxKind.ParenthesizedExpression, SyntaxKind.JoinedTable,
        SyntaxKind.SetOperationQuery, SyntaxKind.QueryWithClauses,
    ];

    private static readonly string[] s_clauseWords =
    [
        "select", "from", "where", "group", "order", "having", "limit", "join", "on", "union", "by", "with", "as", "and", "or", "values", "left", "inner",
        "case", "when", "then", "else", "end",
    ];

    /// <summary>A token of a faulty text: what is before it, its own text, and which token of the right query it is, or −1.</summary>
    private readonly record struct Piece(string Gap, string Text, int Index);

    private static string[] ReadQueries()
    {
        string[] queries =
        [
            .. File.ReadLines(RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Parsing", "recovery-queries.txt"))
                .Where(static line => line.Length > 0 && line[0] != '#')
                .Select(static line => line.Replace("\\n", "\n", StringComparison.Ordinal)),
        ];
        Assert.Equal(30, queries.Length);
        return queries;
    }

    /// <summary>
    /// A quote is missing in one of the queries, the opening or the closing one, and other statements follow, also some with
    /// strings: those have the nodes that they have without the mistake. What is skipped of the faulty line can stand before
    /// them. Before a literal could end at its line (syntax-tree.md §4.9) all of them were lost.
    /// </summary>
    [Fact]
    public void A_missing_quote_leaves_the_next_statements_where_they_are()
    {
        string[] followers =
        [
            "SELECT z FROM nt WHERE z = 1;", "SELECT z FROM nt WHERE z = 'b';", "SELECT \"z\" FROM nt;\nSELECT y FROM nt WHERE y = 'e';",
            "SELECT z FROM nt WHERE z = 'b';\nINSERT INTO t VALUES ('c', 'd');\nSELECT y FROM nt WHERE y = 'e' || 'f';",
        ];
        int texts = 0;
        int lost = 0;
        int more = 0;
        foreach (string query in ReadQueries())
        {
            foreach (TokenData token in LexedText.Lex(query).Tokens)
            {
                if (token.Length < 3 || query[token.Start] is not ('\'' or '"') || query.AsSpan(token.Start, token.Length).Contains('\n'))
                {
                    continue;
                }

                foreach (int quote in (int[])[token.Start, token.End - 1])
                {
                    foreach (string next in followers)
                    {
                        SyntaxTree tree = SyntaxTree.Parse(query.Remove(quote, 1) + ";\n" + next);
                        if (!tree.HasErrors)
                        {
                            continue;       // that was no mistake
                        }

                        string[] expected = [.. ((StatementListSyntax)SyntaxTree.Parse(next).Root).Statements.Select(static statement => TreeText.Of(statement))];
                        string[] actual = [.. ((StatementListSyntax)tree.Root).Statements.Select(static statement => TreeText.Of(statement, withSkipped: false))];
                        texts++;
                        lost += actual.Length > expected.Length && actual[^expected.Length..].SequenceEqual(expected) ? 0 : 1;
                        more += tree.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) > 1 ? 1 : 0;
                    }
                }
            }
        }

        output.WriteLine($"{texts} texts, {(double)lost / texts:P1} without the next statements, {(double)more / texts:P1} with a second error");
        Assert.InRange(texts, 300, int.MaxValue);
        Assert.True((double)lost / texts < 0.005, "More statements behind a missing quote are lost than before.");
        Assert.True((double)more / texts < 0.02, "More texts with a missing quote have a second error than before.");
    }

    /// <summary>Statements with a string of several lines. The string is typed; <c>¦</c> stands where its quotes are.</summary>
    private static readonly string[] s_typed =
    [
        "COMMENT ON TABLE t IS ¦This table holds the orders.\n\nEvery order has one customer and at least one line.\nSelect the open ones with the view above.¦;",
        "INSERT INTO t (key, value) VALUES (¦{\n  \"name\": \"x\",\n  \"tags\": [1, 2, 3],\n  \"a\": {\"b\": true}\n}¦, 1);",
        "CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS ¦\nDECLARE\n  x int := 1;\nBEGIN\n  IF new.a IS NULL THEN\n    UPDATE t SET a = 1;\n  END IF;\n\n  RETURN new;\nEND;\n¦;",
        "INSERT INTO p VALUES (1, ¦<div class=\"c\">\n  <p>Hello, world!</p>\n  <a href=\"x\">link</a>\n</div>¦);",
        "SELECT cron.schedule(¦DELETE FROM a WHERE b < now();\nDELETE FROM c;\nVACUUM a;¦, 1);",
        "UPDATE t SET a = ¦one\ntwo, three; four\nfive¦ WHERE b = 1;",
        "INSERT INTO t VALUES (1, ¦id,name,update_time\n1,one,now\ndelete_flag,2,3\n\nwith a bit of text behind it, and that goes on\nfor more than one line, as texts do.¦);",
        "CREATE FUNCTION f() RETURNS int LANGUAGE plpgsql AS ¦\n\nDECLARE\n  x int;\n\nBEGIN\n  x := 1;\n\n  DELETE FROM a;\n\n  RETURN x;\nEND;\n¦;",
        "INSERT INTO t VALUES (¦# How to\n\nRun this once a week:\n\nVACUUM a;\n\nand look at what it says.¦);",
    ];

    /// <summary>
    /// What can stand behind such a string. Text and strings change places there, so it matters what the strings are, and
    /// whether the statements have empty lines or comments between them.
    /// </summary>
    private static readonly string[] s_behind =
    [
        "SELECT z FROM nt WHERE z = 'b';\n\nINSERT INTO t VALUES ('c', 'd');\n\nCREATE TABLE u (a text DEFAULT 'e');\n\nSELECT 'f';",
        "SELECT a FROM t WHERE b = '/y' AND c LIKE '%z%';\n\nSELECT string_agg(a, ', ') FROM t;\n\nSELECT 'f';",
        "CREATE FUNCTION g() RETURNS int LANGUAGE plpgsql AS '\nBEGIN\n  RETURN 3;\nEND;\n';\n\nDO 'BEGIN\n  PERFORM g();\nEND';\n\nSELECT 'f';",
        "CREATE TRIGGER u BEFORE INSERT ON t FOR EACH ROW EXECUTE FUNCTION f();\n\nGRANT SELECT ON t TO u;\n\nSELECT 'f';",
        "comment on column t.a is 'c';\nset x = 'y';\n\ncall f('b');",
        "-- who may call it\ncall f('b');\n\n/* and\n   then */\ncomment on column t.a is 'c';\ncomment on column t.b is 'd';\nselect 1;",
    ];

    /// <summary>
    /// Somebody types a string of several lines in the middle of a script: whatever is there of it so far, the statements
    /// behind it are what they are, and there is hardly ever more than one error.
    /// </summary>
    [Fact]
    public void Typing_a_string_of_several_lines_leaves_the_next_statements_where_they_are()
    {
        int texts = 0;
        int lost = 0;
        int errors = 0;
        int wrongLine = 0;
        foreach (string typed in s_typed)
        {
            int start = typed.IndexOf('¦', StringComparison.Ordinal);
            string text = typed.Replace('¦', '\'');
            Assert.False(SyntaxTree.Parse(text).HasErrors, text);
            foreach (string next in s_behind)
            {
                string[] expected = [.. ((StatementListSyntax)SyntaxTree.Parse(next).Root).Statements.Select(static statement => TreeText.Of(statement))];
                for (int i = 0; i < 2 * (typed.LastIndexOf('¦', StringComparison.Ordinal) - start - 1); i++)
                {
                    SyntaxTree tree = SyntaxTree.Parse(text[..(start + 1 + (i / 2))] + (i % 2 == 0 ? "\n\n" : ";\n\n") + next);
                    string[] actual = [.. ((StatementListSyntax)tree.Root).Statements.Select(static statement => TreeText.Of(statement, withSkipped: false))];
                    texts++;
                    lost += actual.Length > expected.Length && actual[^expected.Length..].SequenceEqual(expected) ? 0 : 1;
                    errors += tree.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
                    wrongLine += tree.Diagnostics.Any(diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote" && ((SourceLocation)diagnostic.Location).Span.Start == start) ? 0 : 1;
                }
            }
        }

        output.WriteLine($"{texts} texts, {(double)lost / texts:P1} without the next statements, {(double)errors / texts:F2} errors in each, {(double)wrongLine / texts:P1} with the warning at another place");
        Assert.InRange(texts, 7000, int.MaxValue);
        Assert.True((double)lost / texts < 0.01, "More statements are lost while a string is typed than before.");
        Assert.True((double)errors / texts < 1.04, "There are more errors while a string is typed than before.");
        Assert.True((double)wrongLine / texts < 0.01, "The warning stands at another string more often than before.");
    }

    /// <summary>
    /// One quote is missing in a statement without nodes, in which everything behind the first error is skipped, or where
    /// text can look like SQL: the warning is at the string without its quote, and the next statements are there, also with
    /// another mistake in the statement.
    /// </summary>
    [Theory]
    [InlineData("CREATE TABLE p (id integer PRIMARY KEY, state text DEFAULT ¦new¦,\n a text NOT NULL,\n b text NOT NULL,\n c integer NOT NULL,\n d text NOT NULL,\n e integer NOT NULL,\n lang text DEFAULT 'en');")]
    [InlineData("CREATE TABLE p (id integer primry KEY, state text DEFAULT ¦new¦,\n a text NOT NULL,\n b text NOT NULL,\n c integer NOT NULL,\n d text NOT NULL,\n e integer NOT NULL,\n lang text DEFAULT 'en');")]
    [InlineData("MERGE INTO s USING d ON d.id = s.id\nWHEN MATCHED AND d.kind = ¦in¦ THEN UPDATE SET amount = s.amount + d.amount\nWHEN MATCHED AND d.kind = 'out' THEN UPDATE SET amount = s.amount - d.amount\nWHEN NOT MATCHED THEN INSERT (id, amount) VALUES (d.id, d.amount);")]
    [InlineData("INSERT INTO t VALUES (¦a¦);\n\nCREATE FUNCTION g() RETURNS int AS '\n  SELECT 4;\n' LANGUAGE sql;")]
    [InlineData("INSERT INTO t VALUES (1, ¦a¦);\nCOMMENT ON TABLE t IS 'one; two';")]
    [InlineData("SELECT f(1, 'a\nb'), f(1, 'a\nb'), f(1, 'a\nb'), f(1, 'a\nb'), f(1, 'a\nb'), f(1, 'a\nb'), f(2, ¦c¦);")]
    [InlineData("INSERT INTO t VALUES (¦a¦, 'b');")]
    [InlineData("INSERT INTO t VALUES (1, ¦de¦, 'Text\n\nand more text'), (2, 'en', 'c');")]
    [InlineData("INSERT INTO t VALUES (¦a¦, '\nversion: 3\nservices:\n  web: 1\n');")]
    [InlineData("SELECT f(¦a¦, 'b') AS c, 'd' || e FROM t WHERE g = 'h';")]
    [InlineData("SELECT f(1) AS c FROM t WHERE a = ¦b¦ OR c = 'd';")]
    [InlineData("SELECT , a FROM t WHERE a IN (¦b¦, 'c', 'd') AND e = 'f';")]
    [InlineData("SELECT ¦a¦ || b || 'c' FROM t;")]
    public void The_warning_is_at_the_string_without_its_quote(string statement)
    {
        const string Next = "\n\nSELECT 'x';\nSELECT 2;";
        int quote = statement.IndexOf('¦', StringComparison.Ordinal);
        string text = statement[..quote] + "'" + statement[(quote + 1)..].Replace("¦", "", StringComparison.Ordinal) + Next;
        SyntaxTree tree = SyntaxTree.Parse(text);
        Diagnostic warning = Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
        Assert.Equal(quote, ((SourceLocation)warning.Location).Span.Start);
        Assert.Equal(["SelectQuery[ SELECT 'x' ] ;", "SelectQuery[ SELECT 2 ] ;"], ((StatementListSyntax)tree.Root).Statements.TakeLast(2).Select(static node => TreeText.Of(node, withSkipped: false)));
    }

    /// <summary>
    /// The opening quote of a string is missing before another one on its line: the closing one is passed over, the warning
    /// says so there, and the other strings and statements are what they are.
    /// </summary>
    [Theory]
    [InlineData("INSERT INTO t VALUES (a¦, 'b');", "UnmodeledStatement[ INSERT INTO t VALUES ( a , 'b' ) ] ;")]
    [InlineData("SELECT f(a¦, 'b\nc') FROM t;", "SelectQuery[ SELECT FunctionCallExpression[ f FunctionArgumentList[ ( a , 'b\nc' ) ] ] FromClause[ FROM t ] ] ;")]
    [InlineData("SELECT a FROM t WHERE b = c¦ AND d = 'e';", "SelectQuery[ SELECT a FromClause[ FROM t ] WhereClause[ WHERE BinaryExpression[ BinaryExpression[ b = c ] AND BinaryExpression[ d = 'e' ] ] ] ] ;")]
    [InlineData("SELECT f(b¦, 'c'), e¦, 'd';", "SelectQuery[ SELECT FunctionCallExpression[ f FunctionArgumentList[ ( b , 'c' ) ] ] , e¦ , 'd' ] ;")]
    public void A_quote_whose_partner_is_missing_is_passed_over(string statement, string expected)
    {
        // Only the first mark is a quote without its partner; a second one is a string with both.
        int quote = statement.IndexOf('¦', StringComparison.Ordinal);
        string text = statement[..quote] + "'" + statement[(quote + 1)..].Replace("e¦", "'e'", StringComparison.Ordinal) + "\nSELECT 'x';\nSELECT 2;";
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.Null(TreeValidator.Check(tree, text));
        Diagnostic warning = Assert.Single(tree.Diagnostics, static diagnostic => diagnostic.Id is "MissingClosingQuote" or "MissingOpeningQuote");
        Assert.Equal(quote, ((SourceLocation)warning.Location).Span.Start);
        Assert.Contains("before this one", warning.Message, StringComparison.Ordinal);
        Assert.Equal([expected.Replace("e¦", "'e'", StringComparison.Ordinal), "SelectQuery[ SELECT 'x' ] ;", "SelectQuery[ SELECT 2 ] ;"], ((StatementListSyntax)tree.Root).Statements.Select(static node => TreeText.Of(node, withSkipped: false)));
    }

    /// <summary>
    /// Every statement of PostgreSQL's test suites is recognized behind a line on which only the semicolon is missing, or a
    /// quote and with it the semicolon.
    /// </summary>
    [Fact]
    public void Every_kind_of_statement_begins_behind_a_line_without_its_end()
    {
        string[] statements =
        [
            .. CorpusInputs.Files.Where(static file => file.Key.StartsWith("capture/", StringComparison.Ordinal)).OrderBy(static file => file.Key, StringComparer.Ordinal)
                .SelectMany(static file => file.Value.Texts.Where((text, i) => text.Length < 1000 && file.Value.File.Records[i] is { Mode: RawParseMode.Default, Outcome: PgoOutcome.Ok }))
                .Distinct(StringComparer.Ordinal),
        ];
        foreach ((string before, int most) in ((string, int)[])[("SELECT a FROM t WHERE x = 1\n", 40), ("SELECT a FROM t WHERE x = 'b;\n", 120)])
        {
            var lost = new ConcurrentBag<string>();
            int count = 0;
            Parallel.ForEach(statements, text =>
            {
                SyntaxList<RawStatementSyntax> alone = ((StatementListSyntax)SyntaxTree.Parse(text).Root).Statements;
                if (alone.Count != 1 || alone[0].Span.Start != 0)
                {
                    return;
                }

                Interlocked.Increment(ref count);
                SyntaxList<RawStatementSyntax> behind = ((StatementListSyntax)SyntaxTree.Parse(before + text).Root).Statements;
                if (behind.Count != 2 || TreeText.Of(behind[1]) != TreeText.Of(alone[0]))
                {
                    lost.Add(text);
                }
            });
            output.WriteLine($"{lost.Count} of {count} statements are lost behind {before.Trim()}");
            Assert.InRange(count, 10_000, int.MaxValue);
            Assert.True(lost.Count <= most, string.Join("\n", lost.OrderBy(static text => text.Length).Take(30)));
        }
    }

    [Fact]
    public void One_mistake_leaves_the_rest_of_the_query_where_it_is()
    {
        string[] queries = ReadQueries();
        var results = new ConcurrentBag<(string Mistake, double Right, bool HasMoreErrors, bool IsNextLost)>();
        Parallel.ForEach(queries, query => Measure(query, results));

        var table = results.GroupBy(static result => result.Mistake).OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Append(results.GroupBy(static _ => "all").Single());
        foreach (var group in table)
        {
            output.WriteLine(
                $"{group.Key,-20} {group.Count(),6} texts, {group.Average(static result => result.Right),7:P2} of the tokens in their place, "
                + $"{Share(group, static result => result.HasMoreErrors),6:P1} with a second error, {Share(group, static result => result.IsNextLost),6:P1} without the next statement");
        }

        Assert.True(results.Average(static result => result.Right) > 0.955, "Fewer tokens are in their place than before.");
        Assert.True(Share(results, static result => result.HasMoreErrors) < 0.032, "More texts have a second error than before.");

        // Behind a semicolon the next statement is never lost, and without one hardly ever.
        Assert.DoesNotContain(results, static result => result.IsNextLost && result.Mistake != "cut, no semicolon");
        Assert.True(Share(results.Where(static result => result.Mistake == "cut, no semicolon"), static result => result.IsNextLost) < 0.03);
    }

    private static double Share<T>(IEnumerable<T> items, Func<T, bool> predicate) => items.Average(item => predicate(item) ? 1.0 : 0.0);

    private static void Measure(string query, ConcurrentBag<(string, double, bool, bool)> results)
    {
        SyntaxTree right = SyntaxTree.Parse(query + ";\n" + Next);
        Assert.False(right.HasErrors, query);
        string[] places = [.. Places(right).Select(static token => token.Place)];
        foreach ((string mistake, List<Piece> pieces, bool semicolon) in Mistakes(Split(query)))
        {
            var text = new StringBuilder();
            var original = new Dictionary<int, int>();
            foreach (Piece piece in pieces)
            {
                text.Append(piece.Gap);
                if (piece.Index >= 0)
                {
                    original.Add(text.Length, piece.Index);
                }

                text.Append(piece.Text);
            }

            text.Append(semicolon ? ";\n" : "\n\n");
            int next = text.Length;
            SyntaxTree tree = SyntaxTree.Parse(text.Append(Next).ToString());
            if (!tree.HasErrors)
            {
                continue;       // that was no mistake
            }

            int found = Places(tree).Count(token => original.TryGetValue(token.Start, out int index) && token.Place == places[index]);
            SyntaxList<RawStatementSyntax> statements = ((StatementListSyntax)tree.Root).Statements;
            bool isNextLost = statements.Count < 2 || statements[^1].Span.Start != next
                || TreeText.Of(statements[^1]) != "SelectQuery[ SELECT z FromClause[ FROM nt ] WhereClause[ WHERE BinaryExpression[ z = 1 ] ] ] ;";
            results.Add((
                mistake, original.Count == 0 ? 1 : (double)found / original.Count,
                tree.Diagnostics.Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) > 1, isNextLost));
        }
    }

    /// <summary>Where each token of a tree stands: the kinds of the nodes around it, and whether it is in the first statement.</summary>
    private static IEnumerable<(int Start, string Place)> Places(SyntaxTree tree)
    {
        SyntaxList<RawStatementSyntax> statements = ((StatementListSyntax)tree.Root).Statements;
        int second = statements.Count > 1 ? statements[1].Span.Start : int.MaxValue;
        foreach (SyntaxToken token in tree.GetTokens())
        {
            var place = new StringBuilder(token.Span.Start < second ? "1" : "2");
            for (SyntaxNode? node = token.Parent; node is not null; node = node.Parent)
            {
                if (!s_ignored.Contains(node.Kind))
                {
                    place.Append(' ').Append(node.Kind);
                }
            }

            yield return (token.Span.Start, place.ToString());
        }
    }

    private static Piece[] Split(string text)
    {
        TokenData[] tokens = LexedText.Lex(text).Tokens;
        var pieces = new Piece[tokens.Length - 1];
        for (int i = 0; i < pieces.Length; i++)
        {
            int end = i == 0 ? 0 : tokens[i - 1].End;
            pieces[i] = new Piece(text[end..tokens[i].Start], text.Substring(tokens[i].Start, tokens[i].Length), i);
        }

        return pieces;
    }

    /// <summary>The query with every mistake in turn, and whether a semicolon follows it.</summary>
    private static IEnumerable<(string Mistake, List<Piece> Pieces, bool Semicolon)> Mistakes(Piece[] query)
    {
        for (int i = 0; i < query.Length; i++)
        {
            string text = query[i].Text;
            bool isConstant = text[0] is '\'' or (>= '0' and <= '9');
            bool isWord = char.IsLetter(text[0]) || text[0] == '_';
            bool isClause = s_clauseWords.Contains(text, StringComparer.OrdinalIgnoreCase);
            if (query.Length > 1)
            {
                yield return ("missing " + (isClause ? "keyword" : isWord ? "word" : isConstant ? "constant" : text is "(" or ")" or "," ? text : "operator"), Without(i, 1), true);
            }

            yield return ("twice", With(i + 1, " ", text), true);
            if (i + 1 < query.Length)
            {
                List<Piece> swapped = [.. query];
                (swapped[i], swapped[i + 1]) = (query[i + 1] with { Gap = query[i].Gap }, query[i] with { Gap = " " });
                yield return ("swapped", swapped, true);
                yield return ("cut", [.. query[..(i + 1)]], true);
                yield return ("cut, no semicolon", [.. query[..(i + 1)]], false);
            }

            if (i + 6 < query.Length)
            {
                yield return ("three tokens missing", Without(i + 1, 3), true);
            }

            if (isClause && text.Length > 2)
            {
                yield return ("misspelled", Instead(i, text[^1] != text[^2] ? text[..^2] + text[^1] + text[^2] : text[..1] + text), true);
            }

            if (isClause && text.Length > 3)
            {
                yield return ("misspelled", Instead(i, text[..1] + text[2..]), true);
            }

            if (isWord && !isClause && i > 0)
            {
                foreach (string reserved in (string[])["order", "user", "table", "group"])
                {
                    yield return ("reserved word", Instead(i, reserved), true);
                }
            }

            if (isWord || isConstant || text == ")")
            {
                yield return (") too many", With(i + 1, "", ")"), true);
                yield return ("( too many", With(i, query[i].Gap, "("), true);
                yield return (", too many", With(i + 1, "", ","), true);
                yield return ("word too many", With(i + 1, " ", "foo"), true);
                yield return ("= too many", With(i + 1, " ", "="), true);
            }
        }

        List<Piece> With(int at, string gap, string text)
        {
            List<Piece> pieces = [.. query];
            pieces.Insert(at, new Piece(gap, text, -1));
            return pieces;
        }

        List<Piece> Instead(int at, string text)
        {
            List<Piece> pieces = [.. query];
            pieces[at] = new Piece(query[at].Gap, text, -1);
            return pieces;
        }

        List<Piece> Without(int at, int count)
        {
            List<Piece> pieces = [.. query];
            pieces.RemoveRange(at, count);
            if (at > 0 && at < pieces.Count && pieces[at].Gap.Length == 0 && IsPartOfWord(pieces[at - 1].Text[^1]) && IsPartOfWord(pieces[at].Text[0]))
            {
                pieces[at] = pieces[at] with { Gap = " " };     // otherwise the two would become one word
            }

            return pieces;
        }

        static bool IsPartOfWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '$';
    }
}
