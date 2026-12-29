// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Catalog;

/// <summary>
/// Format 1.1 file-transfer operation rules (OT-CAT-065 to OT-CAT-069, design lock D22).
/// There is no <c>multipart/form-data</c>: REST uploads are <c>FilePart</c> sequences and REST
/// downloads are raw bytes.
/// </summary>
internal static class CatalogFileRules
{
    private const int MAX_MEDIA_TYPE_LENGTH = 255;
    private const int MAX_MEDIA_TYPE_PART_LENGTH = 127;

    private static readonly HashSet<string> DownloadKeys = new(StringComparer.Ordinal)
    {
        "mediaTypes",
        "maxBytes",
        "disposition",
    };

    private static readonly HashSet<string> UploadKeys = new(StringComparer.Ordinal)
    {
        "mediaTypes",
        "maxFileBytes",
        "maxTotalBytes",
        "minFiles",
        "maxFiles",
    };

    private static readonly HashSet<string> ActiveMediaTypes = new(StringComparer.Ordinal)
    {
        "text/html",
        "application/xhtml+xml",
        "image/svg+xml",
        "application/xml",
        "text/xml",
        "text/xsl",
        "multipart/x-mixed-replace",
        "application/ecmascript",
        "application/javascript",
        "application/x-ecmascript",
        "application/x-javascript",
        "text/ecmascript",
        "text/javascript",
        "text/javascript1.0",
        "text/javascript1.1",
        "text/javascript1.2",
        "text/javascript1.3",
        "text/javascript1.4",
        "text/javascript1.5",
        "text/jscript",
        "text/livescript",
        "text/x-ecmascript",
        "text/x-javascript",
    };

    public static void Check(
        JsonObject operation,
        string path,
        bool isFormat11,
        CatalogSchema.Refusals refusals
    )
    {
        var shape = JsonTree.GetString(operation, "shape");
        var isDownload = string.Equals(shape, "file-download", StringComparison.Ordinal);
        var isUpload = string.Equals(shape, "file-upload", StringComparison.Ordinal);
        var hasFile = operation.TryGetPropertyValue("file", out var fileNode);

        if (!isDownload && !isUpload)
        {
            if (hasFile)
            {
                AddRefusal(
                    refusals,
                    path + "/file",
                    "'file' is allowed only on 'file-download' and 'file-upload' operations (OT-CAT-065, OT-CAT-066)."
                );
            }

            return;
        }

        if (!isFormat11)
        {
            AddRefusal(
                refusals,
                path + "/shape",
                $"Shape {CatalogSchema.Shown(shape!)} requires catalog format 1.1 (OT-CAT-065, OT-CAT-066)."
            );
            return;
        }

        if (!hasFile || fileNode is not JsonObject file)
        {
            AddRefusal(
                refusals,
                path + "/file",
                "'file' must be an object on a file-transfer operation (OT-CAT-065, OT-CAT-066)."
            );
            return;
        }

        var hasRest = HasRestTransport(operation);
        var hasMethod = operation.ContainsKey("method");
        var method = JsonTree.GetString(operation, "method");
        var hasRequest = CatalogSchema.IsString(operation, "request");
        var hasResponse = CatalogSchema.IsString(operation, "response");
        if (operation.ContainsKey("request") && !hasRequest)
        {
            AddRefusal(
                refusals,
                path + "/request",
                "'request' must be a string (OT-CAT-065, OT-CAT-066)."
            );
        }

        if (isDownload)
        {
            if (operation.ContainsKey("response"))
            {
                AddRefusal(
                    refusals,
                    path + "/response",
                    "A 'file-download' operation must not declare 'response' (OT-CAT-065)."
                );
            }

            if (hasRest)
            {
                if (method is not ("GET" or "POST"))
                {
                    AddRefusal(
                        refusals,
                        hasMethod ? path + "/method" : path,
                        "A REST 'file-download' operation must use method GET or POST (OT-CAT-065)."
                    );
                }
                else if (
                    string.Equals(method, "GET", StringComparison.Ordinal)
                    && operation.ContainsKey("request")
                )
                {
                    AddRefusal(
                        refusals,
                        path + "/request",
                        "A GET 'file-download' operation must not declare 'request' (OT-CAT-065)."
                    );
                }
                else if (
                    string.Equals(method, "POST", StringComparison.Ordinal)
                    && !operation.ContainsKey("request")
                )
                {
                    AddRefusal(
                        refusals,
                        path,
                        "A POST 'file-download' operation must declare a string 'request' (OT-CAT-065)."
                    );
                }
            }
            else if (hasMethod)
            {
                AddRefusal(
                    refusals,
                    path + "/method",
                    "A session-only 'file-download' operation must not declare 'method' (OT-CAT-065)."
                );
            }

            CheckAllowedKeys(file, DownloadKeys, path + "/file", refusals);
            CheckMediaTypes(file, path + "/file", isDownload: true, refusals);
            CheckLongLimit(file, "maxBytes", path + "/file", refusals);
            CheckDisposition(file, path + "/file", refusals);
        }
        else
        {
            if (!hasResponse)
            {
                AddRefusal(
                    refusals,
                    operation.ContainsKey("response") ? path + "/response" : path,
                    "A 'file-upload' operation must declare a string 'response' (OT-CAT-066)."
                );
            }

            if (hasRest && !string.Equals(method, "POST", StringComparison.Ordinal))
            {
                AddRefusal(
                    refusals,
                    hasMethod ? path + "/method" : path,
                    "A REST 'file-upload' operation must use method POST (OT-CAT-066)."
                );
            }
            else if (!hasRest && hasMethod)
            {
                AddRefusal(
                    refusals,
                    path + "/method",
                    "A session-only 'file-upload' operation must not declare 'method' (OT-CAT-066)."
                );
            }

            CheckAllowedKeys(file, UploadKeys, path + "/file", refusals);
            CheckMediaTypes(file, path + "/file", isDownload: false, refusals);
            var maxFile = CheckLongLimit(file, "maxFileBytes", path + "/file", refusals);
            var maxTotal = CheckLongLimit(file, "maxTotalBytes", path + "/file", refusals);
            if (maxFile is { } mf && maxTotal is { } mt && mt < mf)
            {
                AddRefusal(
                    refusals,
                    path + "/file/maxTotalBytes",
                    "'maxTotalBytes' must not be below 'maxFileBytes' (OT-CAT-068)."
                );
            }

            var minFiles = CheckOptionalIntLimit(file, "minFiles", path + "/file", refusals) ?? 1;
            var maxFiles = CheckOptionalIntLimit(file, "maxFiles", path + "/file", refusals) ?? 1;
            if (maxFiles < minFiles)
            {
                AddRefusal(
                    refusals,
                    path + "/file",
                    "'maxFiles' must not be below 'minFiles' (OT-CAT-068)."
                );
            }
        }
    }

