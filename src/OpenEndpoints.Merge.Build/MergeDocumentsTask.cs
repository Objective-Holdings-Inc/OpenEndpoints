// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using Microsoft.Build.Framework;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.Build;

public sealed class MergeDocumentsTask : Microsoft.Build.Utilities.Task
{
    [Required]
    public ITaskItem[] Documents { get; set; } = [];

    [Required]
    public string OutputDirectory { get; set; } = "";

    [Required]
    public string ProjectDirectory { get; set; } = "";

    public string Title { get; set; } = "Merged API";

    public string Version { get; set; } = "1.0.0";

    public string? Servers { get; set; }

    public string? AllowedRoots { get; set; }

    public string? OnSchemaConflict { get; set; }

    public string? OnOperationIdConflict { get; set; }

    public string? Self { get; set; }

    public bool GroupByService { get; set; } = true;

    public override bool Execute()
    {
        try
        {
            var project = MergeConfiguration.ResolveConfiguredPath(
                ".",
                ProjectDirectory,
                source: null,
                "/projectDirectory"
            );
            var outputRaw = MergeConfiguration.ResolveConfiguredPath(
                project,
                OutputDirectory,
                source: null,
                "/outputDirectory"
            );
            var outputDiagnostics = new List<MergeDiagnostic>();
            var output = PathScope.ResolveDirectory(
                outputRaw,
                [project],
                outputDiagnostics,
                PathScope.Display(outputRaw, [project])
            );
            if (output is null)
            {
                foreach (var diagnostic in outputDiagnostics)
                {
                    LogDiagnostic(diagnostic);
                }

                return false;
            }

            var roots = ParseRoots(AllowedRoots, project);
            var options = new MergeOptions
            {
                Title = string.IsNullOrWhiteSpace(Title) ? "Merged API" : Title,
                Version = string.IsNullOrWhiteSpace(Version) ? "1.0.0" : Version,
                Servers = InjectedServerAddress.Resolve(
                    Split(Servers) is { Length: > 0 } configured ? configured : null
                ),
                Self = string.IsNullOrWhiteSpace(Self) ? null : Self,
                OnSchemaConflict = ParsePolicy<SchemaConflictPolicy>(
                    OnSchemaConflict,
                    nameof(OnSchemaConflict)
                ),
                OnOperationIdConflict = ParsePolicy<OperationIdConflictPolicy>(
                    OnOperationIdConflict,
                    nameof(OnOperationIdConflict)
                ),
                GroupByService = GroupByService,
                AllowedRoots = roots,
            };

            var items = new List<FileDocumentItem>(Documents.Length);
            for (var i = 0; i < Documents.Length; i++)
            {
                var document = Documents[i];
                var spec = document.ItemSpec;
                var path = MergeConfiguration.ResolveConfiguredPath(
                    project,
                    spec,
                    source: null,
                    "/documents/" + i.ToString(CultureInfo.InvariantCulture) + "/path"
                );
                var serviceId = document.GetMetadata("ServiceId");
                var kind = document.GetMetadata("Kind");
                if (string.IsNullOrWhiteSpace(serviceId) || string.IsNullOrWhiteSpace(kind))
                {
                    LogDiagnostic(
                        new MergeDiagnostic(
                            OemCodes.InvalidConfig,
                            MergeSeverity.Error,
                            "/",
                            "OpenEndpointsDocument requires ServiceId and Kind metadata.",
                            PathScope.Display(path, roots)
                        )
                    );
                    continue;
                }

                items.Add(
                    new FileDocumentItem
                    {
                        ServiceId = serviceId,
                        Kind = kind,
                        Path = path,
                        MountPrefix = EmptyToNull(document.GetMetadata("MountPrefix")),
                        Destination = EmptyToNull(document.GetMetadata("Destination")),
                        Order = ParseInt(document.GetMetadata("Order"), "Order"),
                        StripPrefix = ParseBool(
                            document.GetMetadata("StripPrefix"),
                            defaultValue: true,
                            "StripPrefix"
                        ),
                        RouteHints = HintsFromMetadata(document),
                    }
                );
            }

            if (Log.HasLoggedErrors)
            {
                return false;
            }

            var configuration = new MergeConfiguration { Options = options, Documents = items };
            var result = MergeSession.Execute(configuration);
            foreach (var diagnostic in result.Report.Diagnostics)
            {
                LogDiagnostic(diagnostic, file: FirstDisplayPath(items, roots));
            }

            MergeSession.Write(result, output);

            return !Log.HasLoggedErrors && result.Succeeded;
        }
        catch (MergeParseException ex)
        {
            LogDiagnostic(ex.Diagnostic);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDiagnostic(
                new MergeDiagnostic(
                    OemCodes.UnreadableFile,
                    MergeSeverity.Error,
                    "/",
                    "A file or folder of the merge could not be accessed."
                )
            );
            return false;
        }
    }

