#!/usr/bin/env dotnet
// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Two gates over the tracked files (git ls-files):
// 1. Banned packages, first and always: no commercial or community-licensed dependency in any
//    Objective-Holdings repository. Every tracked *.csproj, *.fsproj, *.vbproj, *.proj, *.props, *.targets,
//    *.projitems and *.user file is parsed as XML (the whole file, so attribute order, quote style, line
//    breaks, a ">" inside an attribute value and a character reference do not matter; element and attribute
//    names are matched in any letter case so that no spelling evades the gate, MSBuild item types being
//    case-insensitive): a PackageReference, PackageVersion, GlobalPackageReference or PackageDownload whose
//    Include or Update names, alone or in a ';' list, an id equal to or starting with a banned id (after the
//    "%XX" unescaping MSBuild applies) fails. A DTD is refused, never expanded. Not found: an id that an
//    MSBuild property builds ("Fluent$(X)"), a file that a project imports by a closed `$(...)` property
//    expression or an unescaped `*` or `?` wildcard when it does not match a literal tracked path (an unclosed
//    `$(` is treated as literal text by MSBuild, checked as a tracked path, and fails closed when it names an
//    existing untracked file; literal `$`, `%24`, `%2A` and `%3F` are checked), a
//    package that only a dependency pulls in (see --restored), and the case of the "#:package" keyword (C#
//    directives are case-sensitive). A file of another extension that a project imports by a literal
//    relative path (each entry of a ";" list, "%XX" unescaped, a backslash read as a slash, every letter case
//    of a tracked name; one that names no tracked regular file but exists inside the repository fails) is
//    parsed as a project file too, and so is every extension that ends in "proj"
//    (*.esproj, *.shproj, *.sqlproj, *.msbuildproj). An SDK is a package: the Sdk attribute of Project and
//    Import, an Sdk element, the msbuild-sdks of global.json and a "#:sdk" directive are checked as ids.
//    So does such an id as a package name in a packages.lock.json, or in a `#:package` directive of a
//    tracked *.cs file. A submodule fails, because its files are not in this repository, and so does a
//    tracked symlink with a name the gate reads (a link may point at a device or a pipe, so it is never
//    followed, and what MSBuild reads through it is not checked); any other symlink is not read. An import
//    that resolves outside the current folder (the repository root) is not this repository's content and is
//    skipped; one inside it that names an existing file git does not track as a regular file, or a path the
//    file system cannot take, fails (so does an import of a generated file that is ignored by git: an
//    import of one must be guarded by a property, which the gate cannot follow).
// 2. Banned terms: a tracked file that mentions a term that must never ship here (product, tenant or
//    personal names). The terms are not stored here: they come from the OE_BANNED_TERMS environment
//    variable (a regular expression), set from the repository variable BANNED_TERMS in CI and from the
//    maintainer's own environment locally.
//   dotnet Scripts/BannedTerms.cs [--packages-only | --restored]
//     exit 0 both clean; 1 a banned package or term (or a project file that cannot be read or parsed, or a lock file that is not valid JSON);
//     2 OE_BANNED_TERMS is not set (the package result is still printed, and a package hit still exits 1)
//       or git ls-files failed, or an unknown argument.
//     --packages-only runs the package gate alone (CI runs it unconditionally): exit 0 clean, 1 hit, 2 git failed.
//     --restored reads the libraries of every project.assets.json under the current folder (including
//     .git), without following links: a symlinked project.assets.json, or a symlinked directory whose final
//     target is outside the current folder, cannot be resolved, or is unreadable, fails closed (in-repo
//     directory links are skipped because the walk scans their target directly), and an unreadable folder
//     fails (run it after a restore: a package that an allowed one depends on is only there):
//     exit 0 clean, 1 a hit or no such file (a restore that did not run is not "ok").
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

// Package ids that never ship in a dependency graph here (licence terms: FluentAssertions; the Open Source
// Maintenance Fee licence: the three json-everything packages); an id that starts with one is banned too
// (FluentAssertions.Json). Extend this array.
string[] bannedPackages =
[
    "FluentAssertions",
    "JsonSchema.Net",
    "JsonPointer.Net",
    "Json.More.Net",
];

