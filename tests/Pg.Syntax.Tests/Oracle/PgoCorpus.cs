using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>
/// The committed golden files (oracle.md 5.3): what real PostgreSQL said about every input of the corpus. The
/// tests read them from the repository, like the vendored files, and never need the oracle. A file is only
/// handed out if it has the hash the manifest records, so a golden file changed by hand fails every test that
/// uses it.
/// </summary>
internal static class PgoCorpus
{
    /// <summary>The folder of the golden files.</summary>
    public static string Root { get; } = RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Oracle");

    private static readonly Lazy<PgoManifest> s_manifest = new(static () => PgoManifest.Parse(File.ReadAllBytes(Path.Combine(Root, PgoManifest.FileName))));

    public static PgoManifest Manifest => s_manifest.Value;

    /// <summary>The golden files, as paths relative to <see cref="Root"/> with forward slashes, in ordinal order.</summary>
    public static IReadOnlyList<string> Files { get; } = [.. s_manifest.Value.Files.Keys.Where(static path => path.EndsWith(".pgo", StringComparison.Ordinal))];

    public static string FullPath(string relativePath) => Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The bytes of a file of the corpus, after checking them against the manifest.</summary>
    public static byte[] ReadVerified(string relativePath)
    {
        if (!Manifest.Files.TryGetValue(relativePath, out (string Sha256, int Records) expected))
        {
            throw new InvalidDataException($"{relativePath} is not in Oracle/manifest.tsv.");
        }

        byte[] bytes = File.ReadAllBytes(FullPath(relativePath));
        return PgoManifest.Sha256Hex(bytes) == expected.Sha256
            ? bytes
            : throw new InvalidDataException($"{relativePath} does not have the hash of Oracle/manifest.tsv. Golden files are written only by OracleRunner; never edit them.");
    }

    public static PgoFile Load(string relativePath) => PgoFile.Parse(ReadVerified(relativePath), relativePath);

    /// <summary>The files below a folder, for theories with one row per file.</summary>
    public static TheoryData<string> FilesBelow(string prefix) => [.. Files.Where(path => path.StartsWith(prefix, StringComparison.Ordinal))];
}
