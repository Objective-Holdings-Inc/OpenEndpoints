namespace OpenEndpoints.Generator.Tests;

internal static class RepoRoot
{
    internal static string Path { get; } = Find();

    internal static string TempFolder(string purpose)
    {
        var folder = System.IO.Path.Combine(
            Path,
            "artifacts",
            "tests",
            purpose + "-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Find()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "OpenEndpoints.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("OpenEndpoints.slnx was not found.");
    }
}