    private static bool HasRestTransport(JsonObject operation)
    {
        if (operation["transports"] is not JsonArray transports)
        {
            return false;
        }

        foreach (var item in transports)
        {
            if (
                item is JsonValue val
                && val.TryGetValue<string>(out var t)
                && string.Equals(t, "rest", StringComparison.Ordinal)
            )
            {
                return true;
            }
        }

        return false;
    }

    private static void CheckAllowedKeys(
        JsonObject file,
        HashSet<string> allowed,
        string path,
        CatalogSchema.Refusals refusals
    )
    {
        foreach (var property in file)
        {
            if (!allowed.Contains(property.Key))
            {
                AddRefusal(
                    refusals,
                    new JsonTree.PathPointer(null, path + "/", property.Key).Format(),
                    $"The key {CatalogSchema.Shown(property.Key)} is not allowed in 'file' (OT-CAT-065, OT-CAT-066)."
                );
            }
        }
    }

    private static void CheckMediaTypes(
        JsonObject file,
        string path,
        bool isDownload,
        CatalogSchema.Refusals refusals
    )
    {
        if (file["mediaTypes"] is not JsonArray mediaTypes || mediaTypes.Count == 0)
        {
            AddRefusal(
                refusals,
                path + "/mediaTypes",
                "'mediaTypes' must be a non-empty array of strings (OT-CAT-067)."
            );
            return;
        }

        var outOfOrder = false;
        string? previous = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < mediaTypes.Count; i++)
        {
            var itemPath = path + "/mediaTypes/" + CatalogSchema.Index(i);
            if (
                mediaTypes[i] is not JsonValue val
                || !val.TryGetValue<string>(out var mediaType)
                || !IsLowerMediaType(mediaType)
            )
            {
                AddRefusal(
                    refusals,
                    itemPath,
                    "Each entry of 'mediaTypes' must be lowercase type/subtype with no parameter or wildcard (OT-CAT-067)."
                );
                continue;
            }

            if (!seen.Add(mediaType))
            {
                AddRefusal(
                    refusals,
                    itemPath,
                    $"'mediaTypes' contains duplicate {CatalogSchema.Shown(mediaType)} (OT-CAT-067)."
                );
                continue;
            }

            if (previous is not null && string.CompareOrdinal(mediaType, previous) < 0)
            {
                outOfOrder = true;
            }

            previous = mediaType;

            if (isDownload && IsActiveMediaType(mediaType))
            {
                AddRefusal(
                    refusals,
                    itemPath,
                    $"A 'file-download' must not list active media type {CatalogSchema.Shown(mediaType)} (OT-CAT-067)."
                );
            }
        }

