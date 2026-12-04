using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenEndpoints.Generator;

internal static class OpenApiDocumentBuilder
{
    internal static string Build(
        DocumentOptions options,
        IReadOnlyList<OperationModel> operations,
        SchemaWalker schemas
    )
    {
        var json = new JsonText();
        json.BeginObject();
        json.Name("openapi");
        json.String("3.2.0");
        json.Name("info");
        json.BeginObject();
        json.Name("title");
        json.String(options.Title);
        json.Name("version");
        json.String(options.Version);
        json.EndObject();
        json.Name("jsonSchemaDialect");
        json.String("https://spec.openapis.org/oas/3.2/dialect/2025-09-17");
        WritePaths(json, operations);
        json.Name("components");
        json.BeginObject();
        WriteSchemas(json, schemas);
        WriteResponses(json);
        WriteSecuritySchemes(json);
        json.EndObject();
        json.EndObject();
        return json.ToString() + "\n";
    }

    private static void WritePaths(JsonText json, IReadOnlyList<OperationModel> operations)
    {
        var byPath = new SortedDictionary<string, List<OperationModel>>(StringComparer.Ordinal);
        foreach (var operation in operations)
        {
            if (!byPath.TryGetValue(operation.Path, out var list))
            {
                list = new List<OperationModel>();
                byPath[operation.Path] = list;
            }

            list.Add(operation);
        }

        json.Name("paths");
        json.BeginObject();
        foreach (var pair in byPath)
        {
            json.Name(pair.Key);
            json.BeginObject();
            pair.Value.Sort((a, b) => string.CompareOrdinal(a.HttpMethod, b.HttpMethod));
            foreach (var operation in pair.Value)
            {
                json.Name(operation.HttpMethod);
                WriteOperation(json, operation);
            }

            json.EndObject();
        }

        json.EndObject();
    }

    private static void WriteOperation(JsonText json, OperationModel operation)
    {
        json.BeginObject();
        json.Name("operationId");
        json.String(operation.Endpoint.Name);
        json.Name("summary");
        json.String(operation.Endpoint.DisplayName);
        json.Name("description");
        json.String(operation.Endpoint.Description);
        if (operation.Endpoint.Tags.Count > 0)
        {
            json.Name("tags");
            var tags = new List<string>(operation.Endpoint.Tags);
            tags.Sort(StringComparer.Ordinal);
            json.Strings(tags);
        }

        if (operation.Endpoint.Obsolete)
        {
            json.Name("deprecated");
            json.Boolean(true);
        }

        if (operation.Parameters.Count > 0)
        {
            json.Name("parameters");
            json.BeginArray();
            foreach (var parameter in operation.Parameters)
            {
                json.BeginObject();
                json.Name("name");
                json.String(parameter.Name);
                json.Name("in");
                json.String(parameter.In);
                json.Name("required");
                json.Boolean(parameter.Required);
                json.Name("schema");
                WriteSchemaRef(json, parameter.Schema);
                json.EndObject();
            }

            json.EndArray();
        }

        if (operation.Body is not null)
        {
            json.Name("requestBody");
            json.BeginObject();
            json.Name("required");
            json.Boolean(true);
            json.Name("content");
            json.BeginObject();
            json.Name(operation.BodyMediaType);
            json.BeginObject();
            json.Name("schema");
            WriteSchemaRef(json, operation.Body);
            json.EndObject();
            json.EndObject();
            json.EndObject();
        }

        json.Name("responses");
        json.BeginObject();
        json.Name(operation.SuccessStatus.ToString(CultureInfo.InvariantCulture));
        json.BeginObject();
        json.Name("description");
        json.String("Success");
        json.Name("content");
        json.BeginObject();
        json.Name(operation.SuccessMediaType);
        json.BeginObject();
        json.Name("schema");
        if (operation.Success is not null)
        {
            WriteSchemaRef(json, operation.Success);
        }
        else
        {
            json.BeginObject();
            json.Name("type");
            json.String("object");
            json.EndObject();
        }

        json.EndObject();
        json.EndObject();
        json.EndObject();

        var problems = new SortedSet<int>();
        foreach (var code in operation.Endpoint.Problems)
        {
            problems.Add(code);
        }

        problems.Add(422);
        problems.Add(500);
        foreach (var code in problems)
        {
            json.Name(code.ToString(CultureInfo.InvariantCulture));
            json.BeginObject();
            json.Name("$ref");
            json.String(
                code == 422
                    ? "#/components/responses/ValidationProblem"
                    : "#/components/responses/Problem"
            );
            json.EndObject();
        }

        json.EndObject();

        json.Name("security");
        json.BeginArray();
        if (!operation.Endpoint.IsAnonymous)
        {
            json.BeginObject();
            json.Name("bearer");
            json.BeginArray();
            json.EndArray();
            json.EndObject();
        }

        json.EndArray();
        if (operation.Endpoint.Roles is { Count: > 0 })
        {
            json.Name("x-roles");
            var roles = new List<string>(operation.Endpoint.Roles);
            roles.Sort(StringComparer.Ordinal);
            json.Strings(roles);
        }

        json.EndObject();
    }

