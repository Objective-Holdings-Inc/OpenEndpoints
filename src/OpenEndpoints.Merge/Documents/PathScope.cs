using System.Globalization;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Documents;

/// <summary>
/// Confines file and directory paths to allowed roots after resolving symlinks.
/// </summary>
public static class PathScope
{
    private const int MAX_SYMLINK_HOPS = 40;

    private static readonly char[] PathSeparators =
        Path.DirectorySeparatorChar == Path.AltDirectorySeparatorChar
            ? [Path.DirectorySeparatorChar]
            : [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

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
        if (!TryValidatePath(path, diagnostics, source, "/", out var validPath))
        {
            return null;
        }

        if (!RequireRoots(allowedRoots, validPath, diagnostics, source, out var roots))
        {
            return null;
        }

        var (canonicalRoots, allowedWindowsUncRoots) = CanonicalizeAllowedRoots(roots);
        if (
            !TryCanonicalize(path, out var canonical, allowedWindowsUncRoots)
            || !IsInsideAny(canonical, canonicalRoots)
        )
        {
            diagnostics.Add(Escape(validPath, roots, source));
            return null;
        }

        if (!File.Exists(canonical))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.MissingFile,
                    MergeSeverity.Error,
                    "/",
                    $"File '{Display(validPath, roots)}' does not exist.",
                    DiagnosticText.NormalizeBoundedSource(source)
                )
            );
            return null;
        }

        return canonical;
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
        if (!TryValidatePath(path, diagnostics, source, "/", out var validPath))
        {
            return null;
        }

        if (!RequireRoots(allowedRoots, validPath, diagnostics, source, out var roots))
        {
            return null;
        }

        var (canonicalRoots, allowedWindowsUncRoots) = CanonicalizeAllowedRoots(roots);
        if (
            !TryCanonicalize(path, out var canonical, allowedWindowsUncRoots)
            || !IsInsideAny(canonical, canonicalRoots)
        )
        {
            diagnostics.Add(Escape(validPath, roots, source));
            return null;
        }

        return canonical;
    }

    private static bool TryValidatePath(
        string rawPath,
        ICollection<MergeDiagnostic> diagnostics,
        string source,
        string pointer,
        out string fullPath
    )
    {
        try
        {
            fullPath = MergeConfiguration.ResolveConfiguredPath(
                ".",
                rawPath,
                source: null,
                pointer
            );
            return true;
        }
        catch (MergeParseException ex)
        {
            diagnostics.Add(
                ex.Diagnostic with
                {
                    SourceA = DiagnosticText.NormalizeBoundedSource(source),
                }
            );
            fullPath = string.Empty;
            return false;
        }
    }

    internal static string Canonicalize(string path) =>
        TryCanonicalize(path, out var canonical) ? canonical : Path.GetFullPath(path);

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

    internal static bool IsUnsafeSegment(string segment, bool isWindows) =>
        segment.Length > 0
        && (
            segment.Contains('/', StringComparison.Ordinal)
            || (
                isWindows
                && (
                    segment.Contains('\\', StringComparison.Ordinal)
                    || segment.Contains(':', StringComparison.Ordinal)
                )
            )
        );

    private static bool IsWindowsUncOrDeviceRoot(string root) =>
        root.Length >= 2 && root[0] is '\\' or '/' && root[1] is '\\' or '/' or '?';

    internal static bool IsAllowedWindowsUncRoot(
        string root,
        IReadOnlyList<string>? allowedRootPrefixes
    )
    {
        if (!IsWindowsUncOrDeviceRoot(root))
        {
            return true;
        }

        if (allowedRootPrefixes is not { Count: > 0 })
        {
            return false;
        }

        var normalizedRoot = root.Replace('/', '\\').TrimEnd('\\');
        if (
            normalizedRoot.StartsWith(@"\?", StringComparison.Ordinal)
            || normalizedRoot.TrimStart('\\', '?', '.').Length == 0
        )
        {
            return false;
        }

        foreach (var allowed in allowedRootPrefixes)
        {
            var normalizedAllowed = allowed.Replace('/', '\\').TrimEnd('\\');
            if (Same(normalizedRoot, normalizedAllowed, ignoreAsciiCase: true))
            {
                return true;
            }
        }

        return false;
    }

    private static (
        List<string> CanonicalRoots,
        List<string>? AllowedWindowsUncRoots
    ) CanonicalizeAllowedRoots(IReadOnlyList<string> roots)
    {
        var canonicalRoots = new List<string>(roots.Count);
        var allowedUncRoots = (List<string>?)null;
        foreach (var root in roots)
        {
            var ownUncRoot = (IReadOnlyList<string>?)null;
            if (OperatingSystem.IsWindows())
            {
                var rawRoot = Path.GetPathRoot(root);
                if (rawRoot is not null && IsWindowsUncOrDeviceRoot(rawRoot))
                {
                    ownUncRoot = [rawRoot.Replace('/', '\\')];
                }
            }

            if (!TryCanonicalize(root, out var canonicalRoot, ownUncRoot))
            {
                continue;
            }

            canonicalRoots.Add(canonicalRoot);
            if (OperatingSystem.IsWindows())
            {
                var canonicalRootPrefix = Path.GetPathRoot(canonicalRoot);
                if (
                    canonicalRootPrefix is not null
                    && IsWindowsUncOrDeviceRoot(canonicalRootPrefix)
                )
                {
                    (allowedUncRoots ??= []).Add(canonicalRootPrefix.Replace('/', '\\'));
                }
            }
        }

        return (canonicalRoots, allowedUncRoots);
    }

    private static bool TryCanonicalize(
        string path,
        out string canonical,
        IReadOnlyList<string>? allowedWindowsUncRoots = null
    )
    {
        var pending = new Stack<string>();
        string current;
        if (
            OperatingSystem.IsWindows()
            && path.Length >= 2
            && path[0] is '\\' or '/'
            && path[1] == '?'
        )
        {
            canonical = string.Empty;
            return false;
        }

        if (Path.IsPathFullyQualified(path))
        {
            var root = Path.GetPathRoot(path);
            if (
                string.IsNullOrEmpty(root)
                || (
                    OperatingSystem.IsWindows()
                    && !IsAllowedWindowsUncRoot(root, allowedWindowsUncRoots)
                )
            )
            {
                canonical = string.Empty;
                return false;
            }

            current = root;
            PushSegments(pending, path[root.Length..]);
        }
        else if (Path.IsPathRooted(path))
        {
            if (path[0] != Path.DirectorySeparatorChar && path[0] != Path.AltDirectorySeparatorChar)
            {
                canonical = string.Empty;
                return false;
            }

            var cwdRoot = Path.GetPathRoot(Directory.GetCurrentDirectory());
            if (
                string.IsNullOrEmpty(cwdRoot)
                || (
                    OperatingSystem.IsWindows()
                    && !IsAllowedWindowsUncRoot(cwdRoot, allowedWindowsUncRoots)
                )
            )
            {
                canonical = string.Empty;
                return false;
            }

            current = cwdRoot;
            PushSegments(pending, path);
        }
        else
        {
            var cwd = Directory.GetCurrentDirectory();
            var cwdRoot = Path.GetPathRoot(cwd);
            if (
                string.IsNullOrEmpty(cwdRoot)
                || (
                    OperatingSystem.IsWindows()
                    && !IsAllowedWindowsUncRoot(cwdRoot, allowedWindowsUncRoots)
                )
            )
            {
                canonical = string.Empty;
                return false;
            }

            current = cwdRoot;
            PushSegments(pending, path);
            PushSegments(pending, cwd[cwdRoot.Length..]);
        }

        var hops = 0;
        while (pending.Count > 0)
        {
            var segment = pending.Pop();
            if (segment.Length == 0 || string.Equals(segment, ".", StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(segment, "..", StringComparison.Ordinal))
            {
                var parent = Path.GetDirectoryName(current);
                if (!string.IsNullOrEmpty(parent))
                {
                    current = parent;
                }

                continue;
            }

            if (IsUnsafeSegment(segment, OperatingSystem.IsWindows()))
            {
                canonical = string.Empty;
                return false;
            }

            var next = Path.Join(current, segment);
            string? rawTarget;
            try
            {
                rawTarget = new FileInfo(next).LinkTarget ?? new DirectoryInfo(next).LinkTarget;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                rawTarget = null;
            }
            catch (Exception ex)
                when (ex
                        is IOException
                            or UnauthorizedAccessException
                            or NotSupportedException
                            or PathTooLongException
                            or ArgumentException
                )
            {
                canonical = string.Empty;
                return false;
            }

            if (rawTarget is null)
            {
                current = next;
                continue;
            }

            if (rawTarget.Length == 0 || ++hops > MAX_SYMLINK_HOPS)
            {
                canonical = string.Empty;
                return false;
            }

            if (
                OperatingSystem.IsWindows()
                && rawTarget.Length >= 2
                && rawTarget[0] is '\\' or '/'
                && rawTarget[1] == '?'
            )
            {
                canonical = string.Empty;
                return false;
            }

            if (Path.IsPathFullyQualified(rawTarget))
            {
                var targetRoot = Path.GetPathRoot(rawTarget);
                if (
                    string.IsNullOrEmpty(targetRoot)
                    || (
                        OperatingSystem.IsWindows()
                        && !IsAllowedWindowsUncRoot(targetRoot, allowedWindowsUncRoots)
                    )
                )
                {
                    canonical = string.Empty;
                    return false;
                }

                current = targetRoot;
                PushSegments(pending, rawTarget[targetRoot.Length..]);
            }
            else if (Path.IsPathRooted(rawTarget))
            {
                if (
                    rawTarget[0] != Path.DirectorySeparatorChar
                    && rawTarget[0] != Path.AltDirectorySeparatorChar
                )
                {
                    canonical = string.Empty;
                    return false;
                }

                var currentRoot = Path.GetPathRoot(current);
                if (string.IsNullOrEmpty(currentRoot))
                {
                    canonical = string.Empty;
                    return false;
                }

                current = currentRoot;
                PushSegments(pending, rawTarget);
            }
            else
            {
                PushSegments(pending, rawTarget);
            }
        }

        canonical = Path.GetFullPath(current);
        return true;
    }

    private static void PushSegments(Stack<string> pending, string remainder)
    {
        var parts = remainder.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        for (var i = parts.Length - 1; i >= 0; i--)
        {
            pending.Push(parts[i]);
        }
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
            var resolved = new string[allowedRoots.Count];
            for (var i = 0; i < allowedRoots.Count; i++)
            {
                if (
                    !TryValidatePath(
                        allowedRoots[i],
                        diagnostics,
                        source,
                        "/allowedRoots/" + i.ToString(CultureInfo.InvariantCulture),
                        out resolved[i]
                    )
                )
                {
                    roots = [];
                    return false;
                }
            }

            roots = resolved;
            return true;
        }

        roots = [];
        diagnostics.Add(
            new MergeDiagnostic(
                OemCodes.PathEscape,
                MergeSeverity.Error,
                "/",
                $"Path '{Display(path, allowedRoots)}' is refused because no allowed root is configured.",
                DiagnosticText.NormalizeBoundedSource(source)
            )
        );
        return false;
    }

    private static bool IsInsideAny(string canonical, IReadOnlyList<string> canonicalRoots)
    {
        foreach (var canonicalRoot in canonicalRoots)
        {
            if (IsInside(canonical, canonicalRoot, Path.DirectorySeparatorChar, IgnoresAsciiCase))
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

        var cleaned = new System.Text.StringBuilder(Math.Min(shown.Length, 258));
        for (var i = 0; i < shown.Length && cleaned.Length < 257; i++)
        {
            var c = shown[i];
            if (char.IsControl(c))
            {
                continue;
            }

            if (
                char.IsHighSurrogate(c)
                && i + 1 < shown.Length
                && char.IsLowSurrogate(shown[i + 1])
            )
            {
                if (cleaned.Length + 2 > 258)
                {
                    break;
                }

                cleaned.Append(c);
                cleaned.Append(shown[i + 1]);
                i++;
            }
            else
            {
                cleaned.Append(c);
            }
        }

        return DiagnosticText.BoundedPrintable(cleaned.ToString(), 256);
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
            DiagnosticText.NormalizeBoundedSource(source)
        );
}
