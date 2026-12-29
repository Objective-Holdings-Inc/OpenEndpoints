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
    /// <summary>Upper bound on configured JSON nesting depth, aligned with <see cref="Utf8JsonWriter"/> default max depth.</summary>
    internal const int MAX_NESTING_DEPTH = 1000;

    /// <summary>Upper bound on configured <c>maxDocumentBytes</c> (128 MiB).</summary>
    internal const int MAX_DOCUMENT_BYTES = 128 * 1024 * 1024;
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
        var full = ResolveConfiguredPath(".", configPath, source: null, "/configPath");
        var displayName = DisplayFileName(full);
        if (!File.Exists(full))
        {
            if (Directory.Exists(full))
            {
                throw new MergeParseException(
                    PathScope.CreateRegularFileFailureDiagnostic(
                        RegularFileCheckStatus.NotRegularFile,
                        displayName,
                        displayName
                    )
                );
            }

            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.MissingFile,
                    MergeSeverity.Error,
                    "/",
                    $"Config file '{displayName}' does not exist."
                )
            );
        }

        var bytes = ReadBoundedBytes(
            full,
            MergeOptions.Default.MaxDocumentBytes,
            displayName,
            displayName
        );
        var node = StrictJsonParser.Parse(bytes, MergeOptions.Default, displayName);
        var directory = Path.GetDirectoryName(full) ?? Directory.GetCurrentDirectory();
        return Parse(node, directory, displayName, Environment.GetEnvironmentVariable);
    }

    internal static byte[] ReadBoundedBytes(
        string fullPath,
        int maxBytes,
        string displayPath,
        string source
    )
    {
        if (maxBytes < 0)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/",
                    $"File '{displayPath}' exceeds the limit of {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        var regularStatus = PathScope.CheckRegularFile(fullPath);
        if (regularStatus != RegularFileCheckStatus.RegularFile)
        {
            throw new MergeParseException(
                PathScope.CreateRegularFileFailureDiagnostic(regularStatus, displayPath, source)
            );
        }

        using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite
        );
        return ReadBoundedBytes(stream, maxBytes, displayPath, source);
    }

    internal static byte[] ReadBoundedBytes(
        Stream stream,
        int maxBytes,
        string displayPath,
        string source
    )
    {
        if (maxBytes < 0)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/",
                    $"File '{displayPath}' exceeds the limit of {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        var initialCapacity = 0;
        if (stream.CanSeek)
        {
            var streamLength = stream.Length;
            if (streamLength > maxBytes)
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.DocumentTooLarge,
                        MergeSeverity.Error,
                        "/",
                        $"File '{displayPath}' is {streamLength.ToString(CultureInfo.InvariantCulture)} bytes; the limit is {maxBytes.ToString(CultureInfo.InvariantCulture)}.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            initialCapacity = (int)Math.Min(Math.Max(streamLength, 0L), 65_536L);
        }

        using var buffer = new MemoryStream(initialCapacity);
        var chunk = new byte[8192];
        var limit = (long)maxBytes;
        var total = 0L;
        var read = 0;
        while ((read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, limit + 1L - total))) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.DocumentTooLarge,
                        MergeSeverity.Error,
                        "/",
                        $"File '{displayPath}' exceeds {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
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
        var resolvedRoots = ResolveRoots(allowedRoots, baseDirectory, sourceName);
        var maxNestingDepth = OptionalInt(root, "maxNestingDepth", sourceName, "/maxNestingDepth")
            ?? MergeOptions.Default.MaxNestingDepth;
        if (maxNestingDepth < 1 || maxNestingDepth > MAX_NESTING_DEPTH)
        {
            throw Invalid(
                sourceName,
                "/maxNestingDepth",
                $"'maxNestingDepth' must be between 1 and {MAX_NESTING_DEPTH.ToString(CultureInfo.InvariantCulture)}."
            );
        }

        var maxDocumentBytes = OptionalInt(
            root,
            "maxDocumentBytes",
            sourceName,
            "/maxDocumentBytes"
        ) ?? MergeOptions.Default.MaxDocumentBytes;
        if (maxDocumentBytes < 1 || maxDocumentBytes > MAX_DOCUMENT_BYTES)
        {
            throw Invalid(
                sourceName,
                "/maxDocumentBytes",
                $"'maxDocumentBytes' must be between 1 and {MAX_DOCUMENT_BYTES.ToString(CultureInfo.InvariantCulture)}."
            );
        }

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
            MaxDocumentBytes = maxDocumentBytes,
            MaxNestingDepth = maxNestingDepth,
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
            var path = ResolveConfiguredPath(
                baseDirectory,
                relative,
                sourceName,
                pointer + "/path"
            );
            var routeHints = (RouteHints?)null;
            if (document.TryGetPropertyValue("routeHints", out var hints))
            {
                var hintDiagnostics = new List<MergeDiagnostic>();
                RouteHints.CheckNode(
                    hints,
                    pointer + "/routeHints",
                    sourceName,
                    OemCodes.InvalidConfig,
                    hintDiagnostics
                );
                if (hintDiagnostics.Count > 0)
                {
                    throw new MergeParseException(hintDiagnostics[0]);
                }

                routeHints = RouteHints.FromExtension(hints);
            }

            var rawDestination = OptionalString(
                document,
                "destination",
                sourceName,
                pointer + "/destination"
            );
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
                    Destination = string.IsNullOrWhiteSpace(rawDestination) ? null : rawDestination,
                    Order = OptionalInt(document, "order", sourceName, pointer + "/order") ?? 0,
                    StripPrefix = OptionalBool(
                        document,
                        "stripPrefix",
                        sourceName,
                        pointer + "/stripPrefix"
                    ) ?? true,
                    RouteHints = routeHints,
                }
            );
        }

        return new MergeConfiguration { Options = options, Documents = items };
    }

    internal static string ResolveConfiguredPath(
        string baseDirectory,
        string rawPath,
        string? source,
        string pointer
    )
    {
        if (
            string.IsNullOrWhiteSpace(baseDirectory)
            || string.IsNullOrWhiteSpace(rawPath)
            || baseDirectory.Contains('\0', StringComparison.Ordinal)
            || rawPath.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidConfig,
                    MergeSeverity.Error,
                    pointer,
                    $"Path value at '{pointer}' is not a valid filesystem path.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        try
        {
            return Path.GetFullPath(rawPath, Path.GetFullPath(baseDirectory));
        }
        catch (Exception ex)
            when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidConfig,
                    MergeSeverity.Error,
                    pointer,
                    $"Path value at '{pointer}' is not a valid filesystem path.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }
    }

    internal static string DisplayFileName(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0', StringComparison.Ordinal))
        {
            return "config";
        }

        var rawName = Path.GetFileName(path);
        return string.IsNullOrEmpty(rawName)
            ? "config"
            : DiagnosticText.BoundedPrintable(rawName, 64);
    }

    private static string[] ResolveRoots(
        string[]? allowedRoots,
        string baseDirectory,
        string sourceName
    )
    {
        if (allowedRoots is null || allowedRoots.Length == 0)
        {
            return [ResolveConfiguredPath(".", baseDirectory, sourceName, "/allowedRoots")];
        }

        var resolved = new string[allowedRoots.Length];
        for (var i = 0; i < allowedRoots.Length; i++)
        {
            resolved[i] = ResolveConfiguredPath(
                baseDirectory,
                allowedRoots[i],
                sourceName,
                "/allowedRoots/" + i.ToString(CultureInfo.InvariantCulture)
            );
        }

        return resolved;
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
                var fullPointer =
                    pointer == "/"
                        ? new JsonTree.PathPointer(null, "/", property.Key).Format()
                        : new JsonTree.PathPointer(
                            new JsonTree.PathPointer(null, pointer, null),
                            "/",
                            property.Key
                        ).Format();
                throw Invalid(
                    source,
                    fullPointer,
                    $"Unknown property '{DiagnosticText.Bounded(property.Key)}'."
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

            if (
                JsonTree.TryGetElement(value, out var element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt32(out var n)
            )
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

    internal static bool TryParsePolicy<TEnum>(string text, out TEnum parsed)
        where TEnum : struct, Enum
    {
        var names = Enum.GetNames<TEnum>();
        var values = Enum.GetValues<TEnum>();
        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(text, names[i], StringComparison.OrdinalIgnoreCase))
            {
                parsed = values[i];
                return true;
            }
        }

        parsed = default;
        return false;
    }

    private static TEnum ReadPolicy<TEnum>(JsonObject obj, string name, string source)
        where TEnum : struct, Enum
    {
        var text = OptionalString(obj, name, source, "/" + name);
        if (text is null)
        {
            return default;
        }

        if (TryParsePolicy(text, out TEnum value))
        {
            return value;
        }

        throw Invalid(
            source,
            "/" + name,
            $"'{name}' value '{DiagnosticText.Bounded(text)}' is not recognized."
        );
    }

    private static MergeParseException Invalid(string source, string pointer, string message) =>
        new(
            new MergeDiagnostic(
                OemCodes.InvalidConfig,
                MergeSeverity.Error,
                pointer,
                message,
                DiagnosticText.BoundedSource(source)
            )
        );
}
