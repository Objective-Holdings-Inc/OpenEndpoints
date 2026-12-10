#!/usr/bin/env dotnet
// Two gates over the tracked files (git ls-files):
// 1. Banned packages, first and always: no commercial or community-licensed dependency in any
//    Objective-Holdings repository. Every tracked *.csproj, *.fsproj, *.vbproj, *.proj, *.props, *.targets,
//    *.projitems and *.user file is parsed as XML (the whole file, so attribute order, quote style, line
//    breaks, a ">" inside an attribute value and a character reference do not matter; element and attribute
//    names are matched in any letter case so that no spelling evades the gate, MSBuild item types being
//    case-insensitive): a PackageReference, PackageVersion, GlobalPackageReference or PackageDownload whose
//    Include or Update names, alone or in a ';' list, an id equal to or starting with a banned id (after the
//    "%XX" unescaping MSBuild applies) fails. A DTD is refused, never expanded. Not found: an id that an
//    MSBuild property builds ("Fluent$(X)"), a package item in a file of another extension that a project
//    imports or in another project type (*.esproj, *.shproj, *.sqlproj), a package restored through an SDK,
//    and a package that only a dependency pulls in.
//    So does such an id as a package name in a packages.lock.json, or in a `#:package` directive of a
//    tracked *.cs file.
// 2. Banned terms: a tracked file that mentions a term that must never ship here (product, tenant or
//    personal names). The terms are not stored here: they come from the OE_BANNED_TERMS environment
//    variable (a regular expression), set from the repository variable BANNED_TERMS in CI and from the
//    maintainer's own environment locally.
//   dotnet Scripts/BannedTerms.cs [--packages-only]
//     exit 0 both clean; 1 a banned package or term (or a project file that cannot be read or parsed, or a lock file that is not valid JSON);
//     2 OE_BANNED_TERMS is not set (the package result is still printed, and a package hit still exits 1)
//       or git ls-files failed, or an unknown argument.
//     --packages-only runs the package gate alone (CI runs it unconditionally): exit 0 clean, 1 hit, 2 git failed.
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

if (args.Length > 1 || (args.Length == 1 && args[0] != "--packages-only"))
{
    Console.Error.WriteLine("usage: dotnet Scripts/BannedTerms.cs [--packages-only]");
    return 2;
}

var packagesOnly = args.Length == 1;
string[] names;
try
{
    using var list = Process.Start(
        new ProcessStartInfo("git", "ls-files -z")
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

    names = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
}
catch (System.ComponentModel.Win32Exception exception)
{
    Console.Error.WriteLine("git could not be started: " + exception.Message);
    return 2;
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

var packageHits = 0;
foreach (var name in names.Where(File.Exists))
{
    var file = Path.GetFileName(name);
    var extension = Path.GetExtension(name);
    if (
        new[]
        {
            ".csproj",
            ".fsproj",
            ".vbproj",
            ".proj",
            ".props",
            ".targets",
            ".projitems",
            ".user",
        }.Contains(extension, StringComparer.OrdinalIgnoreCase)
    )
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
            Console.WriteLine(
                $"{name}: could not be read, packages cannot be checked: {exception.Message}"
            );
            packageHits++;
            continue;
        }
        catch (XmlException exception)
        {
            Console.WriteLine(
                $"{name}: not well-formed XML, packages cannot be checked: {exception.Message}"
            );
            packageHits++;
            continue;
        }

        foreach (var element in project.Descendants())
        {
            if (!IsNamed(element.Name.LocalName, packageItems))
            {
                continue;
            }

            foreach (
                var attribute in element
                    .Attributes()
                    .Where(a => IsNamed(a.Name.LocalName, idAttributes))
            )
            {
                foreach (var id in Ids(attribute.Value))
                {
                    Report(name, ((IXmlLineInfo)element).LineNumber, id);
                }
            }
        }
    }
    else if (file.Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase))
    {
        var bytes = File.ReadAllBytes(name);
        var reader = new Utf8JsonReader(
            bytes,
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip }
        );
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName && Banned(reader.GetString()))
                {
                    var line = 1 + bytes.AsSpan(0, (int)reader.TokenStartIndex).Count((byte)'\n');
                    Report(name, line, reader.GetString()!);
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
    else if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
    {
        // A file-based app names its packages with `#:package <id>[@<version>]` directives.
        var lineNumber = 0;
        foreach (var line in File.ReadLines(name))
        {
            lineNumber++;
            var text = line.TrimStart();
            if (!text.StartsWith("#:package", StringComparison.Ordinal))
            {
                continue;
            }

            var reference = text["#:package".Length..].Trim();
            var id = reference.Split('@', 2)[0].Trim();
            if (Banned(id))
            {
                Report(name, lineNumber, id);
            }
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
foreach (var name in names.Where(File.Exists))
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

Console.WriteLine(hits == 0 ? "banned-terms: ok" : $"banned-terms: {hits} hit(s)");
return hits == 0 && packageHits == 0 ? 0 : 1;

IEnumerable<string> Ids(string? value) =>
    (value ?? "")
        .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Where(id => Banned(Uri.UnescapeDataString(id).Trim()));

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
