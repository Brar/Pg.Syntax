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
        _ => Usage(),
    };
}
catch (UsageException e)
{
    Console.Error.WriteLine(e.Message);
    return Usage();
}
catch (Exception e) when (e is OracleUnavailableException or OracleCallException or InvalidDataException)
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
          parse [--mode m] [--trace] [--tree] [--lex] <sql>             show what the oracle says about one input
        """);
    return 64;
}
