using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Oracle.Commands;

/// <summary><c>oracle build|start|stop|status|capture</c>: thin wrappers around the scripts of tools/oracle.</summary>
public static class OracleCommands
{
    public static async Task<int> RunAsync(CommandContext context)
    {
        string? command = context.Arguments.Next();
        switch (command)
        {
            case "build":
                bool force = context.Arguments.Flag("force");
                string variantName = context.Arguments.Option("variant") ?? "oracle";
                context.Arguments.End();
                OracleVariant[] variants = variantName switch
                {
                    "all" => [OracleVariant.Oracle, OracleVariant.Trace, OracleVariant.Capture],
                    "oracle" => [OracleVariant.Oracle],
                    "trace" => [OracleVariant.Trace],
                    "capture" => [OracleVariant.Capture],
                    _ => throw new UsageException($"Unknown variant '{variantName}'."),
                };
                foreach (OracleVariant variant in variants)
                {
                    int code = await RunScriptAsync(context, "build.sh", variant, force ? ["--force"] : []);
                    if (code != 0)
                    {
                        Console.Error.WriteLine($"The {OracleHostBase.VariantName(variant)} build failed with exit code {code}. Logs: $PGO_HOME/{OracleHostBase.VariantName(variant)}/log.");
                        return code;
                    }
                }

                return 0;
            case "start" or "stop" or "status":
                OracleVariant single = context.Variant();
                context.Arguments.End();
                return await RunScriptAsync(context, "oracle.sh", single, [command]);
            case "capture":
                return await RunScriptAsync(context, "capture.sh", OracleVariant.Capture, context.Arguments.Remaining());
            default:
                throw new UsageException("oracle needs build, start, stop, status or capture.");
        }
    }

    private static async Task<int> RunScriptAsync(CommandContext context, string script, OracleVariant variant, IReadOnlyList<string> arguments)
    {
        using Stream output = Console.OpenStandardOutput();
        OracleRunResult result = await context.Host.RunAsync(script, variant, arguments, output, context.CancellationToken);
        Console.Error.Write(result.StandardError);
        return result.ExitCode;
    }
}

/// <summary><c>parse</c>: what the oracle says about one input, for looking things up while porting.</summary>
public static class AdHocCommands
{
    public static async Task<int> ParseAsync(CommandContext context)
    {
        RawParseMode mode = context.Arguments.Option("mode") switch
        {
            null or "sql" => RawParseMode.Default,
            "type" => RawParseMode.TypeName,
            "expr" => RawParseMode.PlpgsqlExpr,
            "assign1" => RawParseMode.PlpgsqlAssign1,
            "assign2" => RawParseMode.PlpgsqlAssign2,
            "assign3" => RawParseMode.PlpgsqlAssign3,
            string other => throw new UsageException($"Unknown mode '{other}': sql, type, expr, assign1, assign2 or assign3."),
        };
        bool trace = context.Arguments.Flag("trace");
        bool tree = context.Arguments.Flag("tree");
        bool lex = context.Arguments.Flag("lex");
        bool plpgsql = context.Arguments.Flag("plpgsql");
        string sql = context.Arguments.Next() ?? throw new UsageException("parse needs the SQL text.");
        context.Arguments.End();

        var client = new OracleClient(context.Host, context.RepoRoot);
        OracleInput[] inputs = [new(sql, mode)];
        ParseRow row = (await client.ParseAsync(inputs, tree ? 2 : 0, cancellationToken: context.CancellationToken))[0];
        if (row.Ok is null)
        {
            Console.WriteLine("not representable: " + row.Message);
            return 0;
        }

        Console.WriteLine(row.Ok.Value
            ? "ok       " + row.Statements
            : $"error    {row.SqlState} at {row.CursorPos}: {row.Message}");
        Print("detail   ", row.Detail);
        Print("hint     ", row.Hint);
        Print("source   ", row.ErrorSource);
        Print("notices  ", row.Notices?.TrimEnd('\n').Replace("\n", "\n         ", StringComparison.Ordinal));
        Print("tree     ", row.Tree ?? row.TreeError);

        // The parser on the same text, with the notices and the first error in one form for both.
        string ours = ParserProbe.Describe(sql, (int)mode, BackslashQuoteSetting.SafeEncoding);
        Console.WriteLine(ours == FuzzParserCommand.Describe(row) ? "parser   the same" : "parser   DIFFERS: " + ours.TrimEnd('\n').Replace("\n", "\n         ", StringComparison.Ordinal));
        if (row.InternalPos is not (null or 0))
        {
            Console.WriteLine($"ORACLE FAILURE: internalpos is {row.InternalPos}");
        }

        if (lex)
        {
            LexRow dump = (await client.LexAsync(inputs, cancellationToken: context.CancellationToken))[0];
            Console.WriteLine("core tokens:\n" + dump.Core);
            Console.WriteLine("base tokens:\n" + dump.Base);
        }

        if (plpgsql)
        {
            LexRow dump = (await client.LexPlpgsqlAsync(inputs, cancellationToken: context.CancellationToken))[0];
            Console.WriteLine("core tokens over PL/pgSQL's reserved keywords:\n" + dump.Core);
        }

        if (trace)
        {
            TraceRow traced = (await client.TraceAsync(inputs, cancellationToken: context.CancellationToken))[0];
            Console.WriteLine("trace:\n" + traced.Trace);
        }

        return 0;

        static void Print(string label, string? value)
        {
            if (value is not null)
            {
                Console.WriteLine(label + value);
            }
        }
    }
}