if (args.Length > 1 || (args.Length == 1 && args[0] is not ("--packages-only" or "--restored")))
{
    Console.Error.WriteLine("usage: dotnet Scripts/BannedTerms.cs [--packages-only | --restored]");
    return 2;
}

var packagesOnly = args.Length == 1 && args[0] == "--packages-only";
var restored = args.Length == 1 && args[0] == "--restored";
var packageHits = 0;
if (restored)
{
    return ScanRestored();
}

string[] entries;
try
{
    using var list = Process.Start(
        new ProcessStartInfo("git", "ls-files -s -z")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }
    )!;
    var output = list.StandardOutput.ReadToEnd();
    var error = list.StandardError.ReadToEnd();
    list.WaitForExit();
    if (list.ExitCode != 0)
    {
        Console.Error.WriteLine("git ls-files failed: " + error.Trim());
        return 2;
    }

    entries = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
}
catch (System.ComponentModel.Win32Exception exception)
{
    Console.Error.WriteLine("git could not be started: " + exception.Message);
    return 2;
}

// `git ls-files -s -z`: "<mode> <object> <stage>\t<path>". A gitlink (mode 160000, a submodule) is a
// directory that is not in this repository: its packages cannot be checked, so it fails. A symlink (120000)
// may point at a device or a pipe, and reading it could stall the gate: it is never followed, and one that
// the gate would have read fails like a submodule. Everything else is a regular file.
string[] projectExtensions = [".props", ".targets", ".projitems", ".user"];
var files = new SortedSet<string>(StringComparer.Ordinal);
foreach (var entry in entries)
{
    var tab = entry.IndexOf('\t', StringComparison.Ordinal);
    var mode = entry[..entry.IndexOf(' ', StringComparison.Ordinal)];
    var path = entry[(tab + 1)..];
    if (mode == "160000")
    {
        Console.WriteLine($"{path}: a submodule, packages cannot be checked");
        packageHits++;
    }
    else if (mode == "120000")
    {
        if (IsRead(path))
        {
            Console.WriteLine($"{path}: a symlink, packages behind it cannot be checked");
            packageHits++;
        }
    }
    else if (File.Exists(path))
    {
        files.Add(path);
    }
}

// The items that name a package id, and the attributes that carry it (MSBuild reads both without regard to case).
string[] packageItems =
[
    "PackageReference",
    "PackageVersion",
    "GlobalPackageReference",
    "PackageDownload",
];
string[] idAttributes = ["Include", "Update"];
string[] directives = ["#:package", "#:sdk"];

// A project file is parsed as XML; a file that one of them imports by a literal relative path is one too.
var projects = new Queue<string>(files.Where(IsProject));
var queued = new HashSet<string>(projects, StringComparer.Ordinal);
while (projects.TryDequeue(out var name))
{
    ScanProject(name);
}

