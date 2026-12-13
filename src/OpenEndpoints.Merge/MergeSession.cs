// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge;

public static class MergeSession
{
    public const string OpenApiFileName = "openapi.json";
    public const string CatalogFileName = "catalog.json";
    public const string RouteTableFileName = "openendpoints.routes.json";
    public const string ReportFileName = "merge-report.json";

    public static MergeResult Execute(MergeConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var engine = new MergeEngine(configuration.Options);
        return engine.Merge(new FileDocumentSource(configuration.Documents));
    }

    /// <summary>Writes the report and, when the merge succeeded, the merged documents.</summary>
    /// <exception cref="MergeParseException">
    /// A folder or file could not be written (<see cref="OemCodes.WriteFailed"/>); its diagnostic
    /// names no path.
    /// </exception>
    public static void Write(MergeResult result, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        try
        {
            Directory.CreateDirectory(outputDirectory);
            File.WriteAllBytes(
                Path.Combine(outputDirectory, ReportFileName),
                result.WriteReportUtf8()
            );
            if (!result.Succeeded)
            {
                return;
            }

            if (result.OpenApi is not null)
            {
                File.WriteAllBytes(
                    Path.Combine(outputDirectory, OpenApiFileName),
                    result.WriteOpenApiUtf8()
                );
            }

            if (result.Catalog is not null)
            {
                File.WriteAllBytes(
                    Path.Combine(outputDirectory, CatalogFileName),
                    result.WriteCatalogUtf8()
                );
            }

            if (result.RouteTable is not null)
            {
                File.WriteAllBytes(
                    Path.Combine(outputDirectory, RouteTableFileName),
                    result.WriteRouteTableUtf8()
                );
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The exception text names an absolute path; the caller prints this diagnostic.
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.WriteFailed,
                    MergeSeverity.Error,
                    "/",
                    "The merge output could not be written."
                )
            );
        }
    }
}
