using System.Collections.Concurrent;
using System.Globalization;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Infrastructure;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Parsing;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Tests.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// The stack never overflows, however deep a text is nested and however little stack the caller has (syntax-tree.md §5.1).
/// </summary>
public class StackSafetyTests
{
    private const int MB = 1 << 20;

    private static readonly ParseOptions s_noThread = new() { LargeStackSize = 0 };

    private static readonly SqlParseMode[] s_modes = Enum.GetValues<SqlParseMode>();

    /// <summary>
    /// The bound: at bison's stack limit the parser needs at most a quarter of the large stack, whatever is nested. The texts
    /// nest each recursive rule of gram.y as deeply as PostgreSQL allows, and for a part of them one level deeper. (Measured on 2026-12-24 for 64
    /// bits: 19 MB in a release build, 33 MB in a debug build, for JSON_ARRAY in JSON_ARRAY. With 32 bits the large stack is a
    /// quarter as large. A release build stays below a quarter of that as well, a debug build below half of it.)
    /// </summary>
    [Fact]
    public void A_quarter_of_the_large_stack_holds_everything_that_PostgreSQL_allows()
    {
#if DEBUG
        int share = IntPtr.Size == 4 ? 2 : 4;
#else
        int share = 4;
#endif

        // One after the other, because all of them together are too much for a process of 32 bits. And on few threads, because each
        // garbage collection reads the stacks of all of them.
        // Those that PostgreSQL accepts go deepest; of the others, which end one level later or in a check, a few are enough.
        PgoRecord[] records = [.. PgoCorpus.Load("generated/depth.pgo").Records.Where(static (record, i) => record.Outcome == PgoOutcome.Ok || i % 5 == 0)];
        Assert.InRange(records.Length, 500, 1000);
        var specs = new GeneratorSpecs();
        var failures = new ConcurrentBag<string>();
        int next = 0;
        RunThreads(IntPtr.Size == 4 ? 2 : 4, LargeStack.DefaultBytes / share, () =>
        {
            while (true)
            {
                PgoRecord record;
                string text;
                bool isEighth;
                lock (specs)
                {
                    if (next == records.Length)
                    {
                        return;
                    }

                    isEighth = next % 8 == 0;
                    record = records[next++];
                    text = record.Text ?? specs.Resolve(record.Origin).Text;
                }

                // The parse that stops goes as deep as the one with recovery, which ends at the same limit. A part is enough of that.
                ParseOptions options = isEighth ? s_noThread : s_noThread with { Recovery = ErrorRecovery.StopAtFirstError };
                SyntaxTree tree = Parser.ParseTree(LexedText.Lex(text), (SqlParseMode)record.Mode, options);
                if (tree.Diagnostics.Any(static diagnostic => diagnostic.Id is "StatementTooDeep" or "NotImplemented"))
                {
                    failures.Add(tree.FirstError + ": " + text[..80]);
                }
            }
        });

        Assert.True(failures.IsEmpty, $"{failures.Count} texts:\n" + string.Join('\n', failures.Take(10)));
    }

    /// <summary>
    /// Bison's limit comes before every limit of the library, also where two things are nested in each other: the parser asks for
    /// stack more often there than bison has symbols. (The first limit was too low for <c>NOT (NOT (</c>, and statements that
    /// PostgreSQL accepts were rejected.)
    /// </summary>
    [Fact]
    public void Bison_gives_up_first_whatever_is_nested()
    {
        string[] opens =
        [
            "(", "NOT ", "- ", "+ ", "@@ ", "ARRAY[", "CASE ", "CASE WHEN ", "f(", "ROW(", "(SELECT ", "a[", "1 IN (", "1 = ANY (", "JSON_ARRAY(", "1 + ", "1 BETWEEN ", "CAST(", "EXISTS (SELECT ", "COALESCE(",
            "f(1) OVER (ORDER BY ", "GROUPING(", "XMLELEMENT(NAME x, ", "(a, ", "1 LIKE ", "EXTRACT(year FROM ", "OVERLAY(", "(VALUES (",
        ];
        (string First, string Second)[] pairs = [.. opens.SelectMany(first => opens.Select(second => (first, second)))];
        var failures = new ConcurrentBag<string>();
        int next = -1;
        RunThreads(IntPtr.Size == 4 ? 2 : 4, LargeStack.DefaultBytes / 2, () =>
        {
            int i;
            while ((i = Interlocked.Increment(ref next)) < pairs.Length)
            {
                (string first, string second) = pairs[i];
                string text = "SELECT " + string.Concat(Enumerable.Repeat(first + second, 10_000));
                SyntaxTree tree = SyntaxTree.Parse(text, new ParseOptions { LargeStackSize = 0, Recovery = ErrorRecovery.StopAtFirstError });
                if (tree.FirstError?.Id == "StatementTooDeep")
                {
                    failures.Add(first + second + ": " + tree.FirstError.Location);
                }
            }
        });

        Assert.True(failures.IsEmpty, string.Join('\n', failures.Take(20)));

        // What the options promise is what the bound was measured with.
        Assert.Equal(LargeStack.DefaultBytes, ParseOptions.Default.LargeStackSize);
        Assert.False(SyntaxTree.Parse("SELECT " + string.Concat(Enumerable.Repeat("NOT (", 4990)) + "a" + new string(')', 4990)).HasErrors);
        Assert.False(SyntaxTree.Parse("SELECT " + string.Concat(Enumerable.Repeat("JSON_ARRAY(", 4990)) + "a" + new string(')', 4990)).HasErrors);
    }

