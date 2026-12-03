using System.Diagnostics;
using System.Text;

namespace Pg.Syntax.Oracle;

/// <summary>
/// The PostgreSQL reference clone (<c>refs/postgresql</c>, or <c>PGO_PGREPO</c>), read through git only: files come
/// as blobs at a commit, so no working tree and no line-ending conversion is involved (oracle.md 4.1).
/// </summary>
public sealed class PgSource
{
    public PgSource(string repoRoot)
    {
        Clone = Environment.GetEnvironmentVariable("PGO_PGREPO") is { Length: > 0 } path ? path : Path.Combine(repoRoot, "refs", "postgresql");
        PinnedCommit = File.ReadAllText(Path.Combine(repoRoot, "vendor", "postgresql", "PG_COMMIT")).Trim();
    }

    /// <summary>The clone's directory.</summary>
    public string Clone { get; }

    /// <summary>The commit of <c>vendor/postgresql/PG_COMMIT</c>.</summary>
    public string PinnedCommit { get; }

    public bool Exists => Directory.Exists(Clone);

    /// <summary>Runs git in the clone and returns its standard output; a non-zero exit code throws.</summary>
    public byte[] Git(params string[] arguments)
    {
        (int exitCode, byte[] output, string error) = TryGit(arguments);
        return exitCode == 0
            ? output
            : throw new InvalidDataException($"git {string.Join(' ', arguments)} failed in {Clone} (exit code {exitCode}): {error.Trim()}");
    }

    public (int ExitCode, byte[] Output, string Error) TryGit(params string[] arguments)
    {
        if (!Exists)
        {
            throw new InvalidDataException($"The PostgreSQL clone {Clone} does not exist (set PGO_PGREPO to a clone that contains {PinnedCommit}).");
        }

        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add("-C");
        startInfo.ArgumentList.Add(Clone);
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("core.quotepath=off");
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("git failed to start.");
        process.StandardInput.Close();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        return (process.ExitCode, output.ToArray(), error.GetAwaiter().GetResult());
    }

    /// <summary>Git's standard output as text, without the trailing line break.</summary>
    public string GitText(params string[] arguments) => Encoding.UTF8.GetString(Git(arguments)).TrimEnd('\n', '\r');

    /// <summary>The bytes of a file at the pinned commit, or at <paramref name="commit"/>.</summary>
    public byte[] Show(string path, string? commit = null) => Git("show", $"{commit ?? PinnedCommit}:{path}");

    /// <summary>The bytes of many files at the pinned commit, through one <c>git cat-file --batch</c> process.</summary>
    public IReadOnlyList<byte[]> ShowMany(IReadOnlyList<string> paths)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in (string[])["-C", Clone, "cat-file", "--batch"])
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("git failed to start.");
        Task<string> error = process.StandardError.ReadToEndAsync();
        Task writer = Task.Run(() =>
        {
            using Stream input = process.StandardInput.BaseStream;
            foreach (string path in paths)
            {
                input.Write(Encoding.UTF8.GetBytes($"{PinnedCommit}:{path}\n"));
            }
        });

        // Per object: "<id> blob <size>\n", the bytes, "\n".
        Stream output = process.StandardOutput.BaseStream;
        var result = new List<byte[]>(paths.Count);
        var header = new List<byte>();
        foreach (string path in paths)
        {
            header.Clear();
            for (int b = output.ReadByte(); b != '\n'; b = output.ReadByte())
            {
                if (b < 0)
                {
                    throw new InvalidDataException($"git cat-file ended before {path}: {error.GetAwaiter().GetResult().Trim()}");
                }

                header.Add((byte)b);
            }

            string[] fields = Encoding.UTF8.GetString([.. header]).Split(' ');
            if (fields is not [_, "blob", string size])
            {
                throw new InvalidDataException($"{path} is no file at {PinnedCommit}: {string.Join(' ', fields)}");
            }

            byte[] content = new byte[int.Parse(size, System.Globalization.CultureInfo.InvariantCulture)];
            output.ReadExactly(content);
            output.ReadByte();
            result.Add(content);
        }

        writer.GetAwaiter().GetResult();
        process.WaitForExit();
        return result;
    }

    /// <summary>The id of a file's blob at a commit, or null if the file does not exist there.</summary>
    public string? BlobId(string commit, string path)
    {
        (int exitCode, byte[] output, _) = TryGit("rev-parse", "--verify", "--quiet", $"{commit}:{path}");
        return exitCode == 0 ? Encoding.UTF8.GetString(output).Trim() : null;
    }

    /// <summary>The files below the given paths at the pinned commit, sorted by path (ordinal).</summary>
    public IReadOnlyList<string> ListFiles(params string[] paths)
    {
        string[] files = Encoding.UTF8.GetString(Git(["ls-tree", "-r", "--name-only", "-z", PinnedCommit, "--", .. paths]))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        Array.Sort(files, StringComparer.Ordinal);
        return files;
    }
}
