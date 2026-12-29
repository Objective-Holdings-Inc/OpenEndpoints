// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
        if (!IsBelowScratch(full, scratch, ignoreAsciiCase: OperatingSystem.IsWindows()))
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

    /// <summary>
    /// Whether <paramref name="full"/> is below <paramref name="scratch"/> (which ends in a separator),
    /// never the folder itself, with the rule of <c>PathScope.IsInside</c> of the merge library: on
    /// Windows the case of an ASCII letter is ignored and no other character is (the casing table of
    /// .NET makes the Kelvin sign equal to <c>k</c>, which the volume keeps apart); elsewhere the
    /// comparison is exact.
    /// </summary>
    internal static bool IsBelowScratch(string full, string scratch, bool ignoreAsciiCase)
    {
        ArgumentNullException.ThrowIfNull(full);
        ArgumentNullException.ThrowIfNull(scratch);
        if (full.Length <= scratch.Length)
        {
            return false;
        }

        for (var i = 0; i < scratch.Length; i++)
        {
            var left = full[i];
            var right = scratch[i];
            if (
                left != right
                && !(
                    ignoreAsciiCase
                    && char.IsAsciiLetter(left)
                    && char.IsAsciiLetter(right)
                    && (left | 0x20) == (right | 0x20)
                )
            )
            {
                return false;
            }
        }

        return true;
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
