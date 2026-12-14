// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using Corvus.Text.Json;
using Corvus.Text.Json.RuntimeEvaluator;
using Validator = Corvus.Text.Json.Validator;

namespace OpenEndpoints.TestSupport;

/// <summary>
/// A JSON Schema 2020-12 compiled for a test, and the assertions a document fails against it.
/// </summary>
/// <remarks>
/// The library keeps every compiled schema in a process-wide cache keyed by its canonical URI, which
/// is the schema's <c>$id</c> when none is given, so each compile here gets a URI of its own: two
/// tests that compile different texts under one <c>$id</c> cannot be handed each other's schema. A schema that refers to another by <c>$id</c> finds it among the
/// <c>documents</c> the caller passes (absolute <c>$id</c> to text), never on disk or over HTTP.
/// <c>format</c> annotates, as 2020-12 says.
/// </remarks>
internal sealed class CompiledSchema
{
    private readonly Validator.JsonSchema _schema;

    private CompiledSchema(Validator.JsonSchema schema) => _schema = schema;

    /// <summary>Compiles a schema text; <paramref name="documents"/> are the schemas it refers to by <c>$id</c>.</summary>
    public static CompiledSchema FromText(
        string text,
        IReadOnlyDictionary<string, string>? documents = null
    )
    {
        var options = new Validator.JsonSchema.Options(
            additionalSchemaFiles: null,
            allowFileSystemAndHttpResolution: false,
            defaultDialect: JsonSchemaDialect.Draft202012,
            alwaysAssertFormat: false,
            additionalDocumentResolver: (string uri, out ReadOnlyMemory<byte> utf8) =>
            {
                if (documents is not null && documents.TryGetValue(uri, out var found))
                {
                    utf8 = Encoding.UTF8.GetBytes(found);
                    return true;
                }

                utf8 = default;
                return false;
            },
            // Corvus stops one pattern match after 1 second by default and throws out of the
            // validation; a loaded host can take longer for a match that is correct.
            regexMatchTimeout: TimeSpan.FromSeconds(30)
        );
        return new CompiledSchema(
            Validator.JsonSchema.FromText(
                text,
                "urn:uuid:" + Guid.NewGuid().ToString("D"),
                options,
                refreshCache: true
            )
        );
    }

    /// <summary>True when the document conforms to the schema.</summary>
    public bool IsValid(string json) => _schema.Validate(json);

    /// <summary>True when the UTF-8 document conforms to the schema.</summary>
    public bool IsValid(ReadOnlyMemory<byte> utf8Json) => _schema.Validate(utf8Json);

    /// <summary>True when the element conforms to the schema.</summary>
    public bool IsValid(System.Text.Json.JsonElement element) =>
        _schema.Validate(element.GetRawText());

    /// <summary>The assertions the document fails, one per line (instance location, schema location, message); empty when it conforms.</summary>
    public string Explain(string json)
    {
        using var collector = JsonSchemaResultsCollector.CreateUnrented(
            JsonSchemaResultsLevel.Detailed,
            64
        );
        if (_schema.Validate(json, collector))
        {
            return "";
        }

        var lines = new List<string>();
        foreach (var result in collector.EnumerateResults())
        {
            if (!result.IsMatch)
            {
                lines.Add(
                    $"{result.GetDocumentEvaluationLocationText()} {result.GetSchemaEvaluationLocationText()}: {result.GetMessageText()}"
                );
            }
        }

        return string.Join("\n", lines);
    }
}
