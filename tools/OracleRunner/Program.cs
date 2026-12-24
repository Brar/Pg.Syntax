using System.Text;
using Pg.Syntax.Oracle;
using Pg.Syntax.Oracle.Commands;
using Pg.Syntax.Oracle.Hosting;

// OracleRunner: the driver of the PostgreSQL parse oracle (docs/design/oracle.md 3.5).
//   dotnet run --project tools/OracleRunner -- <command> [arguments]
Console.OutputEncoding = new UTF8Encoding(false);
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var arguments = new Arguments(args);
string repoRoot = OracleHost.FindRepoRoot();
var context = new CommandContext(repoRoot, OracleHost.Create(repoRoot), arguments, cancellation.Token);
try
{
    return arguments.Next() switch
    {
        "oracle" => await OracleCommands.RunAsync(context),
        "grammar" => await GrammarCommands.RunAsync(context),
        "parse" => await AdHocCommands.ParseAsync(context),
        "drift" => DriftCommand.Run(context),
        "generate" => await GenerateCommands.RunAsync(context),
        "fuzz" => await FuzzCommand.RunAsync(context),
        "adopt" => await AdoptCommand.RunAsync(context),
        "bench" => await BenchCommand.RunAsync(context),
        "extract" => await ExtractCommand.RunAsync(context),
        "vectors" => await VectorsCommand.RunAsync(context),
        "trace" => await TraceCommand.RunAsync(context),
        "report" => ReportCommand.Run(context),
        "record" => await RecordCommands.RecordAsync(context),
        "verify" => await RecordCommands.VerifyAsync(context),
        _ => Usage(),
    };
}
catch (UsageException e)
{
    Console.Error.WriteLine(e.Message);
    return Usage();
}
catch (Exception e) when (e is OracleUnavailableException or OracleCallException or InvalidDataException or Pg.Syntax.Oracle.Recording.OracleSelfCheckException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
    return 130;
}

static int Usage()
{
    Console.Error.WriteLine(
        """
        Usage: OracleRunner <command>
          oracle build [--variant oracle|capture|trace|all] [--force]   build, initdb and self-test (tools/oracle/build.sh)
          oracle start|stop|status [--variant v]                        control the server
          oracle capture [suite...]                                     run PostgreSQL's test suites on the capture build
          grammar import                                                import the oracle build's grammar into GrammarTools
          grammar facts                                                 print the established facts of the committed grammar
          grammar report [--out dir]                                    write the analysis reports (default artifacts/grammar)
          grammar validate                                              check the coverage sentences and the grammar oracle on the real oracle
          grammar tune                                                  find the rules each coverage sentence must avoid (coverage-bans.tsv)
          grammar suites [--only lrstates|keywords|depth] [--offline]   generate the suites and check them on the real oracle
          grammar milestones                                            derive every nonterminal's milestone from the seeds (milestones.tsv)
          parse [--mode m] [--trace] [--tree] [--lex] [--plpgsql] <sql> show what the oracle says about one input
          extract [capture|deparse|static ...]                          record the natural corpus: the capture and the static sources
          generate [coverage|lrstates|keywords|depth|actions|mutants]   record the generated suites as golden files (generated/, fuzz/)
          fuzz lexer [--seed s] [--count n] [--record n]                compare the lexer with PostgreSQL on random inputs (fuzz/lexer.pgo)
          fuzz lexer --keywords plpgsql [--seed s] [--count n]          the same over PL/pgSQL's reserved keywords, as pl_scanner.c lexes
          fuzz parser [--seed s] [--count n]                            compare the parser with PostgreSQL on random walks and token mutants
          fuzz equivalence [--seed s] [--count n]                       ask PostgreSQL whether texts that the library calls equivalent have the same parse tree
          fuzz parser --inputs <file>                                   the same on inputs from a file: per line a mode (0 to 5), a tab, the text
          adopt <file>                                                  record inputs on which the parser once differed (regressions.pgo)
          bench [--passes n]                                            throughput on the natural corpus: PostgreSQL's raw_parser, the lexer (-c Release)
          vectors                                                       record the documents' test vectors and compare them with the oracle
          trace                                                         from the trace build: structural trace data, gate sets, rule coverage
          report [--update-baseline]                                    corpus statistics, and the ratchet against report-baseline.json
          record [--source folder]                                      ask the oracle again and rewrite the golden files
          verify [--sample n] [--seed s] [--all]                        ask the oracle again and fail on any difference
          drift [--no-fetch] [--branch b]                            has upstream changed a file the parser is ported from?
        """);
    return 64;
}
