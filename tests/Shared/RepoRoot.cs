namespace OpenEndpoints.TestSupport;

/// <summary>The repository root (the folder of OpenEndpoints.slnx) and scratch folders under it; shared by the test projects.</summary>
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

    /// <summary>
    /// Deletes a folder made by <see cref="TempFolder"/>. Git writes its object files read-only, and
    /// Windows refuses to delete a read-only file, so the attribute is cleared first on the files of
    /// that folder only: links are neither followed nor changed.
    /// </summary>
    internal static void DeleteTempFolder(string folder)
    {
        var scratch =
            System.IO.Path.Combine(Path, "artifacts", "tests")
            + System.IO.Path.DirectorySeparatorChar;
        var full = System.IO.Path.GetFullPath(folder);
        if (!full.StartsWith(scratch, StringComparison.Ordinal) || full.Length == scratch.Length)
        {
            throw new InvalidOperationException($"{folder} is not a scratch folder of the tests.");
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var file in new DirectoryInfo(full).EnumerateFiles("*", options))
        {
            if (file.IsReadOnly)
            {
                file.IsReadOnly = false;
            }
        }

        Directory.Delete(full, recursive: true);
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
