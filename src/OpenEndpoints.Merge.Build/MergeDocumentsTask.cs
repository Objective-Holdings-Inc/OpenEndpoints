// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
            var project = Path.GetFullPath(ProjectDirectory);
            var outputRaw = Path.IsPathRooted(OutputDirectory)
                ? OutputDirectory
                : Path.Combine(project, OutputDirectory);
            var outputDiagnostics = new List<MergeDiagnostic>();
            var output = PathScope.ResolveDirectory(
                outputRaw,
                [project],
                outputDiagnostics,
                project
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
                OnSchemaConflict = ParsePolicy<SchemaConflictPolicy>(OnSchemaConflict),
                OnOperationIdConflict = ParsePolicy<OperationIdConflictPolicy>(
                    OnOperationIdConflict
                ),
                GroupByService = GroupByService,
                AllowedRoots = roots,
            };

            var items = new List<FileDocumentItem>(Documents.Length);
            foreach (var document in Documents)
            {
                var spec = document.ItemSpec;
                var path = Path.IsPathRooted(spec)
                    ? Path.GetFullPath(spec)
                    : Path.GetFullPath(Path.Combine(project, spec));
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
                            spec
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
                        Order = ParseInt(document.GetMetadata("Order")),
                        StripPrefix = ParseBool(
                            document.GetMetadata("StripPrefix"),
                            defaultValue: true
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
                LogDiagnostic(diagnostic, file: FirstPath(items));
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
        var request = ParseLong(document.GetMetadata("RequestMicroseconds"));
        var idle = ParseLong(document.GetMetadata("IdleMicroseconds"));
        var limit = ParseLong(document.GetMetadata("MaxRequestBodyBytes"));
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
        var path = DiagnosticText.Printable(diagnostic.SourceA ?? file ?? "");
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
        foreach (var root in Split(allowedRoots))
        {
            roots.Add(
                Path.IsPathRooted(root)
                    ? Path.GetFullPath(root)
                    : Path.GetFullPath(Path.Combine(projectDirectory, root))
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

    private static TEnum ParsePolicy<TEnum>(string? value)
        where TEnum : struct, Enum =>
        string.IsNullOrWhiteSpace(value) ? default : Enum.Parse<TEnum>(value, ignoreCase: true);

    private static int ParseInt(string? value) =>
        int.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;

    private static long? ParseLong(string? value) =>
        long.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static bool ParseBool(string? value, bool defaultValue) =>
        string.IsNullOrWhiteSpace(value) ? defaultValue : bool.Parse(value);

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static string? FirstPath(List<FileDocumentItem> items) =>
        items.Count == 0 ? null : items[0].Path;
}