foreach (var name in files)
{
    var file = Path.GetFileName(name);
    var extension = Path.GetExtension(name);
    if (file.Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase))
    {
        ScanJson(name);
    }
    else if (file.Equals("global.json", StringComparison.OrdinalIgnoreCase))
    {
        // The SDKs MSBuild restores are the names under msbuild-sdks.
        ScanJson(name, "msbuild-sdks");
    }
    else if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
    {
        // A file-based app names its packages and SDKs with `#:package <id>[@<version>]` and
        // `#:sdk <id>[@<version>]` directives.
        var lineNumber = 0;
        try
        {
            foreach (var line in File.ReadLines(name))
            {
                lineNumber++;
                var text = line.TrimStart();
                foreach (var directive in directives)
                {
                    if (!text.StartsWith(directive, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var id = text[directive.Length..].Trim().Split('@', 2)[0].Trim();
                    if (Banned(id))
                    {
                        Report(name, lineNumber, id);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Unreadable(name, exception);
        }
    }
}

Console.WriteLine(
    packageHits == 0 ? "banned-packages: ok" : $"banned-packages: {packageHits} hit(s)"
);

if (packagesOnly)
{
    return packageHits == 0 ? 0 : 1;
}

var pattern = Environment.GetEnvironmentVariable("OE_BANNED_TERMS");
if (string.IsNullOrWhiteSpace(pattern))
{
    Console.Error.WriteLine(
        "OE_BANNED_TERMS is not set; set it to a regular expression (see CONTRIBUTING.md)."
    );
    return packageHits == 0 ? 2 : 1;
}

var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
var hits = 0;
foreach (var name in files)
{
    try
    {
        if (Array.IndexOf(File.ReadAllBytes(name), (byte)0) >= 0)
        {
            continue;
        }

        var lineNumber = 0;
        foreach (var line in File.ReadLines(name))
        {
            lineNumber++;
            if (regex.IsMatch(line))
            {
                Console.WriteLine($"{name}:{lineNumber}: banned term");
                hits++;
            }
        }
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine(
            $"{name}: could not be read, terms cannot be checked: {exception.Message}"
        );
        hits++;
    }
}

Console.WriteLine(hits == 0 ? "banned-terms: ok" : $"banned-terms: {hits} hit(s)");
return hits == 0 && packageHits == 0 ? 0 : 1;

bool IsProject(string name) =>
    Path.GetExtension(name).EndsWith("proj", StringComparison.OrdinalIgnoreCase)
    || projectExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

// Whether the gate reads the tracked file for package ids.
bool IsRead(string name) =>
    IsProject(name)
    || Path.GetFileName(name).Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase)
    || Path.GetFileName(name).Equals("global.json", StringComparison.OrdinalIgnoreCase)
    || Path.GetExtension(name).Equals(".cs", StringComparison.OrdinalIgnoreCase);

void Unreadable(string name, Exception exception)
{
    Console.WriteLine(
        $"{name}: could not be read, packages cannot be checked: {exception.Message}"
    );
    packageHits++;
}

// Parses a project file: the package items, the SDKs it names, and the imports to read next.
void ScanProject(string name)
{
    XDocument project;
    try
    {
        // A project file has no DTD: an entity could hide an id or grow without bound. The file is
        // opened here: XmlReader.Create(string) reads its argument as a URI, so "%41" or "#" in a
        // tracked name would open another file than the one MSBuild builds.
        using var stream = File.OpenRead(name);
        using var reader = XmlReader.Create(
            stream,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }
        );
        project = XDocument.Load(reader, LoadOptions.SetLineInfo);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Unreadable(name, exception);
        return;
    }
    catch (XmlException exception)
    {
        Console.WriteLine(
            $"{name}: not well-formed XML, packages cannot be checked: {exception.Message}"
        );
        packageHits++;
        return;
    }

    foreach (var element in project.Descendants())
    {
        var elementName = element.Name.LocalName;
        var line = ((IXmlLineInfo)element).LineNumber;
        if (IsNamed(elementName, packageItems))
        {
            foreach (
                var attribute in element
                    .Attributes()
                    .Where(a => IsNamed(a.Name.LocalName, idAttributes))
            )
            {
                foreach (var id in Ids(attribute.Value))
                {
                    Report(name, line, id);
                }
            }
        }

        // An SDK is restored as a package: <Project Sdk="Id/version;Other">, <Import Sdk="Id">, <Sdk Name="Id">.
        var sdk = element
            .Attributes()
            .FirstOrDefault(a =>
                a.Name.LocalName.Equals(
                    elementName.Equals("Sdk", StringComparison.OrdinalIgnoreCase) ? "Name" : "Sdk",
                    StringComparison.OrdinalIgnoreCase
                )
                && (
                    elementName.Equals("Project", StringComparison.OrdinalIgnoreCase)
                    || elementName.Equals("Import", StringComparison.OrdinalIgnoreCase)
                    || elementName.Equals("Sdk", StringComparison.OrdinalIgnoreCase)
                )
            );
        if (sdk is not null)
        {
            foreach (var id in Ids(sdk.Value, sdk: true))
            {
                Report(name, line, id);
            }
        }

        // A literal relative import of a tracked file is read as a project file: MSBuild resolves it
        // from the folder of the importing file, splits the value at ";" and unescapes "%XX", and reads
        // a backslash as a slash on every OS. A path with a property or a wildcard cannot be resolved.
        if (
            elementName.Equals("Import", StringComparison.OrdinalIgnoreCase)
            && element
                .Attributes()
                .FirstOrDefault(a =>
                    a.Name.LocalName.Equals("Project", StringComparison.OrdinalIgnoreCase)
                )
                is { Value: var target }
        )
        {
            foreach (
                var part in target.Split(
                    ';',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                )
            )
            {
                FollowImport(name, line, part);
            }
        }
    }
}

void FollowImport(string importer, int line, string rawTarget)
{
    var openProperty = rawTarget.IndexOf("$(", StringComparison.Ordinal);
    var hasExpressionOrWildcard =
        (
            openProperty >= 0
            && rawTarget.IndexOf(')', openProperty + 2, StringComparison.Ordinal) >= 0
        )
        || rawTarget.Contains('*', StringComparison.Ordinal)
        || rawTarget.Contains('?', StringComparison.Ordinal);

    var target = MsBuildUnescape(rawTarget).Replace('\\', '/');

    string full;
    string relative;
    try
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(importer))!;
        full = Path.GetFullPath(target, folder);
        relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), full).Replace('\\', '/');
    }
    catch (Exception exception)
        when (exception is ArgumentException or NotSupportedException or PathTooLongException)
    {
        if (hasExpressionOrWildcard)
        {
            return;
        }

        // A path the file system cannot take names no file in this repository, but MSBuild may
        // read it differently: it cannot be checked, so it fails.
        Console.WriteLine(
            $"{importer}:{line}: imports a path that cannot be resolved ({exception.GetType().Name}): its packages cannot be checked"
        );
        packageHits++;
        return;
    }

    if (
        relative == ".."
        || relative.StartsWith("../", StringComparison.Ordinal)
        || Path.IsPathRooted(relative)
    )
    {
        // Outside the current folder, the repository root: not its content.
        return;
    }

    // Every tracked name that differs only in letter case is read: which one a file system picks is not ours to guess.
    var tracked = files
        .Where(f => f.Equals(relative, StringComparison.OrdinalIgnoreCase))
        .ToArray();
    foreach (var match in tracked)
    {
        if (queued.Add(match))
        {
            projects.Enqueue(match);
        }
    }

    if (!hasExpressionOrWildcard && tracked.Length == 0 && File.Exists(full))
    {
        Console.WriteLine(
            $"{importer}:{line}: imports {relative}, which is not a tracked regular file: its packages cannot be checked"
        );
        packageHits++;
    }
}

