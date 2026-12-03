using System.Globalization;
using System.Text;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Recording;

/// <summary>
/// The committed golden files: <c>tests/Pg.Syntax.Tests/Oracle</c> with <c>manifest.tsv</c>. Only OracleRunner
/// writes here (plan). Files are rewritten only when their bytes change, and the uncommitted sidecars with the
/// full error sources go to <c>artifacts/oracle/errsource</c> (oracle.md 5.1).
/// </summary>
public sealed class CorpusStore
{
    private readonly string _sidecars;
    private readonly PgoManifest _manifest;

    public CorpusStore(string repoRoot, PgoStamp stamp)
    {
        Root = RootOf(repoRoot);
        _sidecars = Path.Combine(repoRoot, "artifacts", "oracle", "errsource");
        Stamp = stamp;
        string manifestPath = Path.Combine(Root, PgoManifest.FileName);
        PgoManifest? existing = File.Exists(manifestPath) ? PgoManifest.Parse(File.ReadAllBytes(manifestPath)) : null;
        if (existing is not null && existing.Stamp != stamp && existing.Files.Count > 0)
        {
            StaleFiles = [.. existing.Files.Keys];
        }

        _manifest = new PgoManifest { Stamp = stamp, Files = existing?.Files ?? new(StringComparer.Ordinal) };
    }

    public static string RootOf(string repoRoot) => Path.Combine(repoRoot, "tests", "Pg.Syntax.Tests", "Oracle");

    public string Root { get; }

    public PgoStamp Stamp { get; }

    /// <summary>
    /// Files recorded by another build, if the manifest names one: <see cref="Save"/> refuses to mix stamps, so
    /// every one of them must be written again in this run (oracle.md 5.4).
    /// </summary>
    public IReadOnlyCollection<string> StaleFiles { get; private set; } = [];

    public int FilesWritten { get; private set; }

    public int FilesUnchanged { get; private set; }

    /// <summary>The golden files below a folder (or all), as paths relative to the root with forward slashes.</summary>
    public IReadOnlyList<string> List(string prefix = "") =>
        [.. _manifest.Files.Keys.Where(path => path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(".pgo", StringComparison.Ordinal))];

    public PgoFile Read(string relativePath) => PgoFile.Parse(File.ReadAllBytes(FullPath(relativePath)), relativePath);

    /// <summary>Writes a golden file from recorded inputs, with its sidecar.</summary>
    public void Write(string relativePath, string source, IReadOnlyList<Recorded> recorded)
    {
        var file = new PgoFile { Source = source, Stamp = Stamp, Records = [.. recorded.Select(static r => r.Record)] };
        WriteBytes(relativePath, file.ToBytes(), file.Records.Count);

        string sidecar = Path.Combine(_sidecars, relativePath.Replace('/', Path.DirectorySeparatorChar) + ".tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(sidecar)!);
        var text = new StringBuilder();
        foreach (Recorded r in recorded)
        {
            if (r.ErrorSource is not null)
            {
                text.Append(r.Record.Id).Append('\t').Append(r.ErrorSource).Append('\t')
                    .Append(r.End is { } end ? string.Create(CultureInfo.InvariantCulture, $"state {end.State} rule {end.RaisingRule}") : "").Append('\n');
            }
        }

        File.WriteAllText(sidecar, text.ToString(), new UTF8Encoding(false));
    }

    /// <summary>Writes another committed file of the corpus, such as a <c>.seq</c> file; lines are counted as its records.</summary>
    public void WriteText(string relativePath, string content) =>
        WriteBytes(relativePath, BatchFormat.StrictUtf8.GetBytes(content), content.AsSpan().Count('\n'));

    private void WriteBytes(string relativePath, byte[] bytes, int records)
    {
        if (relativePath.Contains('\\', StringComparison.Ordinal) || relativePath.Length == 0 || relativePath[0] == '/' || relativePath.Split('/').Contains(".."))
        {
            throw new ArgumentException($"'{relativePath}' is no relative path with forward slashes.", nameof(relativePath));
        }

        string path = FullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            FilesUnchanged++;
        }
        else
        {
            File.WriteAllBytes(path, bytes);
            FilesWritten++;
        }

        _manifest.Files[relativePath] = (PgoManifest.Sha256Hex(bytes), records);
        StaleFiles = [.. StaleFiles.Where(stale => stale != relativePath)];
    }

    /// <summary>
    /// Removes the files below a folder, with the given extension, that this run did not write: their source no
    /// longer exists.
    /// </summary>
    public int RemoveOthers(string prefix, IReadOnlySet<string> written, string extension)
    {
        int removed = 0;
        foreach (string path in _manifest.Files.Keys.Where(path =>
            path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(extension, StringComparison.Ordinal) && !written.Contains(path)).ToArray())
        {
            File.Delete(FullPath(path));
            _manifest.Files.Remove(path);
            StaleFiles = [.. StaleFiles.Where(stale => stale != path)];
            removed++;
        }

        return removed;
    }

    /// <summary>Writes the manifest. Fails if files of another build would remain next to the new ones.</summary>
    public void Save()
    {
        if (StaleFiles.Count > 0)
        {
            throw new InvalidDataException(
                $"{StaleFiles.Count} golden file(s) were recorded by another build ({string.Join(", ", StaleFiles.Take(3))}…). "
                + "A change of the pin re-records everything: run `OracleRunner record`.");
        }

        string path = Path.Combine(Root, PgoManifest.FileName);
        byte[] bytes = _manifest.ToBytes();
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            Directory.CreateDirectory(Root);
            File.WriteAllBytes(path, bytes);
        }
    }

    private string FullPath(string relativePath) => Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
