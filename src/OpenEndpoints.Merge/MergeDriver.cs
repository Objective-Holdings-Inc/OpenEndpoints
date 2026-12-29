// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge;

public static class MergeDriver
{
    public const int ExitSuccess = 0;
    public const int ExitMergeError = 1;
    public const int ExitUsage = 2;
    public const int ExitIo = 3;

    public static int Run(string configPath, string outputDirectory, TextWriter diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(diagnostics);
        try
        {
            outputDirectory = MergeConfiguration.ResolveConfiguredPath(
                ".",
                outputDirectory,
                source: null,
                "/outputDirectory"
            );
            var configuration = MergeConfiguration.Load(configPath);
            var result = MergeSession.Execute(configuration);
            foreach (var diagnostic in result.Report.Diagnostics)
            {
                WriteDiagnostic(diagnostics, diagnostic);
            }

            MergeSession.Write(result, outputDirectory);

            return result.Succeeded ? ExitSuccess : ExitMergeError;
        }
        catch (MergeParseException ex)
        {
            WriteDiagnostic(diagnostics, ex.Diagnostic);
            return ExitIo;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The exception text names an absolute path.
            WriteDiagnostic(
                diagnostics,
                new MergeDiagnostic(
                    OemCodes.UnreadableFile,
                    MergeSeverity.Error,
                    "/",
                    $"Config file '{MergeConfiguration.DisplayFileName(configPath)}' could not be read."
                )
            );
            return ExitIo;
        }
    }

    public static bool TryParseArgs(
        string[] args,
        out string? configPath,
        out string? outputDirectory
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        configPath = null;
        outputDirectory = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "--help")
            {
                return false;
            }

            if (arg == "--config" && i + 1 < args.Length)
            {
                configPath = args[++i];
                continue;
            }

            if (arg == "--out" && i + 1 < args.Length)
            {
                outputDirectory = args[++i];
                continue;
            }

            return false;
        }

        return !string.IsNullOrWhiteSpace(configPath)
            && !string.IsNullOrWhiteSpace(outputDirectory);
    }

    private static void WriteDiagnostic(TextWriter writer, MergeDiagnostic diagnostic) =>
        writer.WriteLine(DiagnosticText.Line(diagnostic));
}
