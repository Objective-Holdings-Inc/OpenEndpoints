using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Documents;

/// <summary>
/// Confines file and directory paths to allowed roots after resolving symlinks.
/// </summary>
public static class PathScope
{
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
            diagnostics.Add(Escape(path, source));
            return null;
        }

        if (!File.Exists(canonical))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.MissingFile,
                    MergeSeverity.Error,
                    "/",
                    $"File '{path}' does not exist.",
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
            diagnostics.Add(Escape(path, source));
            return null;
        }

        return canonical;
    }

    internal static string Canonicalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            return full;
        }

        var current =
            root.Length == 1 && root[0] == Path.DirectorySeparatorChar
                ? ResolveOne(root)
                : ResolveOne(root.TrimEnd(Path.DirectorySeparatorChar));
        if (current.Length == 0)
        {
            current = Path.DirectorySeparatorChar.ToString();
        }

        var relative = full[root.Length..];
        foreach (
            var segment in relative.Split(
                Path.DirectorySeparatorChar,
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            current = ResolveOne(Path.Combine(current, segment));
        }

        return Path.GetFullPath(current);
    }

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
                $"Path '{path}' is refused because no allowed root is configured.",
                source
            )
        );
        return false;
    }

    private static bool IsInsideAny(string canonical, IReadOnlyList<string> allowedRoots)
    {
        foreach (var root in allowedRoots)
        {
            if (IsInside(canonical, CanonicalizePossiblyMissing(root)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInside(string canonical, string root)
    {
        var prefix =
            root.Length > 0 && root[^1] == Path.DirectorySeparatorChar
                ? root
                : root + Path.DirectorySeparatorChar;
        return canonical.Equals(root, StringComparison.Ordinal)
            || canonical.Equals(prefix, StringComparison.Ordinal)
            || canonical.StartsWith(prefix, StringComparison.Ordinal);
    }

    private static MergeDiagnostic Escape(string path, string source) =>
        new(
            OemCodes.PathEscape,
            MergeSeverity.Error,
            "/",
            $"Path '{path}' is outside the allowed roots.",
            source
        );
}
