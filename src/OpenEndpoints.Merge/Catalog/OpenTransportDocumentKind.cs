using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.Catalog;

public sealed class OpenTransportDocumentKind : IApiDocumentKind
{
    public const string FormatMajorMinor = "1.0";

    // The grammars are scans, not Regex objects: a shared Regex hands a second concurrent caller a
    // new runner, which makes the allocation of a merge depend on what else is running.

    /// <summary>^[a-z][a-z0-9]*(-[a-z0-9]+)*$ of OT-CAT-010, with the end of the text as the end.</summary>
    private static bool IsServiceId(string id)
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

    /// <summary>
    /// The JSON text of a value from a source document, which escapes every control and non-ASCII
    /// character, cut to 64 characters: the value may be as large as the document.
    /// </summary>
    private static string Shown(JsonNode? node)
    {
        var text = node?.ToJsonString() ?? "null";
        return text.Length <= 64 ? text : text[..64] + "...";
    }

    private static bool IsLowerAlphanumeric(char c) =>
        char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c);

    /// <summary>
    /// OT-CAT-070: a non-empty relative path of literal segments, each of which may begin with one
    /// dot, with no leading or trailing slash.
    /// </summary>
    private static bool IsMount(string mount)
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

        // OT-CAT-002 and the schema pattern of `format`: this reader implements exactly 1.0, so
        // every other text (another major, a higher minor, a leading zero, a trailing line feed, a
        // non-ASCII digit, a value that is not a string) is one refusal.
        if (
            !document.TryGetPropertyValue("format", out var formatNode)
            || formatNode is not JsonValue formatValue
            || !formatValue.TryGetValue<string>(out var format)
            || !string.Equals(format, FormatMajorMinor, StringComparison.Ordinal)
        )
        {
            var found = formatNode is null ? "<missing>" : Shown(formatNode);
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.CatalogFormat,
                    MergeSeverity.Error,
                    "/format",
                    $"OpenTransport catalog format {FormatMajorMinor} is required; found {found}.",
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
                if (id is null || !IsServiceId(id))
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

                if (service.TryGetPropertyValue("mount", out var mountNode))
                {
                    if (
                        mountNode is JsonValue mountValue
                        && mountValue.TryGetValue<string>(out var mount)
                        && IsMount(mount)
                    )
                    {
                        mounts.Add(new MountContribution("webtransport", "/" + mount));
                        mounts.Add(new MountContribution("websocket", "/" + mount + "-ws"));
                    }
                    else
                    {
                        diagnostics.Add(
                            new MergeDiagnostic(
                                OemCodes.InvalidMount,
                                MergeSeverity.Error,
                                "/services/"
                                    + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                    + "/mount",
                                $"Mount {Shown(mountNode)} is not a relative path of literal segments with no leading or trailing '/' (OT-CAT-070).",
                                source.ServiceId
                            )
                        );
                    }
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
