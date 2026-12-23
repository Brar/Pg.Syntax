using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Lexing;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// The parser against bison's automaton on random sentences (<see cref="RandomWalks"/>): the same outcome, the same
/// token of a syntax error, the same steps (<see cref="BisonModel.Agrees"/>), and a tree with the shape of bison's parse
/// (<see cref="TreeShape"/>). No oracle is needed. The grammar
/// oracle runs no actions, so where the parser says that an action raised, only the steps before it are compared
/// and that bison reduces a rule there whose action can raise.
/// </summary>
/// <remarks>
/// <c>PGSYNTAX_FUZZ_SEED</c> and <c>PGSYNTAX_FUZZ_COUNT</c> choose another campaign; the default one is fixed, so a
/// failure is the same on every machine. What differs is written to artifacts/parser-spike/_walks.txt.
/// </remarks>
public class ParserModelTests
{
    private const int MaxProblems = 20_000;

    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    [Fact]
    public void On_random_walks_the_parser_does_what_bison_does()
    {
        var walks = new RandomWalks(GrammarData.Grammar, GrammarData.Automaton);
        var problems = new ConcurrentDictionary<int, string>();
        int found = 0;
        int accepted = 0;
        int raised = 0;
        Parallel.ForEach(
            Partitioner.Create(0, s_count, 1000),
            static () => (Model: new BisonModel(), Steps: new List<LrStep>(), Shape: new TreeShape(), Accepted: 0, Raised: 0),
            (range, _, local) =>
            {
                for (int i = range.Item1; i < range.Item2 && Volatile.Read(ref found) < MaxProblems; i++)
                {
                    Sentence sentence = walks.Generate(s_seed, i);
                    string text = walks.Realize(sentence, s_seed, i);
                    if (Difference(local.Model, local.Steps, local.Shape, text, (SqlParseMode)sentence.Mode, out bool isAccepted, out bool isRaised) is string difference)
                    {
                        Interlocked.Increment(ref found);
                        problems[i] = $"WrongSteps {(SqlParseMode)sentence.Mode}: {text}\n    {difference}";
                    }

                    local.Accepted += isAccepted ? 1 : 0;
                    local.Raised += isRaised ? 1 : 0;
                }

                return local;
            },
            local =>
            {
                Interlocked.Add(ref accepted, local.Accepted);
                Interlocked.Add(ref raised, local.Raised);
            });

        string directory = RepositoryRoot.Combine("artifacts", "parser-spike");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "_walks.txt"),
            string.Create(CultureInfo.InvariantCulture, $"seed {s_seed}, {s_count} walks from {walks.StartCount} states: {accepted} accepted, {raised} with an action's error, {problems.Count} differ\n")
            + string.Join('\n', problems.OrderBy(static pair => pair.Key).Select(static pair => pair.Value)) + "\n",
            new UTF8Encoding(false));
        Assert.True(
            problems.IsEmpty,
            $"Seed {s_seed}: on {problems.Count} of {s_count} walks the parser and bison differ.\n" + string.Join("\n", problems.Values.OrderBy(static problem => problem.Length).Take(8)));

        // The campaign is worth its time: many walks are whole statements.
        Assert.InRange(accepted, s_count / 50, s_count);
    }

    /// <summary>
    /// The same where bison's stack runs out: a walk of the default mode inside SQL function bodies, nested so deep
    /// that the 10,000th entry falls into the walk. Which push it is, and whether bison had read the next token
    /// then, decides the error.
    /// </summary>
    [Fact]
    public void Where_bisons_stack_runs_out_the_parser_says_so_at_the_same_token()
    {
        int count = s_count / 40;       // each text is long
        var walks = new RandomWalks(GrammarData.Grammar, GrammarData.Automaton);
        var problems = new ConcurrentBag<string>();
        int exhausted = 0;
        Parallel.For(
            0,
            count,
            static () => (Model: new BisonModel(), Steps: new List<LrStep>(), Shape: new TreeShape()),
            (i, loop, local) =>
            {
                Sentence sentence = walks.Generate(s_seed, i);
                if (sentence.Mode == 0 && problems.Count < 100)
                {
                    string walk = walks.Realize(sentence, s_seed, i);
                    int peak = local.Model.Run(LexedText.Lex(walk), SqlParseMode.Default, static _ => false).PeakHeight;
                    string text = string.Concat(RandomWalks.NestStatement(LalrLimit - (i % peak)).Select(static part => new StringBuilder().Insert(0, part.Text, part.Count))) + walk;
                    if (Difference(local.Model, local.Steps, local.Shape, text, SqlParseMode.Default, out _, out _) is string difference)
                    {
                        problems.Add($"{LalrLimit - (i % peak)}: {walk}\n    {difference}");
                    }

                    if (local.Steps.Count > 0 && local.Steps[^1].Height == LalrLimit)
                    {
                        Interlocked.Increment(ref exhausted);
                    }
                }

                return local;
            },
            static _ => { });
        Assert.True(problems.IsEmpty, $"Seed {s_seed}: the parser and bison differ at the stack limit.\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(8)));
        Assert.InRange(exhausted, count / 3, count);
    }

    /// <summary>YYMAXDEPTH.</summary>
    private const int LalrLimit = 10_000;

    private static string? Difference(BisonModel model, List<LrStep> steps, TreeShape shape, string text, SqlParseMode mode, out bool isAccepted, out bool isRaised)
    {
        LexedText lexed = LexedText.Lex(text);
        LalrResult result = model.Run(lexed, mode, static rule => GrammarData.Grammar.Rules[rule].CanRaise);
        steps.Clear();
        ParseOutcome outcome = Parser.Parse(lexed, mode, steps, out SyntaxTree tree);
        isAccepted = outcome.IsAccepted;
        isRaised = steps.Count > 0 && steps[^1].Kind == LrStepKind.Raise;
        if (outcome.Unsupported is string what)
        {
            return "the parser does not implement " + what;
        }

        if (!isRaised)
        {
            // A walk's text is ASCII, so a cursor position is an index plus 1.
            string theirs = result.Outcome == LalrOutcome.Accepted ? "accepted"
                : result.Outcome == LalrOutcome.Incomplete ? LexerError(LexMessages.Render(lexed, lexed.FirstError!.Value))
                : string.Create(CultureInfo.InvariantCulture, $"{(result.Outcome == LalrOutcome.Exhausted ? "memory exhausted" : "syntax error")} at {lexed.Tokens[model.TokenOfResult].Start + 1}");
            string ours = outcome.FirstError is not RenderedDiagnostic error ? "accepted"
                : result.Outcome == LalrOutcome.Incomplete ? LexerError(error)
                : string.Create(CultureInfo.InvariantCulture, $"{(error.Message.StartsWith("syntax error", StringComparison.Ordinal) ? "syntax error" : error.Message.StartsWith("memory exhausted", StringComparison.Ordinal) ? "memory exhausted" : error.Message)} at {error.CursorPosition}");
            if (theirs != ours)
            {
                return $"PostgreSQL: {theirs}; the parser: {ours}";
            }
        }

        return !model.Agrees(steps, out string detail) ? detail
            : TreeValidator.Check(tree, text) ?? (isRaised ? null : shape.Check(tree, model.Reductions, isAccepted)) ?? RecoveryChecks.Compare(text, tree);

        static string LexerError(RenderedDiagnostic error) => string.Create(CultureInfo.InvariantCulture, $"{error.SqlState} at {error.CursorPosition}: {error.Message}");
    }
}