// Reads a JSON file for package ids: every property name, or, with `section`, those of the object that
// is the value of the top-level property of that name.
void ScanJson(string name, string? section = null)
{
    byte[] bytes;
    try
    {
        bytes = File.ReadAllBytes(name);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Unreadable(name, exception);
        return;
    }

    var reader = new Utf8JsonReader(
        bytes,
        new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip }
    );
    var inSection = section is null;
    try
    {
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                var property = reader.GetString();
                if (section is not null && reader.CurrentDepth == 1)
                {
                    inSection = property == section;
                }
                else if (
                    inSection
                    && (section is null || reader.CurrentDepth == 2)
                    && Banned(IdOf(property))
                )
                {
                    var line = 1 + bytes.AsSpan(0, (int)reader.TokenStartIndex).Count((byte)'\n');
                    Report(name, line, IdOf(property)!);
                }
            }
        }
    }
    catch (JsonException exception)
    {
        Console.WriteLine(
            $"{name}: not valid JSON, packages cannot be checked: {exception.Message}"
        );
        packageHits++;
    }
}

// An assets file names its libraries "<id>/<version>".
string? IdOf(string? library) => library?.Split('/', 2)[0];

// --restored: the libraries of every project.assets.json a restore wrote. A package that an allowed
// one depends on is in no tracked file, but it is here.
int ScanRestored()
{
    var assets = new List<string>();
    var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory.GetCurrentDirectory()));
    var rootPrefix = root + Path.DirectorySeparatorChar;
    var pathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    var stack = new Stack<DirectoryInfo>();
    stack.Push(new DirectoryInfo(root));

    while (stack.Count > 0)
    {
        var current = stack.Pop();
        FileSystemInfo[] entries;
        try
        {
            entries = current.GetFileSystemInfos();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var rel = Path.GetRelativePath(root, current.FullName).Replace('\\', '/');
            Unreadable(rel, exception);
            continue;
        }

        foreach (var entry in entries)
        {
            var isLink = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
            if (isLink)
            {
                var rel = Path.GetRelativePath(root, entry.FullName).Replace('\\', '/');
                if (entry.Name.Equals("project.assets.json", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"{rel}: a symlink, packages behind it cannot be checked");
                    packageHits++;
                    continue;
                }

                FileSystemInfo? resolved;
                try
                {
                    resolved = entry.ResolveLinkTarget(returnFinalTarget: true);
                }
                catch (Exception exception)
                    when (exception is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"{rel}: a symlink, packages behind it cannot be checked");
                    packageHits++;
                    continue;
                }

                if (resolved is null)
                {
                    Console.WriteLine($"{rel}: a symlink, packages behind it cannot be checked");
                    packageHits++;
                    continue;
                }

                var targetFull = Path.TrimEndingDirectorySeparator(
                    Path.GetFullPath(resolved.FullName)
                );
                FileAttributes targetAttributes;
                try
                {
                    targetAttributes = File.GetAttributes(targetFull);
                }
                catch (Exception exception)
                    when (exception is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Confirmed missing (dangling) target: nothing to scan behind it.
                    continue;
                }
                catch (Exception exception)
                    when (exception is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"{rel}: a symlink, packages behind it cannot be checked");
                    packageHits++;
                    continue;
                }

                if (
                    (targetAttributes & FileAttributes.Directory) != 0
                    && !targetFull.Equals(root, pathComparison)
                    && !targetFull.StartsWith(rootPrefix, pathComparison)
                )
                {
                    Console.WriteLine($"{rel}: a symlink, packages behind it cannot be checked");
                    packageHits++;
                }

                continue;
            }

            if (entry is DirectoryInfo dir)
            {
                stack.Push(dir);
            }
            else if (entry.Name.Equals("project.assets.json", StringComparison.OrdinalIgnoreCase))
            {
                assets.Add(Path.GetRelativePath(root, entry.FullName).Replace('\\', '/'));
            }
        }
    }

    if (assets.Count == 0 && packageHits == 0)
    {
        Console.WriteLine("no project.assets.json found: run dotnet restore first");
        return 1;
    }

    assets.Sort(StringComparer.Ordinal);
    foreach (var name in assets)
    {
        ScanJson(name, "libraries");
    }

    Console.WriteLine(
        packageHits == 0 ? "banned-packages: ok" : $"banned-packages: {packageHits} hit(s)"
    );
    return packageHits == 0 ? 0 : 1;
}

