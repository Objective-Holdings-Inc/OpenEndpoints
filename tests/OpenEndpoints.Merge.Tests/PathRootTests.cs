// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using TUnit.Assertions;
using TUnit.Core;
using TUnit.Core.Enums;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// The root handling of <see cref="PathScope"/> (OpenEndpoints-archive#57). The pure part runs on every platform with the
/// path and the root as Windows reports them (<c>Path.GetFullPath</c>, then <c>Path.GetPathRoot</c>),
/// so a Windows root is tested on Linux too. The Windows-only part runs the real code from another
/// current folder: a drive root that loses its separator (<c>C:</c>) is relative to the current
/// folder of that drive. Those tests change the process's current folder, so they run alone.
/// </summary>
public sealed class PathRootTests
{
    public static IEnumerable<
        Func<(string Full, string Root, string Start, string[] Segments)>
    > Roots()
    {
        yield return () => (@"C:\w\ot\x", @"C:\", @"C:\", ["w", "ot", "x"]);
        yield return () => (@"C:\", @"C:\", @"C:\", []);
        yield return () => (@"Q:\x\", @"Q:\", @"Q:\", ["x"]);
        yield return () => (@"c:\a\b\", @"c:\", @"c:\", ["a", "b"]);
        yield return () => (@"\\srv\share\a", @"\\srv\share", @"\\srv\share", ["a"]);
        yield return () => (@"\\srv\share\", @"\\srv\share", @"\\srv\share", []);
        yield return () => (@"\\?\C:\a", @"\\?\C:\", @"\\?\C:\", ["a"]);
        yield return () =>
            (@"\\?\UNC\srv\share\a", @"\\?\UNC\srv\share", @"\\?\UNC\srv\share", ["a"]);
    }

    [Test]
    [MethodDataSource(nameof(Roots))]
    public async Task A_windows_root_is_kept_whole_with_its_separator(
        string full,
        string root,
        string start,
        string[] segments
    )
    {
        var split = PathScope.SplitRoot(full, root, '\\');

        await Assert.That(split.Start).IsEqualTo(start);
        await Assert.That(split.Segments).IsEquivalentTo(segments);
    }

    [Test]
    [Arguments("/", new string[0])]
    [Arguments("/a/b", new[] { "a", "b" })]
    [Arguments("/a/b/", new[] { "a", "b" })]
    public async Task A_unix_root_is_the_separator(string full, string[] segments)
    {
        var split = PathScope.SplitRoot(full, "/", '/');

        await Assert.That(split.Start).IsEqualTo("/");
        await Assert.That(split.Segments).IsEquivalentTo(segments);
    }

    // Every case a root could wrongly admit: a sibling with a longer name, another drive or share
    // (where a link to another drive resolves to), the same folder spelled as a device path, a
    // non-ASCII letter the volume keeps apart from an ASCII one, a trailing dot or space, and a
    // drive or device name without its separator. A root written with a trailing separator does not
    // contain its own folder name (as before; callers pass canonical roots, see IsInside). Where
    // Windows and Linux differ, only the ASCII case of a letter makes the difference.
    [Test]
    [Arguments(@"C:\work\x", @"c:\WORK", true)]
    [Arguments(@"C:\work", @"C:\work\", false)]
    [Arguments(@"C:\work\", @"C:\work", true)]
    [Arguments(@"C:\work", @"C:\work", true)]
    [Arguments(@"c:\WORK", @"C:\work", true)]
    [Arguments(@"C:\", @"C:\", true)]
    [Arguments(@"\\srv\share", @"\\srv\share", true)]
    [Arguments(@"\\srv\share", @"\\srv\share\", false)]
    [Arguments(@"Q:\x\a.json", @"Q:\x\", true)]
    [Arguments(@"Q:\x", @"Q:\x\", false)]
    [Arguments(@"C:\x", @"C:\", true)]
    [Arguments(@"\\srv\share\a", @"\\SRV\Share", true)]
    [Arguments(@"C:\work2\x", @"C:\work", false)]
    [Arguments(@"C:\WORK2\x", @"C:\Work", false)]
    [Arguments(@"c:\work2", @"C:\Work", false)]
    [Arguments(@"C:\workx", @"C:\work\", false)]
    [Arguments(@"D:\work\x", @"C:\work", false)]
    [Arguments(@"D:\x", @"C:\", false)]
    [Arguments(@"\\srv\share2\a", @"\\srv\share", false)]
    [Arguments(@"\\srv\shareX", @"\\srv\share", false)]
    [Arguments(@"\\srv2\share\a", @"\\srv\share", false)]
    [Arguments(@"\\?\C:\work\x", @"C:\work", false)]
    [Arguments(@"C:\work\x", @"\\?\C:\work", false)]
    [Arguments("C:\\wor\u212A\\x", @"C:\work", false)]
    [Arguments("C:\\\u2126\\x", "C:\\\u03C9", false)]
    [Arguments("C:\\\u00DC\\x", "C:\\\u00FC", false)]
    [Arguments(@"C:\", @"C:\work", false)]
    [Arguments(@"C:\wor", @"C:\work", false)]
    [Arguments(@"C:\work2", @"C:\work\", false)]
    [Arguments(@"C:\work.", @"C:\work", false)]
    [Arguments(@"C:\work ", @"C:\work\", false)]
    [Arguments(@"C:\work.\x", @"C:\work", false)]
    [Arguments(@"C:", @"C:\", false)]
    [Arguments(@"\\?\C:", @"\\?\C:\", false)]
    [Arguments(@"\\.\C:", @"\\.\C:\", false)]
    [Arguments(@"\\?\C:\", @"\\?\C:\", true)]
    [Arguments(@"\\?\UNC\srv\share", @"\\?\UNC\srv\share\", false)]
    [Arguments(@"\\?\UNC\srv\share", @"\\?\UNC\srv\share", true)]
    [Arguments(@"\\srv\share", @"\\srv\share2\", false)]
    public async Task On_windows_a_root_ignores_only_the_ascii_case_of_a_letter(
        string canonical,
        string root,
        bool inside
    ) => await Assert.That(PathScope.IsInside(canonical, root, '\\', true)).IsEqualTo(inside);

    [Test]
    [Arguments("/work/x", "/work", true)]
    [Arguments("/work/", "/work", true)]
    [Arguments("/work", "/work", true)]
    [Arguments("/work", "/work/", false)]
    [Arguments("/", "/", true)]
    [Arguments("/x", "/", true)]
    [Arguments("/WORK/x", "/work", false)]
    [Arguments("/work2/x", "/work", false)]
    [Arguments("/workx", "/work/", false)]
    [Arguments("/", "/work", false)]
    [Arguments("/wor\u212A/x", "/work", false)]
    [Arguments("/work.", "/work", false)]
    [Arguments("/work ", "/work/", false)]
    [Arguments("/work2", "/work/", false)]
    [Arguments("", "/", false)]
    public async Task On_unix_a_root_keeps_case(string canonical, string root, bool inside) =>
        await Assert.That(PathScope.IsInside(canonical, root, '/', false)).IsEqualTo(inside);

    // On Linux the check is exactly the old one: every pair of these paths gives the answer of the
    // old ordinal Equals/StartsWith check.
    [Test]
    public async Task On_unix_the_check_is_the_old_ordinal_check()
    {
        string[] paths =
        [
            "",
            "/",
            "/work",
            "/work/",
            "/work/x",
            "/work2",
            "/workx/y",
            "/WORK/x",
            "/wor\u212A",
            "/work.",
            "/work ",
            "/a/b",
            "/a/b/c",
        ];
        foreach (var root in paths)
        {
            var prefix = root.Length > 0 && root[^1] == '/' ? root : root + '/';
            foreach (var canonical in paths)
            {
                var old =
                    canonical.Equals(root, StringComparison.Ordinal)
                    || canonical.Equals(prefix, StringComparison.Ordinal)
                    || canonical.StartsWith(prefix, StringComparison.Ordinal);

                await Assert.That(PathScope.IsInside(canonical, root, '/', false)).IsEqualTo(old);
            }
        }
    }

    [Test]
    [Arguments(@"C:\w\\x", @"C:\", new[] { "w", "x" })]
    [Arguments(@"\\srv\share\\a\\", @"\\srv\share", new[] { "a" })]
    public async Task An_empty_segment_is_not_a_step(string full, string root, string[] segments) =>
        await Assert.That(PathScope.SplitRoot(full, root, '\\').Segments).IsEquivalentTo(segments);

    // RepoRoot.DeleteTempFolder compares the scratch prefix with the rule of PathScope.IsInside (issue
    // 25): on Windows the case of an ASCII letter is ignored and nothing else is; elsewhere the
    // comparison is exact. The helper is below the folder, never the folder itself.
    [Test]
    [Arguments(@"C:\r\artifacts\tests\", @"c:\r\artifacts\tests\x", true, true)]
    [Arguments(@"C:\r\artifacts\tests\", @"C:\R\Artifacts\Tests\x", true, true)]
    [Arguments(@"C:\r\artifacts\tests\", @"c:\r\artifacts\tests\x", false, false)]
    [Arguments(@"C:\r\artifacts\tests\", @"C:\r\artifacts\tests\", true, false)]
    [Arguments(@"C:\r\artifacts\tests\", @"C:\r\artifacts\tests-other\x", true, false)]
    [Arguments(@"C:\r\artifacts\tests\", @"C:\r\artifacts\test\x", true, false)]
    [Arguments("/r/artifacts/tests/", "/r/artifacts/tests/x", false, true)]
    [Arguments("/r/artifacts/tests/", "/r/Artifacts/tests/x", false, false)]
    public async Task The_scratch_prefix_of_RepoRoot_follows_the_rule_of_PathScope(
        string scratch,
        string full,
        bool ignoreAsciiCase,
        bool expected
    )
    {
        var actual = OpenEndpoints.TestSupport.RepoRoot.IsBelowScratch(
            full,
            scratch,
            ignoreAsciiCase
        );

        await Assert.That(actual).IsEqualTo(expected);
        // The copy of the rule agrees with the rule itself, so drift between them fails here.
        var separator = scratch[^1];
        await Assert
            .That(
                actual
                    == (
                        PathScope.IsInside(
                            full,
                            scratch.TrimEnd(separator),
                            separator,
                            ignoreAsciiCase
                        )
                        && full.Length > scratch.Length
                    )
            )
            .IsTrue();
    }

    // The Kelvin sign folds to "k" in the casing table of .NET and is another character on disk.
    [Test]
    public async Task The_scratch_prefix_ignores_the_case_of_ASCII_letters_only()
    {
        var kelvin = ((char)0x212A).ToString();

        await Assert
            .That(
                OpenEndpoints.TestSupport.RepoRoot.IsBelowScratch(
                    @"C:\r\" + kelvin + @"\x",
                    @"C:\r\k\",
                    ignoreAsciiCase: true
                )
            )
            .IsFalse();
    }

    // The canonical form has no "..": Canonicalize ends in Path.GetFullPath, and IsInside is only
    // called with canonical paths, so ".." cannot walk out of a root that already matched.
    [Test]
    public async Task A_canonical_path_has_no_parent_step()
    {
        var folder = RepoRoot.TempFolder("path-root");
        Directory.CreateDirectory(Path.Combine(folder, "a"));
        try
        {
            var canonical = PathScope.Canonicalize(Path.Combine(folder, "a", "..", "..", "b"));

            await Assert
                .That(canonical)
                .IsEqualTo(
                    Path.Combine(Path.GetDirectoryName(PathScope.Canonicalize(folder))!, "b")
                );
            await Assert.That(canonical.Split(Path.DirectorySeparatorChar)).DoesNotContain("..");
        }
        finally
        {
            RepoRoot.DeleteTempFolder(folder);
        }
    }

    [Test]
    [RunOn(OS.Windows)]
    [NotInParallel]
    public async Task On_windows_a_file_resolves_from_another_current_folder()
    {
        var project = NewFolder();
        var elsewhere = NewFolder();
        var previous = Environment.CurrentDirectory;
        try
        {
            var file = Path.Combine(project, "documents", "orders.openapi.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "{}");
            Environment.CurrentDirectory = elsewhere;
            var diagnostics = new List<MergeDiagnostic>();

            var resolved = PathScope.ResolveFile(
                file.Replace('\\', '/'),
                [
                    char.ToLowerInvariant(project[0])
                        + string.Concat(
                            project[1..]
                                .Select(static c =>
                                    char.IsAsciiLetterLower(c) ? char.ToUpperInvariant(c) : c
                                )
                        )
                        + @"\",
                ],
                diagnostics,
                "orders"
            );

            await Assert.That(diagnostics.Count).IsEqualTo(0);
            await Assert.That(resolved).IsEqualTo(file);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            RepoRoot.DeleteTempFolder(project);
            RepoRoot.DeleteTempFolder(elsewhere);
        }
    }

    [Test]
    [RunOn(OS.Windows)]
    [NotInParallel]
    public async Task On_windows_an_output_folder_resolves_from_another_current_folder()
    {
        var project = NewFolder();
        var elsewhere = NewFolder();
        var previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = elsewhere;
            var diagnostics = new List<MergeDiagnostic>();

            var resolved = PathScope.ResolveDirectory(
                project + "/wwwroot",
                [project],
                diagnostics,
                "build"
            );

            await Assert.That(diagnostics.Count).IsEqualTo(0);
            await Assert.That(resolved).IsEqualTo(Path.Combine(project, "wwwroot"));
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            RepoRoot.DeleteTempFolder(project);
            RepoRoot.DeleteTempFolder(elsewhere);
        }
    }

    [Test]
    [RunOn(OS.Windows)]
    [NotInParallel]
    public async Task On_windows_a_drive_root_canonicalizes_to_itself_from_another_current_folder()
    {
        var elsewhere = NewFolder();
        var previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = elsewhere;
            var drive = Path.GetPathRoot(elsewhere)!;

            await Assert.That(PathScope.Canonicalize(drive)).IsEqualTo(drive);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            RepoRoot.DeleteTempFolder(elsewhere);
        }
    }

    // A path on a drive that does not exist canonicalizes to itself, without its trailing
    // separator, instead of failing; the pure equivalent is the Q: cases of the tables above.
    [Test]
    [RunOn(OS.Windows)]
    public async Task On_windows_a_path_on_a_missing_drive_canonicalizes_to_itself()
    {
        var used = DriveInfo
            .GetDrives()
            .Select(static d => char.ToUpperInvariant(d.Name[0]))
            .ToHashSet();
        var letter = "ZYXWVUTSRQPONMLKJIHGFED".First(c => !used.Contains(c));

        await Assert.That(PathScope.Canonicalize($@"{letter}:\x\")).IsEqualTo($@"{letter}:\x");
    }

    [Test]
    [RunOn(OS.Windows)]
    [NotInParallel]
    public async Task On_windows_a_link_out_of_the_root_is_still_OEM0001()
    {
        var project = NewFolder();
        var outside = NewFolder();
        var elsewhere = NewFolder();
        var previous = Environment.CurrentDirectory;
        try
        {
            var secret = Path.Combine(outside, "secret.json");
            File.WriteAllText(secret, "{}");
            var link = Path.Combine(project, "inside");
            Directory.CreateSymbolicLink(link, outside);
            Environment.CurrentDirectory = elsewhere;
            var diagnostics = new List<MergeDiagnostic>();

            var resolved = PathScope.ResolveFile(
                Path.Combine(link, "secret.json"),
                [project],
                diagnostics,
                "secret"
            );

            await Assert.That(resolved).IsNull();
            await Assert.That(diagnostics.Count).IsEqualTo(1);
            await Assert.That(diagnostics[0].Code).IsEqualTo(OemCodes.PathEscape);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            RepoRoot.DeleteTempFolder(project);
            RepoRoot.DeleteTempFolder(outside);
            RepoRoot.DeleteTempFolder(elsewhere);
        }
    }

    [Test]
    public async Task Round20_unsafe_segments_and_windows_unc_root_guards()
    {
        // B1: Windows drive-relative and ADS segments are refused; Unix colons stay legal.
        await Assert.That(PathScope.IsUnsafeSegment("C:foo", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("C:", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("D:bar", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("file.json::$DATA", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("normal.json", isWindows: true)).IsFalse();
        await Assert.That(PathScope.IsUnsafeSegment("file:v1.json", isWindows: false)).IsFalse();
        await Assert
            .That(
                PathScope.IsUnsafeSegment(
                    Path.DirectorySeparatorChar + "abs",
                    isWindows: OperatingSystem.IsWindows()
                )
            )
            .IsTrue();

        // S1: UNC and Windows device roots are refused unless explicitly matched in allowedRoots.
        string[] localOnly = [@"C:\"];
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\\attacker\share", localOnly))
            .IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\\attacker\share\", null)).IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"//attacker/share", localOnly))
            .IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\\?\UNC\attacker\share", localOnly))
            .IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\\.\pipe\x", localOnly)).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"C:\", localOnly)).IsTrue();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"//Server/Share\", [@"\\server\share"]))
            .IsTrue();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\\?\UNC\server\share", [@"\\server\share"]))
            .IsFalse();
    }

    [Test]
    [RunOn(OS.Windows)]
    public async Task Round20_on_windows_unc_and_ads_paths_fail_closed_with_OEM0001()
    {
        var project = NewFolder();
        try
        {
            var uncDiags = new List<MergeDiagnostic>();
            await Assert
                .That(
                    PathScope.ResolveFile(
                        @"\\attacker.invalid\share\secret.json",
                        [project],
                        uncDiags,
                        "unc"
                    )
                )
                .IsNull();
            await Assert.That(uncDiags.Count).IsEqualTo(1);
            await Assert.That(uncDiags[0].Code).IsEqualTo(OemCodes.PathEscape);

            var adsDiags = new List<MergeDiagnostic>();
            await Assert
                .That(
                    PathScope.ResolveFile(
                        Path.Combine(project, "file.json::$DATA"),
                        [project],
                        adsDiags,
                        "ads"
                    )
                )
                .IsNull();
            await Assert.That(adsDiags.Count).IsEqualTo(1);
            await Assert.That(adsDiags[0].Code).IsEqualTo(OemCodes.PathEscape);
        }
        finally
        {
            RepoRoot.DeleteTempFolder(project);
        }
    }

    [Test]
    public async Task Round21_mixed_slash_unc_roots_and_windows_backslash_segment()
    {
        string[] localOnly = [@"C:\"];
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\/attacker\share", localOnly))
            .IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"/\attacker\share", localOnly))
            .IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\/?\UNC\attacker\share", localOnly))
            .IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"/\.\pipe\x", localOnly)).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\/", [@"\\"])).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"//", [@"\\"])).IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\/Server/Share\", [@"\\server\share"]))
            .IsTrue();

        await Assert.That(PathScope.IsUnsafeSegment(@"\foo", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment(@"\foo", isWindows: false)).IsFalse();
        await Assert.That(PathScope.IsUnsafeSegment("/foo", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("/foo", isWindows: false)).IsTrue();
    }

    [Test]
    public async Task Round22_pure_unsafe_segment_extended_nt_roots_and_display_bounds()
    {
        // S1: IsUnsafeSegment is pure on isWindows and rejects embedded separators.
        await Assert.That(PathScope.IsUnsafeSegment("C:foo", isWindows: false)).IsFalse();
        await Assert.That(PathScope.IsUnsafeSegment("a/b", isWindows: false)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment("a/b", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment(@"a\b", isWindows: true)).IsTrue();
        await Assert.That(PathScope.IsUnsafeSegment(@"a\b", isWindows: false)).IsFalse();

        // S2: Extended/NT-namespace roots (\??\, \\?\, \\.\, /?\) fail closed.
        string[] localOnly = [@"C:\"];
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"\??\UNC\attacker\share", localOnly))
            .IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\??\C:\", localOnly)).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\??\PIPE\x", localOnly)).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\??\", [@"\??\"])).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\\?\", [@"\\?\"])).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\\.\", [@"\\.\"])).IsFalse();
        await Assert
            .That(PathScope.IsAllowedWindowsUncRoot(@"/?\UNC\attacker\share", localOnly))
            .IsFalse();

        // N1: PathScope.Display and MergeConfiguration.DisplayFileName bound bidi-expanded output.
        var bidiDisplay = PathScope.Display("/tmp/" + new string('\u202e', 260), null);
        await Assert.That(bidiDisplay.Length).IsLessThanOrEqualTo(259);
        await Assert.That(bidiDisplay.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

        var bidiFileName = MergeConfiguration.DisplayFileName("/tmp/" + new string('\u202e', 65));
        await Assert.That(bidiFileName.Length).IsLessThanOrEqualTo(67);
        await Assert.That(bidiFileName.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
    }

    // R23 Security Nit #2 & Nit #3:
    // PathScope.Display emits "..." for a surrogate pair at index 256 without splitting it, and
    // IsAllowedWindowsUncRoot unconditionally rejects \?-prefixed NT roots even if listed.
    [Test]
    public async Task Round23_display_surrogate_at_256_and_nt_prefix_root_parity()
    {
        var displayAt256 = PathScope.Display("/tmp/" + new string('a', 256) + "\U0001F600", null);
        await Assert.That(displayAt256).IsEqualTo(new string('a', 256) + "...");
        await Assert.That(displayAt256.Length).IsEqualTo(259);

        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"\??\C:\", [@"\??\C:\"])).IsFalse();
        await Assert.That(PathScope.IsAllowedWindowsUncRoot(@"/?\C:\", [@"/?\C:\"])).IsFalse();
    }

    // R24 Security Nit #1: PathScope.TryValidatePath preserves already-truncated 258/257-char
    // "..."-ended source strings without double-truncating to "...." / ".....".
    [Test]
    public async Task Round24_resolve_file_invalid_path_preserves_already_truncated_source()
    {
        var src258 = new string('a', 255) + "...";
        var diags258 = new List<MergeDiagnostic>();
        await Assert.That(PathScope.ResolveFile("bad\0.json", ["/tmp"], diags258, src258)).IsNull();
        var diag258 = diags258.Single(static d => d.Code == OemCodes.InvalidConfig);
        await Assert.That(diag258.SourceA).IsEqualTo(src258);
        await Assert.That(diag258.SourceA!.EndsWith("....", StringComparison.Ordinal)).IsFalse();

        var src257 = new string('a', 254) + "...";
        var diags257 = new List<MergeDiagnostic>();
        await Assert.That(PathScope.ResolveFile("bad\0.json", ["/tmp"], diags257, src257)).IsNull();
        var diag257 = diags257.Single(static d => d.Code == OemCodes.InvalidConfig);
        await Assert.That(diag257.SourceA).IsEqualTo(src257);
        await Assert.That(diag257.SourceA!.EndsWith("....", StringComparison.Ordinal)).IsFalse();
    }

    private static string NewFolder() => RepoRoot.TempFolder("path-root");
}
