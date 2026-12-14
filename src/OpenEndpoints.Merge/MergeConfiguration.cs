// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge;

public sealed class MergeConfiguration
{
    private static readonly HashSet<string> RootKeys = new(StringComparer.Ordinal)
    {
        "title",
        "version",
        "servers",
        "self",
        "jsonSchemaDialect",
        "onSchemaConflict",
        "onOperationIdConflict",
        "groupByService",
        "allowPartial",
        "maxDocumentBytes",
        "maxNestingDepth",
        "allowedRoots",
        "documents",
    };

    private static readonly HashSet<string> DocumentKeys = new(StringComparer.Ordinal)
    {
        "serviceId",
        "kind",
        "path",
        "mountPrefix",
        "destination",
        "order",
        "stripPrefix",
        "routeHints",
    };

    public required MergeOptions Options { get; init; }

    public required IReadOnlyList<FileDocumentItem> Documents { get; init; }

    public static MergeConfiguration Load(string configPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        var full = Path.GetFullPath(configPath);
        if (!File.Exists(full))
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.MissingFile,
                    MergeSeverity.Error,
                    "/",
                    $"Config file '{configPath}' does not exist."
                )
            );
        }

        var bytes = File.ReadAllBytes(full);
        var node = StrictJsonParser.Parse(bytes, MergeOptions.Default, full);
        var directory = Path.GetDirectoryName(full) ?? Directory.GetCurrentDirectory();
        return Parse(node, directory, full, Environment.GetEnvironmentVariable);
    }

    public static MergeConfiguration Parse(
        JsonNode node,
        string baseDirectory,
        string sourceName,
        Func<string, string?>? getVariable = null
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        if (node is not JsonObject root)
        {
            throw Invalid(sourceName, "/", "merge.json must be an object.");
        }

        RefuseUnknown(root, RootKeys, sourceName, "/");
        var title = RequireString(root, "title", sourceName);
        var version = RequireString(root, "version", sourceName);
        var allowedRoots = ReadStringArray(root, "allowedRoots", sourceName, "/allowedRoots");
        var resolvedRoots = ResolveRoots(allowedRoots, baseDirectory);
        var options = new MergeOptions
        {
            Title = title,
            Version = version,
            Servers = InjectedServerAddress.Resolve(
                ReadStringArray(root, "servers", sourceName, "/servers"),
                getVariable
            ),
            Self = OptionalString(root, "self", sourceName, "/self"),
            JsonSchemaDialect = OptionalString(
                root,
                "jsonSchemaDialect",
                sourceName,
                "/jsonSchemaDialect"
            ),
            OnSchemaConflict = ReadPolicy<SchemaConflictPolicy>(
                root,
                "onSchemaConflict",
                sourceName
            ),
            OnOperationIdConflict = ReadPolicy<OperationIdConflictPolicy>(
                root,
                "onOperationIdConflict",
                sourceName
            ),
            GroupByService = OptionalBool(root, "groupByService", sourceName, "/groupByService")
                ?? true,
            AllowPartial = OptionalBool(root, "allowPartial", sourceName, "/allowPartial") ?? false,
            MaxDocumentBytes = OptionalInt(
                root,
                "maxDocumentBytes",
                sourceName,
                "/maxDocumentBytes"
            ) ?? MergeOptions.Default.MaxDocumentBytes,
            MaxNestingDepth = OptionalInt(root, "maxNestingDepth", sourceName, "/maxNestingDepth")
                ?? MergeOptions.Default.MaxNestingDepth,
            AllowedRoots = resolvedRoots,
        };

        if (!root.TryGetPropertyValue("documents", out var documentsNode) || documentsNode is null)
        {
            throw Invalid(sourceName, "/documents", "merge.json requires a documents array.");
        }

        if (documentsNode is not JsonArray documents)
        {
            throw Invalid(sourceName, "/documents", "documents must be an array.");
        }

        var items = new List<FileDocumentItem>(documents.Count);
        for (var i = 0; i < documents.Count; i++)
        {
            var pointer = "/documents/" + i.ToString(CultureInfo.InvariantCulture);
            if (documents[i] is not JsonObject document)
            {
                throw Invalid(sourceName, pointer, "Each document entry must be an object.");
            }

            RefuseUnknown(document, DocumentKeys, sourceName, pointer);
            var relative = RequireString(document, "path", sourceName, pointer + "/path");
            var path = Path.IsPathRooted(relative)
                ? Path.GetFullPath(relative)
                : Path.GetFullPath(Path.Combine(baseDirectory, relative));
            items.Add(
                new FileDocumentItem
                {
                    ServiceId = RequireString(
                        document,
                        "serviceId",
                        sourceName,
                        pointer + "/serviceId"
                    ),
                    Kind = RequireString(document, "kind", sourceName, pointer + "/kind"),
                    Path = path,
                    MountPrefix = OptionalString(
                        document,
                        "mountPrefix",
                        sourceName,
                        pointer + "/mountPrefix"
                    ),
                    Destination = OptionalString(
                        document,
                        "destination",
                        sourceName,
                        pointer + "/destination"
                    ),
                    Order = OptionalInt(document, "order", sourceName, pointer + "/order") ?? 0,
                    StripPrefix = OptionalBool(
                        document,
                        "stripPrefix",
                        sourceName,
                        pointer + "/stripPrefix"
                    ) ?? true,
                    RouteHints = document.TryGetPropertyValue("routeHints", out var hints)
                        ? RouteHints.FromExtension(hints)
                        : null,
                }
            );
        }

        return new MergeConfiguration { Options = options, Documents = items };
    }

    private static string[] ResolveRoots(string[]? allowedRoots, string baseDirectory)
    {
        if (allowedRoots is null || allowedRoots.Length == 0)
        {
            return [Path.GetFullPath(baseDirectory)];
        }

        return allowedRoots
            .Select(root =>
                Path.IsPathRooted(root)
                    ? Path.GetFullPath(root)
                    : Path.GetFullPath(Path.Combine(baseDirectory, root))
            )
            .ToArray();
    }

    private static void RefuseUnknown(
        JsonObject obj,
        HashSet<string> allowed,
        string source,
        string pointer
    )
    {
        foreach (var property in obj)
        {
            if (!allowed.Contains(property.Key))
            {
                throw Invalid(
                    source,
                    pointer == "/" ? "/" + property.Key : pointer + "/" + property.Key,
                    $"Unknown property '{property.Key}'."
                );
            }
        }
    }

    private static string RequireString(
        JsonObject obj,
        string name,
        string source,
        string? pointer = null
    )
    {
        var value = OptionalString(obj, name, source, pointer ?? "/" + name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw Invalid(source, pointer ?? "/" + name, $"'{name}' is required.");
        }

        return value;
    }

    private static string? OptionalString(
        JsonObject obj,
        string name,
        string source,
        string pointer
    )
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out var text))
        {
            return text;
        }

        throw Invalid(source, pointer, $"'{name}' must be a string.");
    }

    private static bool? OptionalBool(JsonObject obj, string name, string source, string pointer)
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value && value.TryGetValue<bool>(out var flag))
        {
            return flag;
        }

        throw Invalid(source, pointer, $"'{name}' must be a boolean.");
    }

    private static int? OptionalInt(JsonObject obj, string name, string source, string pointer)
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value)
        {
            if (value.TryGetValue<int>(out var i))
            {
                return i;
            }

            if (value.TryGetValue<JsonElement>(out var element) && element.TryGetInt32(out var n))
            {
                return n;
            }
        }

        throw Invalid(source, pointer, $"'{name}' must be an integer.");
    }

    private static string[]? ReadStringArray(
        JsonObject obj,
        string name,
        string source,
        string pointer
    )
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is not JsonArray array)
        {
            throw Invalid(source, pointer, $"'{name}' must be an array of strings.");
        }

        var values = new string[array.Count];
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
            {
                values[i] = text;
                continue;
            }

            throw Invalid(
                source,
                pointer + "/" + i.ToString(CultureInfo.InvariantCulture),
                $"'{name}' entries must be strings."
            );
        }

        return values;
    }

    private static TEnum ReadPolicy<TEnum>(JsonObject obj, string name, string source)
        where TEnum : struct, Enum
    {
        var text = OptionalString(obj, name, source, "/" + name);
        if (text is null)
        {
            return default;
        }

        if (Enum.TryParse(text, ignoreCase: true, out TEnum value))
        {
            return value;
        }

        throw Invalid(source, "/" + name, $"'{name}' value '{text}' is not recognized.");
    }

    private static MergeParseException Invalid(string source, string pointer, string message) =>
        new(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                pointer,
                message,
                source
            )
        );
}