    private static void WriteSchemas(JsonText json, SchemaWalker schemas)
    {
        json.Name("schemas");
        json.BeginObject();
        WriteProblemDetails(json);
        WriteValidationProblemDetails(json);
        var names = new List<string>(schemas.Schemas.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (var name in names)
        {
            json.Name(name);
            WriteSchemaObject(json, schemas.Schemas[name]);
        }

        json.EndObject();
    }

    private static void WriteSchemaObject(JsonText json, SchemaObject schema)
    {
        json.BeginObject();
        if (schema.Kind == "enum")
        {
            json.Name("type");
            json.String("integer");
            json.Name("enum");
            json.BeginArray();
            foreach (var value in schema.EnumValues)
            {
                json.Number(value);
            }

            json.EndArray();
            json.Name("x-enum-varnames");
            json.Strings(schema.EnumNames);
            json.EndObject();
            return;
        }

        json.Name("type");
        json.String("object");
        json.Name("properties");
        json.BeginObject();
        foreach (var property in schema.Properties)
        {
            json.Name(property.Name);
            WriteSchemaRef(json, property.Schema);
        }

        json.EndObject();
        if (schema.Required.Count > 0)
        {
            json.Name("required");
            json.Strings(schema.Required);
        }

        json.EndObject();
    }

    private static void WriteSchemaRef(JsonText json, SchemaRef schema)
    {
        json.BeginObject();
        if (schema.Kind == "ref" && schema.ComponentName is not null)
        {
            if (schema.Nullable)
            {
                json.Name("anyOf");
                json.BeginArray();
                json.BeginObject();
                json.Name("$ref");
                json.String("#/components/schemas/" + schema.ComponentName);
                json.EndObject();
                json.BeginObject();
                json.Name("type");
                json.String("null");
                json.EndObject();
                json.EndArray();
            }
            else
            {
                json.Name("$ref");
                json.String("#/components/schemas/" + schema.ComponentName);
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "array")
        {
            WriteType(json, "array", schema.Nullable);
            json.Name("items");
            if (schema.Item is not null)
            {
                WriteSchemaRef(json, schema.Item);
            }
            else
            {
                json.BeginObject();
                json.EndObject();
            }

            if (schema.UniqueItems)
            {
                json.Name("uniqueItems");
                json.Boolean(true);
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "map")
        {
            WriteType(json, "object", schema.Nullable);
            json.Name("additionalProperties");
            if (schema.Additional is not null)
            {
                WriteSchemaRef(json, schema.Additional);
            }
            else
            {
                json.BeginObject();
                json.EndObject();
            }

            json.EndObject();
            return;
        }

        if (schema.Type is not null)
        {
            WriteType(json, schema.Type, schema.Nullable);
        }

        if (schema.Format is not null)
        {
            json.Name("format");
            json.String(schema.Format);
        }

        json.EndObject();
    }

    private static void WriteType(JsonText json, string type, bool nullable)
    {
        json.Name("type");
        if (nullable)
        {
            json.BeginArray();
            json.String(type);
            json.String("null");
            json.EndArray();
        }
        else
        {
            json.String(type);
        }
    }

    private static void WriteProblemDetails(JsonText json)
    {
        json.Name("ProblemDetails");
        json.BeginObject();
        json.Name("type");
        json.String("object");
        json.Name("properties");
        json.BeginObject();
        WriteStringProperty(json, "type");
        WriteStringProperty(json, "title");
        json.Name("status");
        json.BeginObject();
        json.Name("type");
        json.String("integer");
        json.Name("format");
        json.String("int32");
        json.EndObject();
        WriteStringProperty(json, "detail");
        WriteStringProperty(json, "instance");
        json.EndObject();
        json.Name("x-problem-types");
        json.BeginArray();
        json.EndArray();
        json.EndObject();
    }

    private static void WriteValidationProblemDetails(JsonText json)
    {
        json.Name("ValidationProblemDetails");
        json.BeginObject();
        json.Name("type");
        json.String("object");
        json.Name("allOf");
        json.BeginArray();
        json.BeginObject();
        json.Name("$ref");
        json.String("#/components/schemas/ProblemDetails");
        json.EndObject();
        json.EndArray();
        json.Name("properties");
        json.BeginObject();
        json.Name("errors");
        json.BeginObject();
        json.Name("type");
        json.String("object");
        json.Name("additionalProperties");
        json.BeginObject();
        json.Name("type");
        json.String("array");
        json.Name("items");
        json.BeginObject();
        json.Name("type");
        json.String("string");
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.EndObject();
    }

    private static void WriteStringProperty(JsonText json, string name)
    {
        json.Name(name);
        json.BeginObject();
        json.Name("type");
        json.String("string");
        json.EndObject();
    }

    private static void WriteResponses(JsonText json)
    {
        json.Name("responses");
        json.BeginObject();
        json.Name("Problem");
        json.BeginObject();
        json.Name("description");
        json.String("Problem details");
        json.Name("content");
        json.BeginObject();
        json.Name("application/problem+json");
        json.BeginObject();
        json.Name("schema");
        json.BeginObject();
        json.Name("$ref");
        json.String("#/components/schemas/ProblemDetails");
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.Name("ValidationProblem");
        json.BeginObject();
        json.Name("description");
        json.String("Validation problem details");
        json.Name("content");
        json.BeginObject();
        json.Name("application/problem+json");
        json.BeginObject();
        json.Name("schema");
        json.BeginObject();
        json.Name("$ref");
        json.String("#/components/schemas/ValidationProblemDetails");
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.EndObject();
        json.EndObject();
    }

    private static void WriteSecuritySchemes(JsonText json)
    {
        json.Name("securitySchemes");
        json.BeginObject();
        json.Name("bearer");
        json.BeginObject();
        json.Name("type");
        json.String("http");
        json.Name("scheme");
        json.String("bearer");
        json.EndObject();
        json.EndObject();
    }
}
