// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Catalog;

/// <summary>
/// The part of the catalog schema (OT-CAT-001) that the merge reads: the closed set of top-level
/// keys, the required keys, and the JSON type of every container and every text the merge or the
/// cross-kind entity link reads (a member the merge never reads, such as a hub <c>id</c>, is not
/// judged). The merge stops before <c>CatalogMerger</c> when this refuses a catalog, so the merger
/// reads these members without a type test.
/// <c>OpenEndpoints.Merge</c> references no OpenTransport assembly (design lock), so this is a
/// second copy of those rules, not the shared validator; whatever it does not read, it does not
/// judge, and the merged catalog is for a tool that runs the validator.
/// </summary>
internal static class CatalogSchema
{
    // The keys of a catalog (OT-CAT-001): any other key, at the top level, is refused. A key such
    // as `version` or `serializers` is the precursor dialect, and `x-openendpoints-route` is a
    // route hint, which a catalog never carries: only the merge configuration and the OpenAPI
    // documents may set one.
    private static readonly HashSet<string> Keys = new(StringComparer.Ordinal)
    {
        "$schema",
        "format",
        "info",
        "types",
        "services",
        "closedUses",
    };

    public static void Check(JsonObject document, string source, List<MergeDiagnostic> diagnostics)
    {
        foreach (var property in document)
        {
            if (!Keys.Contains(property.Key))
            {
                Refuse(
                    diagnostics,
                    source,
                    "/" + Pointer(property.Key),
                    $"The key {Shown(JsonValue.Create(property.Key))} is not a key of a catalog (OT-CAT-001)."
                );
            }
        }

        if (document["info"] is not JsonObject)
        {
            Refuse(diagnostics, source, "/info", "'info' must be an object (OT-CAT-001).");
        }

        if (document["types"] is not JsonArray types)
        {
            Refuse(diagnostics, source, "/types", "'types' must be an array (OT-CAT-001).");
        }
        else
        {
            for (var i = 0; i < types.Count; i++)
            {
                var path = "/types/" + Index(i);
                if (types[i] is not JsonObject type)
                {
                    Refuse(diagnostics, source, path, "A type entry must be an object.");
                }
                else
                {
                    RequireString(type, "name", path, diagnostics, source);
                    RequireString(type, "entry", path, diagnostics, source);
                    CheckEntries(type, "members", "name", path, diagnostics, source);
                    CheckEntries(type, "cases", "id", path, diagnostics, source);
                }
            }
        }

        if (document.TryGetPropertyValue("closedUses", out var closedUses))
        {
            if (closedUses is not JsonArray uses || uses.Any(static u => !IsStringNode(u)))
            {
                Refuse(
                    diagnostics,
                    source,
                    "/closedUses",
                    "'closedUses' must be an array of strings (OT-CAT-001)."
                );
            }
        }

        if (document["services"] is not JsonArray services)
        {
            Refuse(diagnostics, source, "/services", "'services' must be an array (OT-CAT-001).");
            return;
        }

        for (var i = 0; i < services.Count; i++)
        {
            CheckService(services[i], "/services/" + Index(i), diagnostics, source);
        }
    }

    /// <summary>
    /// The JSON text of a value from a source document, which escapes every control and non-ASCII
    /// character, cut to 64 characters: the value may be as large as the document.
    /// </summary>
    public static string Shown(JsonNode? node)
    {
        var text = node?.ToJsonString() ?? "null";
        return text.Length <= 64 ? text : text[..64] + "...";
    }

    public static string Index(int index) => index.ToString(CultureInfo.InvariantCulture);

