// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Documents;

/// <summary>
/// Confines file and directory paths to allowed roots after resolving symlinks.
/// </summary>
public static class PathScope
{
    /// <summary>
    /// On Windows a root and a path may differ in the case of an ASCII letter (a drive letter, a
    /// folder typed in another case). Any other character must match exactly: the casing table of
    /// .NET is not the one of the volume (it makes the Kelvin sign equal to <c>k</c>, which the
    /// volume keeps apart), so wider folding could admit a sibling folder. Elsewhere case is kept,
    /// which refuses rather than admits a path on a case-insensitive macOS volume.
    /// </summary>
    internal static readonly bool IgnoresAsciiCase = OperatingSystem.IsWindows();

    public static string? ResolveFile(
        string path,
        IReadOnlyList<string>? allowedRoots,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (!RequireRoots(allowedRoots, path, diagnostics, source, out var roots))
        {
            return null;
        }

        var canonical = Canonicalize(path);
        if (!IsInsideAny(canonical, roots))
        {
            diagnostics.Add(Escape(path, roots, source));
            return null;
        }

        if (!File.Exists(canonical))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.MissingFile,
                    MergeSeverity.Error,
                    "/",
                    $"File '{Display(path, roots)}' does not exist.",
                    source
                )
            );
            return null;
        }

        return Canonicalize(canonical);
    }

    public static string? ResolveDirectory(
        string path,
        IReadOnlyList<string>? allowedRoots,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (!RequireRoots(allowedRoots, path, diagnostics, source, out var roots))
        {
            return null;
        }

        var canonical = CanonicalizePossiblyMissing(path);
        if (!IsInsideAny(canonical, roots))
        {
            diagnostics.Add(Escape(path, roots, source));
            return null;
        }

        return canonical;
    }

    internal static string Canonicalize(string path)
    {
        var full = Path.GetFullPath(path);
        var (current, segments) = SplitRoot(
            full,
            Path.GetPathRoot(full),
            Path.DirectorySeparatorChar
        );
        foreach (var segment in segments)
        {
            current = ResolveOne(Path.Combine(current, segment));
        }

        return Path.GetFullPath(current);
    }

    /// <summary>
    /// The folder a canonical walk starts from and the segments below it, for a full path and the
    /// root the platform reports for it. The root is kept whole: on Windows a drive root without
    /// its separator (<c>C:</c>) is relative to the current folder of that drive.
    /// </summary>
    internal static (string Start, string[] Segments) SplitRoot(
        string fullPath,
        string? root,
        char separator
    ) =>
        string.IsNullOrEmpty(root)
            ? (fullPath, [])
            : (
                root,
                fullPath[root.Length..].Split(separator, StringSplitOptions.RemoveEmptyEntries)
            );

    private static string CanonicalizePossiblyMissing(string path)
    {
        var full = Path.GetFullPath(path);
        if (Directory.Exists(full) || File.Exists(full))
        {
            return Canonicalize(full);
        }

        var suffix = new Stack<string>();
        var current = full;
        while (true)
        {
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent == current)
            {
                return full;
            }

            suffix.Push(Path.GetFileName(current));
            if (Directory.Exists(parent) || File.Exists(parent))
            {
                var resolved = Canonicalize(parent);
                foreach (var part in suffix)
                {
                    resolved = Path.Combine(resolved, part);
                }

                return Path.GetFullPath(resolved);
            }

            current = parent;
        }
    }

    private static string ResolveOne(string path)
    {
        var full = Path.GetFullPath(path);
        try
        {
            var file = new FileInfo(full);
            var target = file.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                return Path.GetFullPath(target.FullName);
            }

            var directory = new DirectoryInfo(full);
            target = directory.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                return Path.GetFullPath(target.FullName);
            }
        }
        catch (IOException)
        {
            return full;
        }
        catch (UnauthorizedAccessException)
        {
            return full;
        }

        return full;
    }

    private static bool RequireRoots(
        IReadOnlyList<string>? allowedRoots,
        string path,
        ICollection<MergeDiagnostic> diagnostics,
        string source,
        out IReadOnlyList<string> roots
    )
    {
        if (allowedRoots is { Count: > 0 })
        {
            roots = allowedRoots;
            return true;
        }

        roots = [];
        diagnostics.Add(
            new MergeDiagnostic(
                OemCodes.PathEscape,
                MergeSeverity.Error,
                "/",
                $"Path '{Display(path, allowedRoots)}' is refused because no allowed root is configured.",
                source
            )
        );
        return false;
    }

    private static bool IsInsideAny(string canonical, IReadOnlyList<string> allowedRoots)
    {
        foreach (var root in allowedRoots)
        {
            if (
                IsInside(
                    canonical,
                    CanonicalizePossiblyMissing(root),
                    Path.DirectorySeparatorChar,
                    IgnoresAsciiCase
                )
            )
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a canonical path is the root or below it: the old ordinal check (equal to the root,
    /// equal to the root with its separator, or below it), with only the ASCII case of a letter
    /// ignored on Windows. Callers pass a canonical root, which has no trailing separator unless it
    /// is a platform root (<c>/</c>, <c>C:\</c>) or lies on a drive that does not exist.
    /// </summary>
    internal static bool IsInside(
        string canonical,
        string root,
        char separator,
        bool ignoreAsciiCase
    )
    {
        var prefix = root.Length > 0 && root[^1] == separator ? root : root + separator;
        return Same(canonical, root, ignoreAsciiCase)
            || Same(canonical, prefix, ignoreAsciiCase)
            || (
                canonical.Length > prefix.Length
                && Same(canonical.AsSpan(0, prefix.Length), prefix, ignoreAsciiCase)
            );
    }

    private static bool Same(
        ReadOnlySpan<char> left,
        ReadOnlySpan<char> right,
        bool ignoreAsciiCase
    )
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (
                left[i] != right[i]
                && !(
                    ignoreAsciiCase
                    && char.IsAsciiLetter(left[i])
                    && char.IsAsciiLetter(right[i])
                    && (left[i] | 0x20) == (right[i] | 0x20)
                )
            )
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The text a diagnostic shows for a path. Diagnostics are written into the merge report, so
    /// the path is shown relative to the first allowed root (the project or config folder), with
    /// <c>/</c> separators and without control characters. Without a root, or on another volume,
    /// only the last segment is shown. An absolute path is never returned.
    /// </summary>
    internal static string Display(string path, IReadOnlyList<string>? allowedRoots)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path);
        var shown = Path.GetFileName(trimmed);
        if (allowedRoots is { Count: > 0 })
        {
            var relative = Path.GetRelativePath(allowedRoots[0], trimmed);
            if (!Path.IsPathRooted(relative))
            {
                shown = relative.Replace(Path.DirectorySeparatorChar, '/');
            }
        }

        return string.Concat(shown.Where(static c => !char.IsControl(c)));
    }

    private static MergeDiagnostic Escape(
        string path,
        IReadOnlyList<string> roots,
        string source
    ) =>
        new(
            OemCodes.PathEscape,
            MergeSeverity.Error,
            "/",
            $"Path '{Display(path, roots)}' is outside the allowed roots.",
            source
        );
}