// MSBuild turns every "%XX" (two hex digits) into the one character of that value, so "%FF" is "\u00FF";
// Uri.UnescapeDataString reads a run of escapes as UTF-8 and leaves an invalid run as it is. An escape
// that is not two hex digits stays as written.
string MsBuildUnescape(string text)
{
    var result = new System.Text.StringBuilder(text.Length);
    for (var i = 0; i < text.Length; i++)
    {
        if (
            text[i] == '%'
            && i + 2 < text.Length
            && Uri.IsHexDigit(text[i + 1])
            && Uri.IsHexDigit(text[i + 2])
        )
        {
            result.Append((char)Convert.ToInt32(text.Substring(i + 1, 2), 16));
            i += 2;
        }
        else
        {
            result.Append(text[i]);
        }
    }

    return result.ToString();
}

IEnumerable<string> Ids(string? value, bool sdk = false) =>
    (value ?? "")
        .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(id => sdk ? id.Split('/', 2)[0] : id)
        .Where(id => Banned(MsBuildUnescape(id).Trim()));

bool IsNamed(string name, string[] candidates) =>
    candidates.Contains(name, StringComparer.OrdinalIgnoreCase);

bool Banned(string? id) =>
    id is not null && bannedPackages.Any(b => id.StartsWith(b, StringComparison.OrdinalIgnoreCase));

void Report(string file, int line, string id)
{
    // The id comes from the file: no control character reaches the log.
    Console.WriteLine(
        $"{file}:{line}: banned package {new string(id.Select(c => char.IsControl(c) ? '?' : c).ToArray())}"
    );
    packageHits++;
}
