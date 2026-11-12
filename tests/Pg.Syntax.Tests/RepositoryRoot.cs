namespace Pg.Syntax.Tests;

/// <summary>Finds the repository root from the test output folder.</summary>
internal static class RepositoryRoot
{
    public static string Path { get; } = Find();

    public static string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    private static string Find()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "Pg.Syntax.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Pg.Syntax.slnx not found above {AppContext.BaseDirectory}.");
    }
}
