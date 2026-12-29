// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;
using OpenTransport.Validation;

namespace OpenEndpoints.Merge.Catalog;

public sealed class OpenTransportDocumentKind : IApiDocumentKind
{
    public const string FormatMajorMinor = "1.0";

    internal const string FORMAT_11 = "1.1";

    internal const int MAX_NAMESPACE_LENGTH = 256;

    internal static bool IsSupportedFormat(string? format) =>
        string.Equals(format, FormatMajorMinor, StringComparison.Ordinal)
        || string.Equals(format, FORMAT_11, StringComparison.Ordinal);

    /// <summary>^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)*$ of OT-CAT-097, at most 256 characters.</summary>
    internal static bool IsNamespace(string text)
    {
        if (text.Length is 0 or > MAX_NAMESPACE_LENGTH)
        {
            return false;
        }

        var segmentStart = true;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (segmentStart)
            {
                if (!char.IsAsciiLetterUpper(c))
                {
                    return false;
                }

                segmentStart = false;
            }
            else if (c == '.')
            {
                segmentStart = true;
            }
            else if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return !segmentStart;
    }

    // The grammars are scans, not Regex objects: a shared Regex hands a second concurrent caller a
    // new runner, which makes the allocation of a merge depend on what else is running.

    /// <summary>^[a-z][a-z0-9]*(-[a-z0-9]+)*$ of OT-CAT-010, with the end of the text as the end.</summary>
    internal static bool IsServiceId(string id)
    {
        if (id.Length == 0 || !char.IsAsciiLetterLower(id[0]))
        {
            return false;
        }

        for (var i = 1; i < id.Length; i++)
        {
            var valid =
                id[i] == '-'
                    ? i + 1 < id.Length && IsLowerAlphanumeric(id[i + 1])
                    : IsLowerAlphanumeric(id[i]);
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsLowerAlphanumeric(char c) =>
        char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c);

    /// <summary>
    /// OT-CAT-070: a non-empty relative path of literal segments, each of which may begin with one
    /// dot, with no leading or trailing slash.
    /// </summary>
    internal static bool IsMount(string mount)
    {
        foreach (var range in mount.AsSpan().Split('/'))
        {
            var segment = mount.AsSpan(range);
            if (!segment.IsEmpty && segment[0] == '.')
            {
                segment = segment[1..];
            }

            if (segment.IsEmpty || !char.IsAsciiLetterOrDigit(segment[0]))
            {
                return false;
            }

            foreach (var c in segment[1..])
            {
                if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public string Kind => DocumentKindNames.OpenTransport;

    public NormalizedDocument Normalize(SourceDocument source, MergeOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<MergeDiagnostic>();
        if (StrictJsonParser.IsPrototypePollutionKey(source.ServiceId))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.PrototypePollutionKey,
                    MergeSeverity.Error,
                    "/serviceId",
                    "ServiceId must not use a forbidden prototype-pollution property name.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        if (
            source.Destination is not null
            && StrictJsonParser.IsPrototypePollutionKey(source.Destination)
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.PrototypePollutionKey,
                    MergeSeverity.Error,
                    "/destination",
                    "Destination must not use a forbidden prototype-pollution property name.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        if (source.Root is not JsonObject document)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "Catalog must be an object.",
                    DiagnosticText.BoundedSource(source.ServiceId)
                )
            );
            return Fail(source, diagnostics);
        }

        var clampedMaxDepth = Math.Clamp(
            options.MaxNestingDepth,
            1,
            MergeConfiguration.MAX_NESTING_DEPTH
        );

        // OT-CAT-002 and the schema pattern of `format`: this reader implements exactly 1.0 and
        // 1.1, so every other text (another major, a higher minor, a leading zero, a trailing line
        // feed, a non-ASCII digit, a value that is not a string) is one refusal.
        if (CheckFormat(document, source.ServiceId) is { } formatError)
        {
            diagnostics.Add(formatError);
            var formatTreeError = JsonTree.ValidateTree(document, clampedMaxDepth);
            if (formatTreeError == JsonTreeValidationError.PrototypePollutionKey)
            {
                diagnostics.Add(
                    JsonTree.CreateValidationDiagnostic(
                        formatTreeError,
                        clampedMaxDepth,
                        source.ServiceId
                    )!
                );
            }

            return Fail(source, diagnostics);
        }

        // OT-CAT-001: a catalog that has a key or a container the schema refuses is refused whole,
        // never read in part.
        CatalogSchema.Check(document, source.ServiceId, diagnostics, clampedMaxDepth);
        var treeError = JsonTree.ValidateTree(document, clampedMaxDepth);
        if (diagnostics.Count > 0)
        {
            if (treeError == JsonTreeValidationError.PrototypePollutionKey)
            {
                diagnostics.Add(
                    JsonTree.CreateValidationDiagnostic(
                        treeError,
                        clampedMaxDepth,
                        source.ServiceId
                    )!
                );
            }

            return Fail(source, diagnostics);
        }

        if (
            JsonTree.CreateValidationDiagnostic(treeError, clampedMaxDepth, source.ServiceId) is
            { } treeDiag
        )
        {
            diagnostics.Add(treeDiag);
            return Fail(source, diagnostics);
        }

        var mounts = new List<MountContribution>();
        ValidateServiceIdsAndMounts(document, source.ServiceId, diagnostics, mounts);
        var cloned = (JsonObject)JsonTree.Clone(document)!;
        if (diagnostics.Count == 0)
        {
            ValidateWithSharedValidator(cloned, source.ServiceId, clampedMaxDepth, diagnostics);
        }

        return new NormalizedDocument
        {
            ServiceId = source.ServiceId,
            Kind = Kind,
            Catalog = cloned,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            Destination = string.IsNullOrWhiteSpace(source.Destination)
                ? source.ServiceId
                : source.Destination,
            StripPrefix = source.StripPrefix,
            Mounts = mounts,
            Diagnostics = diagnostics,
        };
    }

    internal static MergeDiagnostic? CheckFormat(JsonObject document, string source)
    {
        var hasFormat = document.TryGetPropertyValue("format", out var formatNode);
        if (
            !hasFormat
            || formatNode is not JsonValue formatValue
            || (
                JsonTree.TryGetElement(formatValue, out var formatElement)
                && (
                    formatElement.ValueKind != JsonValueKind.String
                    || JsonMarshal.GetRawUtf8Value(formatElement).Length > 20
                )
            )
            || !formatValue.TryGetValue<string>(out var format)
            || !IsSupportedFormat(format)
        )
        {
            var found = !hasFormat ? "<missing>" : CatalogSchema.Shown(formatNode);
            return new MergeDiagnostic(
                OemCodes.CatalogFormat,
                MergeSeverity.Error,
                "/format",
                $"OpenTransport catalog format {FormatMajorMinor} or {FORMAT_11} is required; found {found}.",
                DiagnosticText.BoundedSource(source)
            );
        }

        return null;
    }

    internal static void ValidateServiceIdsAndMounts(
        JsonObject document,
        string source,
        List<MergeDiagnostic> diagnostics,
        List<MountContribution>? mounts = null
    )
    {
        var idCap = new DiagnosticCap(diagnostics, OemCodes.IdGrammar, "invalid service id");
        var mountCap = new DiagnosticCap(diagnostics, OemCodes.InvalidMount, "invalid mount");
        var services = document["services"]!.AsArray();
        for (var i = 0; i < services.Count; i++)
        {
            var service = services[i]!.AsObject();
            if (!IsServiceId(service["id"]!.GetValue<string>()))
            {
                if (idCap.IsFull)
                {
                    idCap.CountOnly();
                }
                else
                {
                    idCap.Record(
                        new MergeDiagnostic(
                            OemCodes.IdGrammar,
                            MergeSeverity.Error,
                            "/services/" + CatalogSchema.Index(i) + "/id",
                            $"Service id {CatalogSchema.Shown(service["id"])} does not match the catalog id grammar.",
                            source
                        )
                    );
                }
            }

            if (service.TryGetPropertyValue("mount", out var mountNode))
            {
                var mount = mountNode!.GetValue<string>();
                if (IsMount(mount))
                {
                    if (mounts is not null)
                    {
                        mounts.Add(new MountContribution("webtransport", "/" + mount));
                        mounts.Add(new MountContribution("websocket", "/" + mount + "-ws"));
                    }
                }
                else if (mountCap.IsFull)
                {
                    mountCap.CountOnly();
                }
                else
                {
                    mountCap.Record(
                        new MergeDiagnostic(
                            OemCodes.InvalidMount,
                            MergeSeverity.Error,
                            "/services/" + CatalogSchema.Index(i) + "/mount",
                            $"Mount {CatalogSchema.Shown(mountNode)} is not a relative path of literal segments with no leading or trailing '/' (OT-CAT-070).",
                            source
                        )
                    );
                }
            }
        }

        idCap.Close();
        mountCap.Close();
    }

    internal static void ValidateWithSharedValidator(
        JsonObject document,
        string source,
        int maxDepth,
        List<MergeDiagnostic> diagnostics
    )
    {
        var validator = new SpecValidator(
            new ValidationOptions
            {
                Kind = DocumentKind.Catalog,
                IncludeLineColumn = false,
                MaxJsonDepth = maxDepth,
                MaxFindings = CatalogSchema.MAX_LISTED,
            }
        );
        var result = validator.Validate(document.ToJsonString());
        if (result.Findings.Count == 0)
        {
            return;
        }

        AppendFindings(result.Findings, source, diagnostics);
    }

    internal static void AppendFindings(
        IReadOnlyList<Finding> findings,
        string source,
        List<MergeDiagnostic> diagnostics
    )
    {
        var boundedSource = DiagnosticText.BoundedSource(source);
        foreach (var finding in findings)
        {
            var rawLocation = string.IsNullOrEmpty(finding.Path) ? "/" : finding.Path;
            var location = CapPointer(rawLocation);
            var severity =
                finding.Severity == FindingSeverity.Warning
                    ? MergeSeverity.Warning
                    : MergeSeverity.Error;
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidCatalog,
                    severity,
                    location,
                    $"{finding.Code}: {finding.Message}",
                    boundedSource
                )
            );
        }
    }

    private static string CapPointer(string pointer)
    {
        if (pointer.Length <= CatalogSchema.MAX_POINTER_LENGTH)
        {
            return pointer;
        }

        var cut = char.IsHighSurrogate(pointer[CatalogSchema.MAX_POINTER_LENGTH - 1])
            ? CatalogSchema.MAX_POINTER_LENGTH - 1
            : CatalogSchema.MAX_POINTER_LENGTH;
        return pointer[..cut];
    }

    private static NormalizedDocument Fail(
        SourceDocument source,
        List<MergeDiagnostic> diagnostics
    ) =>
        new()
        {
            ServiceId = source.ServiceId,
            Kind = DocumentKindNames.OpenTransport,
            Diagnostics = diagnostics,
            Destination = string.IsNullOrWhiteSpace(source.Destination)
                ? source.ServiceId
                : source.Destination,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            StripPrefix = source.StripPrefix,
        };
}