    /// <summary>
    /// Without a thread the statement ends where it is too deep, and the next one is parsed. The tree has the whole text, and the
    /// error is none of PostgreSQL's.
    /// </summary>
    [Theory]
    [InlineData("(", ")")]
    [InlineData("NOT ", "")]
    [InlineData("- ", "")]
    [InlineData("f(1) OVER (ORDER BY ", ")")]
    [InlineData("JSON_ARRAY(", ")")]
    [InlineData("CASE WHEN ", " THEN 1 END")]
    [InlineData("(SELECT ", ")")]
    [InlineData("a[", "]")]
    public void Without_a_thread_a_statement_can_be_too_deep(string open, string close)
    {
        string deep = "SELECT " + string.Concat(Enumerable.Repeat(open, 3000)) + "1" + string.Concat(Enumerable.Repeat(close, 3000));
        string text = "SELECT 1; " + deep + "; SELECT 2 3; SELECT 4";
        SyntaxTree tree = OnStack(512 << 10, () => SyntaxTree.Parse(text, s_noThread));

        Assert.Null(TreeValidator.Check(tree, text));
        Assert.Equal(["StatementTooDeep", "SyntaxError"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id));
        Diagnostic error = tree.FirstError!;        // nobody knows whether PostgreSQL gets to the other one
        Assert.Same(tree.Diagnostics[0], error);
        Assert.Equal((DiagnosticSeverity.Error, false, null), (error.Severity, error.IsPostgresCompatible, error.SqlState));
        Assert.InRange(((SourceLocation)error.Location).Span.Start, 10 + (40 * open.Length), 10 + (2990 * open.Length));
        SyntaxList<RawStatementSyntax> statements = ((StatementListSyntax)tree.Root).Statements;
        Assert.Equal([false, true, true, false], statements.Select(static statement => statement.HasErrors));
        Assert.Equal("SELECT 4", statements[3].ToString());

        // The parse that stops at the first error says how far it got, and nothing about what comes behind that.
        tree = OnStack(512 << 10, () => SyntaxTree.Parse(text, s_noThread with { Recovery = ErrorRecovery.StopAtFirstError }));
        Assert.Null(TreeValidator.Check(tree, text));
        Assert.Equal("StatementTooDeep", Assert.Single(tree.Diagnostics).Id);
        Assert.True(tree.HasErrors);
        Assert.Equal(2, ((StatementListSyntax)tree.Root).Statements.Count);
    }

