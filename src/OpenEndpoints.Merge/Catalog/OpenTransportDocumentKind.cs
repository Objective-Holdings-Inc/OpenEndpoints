using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.Catalog;

public sealed partial class OpenTransportDocumentKind : IApiDocumentKind
{
    public const string FormatMajorMinor = "1.0";

    [GeneratedRegex("^[a-z][a-z0-9]*(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceIdPattern();

    public string Kind => DocumentKindNames.OpenTransport;

    public bool Recognizes(JsonNode root) =>
        root is JsonObject obj
        && obj.ContainsKey("format")
        && obj.ContainsKey("types")
        && obj.ContainsKey("services");

    public NormalizedDocument Normalize(SourceDocument source, MergeOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<MergeDiagnostic>();
        if (source.Root is not JsonObject document)
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "Catalog must be an object.",
                    source.ServiceId
                )
            );
            return Fail(source, diagnostics);
        }

        var format = JsonTree.GetString(document, "format");
        if (format is null || !format.StartsWith("1.", StringComparison.Ordinal))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.CatalogFormat,
                    MergeSeverity.Error,
                    "/format",
                    $"OpenTransport catalog format 1.0 is required; found '{format ?? "<missing>"}'.",
                    source.ServiceId
                )
            );
            return Fail(source, diagnostics);
        }

        var minor = format.AsSpan(2);
        if (
            !int.TryParse(
                minor,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var minorValue
            )
            || minorValue > 0
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.CatalogFormat,
                    MergeSeverity.Error,
                    "/format",
                    $"Catalog minor '{format}' is higher than implemented 1.0.",
                    source.ServiceId
                )
            );
            return Fail(source, diagnostics);
        }

        var mounts = new List<MountContribution>();
        if (JsonTree.GetArray(document, "services") is { } services)
        {
            for (var i = 0; i < services.Count; i++)
            {
                if (services[i] is not JsonObject service)
                {
                    continue;
                }

                var id = JsonTree.GetString(service, "id");
                if (id is null || !ServiceIdPattern().IsMatch(id))
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.IdGrammar,
                            MergeSeverity.Error,
                            "/services/"
                                + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "/id",
                            $"Service id '{id}' does not match the catalog id grammar.",
                            source.ServiceId
                        )
                    );
                }

                var mount = JsonTree.GetString(service, "mount");
                if (!string.IsNullOrEmpty(mount))
                {
                    var path = mount.StartsWith('/', StringComparison.Ordinal)
                        ? mount
                        : "/" + mount;
                    mounts.Add(new MountContribution("webtransport", path));
                    mounts.Add(new MountContribution("websocket", path + "-ws"));
                }
            }
        }

        return new NormalizedDocument
        {
            ServiceId = source.ServiceId,
            Kind = Kind,
            Catalog = (JsonObject)document.DeepClone(),
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            Destination = source.Destination ?? source.ServiceId,
            StripPrefix = source.StripPrefix,
            Mounts = mounts,
            RouteHints = RouteHints.FromDocument(document),
            Diagnostics = diagnostics,
        };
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
            Destination = source.Destination ?? source.ServiceId,
            MountPrefix = source.MountPrefix ?? "/" + source.ServiceId,
            StripPrefix = source.StripPrefix,
        };
}