    private static RouteHints? HintsFromMetadata(ITaskItem document)
    {
        var hosts = Split(EmptyToNull(document.GetMetadata("Hosts")));
        var protocols = Split(EmptyToNull(document.GetMetadata("Protocols")));
        var policies = Split(EmptyToNull(document.GetMetadata("Policies")));
        var request = ParseLong(document.GetMetadata("RequestMicroseconds"), "RequestMicroseconds");
        var idle = ParseLong(document.GetMetadata("IdleMicroseconds"), "IdleMicroseconds");
        var limit = ParseLong(document.GetMetadata("MaxRequestBodyBytes"), "MaxRequestBodyBytes");
        if (
            hosts.Length == 0
            && protocols.Length == 0
            && policies.Length == 0
            && request is null
            && idle is null
            && limit is null
        )
        {
            return null;
        }

        return new RouteHints
        {
            Hosts = hosts.Length == 0 ? null : hosts,
            Protocols = protocols.Length == 0 ? null : protocols,
            Policies = policies.Length == 0 ? null : policies,
            RequestMicroseconds = request,
            IdleMicroseconds = idle,
            MaxRequestBodyBytes = limit,
        };
    }

    private void LogDiagnostic(MergeDiagnostic diagnostic, string? file = null)
    {
        var path = DiagnosticText.NormalizeBounded(diagnostic.SourceA ?? file ?? "", 256);
        if (diagnostic.Severity == MergeSeverity.Error)
        {
            Log.LogError(
                subcategory: "OpenEndpoints.Merge",
                errorCode: diagnostic.Code,
                helpKeyword: null,
                file: path,
                lineNumber: 0,
                columnNumber: 0,
                endLineNumber: 0,
                endColumnNumber: 0,
                message: "{0}",
                DiagnosticText.Printable(diagnostic.Message)
            );
            return;
        }

        Log.LogWarning(
            subcategory: "OpenEndpoints.Merge",
            warningCode: diagnostic.Code,
            helpKeyword: null,
            file: path,
            lineNumber: 0,
            columnNumber: 0,
            endLineNumber: 0,
            endColumnNumber: 0,
            message: "{0}",
            DiagnosticText.Printable(diagnostic.Message)
        );
    }

    private static List<string> ParseRoots(string? allowedRoots, string projectDirectory)
    {
        var roots = new List<string> { projectDirectory };
        var configured = Split(allowedRoots);
        for (var i = 0; i < configured.Length; i++)
        {
            roots.Add(
                MergeConfiguration.ResolveConfiguredPath(
                    projectDirectory,
                    configured[i],
                    source: null,
                    "/allowedRoots/" + i.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        return roots;
    }

    private static string[] Split(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value.Split(
            ';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
    }

    private static TEnum ParsePolicy<TEnum>(string? value, string propertyName)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrEmpty(value))
        {
            return default;
        }

        if (MergeConfiguration.TryParsePolicy(value, out TEnum parsed))
        {
            return parsed;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                "/",
                $"'{propertyName}' value '{DiagnosticText.Bounded(value)}' is not recognized."
            )
        );
    }

    private static int ParseInt(string? value, string metadataName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        if (
            int.TryParse(
                value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var number
            )
        )
        {
            return number;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                "/",
                $"'{metadataName}' value '{DiagnosticText.Bounded(value)}' is not a valid 32-bit integer."
            )
        );
    }

    private static long? ParseLong(string? value, string metadataName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (
            long.TryParse(
                value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var number
            )
        )
        {
            return number;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                "/",
                $"'{metadataName}' value '{DiagnosticText.Bounded(value)}' is not a valid 64-bit integer."
            )
        );
    }

    private static bool ParseBool(string? value, bool defaultValue, string metadataName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return defaultValue;
        }

        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                "/",
                $"'{metadataName}' value '{DiagnosticText.Bounded(value)}' is not a valid boolean."
            )
        );
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static string? FirstDisplayPath(
        List<FileDocumentItem> items,
        IReadOnlyList<string> roots
    ) => items.Count == 0 ? null : PathScope.Display(items[0].Path, roots);
}