        if (outOfOrder)
        {
            AddRefusal(
                refusals,
                path + "/mediaTypes",
                "'mediaTypes' must be in ascending UTF-8 byte order (OT-CAT-067)."
            );
        }
    }

    private static bool IsActiveMediaType(string mediaType) =>
        ActiveMediaTypes.Contains(mediaType)
        || mediaType.EndsWith("+xml", StringComparison.Ordinal);

    /// <summary>
    /// <c>catalog.schema.json</c> <c>mediaType</c>:
    /// <c>[a-z0-9][a-z0-9!#$&amp;^_.+-]{0,126}</c> on each side, at most 255 characters in all.
    /// </summary>
    private static bool IsLowerMediaType(string text)
    {
        if (text.Length is 0 or > MAX_MEDIA_TYPE_LENGTH)
        {
            return false;
        }

        var slash = text.IndexOf('/');
        if (slash <= 0 || slash == text.Length - 1 || text.IndexOf('/', slash + 1) >= 0)
        {
            return false;
        }

        return IsMediaTypePart(text.AsSpan(0, slash)) && IsMediaTypePart(text.AsSpan(slash + 1));
    }

    private static bool IsMediaTypePart(ReadOnlySpan<char> span)
    {
        if (span.Length is 0 or > MAX_MEDIA_TYPE_PART_LENGTH)
        {
            return false;
        }

        if (!char.IsAsciiLetterLower(span[0]) && !char.IsAsciiDigit(span[0]))
        {
            return false;
        }

        foreach (var c in span[1..])
        {
            if (
                !char.IsAsciiLetterLower(c)
                && !char.IsAsciiDigit(c)
                && c is not ('!' or '#' or '$' or '&' or '^' or '_' or '.' or '+' or '-')
            )
            {
                return false;
            }
        }

        return true;
    }

    private static long? CheckLongLimit(
        JsonObject file,
        string name,
        string path,
        CatalogSchema.Refusals refusals
    )
    {
        if (
            !file.TryGetPropertyValue(name, out var node)
            || !TryReadPositiveInt64(node, out var number)
        )
        {
            AddRefusal(
                refusals,
                path + "/" + name,
                $"'{name}' must be an integer between 1 and {long.MaxValue} (OT-CAT-068)."
            );
            return null;
        }

        return number;
    }

    private static int? CheckOptionalIntLimit(
        JsonObject file,
        string name,
        string path,
        CatalogSchema.Refusals refusals
    )
    {
        if (!file.TryGetPropertyValue(name, out var node))
        {
            return null;
        }

        if (!TryReadPositiveInt64(node, out var number) || number > int.MaxValue)
        {
            AddRefusal(
                refusals,
                path + "/" + name,
                $"'{name}' must be an integer between 1 and {int.MaxValue} (OT-CAT-068)."
            );
            return null;
        }

        return (int)number;
    }

    private static bool TryReadPositiveInt64(JsonNode? node, out long number)
    {
        number = 0;
        if (node is not JsonValue val)
        {
            return false;
        }

        if (JsonTree.TryGetElement(val, out var element))
        {
            return element.ValueKind == JsonValueKind.Number
                && element.TryGetInt64(out number)
                && number >= 1;
        }

        if (!val.TryGetValue<object>(out var raw))
        {
            return false;
        }

        var parsed = raw switch
        {
            byte b => (long)b,
            sbyte sb => sb,
            short s => s,
            ushort us => us,
            int i => i,
            uint ui => ui,
            long l => l,
            ulong ul when ul <= long.MaxValue => (long)ul,
            Int128 i128 when i128 >= 1 && i128 <= long.MaxValue => (long)i128,
            UInt128 u128 when u128 >= 1 && u128 <= long.MaxValue => (long)u128,
            _ => 0L,
        };
        if (parsed < 1)
        {
            return false;
        }

        number = parsed;
        return true;
    }

    private static void CheckDisposition(
        JsonObject file,
        string path,
        CatalogSchema.Refusals refusals
    )
    {
        if (!file.TryGetPropertyValue("disposition", out var node))
        {
            return;
        }

        if (
            node is not JsonValue val
            || !val.TryGetValue<string>(out var disposition)
            || disposition is not ("attachment" or "inline")
        )
        {
            AddRefusal(
                refusals,
                path + "/disposition",
                "'disposition' must be 'attachment' or 'inline' (OT-CAT-069)."
            );
        }
    }

    private static void AddRefusal(CatalogSchema.Refusals refusals, string path, string message)
    {
        if (refusals.IsFull)
        {
            refusals.CountOnly();
        }
        else
        {
            refusals.Add(path, message);
        }
    }
}
