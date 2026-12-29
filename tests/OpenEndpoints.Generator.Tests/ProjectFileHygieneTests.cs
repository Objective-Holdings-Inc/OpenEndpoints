// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// A project file names other repositories through an MSBuild property, never through an absolute path: such a
/// path is machine-specific and breaks two worktrees side by side. Every attribute value and text node of every
/// project, props, targets and solution file is read as XML; a value that starts at a file system root, a user
/// folder or a worktree folder is an offender, wherever it sits (an item, a condition, a command line).
/// </summary>
public sealed partial class ProjectFileHygieneTests
{
    private static readonly string[] Extensions = [".csproj", ".props", ".targets", ".slnx"];

    private static readonly string[] SkippedFolders = ["bin", "obj", "artifacts", "node_modules"];

    [Test]
    public async Task No_project_file_holds_an_absolute_path()
    {
        var offenders = new List<string>();
        foreach (var file in ProjectFiles(RepoRoot.Path))
        {
            var solution = string.Equals(
                System.IO.Path.GetExtension(file),
                ".slnx",
                StringComparison.OrdinalIgnoreCase
            );
            var document = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (var line in Offenders(document.Root!, solution))
            {
                offenders.Add($"{System.IO.Path.GetRelativePath(RepoRoot.Path, file)}:{line}");
            }
        }

        await Assert.That(offenders).IsEmpty();
    }

    [Test]
    [Arguments("""<A Include="/home/someone/Repos/x/x.csproj" />""", false, true)]
    [Arguments("""<A Include="/Users/someone/x/x.csproj" />""", false, true)]
    [Arguments("""<A Include="C:\work\x.csproj" />""", false, true)]
    [Arguments("""<A Include="D:/work/x.csproj" />""", false, true)]
    [Arguments("""<A Include="~/work/x.csproj" />""", false, true)]
    [Arguments("""<A Include="../.t3/worktrees/id/x.csproj" />""", false, true)]
    [Arguments("""<A Include="/repos/OpenTransport.NET" />""", false, true)]
    [Arguments("""<A Include="/opt/x" />""", false, true)]
    [Arguments("""<A Include="/mnt/c/work/x.csproj" />""", false, true)]
    [Arguments("""<A Include="/root/" />""", false, true)]
    [Arguments("""<A Include="//server/share/x.csproj" />""", false, true)]
    [Arguments("""<A Include="\\server\share\x.csproj" />""", false, true)]
    [Arguments("""<A Include="\work\x.csproj" />""", false, true)]
    [Arguments("""<A Include="%HOME%/work/x.csproj" />""", false, true)]
    [Arguments("""<A Include="$(HOME)/work/x.csproj" />""", false, true)]
    [Arguments("""<A Include="file:///home/someone/x.csproj" />""", false, true)]
    [Arguments("""<A Include="a.csproj;/opt/x/b.csproj" />""", false, true)]
    [Arguments("""<P Condition="Exists('/x/y/z.csproj')">v</P>""", false, true)]
    [Arguments("""<P Condition="'$(A)' == '' And Exists('/x/y/z.csproj')">v</P>""", false, true)]
    [Arguments("""<P>/repos/OpenTransport.NET</P>""", false, true)]
    [Arguments("""<E Command="dotnet run --project /opt/x/y.csproj" />""", false, true)]
    [Arguments("""<E Command="dotnet run --out=/opt/x/y" />""", false, true)]
    [Arguments("""<P>$([System.IO.Path]::Combine('/opt/x', 'y'))</P>""", false, true)]
    [Arguments("""<Project Path="/home/someone/x.csproj" />""", true, true)]
    [Arguments("""<A Include="$(OpenTransportSpec)/src/x.csproj" />""", false, false)]
    [Arguments("""<A Include="../../src/x/x.csproj" />""", false, false)]
    [Arguments(
        """<A Include="src/**/*.cs" Exclude="$(Root)/bin/**;$(Root)/obj/**" />""",
        false,
        false
    )]
    [Arguments("""<A Include="@(Compile)" Link="%(Filename)%(Extension)" />""", false, false)]
    [Arguments("""<A Include="$([MSBuild]::NormalizePath('$(Dir)../x'))" />""", false, false)]
    [Arguments(
        """<P>$([System.Text.RegularExpressions.Regex]::Replace('$(T)', '\s*;\s*', ';'))</P>""",
        false,
        false
    )]
    [Arguments("""<P Condition="'$(OS)' == 'Windows_NT'">v</P>""", false, false)]
    [Arguments("""<P Condition="Exists('$(Root)/vectors/manifest.json')">v</P>""", false, false)]
    [Arguments("""<E Command="dotnet msbuild /nologo /p:Configuration=Release" />""", false, false)]
    [Arguments("""<PackageProjectUrl>https://example.test/</PackageProjectUrl>""", false, false)]
    [Arguments(
        """<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003" />""",
        false,
        false
    )]
    [Arguments("""<Folder Name="/src/"><Project Path="src/x/x.csproj" /></Folder>""", true, false)]
    public async Task The_scan_flags_absolute_paths_and_nothing_else(
        string xml,
        bool solution,
        bool expected
    )
    {
        var found = Offenders(XElement.Parse(xml, LoadOptions.SetLineInfo), solution).Any();
        await Assert.That(found).IsEqualTo(expected);
    }

