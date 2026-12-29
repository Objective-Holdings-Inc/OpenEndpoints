// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Documents;

public sealed class FileDocumentSource : IApiDocumentSource
{
    private readonly IReadOnlyList<FileDocumentItem> _items;

    public FileDocumentSource(IReadOnlyList<FileDocumentItem> items)
    {
        _items = items;
    }

    public IReadOnlyList<SourceDocument> Read(
        MergeOptions options,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        var results = new List<SourceDocument>(_items.Count);
        foreach (var item in _items)
        {
            var resolved = Resolve(item.Path, options, diagnostics, item.ServiceId);
            if (resolved is null)
            {
                continue;
            }

            var bytes = (byte[]?)null;
            try
            {
                bytes = MergeConfiguration.ReadBoundedBytes(
                    resolved,
                    Math.Min(options.MaxDocumentBytes, MergeConfiguration.MAX_DOCUMENT_BYTES),
                    PathScope.Display(item.Path, options.AllowedRoots),
                    item.ServiceId
                );
            }
            catch (MergeParseException ex)
            {
                diagnostics.Add(ex.Diagnostic);
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.UnreadableFile,
                        MergeSeverity.Error,
                        "/",
                        $"File '{PathScope.Display(item.Path, options.AllowedRoots)}' could not be read.",
                        DiagnosticText.BoundedSource(item.ServiceId)
                    )
                );
                continue;
            }

            try
            {
                var node = StrictJsonParser.Parse(bytes, options, item.ServiceId);
                results.Add(
                    new SourceDocument
                    {
                        ServiceId = item.ServiceId,
                        Kind = item.Kind,
                        Root = node,
                        Path = resolved,
                        MountPrefix = item.MountPrefix,
                        Destination = item.Destination,
                        Order = item.Order,
                        StripPrefix = item.StripPrefix,
                        RouteHints = item.RouteHints,
                    }
                );
            }
            catch (MergeParseException ex)
            {
                diagnostics.Add(ex.Diagnostic);
            }
        }

        return results;
    }

    internal static string? Resolve(
        string path,
        MergeOptions options,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    ) => PathScope.ResolveFile(path, options.AllowedRoots, diagnostics, source);
}

public sealed class FileDocumentItem
{
    public required string ServiceId { get; init; }

    public required string Kind { get; init; }

    public required string Path { get; init; }

    public string? MountPrefix { get; init; }

    public string? Destination { get; init; }

    public int Order { get; init; }

    public bool StripPrefix { get; init; } = true;

    public Routing.RouteHints? RouteHints { get; init; }
}
