using System.Diagnostics;
using System.Security.Cryptography;

namespace Pg.Syntax.Tests.Vendor;

/// <summary>Pins the files vendored from PostgreSQL (vendor/postgresql/README.md).</summary>
public class VendoredFilesTests
{
    private const string PinnedCommit = "4a80214270a76316d2967ed1275b969914fa0267";

    private static readonly string s_vendor = RepositoryRoot.Combine("vendor", "postgresql");

    public static TheoryData<string, string, string> Files()
    {
        var data = new TheoryData<string, string, string>();
        foreach (string line in File.ReadAllLines(Path.Combine(s_vendor, "FILES.tsv")))
        {
            string[] fields = line.Split('\t');
            data.Add(fields[0], fields[1], fields[2]);
        }

        return data;
    }

    [Fact]
    public void Pinned_commit_is_the_plans_commit()
    {
        Assert.Equal(PinnedCommit + "\n", File.ReadAllText(Path.Combine(s_vendor, "PG_COMMIT")));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Vendored_file_has_its_recorded_hash(string sha256, string upstreamPath, string name)
    {
        byte[] content = File.ReadAllBytes(Path.Combine(s_vendor, name));

        Assert.True(
            sha256 == Convert.ToHexStringLower(SHA256.HashData(content)),
            $"{name} (from {upstreamPath}) was modified. Vendored files are byte-exact copies; never edit them.");
    }

    /// <summary>Needs the reference clone, so it is skipped in CI (plan: dotnet test needs no refs/).</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Vendored_file_is_byte_identical_to_the_pinned_commit(string sha256, string upstreamPath, string name)
    {
        string clone = RepositoryRoot.Combine("refs", "postgresql");
        Assert.SkipUnless(Directory.Exists(clone), "refs/postgresql is not present.");

        var git = new ProcessStartInfo("git") { RedirectStandardOutput = true, UseShellExecute = false };
        git.ArgumentList.Add("-C");
        git.ArgumentList.Add(clone);
        git.ArgumentList.Add("show");
        git.ArgumentList.Add($"{PinnedCommit}:{upstreamPath}");
        using Process process = Process.Start(git)!;
        using var upstream = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(upstream);
        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);
        Assert.True(
            upstream.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(s_vendor, name))),
            $"{name} differs from {upstreamPath} at {PinnedCommit} (recorded hash {sha256}).");
    }
}
