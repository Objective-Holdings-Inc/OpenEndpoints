// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json;

namespace OpenEndpoints.AotSmoke;

/// <summary>
/// Checks a response against the generated OpenAPI 3.2 document: the status and media type are
/// declared for the operation, and the body validates against the declared schema. It knows the
/// keywords the generator writes and refuses any other, so an unknown keyword is a failure and
/// never a silent pass.
/// </summary>
internal sealed class DocumentContract(JsonElement document)
{
    private static readonly HashSet<string> Annotations = new(StringComparer.Ordinal)
    {
        "description",
        "title",
        "deprecated",
        "examples",
    };

    internal string? Validate(string path, string method, int status, string media, string body)
    {
        if (
            !document.GetProperty("paths").TryGetProperty(path, out var item)
            || !item.TryGetProperty(method, out var operation)
        )
        {
            return $"no operation {method} {path}";
        }

        if (!operation.GetProperty("responses").TryGetProperty(Status(status), out var response))
        {
            return $"status {status} is not declared";
        }

        response = Resolve(response);
        if (
            !response.TryGetProperty("content", out var content)
            || !content.TryGetProperty(media, out var mediaType)
        )
        {
            return $"media type {media} is not declared for {status}";
        }

        using var json = JsonDocument.Parse(body);
        return Check(mediaType.GetProperty("schema"), json.RootElement, "$");
    }

    /// <summary>
    /// Checks a request parameter's text against the parameter the document declares: the text is
    /// read as the JSON value its schema's type names (a number, <c>true</c>/<c>false</c>, or a
    /// string) and validated like a body.
    /// </summary>
    internal string? ValidateParameter(string path, string method, string name, string text)
    {
        var operation = document.GetProperty("paths").GetProperty(path).GetProperty(method);
        foreach (var parameter in operation.GetProperty("parameters").EnumerateArray())
        {
            if (parameter.GetProperty("name").GetString() != name)
            {
                continue;
            }

            var schema = parameter.GetProperty("schema");
            var json = Scalar(Resolve(schema), text);
            using var value = JsonDocument.Parse(json);
            return Check(schema, value.RootElement, name);
        }

        return $"no parameter {name} on {method} {path}";
    }

    private string Scalar(JsonElement schema, string text)
    {
        var types = new List<string>();
        if (schema.TryGetProperty("type", out var type))
        {
            if (type.ValueKind == JsonValueKind.Array)
            {
                types.AddRange(type.EnumerateArray().Select(static t => t.GetString()!));
            }
            else
            {
                types.Add(type.GetString()!);
            }
        }

        if (schema.TryGetProperty("anyOf", out var anyOf))
        {
            foreach (var branch in anyOf.EnumerateArray())
            {
                var resolved = Resolve(branch);
                if (
                    resolved.TryGetProperty("type", out var t)
                    && t.ValueKind == JsonValueKind.String
                )
                {
                    types.Add(t.GetString()!);
                }
            }
        }

        var numeric =
            types.Contains("integer") || types.Contains("number") || types.Contains("boolean");
        if (numeric && !types.Contains("string"))
        {
            try
            {
                using var parsed = JsonDocument.Parse(text);
                return parsed.RootElement.GetRawText();
            }
            catch (JsonException)
            {
                // not a JSON number or boolean: validated as a string, which the type refuses
            }
        }

        return JsonSerializer.Serialize(text, ContractJson.Default.String);
    }

    // JSON Schema patterns are ECMA-262, where `$` is the end of the text; in .NET `$` also matches
    // before a final \n, so a trailing `$` is evaluated as `\z`.
    private static string EndOfText(string pattern) =>
        pattern.Length > 0 && pattern[^1] == '$' ? pattern[..^1] + "\\z" : pattern;

    private static string Status(int status) => status.ToString(CultureInfo.InvariantCulture);

    private JsonElement Resolve(JsonElement node)
    {
        while (
            node.ValueKind == JsonValueKind.Object && node.TryGetProperty("$ref", out var reference)
        )
        {
            var target = document;
            foreach (
                var part in reference
                    .GetString()!
                    .TrimStart('#')
                    .Split('/', StringSplitOptions.RemoveEmptyEntries)
            )
            {
                target = target.GetProperty(
                    part.Replace("~1", "/", StringComparison.Ordinal)
                        .Replace("~0", "~", StringComparison.Ordinal)
                );
            }

            node = target;
        }

        return node;
    }

