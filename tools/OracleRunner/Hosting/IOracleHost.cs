using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Pg.Syntax.Oracle.Hosting;

/// <summary>The oracle builds of tools/oracle/build.sh (oracle.md 1.1).</summary>
public enum OracleVariant
{
    /// <summary>PostgreSQL at the pinned commit, unpatched: the ground truth.</summary>
    Oracle,

    /// <summary>With the raw_parser hook that records every input: the corpus source.</summary>
    Capture,

    /// <summary>With bison's YYDEBUG trace: reductions and stack heights.</summary>
    Trace,
}

/// <summary>The result of one script run.</summary>
/// <param name="ExitCode">
/// oracle.sh: 0 ok, 2 connection lost during the query (possibly a backend crash), 3 SQL error, 4 not built,
/// 5 cannot start or connect, 64 usage. Any other code is an infrastructure failure.
/// </param>
public readonly record struct OracleRunResult(int ExitCode, string StandardError)
{
    /// <summary>The PID of the backend that ran the query, which oracle.sh prints first on stderr; 0 if absent.</summary>
    public int BackendPid
    {
        get
        {
            const string Marker = "pgo-backend-pid ";
            int start = StandardError.IndexOf(Marker, StringComparison.Ordinal);
            if (start < 0)
            {
                return 0;
            }

            ReadOnlySpan<char> rest = StandardError.AsSpan(start + Marker.Length);
            int end = rest.IndexOfAnyExcept("0123456789");
            return int.TryParse(end < 0 ? rest : rest[..end], NumberStyles.None, CultureInfo.InvariantCulture, out int pid) ? pid : 0;
        }
    }
}

/// <summary>The oracle could not be reached or is not built.</summary>
public sealed class OracleUnavailableException(int exitCode, string message)
    : Exception($"The oracle is not available (exit code {exitCode}): {message.Trim()}")
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>Where the oracle's scripts run: in WSL on this machine, or directly on Linux (CI).</summary>
public interface IOracleHost
{
    /// <summary>The path under which the oracle side sees a file of this checkout.</summary>
    string ToOraclePath(string localPath);

    /// <summary>Runs <c>tools/oracle/&lt;script&gt;</c> with the arguments and copies its standard output, as bytes.</summary>
    Task<OracleRunResult> RunAsync(string script, OracleVariant variant, IReadOnlyList<string> arguments, Stream standardOutput, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the server once and keeps the host alive until the returned object is disposed, so that the calls of
    /// a run do not meet a stopped WSL distro (oracle.md 3.1).
    /// </summary>
    Task<IAsyncDisposable> BeginRunAsync(OracleVariant variant, CancellationToken cancellationToken);
}

/// <summary>Shared process handling of the hosts.</summary>
public abstract class OracleHostBase(string repoRoot) : IOracleHost
{
    public string RepoRoot { get; } = repoRoot;

    public abstract string ToOraclePath(string localPath);

    /// <summary>The program and the leading arguments that run a script of tools/oracle.</summary>
    protected abstract ProcessStartInfo CreateStartInfo(string script);

    /// <summary>Hands the variant to the script's environment.</summary>
    protected abstract void SetVariant(ProcessStartInfo startInfo, string variant);