    // The line of every attribute value and text node under the element that holds an absolute path. A solution
    // names its projects by the Path attribute; the other attributes (a folder Name such as /src/) are labels.
    private static IEnumerable<int> Offenders(XElement root, bool solution)
    {
        foreach (var element in root.DescendantsAndSelf())
        {
            foreach (var attribute in element.Attributes())
            {
                var name = attribute.Name;
                if (
                    name.LocalName == "xmlns"
                    || name.NamespaceName == "http://www.w3.org/2000/xmlns/"
                )
                {
                    continue;
                }

                if (solution && name.LocalName != "Path")
                {
                    continue;
                }

                if (HoldsAbsolutePath(attribute.Value))
                {
                    yield return Line(attribute);
                }
            }

            if (solution)
            {
                continue;
            }

            foreach (var text in element.Nodes().OfType<XText>())
            {
                if (HoldsAbsolutePath(text.Value))
                {
                    yield return Line(text);
                }
            }
        }
    }

    private static int Line(XObject node) =>
        node is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : 0;

    private static bool HoldsAbsolutePath(string value) => Tokens(value).Any(IsAbsolutePath);

    // A token is absolute when it starts at a root: a slash with a further segment, a backslash, a drive letter, a
    // user folder, or a file URL that carries a path; or when it passes through a worktree folder.
    private static bool IsAbsolutePath(string token) =>
        token.Contains(".t3/worktrees", StringComparison.Ordinal) || AbsoluteToken().IsMatch(token);

    // Splits a value into the words a path can hide in: item lists, quoted arguments of a condition, the words of
    // a command line. A property, item or metadata reference counts as a relative prefix (its own text is
    // scanned too, because a property function can carry a literal path); a home folder variable is a root.
    private static List<string> Tokens(string value)
    {
        var text = HomeVariable().Replace(value, "~");
        var result = new List<string>();
        var current = new StringBuilder();
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if ((c is '$' or '@' or '%') && index + 1 < text.Length && text[index + 1] == '(')
            {
                var end = ClosingParenthesis(text, index + 1);
                var body = text.Substring(index + 2, end - index - 2);
                result.AddRange(Tokens(body));
                current.Append(body is "HOME" or "USERPROFILE" or "HOMEPATH" ? '~' : 'P');
                index = end;
            }
            else if (
                char.IsWhiteSpace(c)
                || c is ';' or '\'' or '"' or '(' or ')' or ',' or '=' or '<' or '>' or '|'
            )
            {
                Flush();
            }
            else
            {
                current.Append(c);
            }
        }

        Flush();
        return result;

        void Flush()
        {
            if (current.Length > 0)
            {
                result.Add(current.ToString());
                current.Clear();
            }
        }
    }

    private static int ClosingParenthesis(string text, int open)
    {
        var depth = 0;
        for (var index = open; index < text.Length; index++)
        {
            depth += text[index] switch
            {
                '(' => 1,
                ')' => -1,
                _ => 0,
            };
            if (depth == 0)
            {
                return index;
            }
        }

        return text.Length - 1;
    }

    // The project files of the repository: every file of the root and of every folder below it except hidden
    // folders and build output.
    private static IEnumerable<string> ProjectFiles(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            if (
                Extensions.Contains(
                    System.IO.Path.GetExtension(file),
                    StringComparer.OrdinalIgnoreCase
                )
            )
            {
                yield return file;
            }
        }

        foreach (var child in Directory.EnumerateDirectories(folder))
        {
            var name = System.IO.Path.GetFileName(child);
            if (name[0] == '.' || SkippedFolders.Contains(name))
            {
                continue;
            }

            foreach (var file in ProjectFiles(child))
            {
                yield return file;
            }
        }
    }

    [GeneratedRegex("""%(HOME|USERPROFILE|HOMEPATH)%""", RegexOptions.IgnoreCase)]
    private static partial Regex HomeVariable();

    // //server/share, /opt/x, \\server\share, \work\x, C:\work, C:/work, ~/work, file:///home/x
    [GeneratedRegex(
        """^(//|/[^/]*/|\\\\|\\[A-Za-z0-9._-]+[\\/]|[A-Za-z]:[\\/]|~[\\/]|file:/{2,3}[^/])"""
    )]
    private static partial Regex AbsoluteToken();
}
