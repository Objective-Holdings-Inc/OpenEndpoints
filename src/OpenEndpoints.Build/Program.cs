// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Build;

return ExtractCli.Run(args, Environment.CurrentDirectory, Console.Out, Console.Error);

internal static class ExtractCli
{
    internal const int Ok = 0;
    internal const int Usage = 2;
    internal const int Refused = 1;

    internal static int Run(
        string[] args,
        string workingDirectory,
        TextWriter output,
        TextWriter error
    )
    {
        args = ExpandResponseFile(args, workingDirectory);
        if (args.Length == 1 && args[0] is "--help" or "-h")
        {
            output.WriteLine(
                "openendpoints-gen extract-document --assembly <dll> --output <file> [--project-dir <dir>]"
            );
            output.WriteLine(
                "openendpoints-gen extract-catalog --assembly <dll> --output <file> [--project-dir <dir>]"
            );
            output.WriteLine(
                "openendpoints-gen @<file>  one argument per line (the MSBuild target passes paths this way)"
            );
            return Ok;
        }

        if (args.Length == 0 || args[0] is not ("extract-document" or "extract-catalog"))
        {
            error.WriteLine(
                "error OE0110: unexpected command; extract-document and extract-catalog are the commands"
            );
            return Usage;
        }

        var catalog = args[0] == "extract-catalog";
        string? assembly = null;
        string? target = null;
        var projectDir = workingDirectory;
        for (var i = 1; i < args.Length; i += 2)
        {
            if (
                i + 1 >= args.Length
                || args[i] is not ("--assembly" or "--output" or "--project-dir")
            )
            {
                error.WriteLine(
                    "error OE0110: unexpected argument '"
                        + (i < args.Length ? args[i] : "")
                        + "'; "
                        + args[0]
                        + " takes --assembly, --output and optional --project-dir"
                );
                return Usage;
            }

            if (args[i] == "--assembly")
            {
                assembly = Path.GetFullPath(Path.Combine(workingDirectory, args[i + 1]));
            }
            else if (args[i] == "--output")
            {
                target = args[i + 1];
            }
            else
            {
                projectDir = Path.GetFullPath(Path.Combine(workingDirectory, args[i + 1]));
            }
        }

        if (assembly is null || target is null)
        {
            error.WriteLine(
                "error OE0110: " + args[0] + " needs --assembly <dll> and --output <file>"
            );
            return Usage;
        }

        if (Path.IsPathRooted(target))
        {
            error.WriteLine(
                "error OE0101: unsafe-output: "
                    + target
                    + " is an absolute path; "
                    + (catalog ? "OpenEndpointsCatalogOutput" : "OpenEndpointsDocumentOutput")
                    + " must be relative to the project; nothing is written"
            );
            return Refused;
        }

        var resolved = Path.GetFullPath(Path.Combine(projectDir, target));
        if (DocumentExtractor.Escape(resolved, projectDir) is { } escaped)
        {
            error.WriteLine(
                "error OE0101: unsafe-output: " + target + " " + escaped + "; nothing is written"
            );
            return Refused;
        }

        if (DocumentExtractor.Refusal(resolved, projectDir) is { } unsafeTarget)
        {
            error.WriteLine(
                "error OE0101: unsafe-output: "
                    + target
                    + " "
                    + unsafeTarget
                    + "; nothing is written"
            );
            return Refused;
        }

        string? document;
        try
        {
            document = catalog
                ? DocumentExtractor.Read(
                    assembly,
                    "OpenEndpoints.Generated",
                    "OpenEndpointsCatalog",
                    "Json"
                )
                : DocumentExtractor.Read(assembly);
        }
        catch (BadImageFormatException e)
        {
            error.WriteLine("error OE0103: not-an-assembly: " + e.Message);
            return Refused;
        }

        if (document is null)
        {
            error.WriteLine(
                "error OE0102: no-document: "
                    + assembly
                    + (
                        catalog
                            ? " holds no OpenEndpointsCatalog.Json; set OpenEndpointsCatalog to true"
                            : " holds no OpenEndpointsDocument.Json; set OpenEndpointsDocument to true"
                    )
            );
            return Refused;
        }

        var written = DocumentExtractor.Write(resolved, document);
        output.WriteLine("openendpoints-gen: " + target + (written ? " written" : " unchanged"));
        return Ok;
    }

    private static string[] ExpandResponseFile(string[] args, string workingDirectory)
    {
        if (args.Length != 1 || args[0].Length < 2 || args[0][0] != '@')
        {
            return args;
        }

        var path = Path.GetFullPath(Path.Combine(workingDirectory, args[0].Substring(1)));
        return File.ReadAllLines(path).Where(static line => line.Length > 0).ToArray();
    }
}