    public async Task<OracleRunResult> RunAsync(
        string script, OracleVariant variant, IReadOnlyList<string> arguments, Stream standardOutput, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = CreateStartInfo(script);
        startInfo.UseShellExecute = false;
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.StandardErrorEncoding = Encoding.UTF8;
        SetVariant(startInfo, VariantName(variant));
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{startInfo.FileName} failed to start.");
        try
        {
            process.StandardInput.Close();
            Task<string> standardError = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.StandardOutput.BaseStream.CopyToAsync(standardOutput, cancellationToken).ConfigureAwait(false);   // raw bytes
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new OracleRunResult(process.ExitCode, await standardError.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            throw;
        }
    }

    public virtual async Task<IAsyncDisposable> BeginRunAsync(OracleVariant variant, CancellationToken cancellationToken)
    {
        OracleRunResult result = await RunAsync("oracle.sh", variant, ["start"], Stream.Null, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? new Nothing() : throw new OracleUnavailableException(result.ExitCode, result.StandardError);
    }

    public static string VariantName(OracleVariant variant) => variant switch
    {
        OracleVariant.Oracle => "oracle",
        OracleVariant.Capture => "capture",
        OracleVariant.Trace => "trace",
        _ => throw new ArgumentOutOfRangeException(nameof(variant)),
    };

    private sealed class Nothing : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Runs the scripts in a WSL distro of this machine.</summary>
/// <remarks>
/// Always <c>wsl.exe --exec</c> with an argument list: without <c>--exec</c> a Linux shell re-parses the command
/// line. <c>WSL_UTF8=1</c> makes wsl.exe's own messages UTF-8 (oracle.md 3.1).
/// </remarks>
public sealed class WslOracleHost(string distro, string repoRoot) : OracleHostBase(repoRoot)
{
    public string Distro { get; } = distro;

    /// <summary><c>C:\x\y</c> becomes <c>/mnt/c/x/y</c> (the default automount root).</summary>
    public override string ToOraclePath(string localPath)
    {
        string full = Path.GetFullPath(localPath);
        return full.Length >= 3 && full[1] == ':'
            ? "/mnt/" + char.ToLowerInvariant(full[0]) + full[2..].Replace('\\', '/')
            : throw new ArgumentException($"'{localPath}' is not on a drive that WSL mounts.", nameof(localPath));
    }

    protected override ProcessStartInfo CreateStartInfo(string script)
    {
        var startInfo = new ProcessStartInfo("wsl.exe");
        startInfo.Environment["WSL_UTF8"] = "1";
        foreach (string argument in (string[])["-d", Distro, "--exec", "/bin/bash", ToOraclePath(Path.Combine(RepoRoot, "tools", "oracle", script))])
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    protected override void SetVariant(ProcessStartInfo startInfo, string variant)
    {
        // WSLENV names the Windows variables that wsl.exe hands to the Linux process.
        startInfo.Environment["PGO_VARIANT"] = variant;
        string? forwarded = startInfo.Environment.TryGetValue("WSLENV", out string? existing) ? existing : null;
        string names = string.IsNullOrEmpty(forwarded) ? "PGO_VARIANT" : forwarded + ":PGO_VARIANT";

        // The PostgreSQL clone, if it is not refs/postgresql (a CI runner): /p translates the path for Linux.
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PGO_PGREPO")))
        {
            names += ":PGO_PGREPO/p";
        }

        startInfo.Environment["WSLENV"] = names;
    }

    public override async Task<IAsyncDisposable> BeginRunAsync(OracleVariant variant, CancellationToken cancellationToken)
    {
        // WSL stops a distro to which no wsl.exe is attached, and with it the postmaster.
        var startInfo = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, RedirectStandardInput = true };
        foreach (string argument in (string[])["-d", Distro, "--exec", "/bin/sleep", "infinity"])
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process keepAlive = Process.Start(startInfo) ?? throw new InvalidOperationException("wsl.exe failed to start.");
        try
        {
            await base.BeginRunAsync(variant, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            keepAlive.Kill();
            keepAlive.Dispose();
            throw;
        }

        return new KeepAlive(keepAlive);
    }

    private sealed class KeepAlive(Process process) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            process.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Runs the scripts directly with bash, for Linux machines such as CI runners.</summary>
public sealed class LocalLinuxHost(string repoRoot) : OracleHostBase(repoRoot)
{
    public override string ToOraclePath(string localPath) => Path.GetFullPath(localPath);

    protected override ProcessStartInfo CreateStartInfo(string script)
    {
        var startInfo = new ProcessStartInfo("/bin/bash");
        startInfo.ArgumentList.Add(Path.Combine(RepoRoot, "tools", "oracle", script));
        return startInfo;
    }

    protected override void SetVariant(ProcessStartInfo startInfo, string variant) => startInfo.Environment["PGO_VARIANT"] = variant;
}

/// <summary>Chooses the host for this machine.</summary>
public static class OracleHost
{
    /// <summary>The WSL distro: <c>PGO_WSL_DISTRO</c>, by default <c>Ubuntu-26.04</c> (plan: Verification 1).</summary>
    public static string Distro => Environment.GetEnvironmentVariable("PGO_WSL_DISTRO") is { Length: > 0 } distro ? distro : "Ubuntu-26.04";

    public static IOracleHost Create(string repoRoot) =>
        OperatingSystem.IsWindows() ? new WslOracleHost(Distro, repoRoot) : new LocalLinuxHost(repoRoot);

    /// <summary>The checkout that contains the running tool: the nearest parent directory with Pg.Syntax.slnx.</summary>
    public static string FindRepoRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Pg.Syntax.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Pg.Syntax.slnx was not found above " + AppContext.BaseDirectory + ".");
    }
}
