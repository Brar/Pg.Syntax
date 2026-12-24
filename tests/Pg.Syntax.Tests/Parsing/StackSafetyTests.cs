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
    /// nest each recursive rule of gram.y as deeply as PostgreSQL allows, and one level deeper. (Measured on 2026-12-24 for 64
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
        Thread[] threads =
        [
            .. Enumerable.Range(0, IntPtr.Size == 4 ? 2 : 4).Select(_ => new Thread(
                () =>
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
                },
                LargeStack.DefaultBytes / share)),
        ];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());

        Assert.True(failures.IsEmpty, $"{failures.Count} texts:\n" + string.Join('\n', failures.Take(10)));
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
        Assert.Equal(["SyntaxError", "StatementTooDeep"], tree.Diagnostics.Select(static diagnostic => diagnostic.Id));
        Diagnostic error = tree.Diagnostics[1];
        Assert.Equal((DiagnosticSeverity.Error, false, null), (error.Severity, error.IsPostgresCompatible, error.SqlState));
        Assert.InRange(((SourceLocation)error.Location).Span.Start, 10 + (40 * open.Length), 10 + (2990 * open.Length));
        Assert.Equal("SyntaxError", tree.FirstError!.Id);       // what PostgreSQL says if it accepts the deep statement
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
                if (tree.Diagnostics.Any(static diagnostic => diagnostic.Id == "StatementTooDeep"))
                {
                    Interlocked.Increment(ref tooDeep);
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
        int free = LargeStack.FreePermits;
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
        Assert.True(free <= LargeStack.PermitCount);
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
    /// As many parses as there are permits hold one, and each starts another parse on a large stack: nobody waits for a permit
    /// while holding one. More of them wait for their turn, and can be cancelled meanwhile.
    /// </summary>
    [Fact]
    public void Nobody_waits_for_a_permit_while_holding_one()
    {
        using var isFull = new CountdownEvent(LargeStack.PermitCount);
        using var go = new ManualResetEventSlim();
        int nested = 0;
        Thread[] holders =
        [
            .. Enumerable.Range(0, LargeStack.PermitCount).Select(_ => new Thread(() => LargeStack.TryRunParse(
                () =>
                {
                    isFull.Signal();
                    go.Wait();
                    LargeStack.TryRunParse(() => Interlocked.Increment(ref nested), MB, CancellationToken.None);
                    LargeStack.TryRun(() => LargeStack.TryRunParse(() => Interlocked.Increment(ref nested), MB, CancellationToken.None), MB);
                }, MB, CancellationToken.None))),
        ];
        Array.ForEach(holders, static thread => thread.Start());
        Assert.True(isFull.Wait(TimeSpan.FromSeconds(60)));

        using var source = new CancellationTokenSource();
        Exception? caught = null;
        bool hasRun = false;
        var waiting = new Thread(() => caught = Record.Exception(() => { LargeStack.TryRunParse(() => hasRun = true, MB, source.Token); }));
        waiting.Start();
        Assert.False(waiting.Join(100));
        source.Cancel();
        Assert.True(waiting.Join(TimeSpan.FromSeconds(60)));
        Assert.Equal(source.Token, Assert.IsType<OperationCanceledException>(caught, exactMatch: false).CancellationToken);
        Assert.False(hasRun);

        // Work of the user takes no permit, so it runs meanwhile.
        Assert.True(LargeStack.TryRun(static () => { }, MB));
        go.Set();
        Assert.All(holders, static thread => Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "A parse in a parse waits forever."));
        Assert.Equal(2 * LargeStack.PermitCount, nested);
    }

    /// <summary>An interrupt does not leave a worker behind that still writes to the tokens, and it is not lost.</summary>
    [Fact]
    public void An_interrupted_caller_waits_for_the_end()
    {
        bool isDone = false;
        bool wasDone = false;
        bool isInterrupted = false;
        using var started = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var caller = new Thread(() =>
        {
            LargeStack.TryRunParse(() =>
            {
                started.Set();
                go.Wait();
                isDone = true;
            }, MB, CancellationToken.None);
            wasDone = isDone;
            isInterrupted = Record.Exception(static () => Thread.Sleep(1)) is ThreadInterruptedException;
        });
        caller.Start();
        started.Wait();
        caller.Interrupt();
        Assert.False(caller.Join(100));
        go.Set();
        Assert.True(caller.Join(TimeSpan.FromSeconds(60)));
        Assert.True(wasDone);
        Assert.True(isInterrupted);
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