    private string? Check(JsonElement schema, JsonElement value, string at)
    {
        schema = Resolve(schema);
        if (schema.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        foreach (var keyword in schema.EnumerateObject())
        {
            var error = keyword.Name switch
            {
                "type" => CheckType(keyword.Value, value, at),
                "format" => CheckFormat(keyword.Value.GetString()!, value, at),
                "properties" => CheckProperties(schema, keyword.Value, value, at),
                "required" => CheckRequired(keyword.Value, value, at),
                "additionalProperties" => null, // checked with properties
                "items" => value.ValueKind == JsonValueKind.Array
                    ? CheckItems(keyword.Value, value, at)
                    : null,
                "enum" => keyword.Value.EnumerateArray().Any(e => JsonElement.DeepEquals(e, value))
                    ? null
                    : $"{at}: {value} is not in the enum",
                "pattern" => value.ValueKind != JsonValueKind.String
                || System.Text.RegularExpressions.Regex.IsMatch(
                    value.GetString()!,
                    EndOfText(keyword.Value.GetString()!),
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                    TimeSpan.FromSeconds(1)
                )
                    ? null
                    : $"{at}: '{value.GetString()}' does not match {keyword.Value.GetString()}",
                "minimum" => value.ValueKind != JsonValueKind.Number
                || decimal.Parse(
                    value.GetRawText(),
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture
                ) >= decimal.Parse(keyword.Value.GetRawText(), CultureInfo.InvariantCulture)
                    ? null
                    : $"{at}: {value} is below {keyword.Value}",
                "maximum" => value.ValueKind != JsonValueKind.Number
                || decimal.Parse(
                    value.GetRawText(),
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture
                ) <= decimal.Parse(keyword.Value.GetRawText(), CultureInfo.InvariantCulture)
                    ? null
                    : $"{at}: {value} is above {keyword.Value}",
                "contentEncoding" => null, // annotation in 2020-12
                "allOf" => keyword
                    .Value.EnumerateArray()
                    .Select(s => Check(s, value, at))
                    .FirstOrDefault(static e => e is not null),
                "anyOf" => keyword.Value.EnumerateArray().Any(s => Check(s, value, at) is null)
                    ? null
                    : $"{at}: none of anyOf",
                "oneOf" => keyword.Value.EnumerateArray().Count(s => Check(s, value, at) is null)
                == 1
                    ? null
                    : $"{at}: not exactly one of oneOf",
                var name
                    when Annotations.Contains(name)
                        || name.StartsWith("x-", StringComparison.Ordinal) => null,
                var name => $"{at}: the contract check does not know the keyword '{name}'",
            };
            if (error is not null)
            {
                return error;
            }
        }

        return null;
    }

    private static string? CheckType(JsonElement type, JsonElement value, string at)
    {
        var names =
            type.ValueKind == JsonValueKind.Array
                ? type.EnumerateArray().Select(static t => t.GetString()!).ToArray()
                : [type.GetString()!];
        foreach (var name in names)
        {
            var match = name switch
            {
                "null" => value.ValueKind == JsonValueKind.Null,
                "string" => value.ValueKind == JsonValueKind.String,
                "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                "number" => value.ValueKind == JsonValueKind.Number,
                "object" => value.ValueKind == JsonValueKind.Object,
                "array" => value.ValueKind == JsonValueKind.Array,
                _ => false,
            };
            if (match)
            {
                return null;
            }
        }

        return $"{at}: {value.ValueKind} is not {string.Join("|", names)}";
    }

    private static string? CheckFormat(string format, JsonElement value, string at)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()!;
        return format switch
        {
            "uuid" => Guid.TryParseExact(text, "D", out _) && !text.Any(char.IsUpper)
                ? null
                : $"{at}: '{text}' is not a lowercase uuid",
            _ => null,
        };
    }

    private string? CheckProperties(
        JsonElement schema,
        JsonElement properties,
        JsonElement value,
        string at
    )
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var closed =
            schema.TryGetProperty("additionalProperties", out var additional)
            && additional.ValueKind == JsonValueKind.False;
        foreach (var member in value.EnumerateObject())
        {
            if (properties.TryGetProperty(member.Name, out var memberSchema))
            {
                if (Check(memberSchema, member.Value, at + "." + member.Name) is { } error)
                {
                    return error;
                }
            }
            else if (closed)
            {
                return $"{at}: '{member.Name}' is not a declared property";
            }
            else if (
                additional.ValueKind == JsonValueKind.Object
                && Check(additional, member.Value, at + "." + member.Name) is { } error
            )
            {
                return error;
            }
        }

        return null;
    }

    private static string? CheckRequired(JsonElement required, JsonElement value, string at)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in required.EnumerateArray())
        {
            if (!value.TryGetProperty(name.GetString()!, out _))
            {
                return $"{at}: required '{name.GetString()}' is missing";
            }
        }

        return null;
    }

    private string? CheckItems(JsonElement items, JsonElement value, string at)
    {
        var i = 0;
        foreach (var element in value.EnumerateArray())
        {
            if (
                Check(items, element, at + "[" + i.ToString(CultureInfo.InvariantCulture) + "]") is
                { } error
            )
            {
                return error;
            }

            i++;
        }

        return null;
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
internal sealed partial class ContractJson : System.Text.Json.Serialization.JsonSerializerContext;