    /// <summary>
    /// The messages, each with its place. What PostgreSQL says before the statement that is too deep is certain and comes first,
    /// and behind it nothing is claimed to be PostgreSQL's first error. No syntax error is found at a token that is right.
    /// </summary>
    [Theory]
    [InlineData("SELECT ((1 2)); SELECT 3 4", 1, "StatementTooDeep@7 SyntaxError@25", "StatementTooDeep@7")]
    [InlineData("SELECT 1 2; SELECT ((1)); SELECT 3 4", 1, "SyntaxError@9 StatementTooDeep@19 SyntaxError@35", "SyntaxError@9")]
    [InlineData("SELECT ((((1)))); SELECT 1a", 1, "StatementTooDeep@7 TrailingJunkAfterNumber@25", "StatementTooDeep@7")]
    [InlineData("SELECT 1a; SELECT ((1))", 1, "TrailingJunkAfterNumber@7 StatementTooDeep@18", "TrailingJunkAfterNumber@7")]
    [InlineData("CREATE GLOBAL TEMP TABLE t (a int); SELECT ((1)); CREATE GLOBAL TEMP TABLE t (a int)", 1, "GlobalIsDeprecated@7 StatementTooDeep@43", "GlobalIsDeprecated@7 StatementTooDeep@43")]
    [InlineData("SELECT 1 2 ((((1))))", 4, "SyntaxError@9 StatementTooDeep@14", "SyntaxError@9")]
    [InlineData("SELECT 1 (((2))); SELECT 1", 3, "SyntaxError@9 StatementTooDeep@11", "SyntaxError@9")]
    [InlineData("SELECT 'a, b FROM t WHERE c = 'd';\nSELECT ((((((1))))));\nSELECT 'x';", 5, "SyntaxError@32 StatementTooDeep@46 MissingClosingQuote@7", null)]
    [InlineData("SELECT ((1)); SELECT 'a;\nSELECT 2;", 1, "StatementTooDeep@7 UnterminatedString@21", "StatementTooDeep@7")]
    [InlineData("SELECT ((((((1)))))); SELECT 'a, b FROM t WHERE c = 'd';\nSELECT 'x';", 5, "StatementTooDeep@11 SyntaxError@54 MissingClosingQuote@29", "StatementTooDeep@11")]
    public void Each_message_has_its_place(string text, int depth, string full, string? stopped)
    {
        ParseOptions options = s_noThread with { MaxDepth = depth };
        Assert.Equal(full, Describe(SyntaxTree.Parse(text, options)));
        if (stopped is not null)
        {
            Assert.Equal(stopped, Describe(SyntaxTree.Parse(text, options with { Recovery = ErrorRecovery.StopAtFirstError })));
        }

        static string Describe(SyntaxTree tree)
        {
            Assert.Same(tree.Diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error), tree.FirstError);
            return string.Join(' ', tree.Diagnostics.Select(static diagnostic => $"{diagnostic.Id}@{((SourceLocation)diagnostic.Location).Span.Start}"));
        }
    }

    /// <summary>Statements that are too deep count for <see cref="ParseOptions.MaxDiagnostics"/> as all errors do.</summary>
    [Theory]
    [InlineData("SELECT ((1)); SELECT 1 2;")]
    [InlineData("SELECT ((1));")]
    public void There_are_not_more_of_them_than_asked_for(string statements)
    {
        SyntaxTree tree = SyntaxTree.Parse(string.Concat(Enumerable.Repeat(statements, 50)), s_noThread with { MaxDepth = 1, MaxDiagnostics = 7 });

        Assert.Equal(8, tree.Diagnostics.Length);
        Assert.Equal("TooManyErrors", tree.Diagnostics[^1].Id);
        Assert.All(((StatementListSyntax)tree.Root).Statements, static statement => Assert.True(statement.HasErrors));
    }

    /// <summary>
    /// Where a quote is left over, parts of the text are parsed on their own to compare how they can be read. Those parses have the
    /// options of the text: no thread if there may be none, and they can be cancelled.
    /// </summary>
    [Theory]
    [InlineData("SELECT a FROM t WHERE b = 'x\nvalues ", ";\nSELECT c FROM d WHERE e = 'y';")]
    [InlineData("SELECT 'a;\nSELECT ", ";\nSELECT 'b' FROM c;\n")]
    public void Parses_for_comparison_start_no_thread_that_is_forbidden(string start, string end)
    {
        string text = start + new string('(', 900) + "1" + new string(')', 900) + end;
        SyntaxTree tree = OnStack(512 << 10, () => WithStart(static _ => Assert.Fail("A thread is started."), () => SyntaxTree.Parse(text, s_noThread)));
        Assert.Null(TreeValidator.Check(tree, text));
        Assert.True(((StatementListSyntax)tree.Root).Statements.Count > 1);
    }

    /// <summary>A mistake in a deep text: the corrections and the parse that goes on have the same stack and no more.</summary>
    [Fact]
    public void Recovery_without_a_thread_makes_whole_trees()
    {
        var random = new DeterministicRandom(ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "11", CultureInfo.InvariantCulture));
        int rounds = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "40", CultureInfo.InvariantCulture);
        string[] opens = ["(", "f(", "(SELECT ", "a[", "CASE WHEN ", "NOT ", "JSON_ARRAY(", "(a, ", "ROW(", "x IN ("];
        string[] junk = ["1", " ", ") ", ", ", "a b ", "'c ", "FROM ", "; ", "]", "SELECT ", "1 + ", "END "];
        for (int round = 0; round < rounds; round++)
        {
            var text = new System.Text.StringBuilder("SELECT ");
            int length = 200 + random.Next(1500);
            string open = opens[random.Next(opens.Length)];
            for (int i = 0; i < length; i++)
            {
                text.Append(random.Next(60) == 0 ? junk[random.Next(junk.Length)] : random.Next(20) == 0 ? opens[random.Next(opens.Length)] : open);
            }

            string script = text.Append("1; SELECT 'x").ToString();
            SqlParseMode mode = s_modes[random.Next(3) == 0 ? random.Next(s_modes.Length) : 0];
            int stack = (160 + random.Next(400)) << 10;
            SyntaxTree without = OnStack(stack, () => SyntaxTree.Parse(script, mode, s_noThread));
            string? problem = TreeValidator.Check(without, script);
            Assert.True(problem is null, $"{problem}\n{mode}, {stack >> 10} KB of stack\n{script}");
            Assert.Null(TokenApiChecks.Check(without));

            // With a thread the caller's stack changes nothing.
            SyntaxTree with = OnStack(stack, () => SyntaxTree.Parse(script, mode));
            SyntaxTree expected = OnStack(64 * MB, () => SyntaxTree.Parse(script, mode, s_noThread));
            Assert.DoesNotContain(expected.Diagnostics, static diagnostic => diagnostic.Id == "StatementTooDeep");
            Assert.True(with.Root.IsEquivalentTo(expected.Root, EquivalenceMode.Exact));
            Assert.Equal(expected.Diagnostics.Select(static diagnostic => diagnostic.ToString()), with.Diagnostics.Select(static diagnostic => diagnostic.ToString()));
        }
    }

    /// <summary>
    /// Each procedure that asks for stack can get the answer no, and has to leave a whole tree behind. Here the depth is limited
    /// in place of the stack, so that every one of them gets it somewhere in the corpus.
    /// </summary>
    [Fact]
    public void A_statement_can_be_too_deep_in_every_procedure()
    {
        Assert.SkipWhen(IntPtr.Size == 4, "The corpus does not fit into a process of 32 bits, and nothing here depends on that.");
        var failures = new ConcurrentDictionary<string, string>();
        int tooDeep = 0;
        CorpusInputs.ForEach(static () => 0, (_, input, i, _) =>
        {
            string text = input.Texts[i];
            if (text.Length > 20_000)
            {
                return;
            }

            ParseOptions options = s_noThread with { MaxDepth = i % 8, Recovery = i % 3 == 0 ? ErrorRecovery.StopAtFirstError : ErrorRecovery.Full };
            string? problem;
#pragma warning disable CA1031 // Any exception is a finding, also a failed assertion of the parser.
            try
            {
                SyntaxTree tree = SyntaxTree.Parse(text, (SqlParseMode)input.File.Records[i].Mode, options);
                problem = TreeValidator.Check(tree, text) ?? TokenApiChecks.Check(tree);
                int[] places = [.. tree.Diagnostics.Where(static diagnostic => diagnostic.Id == "StatementTooDeep").Select(static diagnostic => ((SourceLocation)diagnostic.Location).Span.Start)];
                if (places.Length > 0)
                {
                    Interlocked.Increment(ref tooDeep);
                    if (places.Zip(places.Skip(1)).Any(static pair => pair.First >= pair.Second)
                        || places.Length > (tree.Root is StatementListSyntax list ? Math.Max(list.Statements.Count, 1) : 1))
                    {
                        problem ??= $"The messages are at {string.Join(' ', places)}.";
                    }

                    // What is listed up to the first error is what PostgreSQL says, or the first error is that nobody knows.
                    SyntaxTree whole = SyntaxTree.Parse(text, tree.Mode, options with { MaxDepth = int.MaxValue });
                    int first = tree.Diagnostics.IndexOf(tree.FirstError!);
                    int certain = tree.FirstError!.Id == "StatementTooDeep" ? first : first + 1;
                    if (whole.Diagnostics.Length < certain || !tree.Diagnostics.Take(certain).Select(static diagnostic => diagnostic.ToString() + diagnostic.PostgresPosition)
                        .SequenceEqual(whole.Diagnostics.Take(certain).Select(static diagnostic => diagnostic.ToString() + diagnostic.PostgresPosition)))
                    {
                        problem ??= $"The first error is {tree.FirstError}, and with enough stack {whole.FirstError}.";
                    }
                }
            }
            catch (Exception exception)
            {
                problem = exception.GetType().Name + ": " + exception.Message + (exception.StackTrace ?? "").Split('\n').FirstOrDefault(static frame => frame.Contains("Parser.", StringComparison.Ordinal));
            }
#pragma warning restore CA1031
            if (problem is not null)
            {
                failures.AddOrUpdate(string.Concat(problem.Where(static c => !char.IsDigit(c))), $"{problem} (depth {options.MaxDepth}, {options.Recovery})\n    {text}", (_, old) => old.Length < text.Length + problem.Length ? old : $"{problem} (depth {options.MaxDepth}, {options.Recovery})\n    {text}");
            }
        }, static _ => { });

        Assert.True(failures.IsEmpty, $"{failures.Count} kinds:\n" + string.Join('\n', failures.Values.OrderBy(static failure => failure.Length).Take(12)));
        Assert.InRange(tooDeep, 20_000, 200_000);
    }

    /// <summary>With no stack at all to begin with, and without a thread, the text is skipped.</summary>
    [Fact]
    public void Without_stack_and_without_a_thread_the_text_is_skipped()
    {
        foreach (SqlParseMode mode in s_modes)
        {
            foreach (string text in (string[])["SELECT 1; SELECT 2", "a := 1", "int", "", " -- a", "'a"])
            {
                SyntaxTree tree = OnStack(512 << 10, () => WhenUsedUp(() => SyntaxTree.Parse(text, mode, s_noThread)));
                Assert.Null(TreeValidator.Check(tree, text));
                Assert.Contains(tree.Diagnostics, static diagnostic => diagnostic.Id == "StatementTooDeep");
                Assert.True(tree.Root is not StatementListSyntax { Statements.Count: > 0 });

                // With one it is parsed as usual.
                SyntaxTree expected = SyntaxTree.Parse(text, mode);
                tree = OnStack(512 << 10, () => WhenUsedUp(() => SyntaxTree.Parse(text, mode)));
                Assert.True(tree.Root.IsEquivalentTo(expected.Root, EquivalenceMode.Exact));
            }
        }
    }

    /// <summary>
    /// The size of the stack is the caller's choice. A tiny one counts as 1 MB: with what Linux makes of one byte, .NET cannot run a
    /// single method, and the process would end.
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(MB, true)]
    [InlineData(64 * MB, false)]
    [InlineData(1024 * MB, false)]
    [InlineData(-1, true)]
    public void The_size_of_the_large_stack_can_be_chosen(int bytes, bool isTooDeep)
    {
        string text = "SELECT " + string.Concat(Enumerable.Repeat("JSON_ARRAY(", 4000)) + "1" + new string(')', 4000);
        SyntaxTree tree = OnStack(MB, () => SyntaxTree.Parse(text, new ParseOptions { LargeStackSize = bytes }));

        Assert.Null(TreeValidator.Check(tree, text));
        if (bytes == 1024 * MB && IntPtr.Size == 4)
        {
            return;         // in a process of 32 bits there is not always room for a gigabyte in one piece: then there is no thread
        }

        Assert.Equal(isTooDeep, tree.Diagnostics.Any(static diagnostic => diagnostic.Id == "StatementTooDeep"));
    }

    // ---- The thread ----

    [Theory]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(PlatformNotSupportedException))]
    public void A_thread_that_cannot_be_started_is_like_none(Type failure)
    {
        string text = "SELECT " + new string('(', 9000) + "1" + new string(')', 9000) + "; SELECT 2";
        int starts = 0;
        SyntaxTree tree = OnStack(512 << 10, () => WithStart(_ =>
        {
            starts++;
            throw (Exception)Activator.CreateInstance(failure)!;
        }, () => SyntaxTree.Parse(text)));

        Assert.Equal(1, starts);
        Assert.Null(TreeValidator.Check(tree, text));
        Assert.Equal("StatementTooDeep", Assert.Single(tree.Diagnostics).Id);
        Assert.Equal(2, ((StatementListSyntax)tree.Root).Statements.Count);
    }

    /// <summary>A long text with deep nesting is parsed once. A short one is tried on the caller's stack first.</summary>
    [Fact]
    public void Only_long_texts_start_on_the_large_stack()
    {
        string deep = "SELECT " + new string('(', 250) + "1" + new string(')', 250) + ";";
        string filler = string.Concat(Enumerable.Repeat("SELECT a, b, c FROM d;", 3000));

        Assert.Equal(0, CountStarts(deep));
        Assert.Equal(0, CountStarts(filler));
        Assert.Equal(1, CountStarts(filler + deep));
        Assert.Equal(1, CountStarts("SELECT " + new string('(', 9000) + "1" + new string(')', 9000)));

        static int CountStarts(string text)
        {
            int starts = 0;
            OnStack(MB, () => WithStart(thread =>
            {
                starts++;
                thread.Start();
            }, () => SyntaxTree.Parse(text)));
            return starts;
        }
    }

    [Fact]
    public void An_exception_of_the_work_comes_out_at_the_caller()
    {
        int caller = Environment.CurrentManagedThreadId;
        int worker = caller;

        Assert.Equal("a", Assert.Throws<InvalidOperationException>(() => LargeStack.TryRunParse(
            () =>
            {
                worker = Environment.CurrentManagedThreadId;
                throw new InvalidOperationException("a");
            }, MB, CancellationToken.None)).Message);
        Assert.NotEqual(caller, worker);
        Assert.Throws<InvalidOperationException>(() => LargeStack.TryRun(static () => throw new InvalidOperationException(), MB));
        Assert.False(LargeStack.TryRun(static () => Assert.Fail("It must not run."), 0));
        Assert.False(LargeStack.TryRunParse(static () => Assert.Fail("It must not run."), 0, CancellationToken.None));
    }

    /// <summary>
    /// Whatever happens to the work, its permit comes back. After one more round than there are permits a lost one would leave the
    /// next parse waiting, here until the token is cancelled, and in a program forever.
    /// </summary>
    [Fact]
    public void Each_permit_comes_back()
    {
        Action[] endings =
        [
            static () => throw new InvalidOperationException(),
            static () => throw new OperationCanceledException(),
            static () => LargeStack.TryRunParse(static () => throw new InvalidOperationException(), MB, CancellationToken.None),
        ];
        foreach (Action work in endings)
        {
            for (int i = 0; i <= LargeStack.PermitCount; i++)
            {
                using var source = new CancellationTokenSource(s_patience);
                Exception? failure = Record.Exception(() => { LargeStack.TryRunParse(work, MB, source.Token); });
                Assert.False(source.IsCancellationRequested, "A permit is lost.");
                Assert.NotNull(failure);
            }
        }

        LargeStack.s_start = static _ => throw new OutOfMemoryException();
        try
        {
            for (int i = 0; i <= LargeStack.PermitCount; i++)
            {
                using var source = new CancellationTokenSource(s_patience);
                Assert.False(LargeStack.TryRunParse(static () => { }, MB, source.Token));
            }
        }
        finally
        {
            LargeStack.s_start = null;
        }
    }

    /// <summary>
    /// As many parses as there are permits hold one, and each starts another parse on a large stack: nobody waits for a permit
    /// while holding one. Who else wants one waits, and can be cancelled meanwhile, but not interrupted.
    /// </summary>
    [Fact]
    public void Nobody_waits_for_a_permit_while_holding_one()
    {
        using var isFull = new CountdownEvent(LargeStack.PermitCount);
        using var go = new ManualResetEventSlim();
        int nested = 0;
        Thread[] holders = [.. Enumerable.Range(0, LargeStack.PermitCount).Select(_ => Start(() => LargeStack.TryRunParse(
            () =>
            {
                isFull.Signal();
                go.Wait();
                LargeStack.TryRunParse(() => Interlocked.Increment(ref nested), MB, CancellationToken.None);
                LargeStack.TryRun(() => LargeStack.TryRunParse(() => Interlocked.Increment(ref nested), MB, CancellationToken.None), MB);
            }, MB, CancellationToken.None)))];
        bool hasRun = false;
        bool wasInterrupted = false;
        Thread? interrupted = null;
        try
        {
            Assert.True(isFull.Wait(s_patience));

            // Three ways to a permit: directly, in a parse of a text, and in a comparison of two readings (whose parse has none itself).
            string deep = new string('(', 5000) + "1" + new string(')', 5000);
            Action<CancellationToken>[] ways =
            [
                token => LargeStack.TryRunParse(() => hasRun = true, MB, token),
                token => SyntaxTree.Parse("SELECT " + deep, cancellationToken: token),
                token => SyntaxTree.Parse("SELECT 'a;\nSELECT " + deep + ";\nSELECT 'b' FROM c;\n", cancellationToken: token),

                // The work of a walker has no permit, so a parse in it needs one.
                token => LargeStack.TryRun(() => LargeStack.TryRunParse(() => hasRun = true, MB, token), MB),
            ];
            foreach (Action<CancellationToken> way in ways)
            {
                using var source = new CancellationTokenSource();
                Exception? caught = null;
                Thread waiting = Start(() => caught = Record.Exception(() => way(source.Token)), 512 << 10);
                Assert.False(waiting.Join(200), "It does not wait.");
                source.Cancel();
                Assert.True(waiting.Join(s_patience), "It does not notice the cancellation.");
                Assert.Equal(source.Token, Assert.IsType<OperationCanceledException>(caught, exactMatch: false).CancellationToken);
            }

            Assert.False(hasRun);

            // An interrupt ends neither the wait nor the work, and is not lost, also if a cancellation ends the wait.
            interrupted = Start(() =>
            {
                LargeStack.TryRunParse(() => hasRun = true, MB, CancellationToken.None);
                wasInterrupted = IsInterrupted();
            });
            interrupted.Join(50);
            interrupted.Interrupt();
            Assert.False(interrupted.Join(100));
            using (var source = new CancellationTokenSource())
            {
                bool wasLost = true;
                Thread cancelled = Start(() =>
                {
                    Record.Exception(() => { LargeStack.TryRunParse(static () => { }, MB, source.Token); });
                    wasLost = !IsInterrupted();
                });
                cancelled.Join(50);
                cancelled.Interrupt();
                cancelled.Join(50);
                source.Cancel();
                Assert.True(cancelled.Join(s_patience));
                Assert.False(wasLost);
            }

            // Work of the user takes no permit, so it runs meanwhile.
            Assert.True(LargeStack.TryRun(static () => { }, MB));
        }
        finally
        {
            go.Set();
        }

        long deadline = Environment.TickCount64 + (long)s_patience.TotalMilliseconds;
        Assert.All(holders.Append(interrupted!), thread => Assert.True(thread.Join((int)Math.Max(1, deadline - Environment.TickCount64)), "A parse in a parse waits forever."));
        Assert.Equal(2 * LargeStack.PermitCount, nested);
        Assert.True(hasRun);
        Assert.True(wasInterrupted);
    }

    /// <summary>An interrupt does not leave a worker behind that still writes to the tokens, and it is not lost.</summary>
    [Fact]
    public void An_interrupted_caller_waits_for_the_end()
    {
        bool isDone = false;
        bool wasDone = false;
        bool wasInterrupted = false;
        using var started = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        Thread caller = Start(() =>
        {
            LargeStack.TryRunParse(() =>
            {
                started.Set();
                go.Wait();
                isDone = true;
            }, MB, CancellationToken.None);
            wasDone = isDone;
            wasInterrupted = IsInterrupted();
        });
        Assert.True(started.Wait(s_patience));
        caller.Interrupt();
        Assert.False(caller.Join(100));
        go.Set();
        Assert.True(caller.Join(s_patience));
        Assert.True(wasDone);
        Assert.True(wasInterrupted);
    }

    /// <summary>Threads that are interrupted all the time while they parse deep texts: every tree is right, and no permit is lost.</summary>
    [Fact]
    public void Interrupts_disturb_no_parse()
    {
        string text = "SELECT " + new string('(', 2000) + "1" + new string(')', 2000);
        int parsed = 0;
        int wrong = 0;
        bool isOver = false;
        Thread[] parsers = [.. Enumerable.Range(0, 6).Select(_ => Start(() =>
        {
            while (!Volatile.Read(ref isOver))
            {
                try
                {
                    LargeStack.s_start = null;
                    if (SyntaxTree.Parse(text).HasErrors)
                    {
                        Interlocked.Increment(ref wrong);
                    }

                    Interlocked.Increment(ref parsed);
                    Thread.Sleep(0);
                }
                catch (ThreadInterruptedException)
                {
                    // It belongs to this loop, not to the parse, which gives it back.
                }
            }
        }, 256 << 10))];
        long end = Environment.TickCount64 + 1500;
        while (Environment.TickCount64 < end)
        {
            Array.ForEach(parsers, static thread => thread.Interrupt());
            Thread.SpinWait(2000);
        }

        Volatile.Write(ref isOver, true);
        Assert.All(parsers, static thread => Assert.True(thread.Join(s_patience), "A parse never ends."));
        Assert.Equal(0, wrong);
        Assert.True(parsed > 10, $"{parsed} parses");
        Each_permit_comes_back();
    }

    /// <summary>
    /// An interrupt can also hit .NET while it waits for a lock of its own in the middle of a parse. Then the text is parsed once
    /// more, and the interrupt is there for whatever the caller waits for next.
    /// </summary>
    [Fact]
    public void An_interrupt_in_the_middle_of_a_parse_is_no_error_of_the_text()
    {
        string text = "SELECT " + new string('(', 4000) + "1" + new string(')', 4000);
        int starts = 0;
        bool isInterrupted = false;
        SyntaxTree tree = OnStack(256 << 10, () =>
        {
            SyntaxTree parsed = WithStart(thread =>
            {
                if (++starts == 1)
                {
                    throw new ThreadInterruptedException();
                }

                thread.UnsafeStart();
            }, () => SyntaxTree.Parse(text));
            isInterrupted = IsInterrupted();
            return parsed;
        });

        Assert.Equal(2, starts);
        Assert.Empty(tree.Diagnostics);
        Assert.True(isInterrupted);
    }

    /// <summary>The thread of a parse does not run the handlers of the caller's AsyncLocal values: they could wait for a permit.</summary>
    [Fact]
    public void The_thread_of_a_parse_runs_no_code_of_the_user()
    {
        int handlers = 0;
        var local = new AsyncLocal<int>(change => handlers += change.ThreadContextChanged && Thread.CurrentThread.Name == "Pg.Syntax large stack" ? 1 : 0) { Value = 1 };
        int seen = -1;

        LargeStack.TryRunParse(static () => { }, MB, CancellationToken.None);
        Assert.Equal(0, handlers);
        LargeStack.TryRun(() => seen = local.Value, MB);
        Assert.Equal(1, seen);          // the methods of a walker can expect it
    }

    // ---- What must never happen ----

    /// <summary>
    /// A mistake of the parser, or no memory: the caller gets a tree with the whole text and an error. (In the other tests such a
    /// mistake is an exception.)
    /// </summary>
    [Fact]
    public void An_exception_of_the_parser_becomes_a_diagnostic()
    {
        foreach (SqlParseMode mode in s_modes)
        {
            foreach (string text in (string[])["SELECT 1; SELECT (2", "", " -- a", "a\0b", "U&'a' UESCAPE '!' '", "\uD83D"])
            {
                SourceText source = SourceText.From("(" + text + ")");
                var span = new TextSpan(1, text.Length);
                SyntaxTree[] trees =
                [
                    Parser.MakeUnparsedTree(LexedText.LexOrTakeWhole(source, span, BackslashQuoteMode.SafeEncoding, default), mode, ParseOptions.Default, new InvalidOperationException("why")),
                    Parser.MakeUnparsedTree(LexedText.TakeWhole(source, span), mode, ParseOptions.Default, new InvalidOperationException("why")),
                ];
                foreach (SyntaxTree tree in trees)
                {
                    Assert.Null(TreeValidator.Check(tree, source.ToString()));
                    Assert.Null(TokenApiChecks.Check(tree));
                    Diagnostic error = Assert.Single(tree.Diagnostics);
                    Assert.Same(error, tree.FirstError);
                    Assert.Equal(("InternalError", DiagnosticSeverity.Error, false), (error.Id, error.Severity, error.IsPostgresCompatible));
                    Assert.Equal("System.InvalidOperationException: why", error.Detail);
                    Assert.Equal(span, ((SourceLocation)error.Location).Span);
                    Assert.Equal(span, tree.Span);
                }
            }
        }
    }

    /// <summary>
    /// The way through <see cref="SyntaxTree.Parse(string, ParseOptions?, CancellationToken)"/>: an exception that nobody expects, here of the
    /// start of a thread, does not come out.
    /// </summary>
    [Fact]
    public void No_exception_comes_out_of_a_parse()
    {
        string text = "SELECT " + new string('(', 4000) + "1" + new string(')', 4000);
        SyntaxTree tree = OnStack(256 << 10, () =>
        {
            SyntaxTree.s_catchesInternalErrors = true;
            return WithStart(static _ => throw new InvalidOperationException("why"), () => SyntaxTree.Parse(text));
        });

        Assert.Equal("System.InvalidOperationException: why", Assert.Single(tree.Diagnostics).Detail);
        Assert.Null(TreeValidator.Check(tree, text));

        // If the lexer fails again, the text is one token, up to the first U+0000.
        SourceText source = SourceText.From("(a b\0c)");
        LexedText whole = LexedText.LexOrTakeWhole(source, new TextSpan(1, 5), BackslashQuoteMode.SafeEncoding, default, static () => throw new InvalidOperationException());
        Assert.Equal([(1, 3), (4, 0)], whole.Tokens.Select(static token => (token.Start, token.Length)));
        Assert.Throws<OperationCanceledException>(() => LexedText.LexOrTakeWhole(source, new TextSpan(1, 5), BackslashQuoteMode.SafeEncoding, default, static () => throw new OperationCanceledException()));
    }

    // ---- The walker ----

    private sealed class CountingWalker : SqlSyntaxWalker
    {
        public int Nodes { get; private set; }

        public List<SyntaxNode> TooDeep { get; } = [];

        public HashSet<int> Threads { get; } = [];

        public override void DefaultVisit(SyntaxNode node)
        {
            Nodes++;
            Threads.Add(Environment.CurrentManagedThreadId);
            base.DefaultVisit(node);
        }

        protected override void VisitTooDeep(SyntaxNode node) => TooDeep.Add(node);
    }

    /// <summary>A walk needs the stack too. Without a thread it leaves out what is too deep, and says so.</summary>
    [Fact]
    public void A_walk_goes_as_deep_as_the_stack_allows()
    {
        string text = "SELECT 1" + string.Concat(Enumerable.Repeat(" + 1", 60_000)) + ", 2";
        foreach (int bytes in (int[])[0, 1, 2 * MB, 64 * MB])
        {
            SyntaxNode root = SyntaxTree.Parse(text, new ParseOptions { LargeStackSize = bytes }).Root;
            int expected = root.DescendantNodesAndSelf().Count();
            var walker = new CountingWalker();
            OnStack(512 << 10, () =>
            {
                walker.Visit(root);
                return root.SyntaxTree;
            });

            if (bytes == 0)
            {
                Assert.InRange(walker.TooDeep.Count, 1, 10);        // the long left side, and what stands beside it at that depth
                Assert.Equal(expected, walker.Nodes + walker.TooDeep.Sum(static node => node.DescendantNodesAndSelf().Count()));
                Assert.Single(walker.Threads);
            }
            else
            {
                Assert.Empty(walker.TooDeep);
                Assert.Equal(expected, walker.Nodes);
                Assert.True(walker.Threads.Count > (bytes <= 2 * MB ? 3 : 1), $"{walker.Threads.Count} threads");
            }
        }
    }

    // ---- Helpers ----

    /// <summary>What the tests wait for a thread that should end soon. A machine can be very busy; a mistake shows all the same.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(30);

    /// <summary>Starts a thread that does not keep the process alive if something goes wrong, and whose exceptions do not end it.</summary>
    private static Thread Start(Action work, int stack = MB)
    {
        var thread = new Thread(() => Record.Exception(work), stack) { IsBackground = true };
        thread.Start();
        return thread;
    }

    /// <summary>Runs the same work on some threads and waits for all of them. The first exception comes out.</summary>
    private static void RunThreads(int count, int stack, Action work)
    {
        Exception? failure = null;
        Thread[] threads = [.. Enumerable.Range(0, count).Select(_ => Start(() => failure = Record.Exception(work) ?? failure, stack))];
        Array.ForEach(threads, static thread => thread.Join());
        Assert.Null(failure);
    }

    private static bool IsInterrupted() => Record.Exception(static () => Thread.Sleep(1)) is ThreadInterruptedException;

    private static SyntaxTree OnStack(int bytes, Func<SyntaxTree> parse)
    {
        SyntaxTree? tree = null;
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() => { tree = parse(); }), bytes);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        return tree!;
    }

    /// <summary>Does the work with a starter of threads of its own. The switch belongs to the thread.</summary>
    private static SyntaxTree WithStart(Action<Thread> start, Func<SyntaxTree> parse)
    {
        LargeStack.s_start = start;
        try
        {
            return parse();
        }
        finally
        {
            LargeStack.s_start = null;
        }
    }

    /// <summary>Calls itself until .NET says that the stack is nearly used up, and then does the work.</summary>
    private static SyntaxTree WhenUsedUp(Func<SyntaxTree> parse)
    {
        Span<byte> space = stackalloc byte[512];
        space.Clear();
        SyntaxTree tree = System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack() ? WhenUsedUp(parse) : parse();
        GC.KeepAlive(space[0]);
        return tree;
    }
}