    private static void CheckService(
        JsonNode? node,
        string path,
        List<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (node is not JsonObject service)
        {
            Refuse(diagnostics, source, path, "A service entry must be an object.");
            return;
        }

        // The id and the mount are read by the kind and by the merger: a string, whose grammar the
        // kind judges (OEM1109, OEM1118).
        RequireString(service, "id", path, diagnostics, source);
        OptionalString(service, "mount", path, diagnostics, source);
        OptionalString(service, "pattern", path, diagnostics, source);
        CheckOperations(service, path, diagnostics, source);
        if (service["hubs"] is not JsonArray hubs)
        {
            Refuse(diagnostics, source, path + "/hubs", "'hubs' must be an array (OT-CAT-001).");
            return;
        }

        for (var i = 0; i < hubs.Count; i++)
        {
            var hubPath = path + "/hubs/" + Index(i);
            if (hubs[i] is not JsonObject hub)
            {
                Refuse(diagnostics, source, hubPath, "A hub entry must be an object.");
                continue;
            }

            RequireString(hub, "pattern", hubPath, diagnostics, source);
            CheckOperations(hub, hubPath, diagnostics, source);
        }
    }

    private static void CheckOperations(
        JsonObject owner,
        string path,
        List<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (owner["operations"] is not JsonArray operations)
        {
            Refuse(
                diagnostics,
                source,
                path + "/operations",
                "'operations' must be an array (OT-CAT-001)."
            );
            return;
        }

        for (var i = 0; i < operations.Count; i++)
        {
            var operationPath = path + "/operations/" + Index(i);
            if (operations[i] is not JsonObject operation)
            {
                Refuse(diagnostics, source, operationPath, "An operation entry must be an object.");
                continue;
            }

            RequireString(operation, "name", operationPath, diagnostics, source);
            RequireString(operation, "pattern", operationPath, diagnostics, source);
        }
    }

    private static void RequireString(
        JsonObject owner,
        string name,
        string path,
        List<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (!IsString(owner, name))
        {
            Refuse(
                diagnostics,
                source,
                path + "/" + name,
                $"'{name}' must be a string (OT-CAT-001)."
            );
        }
    }

    /// <summary>An optional array of objects that each have a string member the merge reads.</summary>
    private static void CheckEntries(
        JsonObject owner,
        string array,
        string member,
        string path,
        List<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (!owner.TryGetPropertyValue(array, out var node))
        {
            return;
        }

        if (node is not JsonArray entries)
        {
            Refuse(
                diagnostics,
                source,
                path + "/" + array,
                $"'{array}' must be an array (OT-CAT-001)."
            );
            return;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var entryPath = path + "/" + array + "/" + Index(i);
            if (entries[i] is not JsonObject entry)
            {
                Refuse(diagnostics, source, entryPath, "An entry must be an object.");
                continue;
            }

            RequireString(entry, member, entryPath, diagnostics, source);
            if (array == "members")
            {
                OptionalString(entry, "type", entryPath, diagnostics, source);
            }
        }
    }

    private static bool IsStringNode(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out _);

    private static void OptionalString(
        JsonObject owner,
        string name,
        string path,
        List<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (owner.ContainsKey(name))
        {
            RequireString(owner, name, path, diagnostics, source);
        }
    }

    /// <summary>Whether the member is present and a JSON string.</summary>
    public static bool IsString(JsonObject owner, string name) =>
        owner.TryGetPropertyValue(name, out var node)
        && node is JsonValue value
        && value.TryGetValue<string>(out _);

    /// <summary>A key as one JSON pointer token (RFC 6901), cut to 64 characters on a code point.</summary>
    private static string Pointer(string key)
    {
        var length =
            key.Length > 64 && char.IsHighSurrogate(key[63]) ? 63 : Math.Min(key.Length, 64);
        var token = key[..length]
            .Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);
        return length < key.Length ? token + "..." : token;
    }

    private static void Refuse(
        List<MergeDiagnostic> diagnostics,
        string source,
        string location,
        string message
    ) =>
        diagnostics.Add(
            new MergeDiagnostic(
                OemCodes.InvalidCatalog,
                MergeSeverity.Error,
                location,
                message,
                source
            )
        );
}
