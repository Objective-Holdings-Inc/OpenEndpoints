// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
        json.String(options.Profile.Title ?? options.Title);
        if (!string.IsNullOrEmpty(options.Profile.Description))
        {
            json.Name("description");
            json.String(options.Profile.Description!);
        }

        json.Name("version");
        json.String(options.Profile.Version ?? options.Version);
        json.EndObject();
        json.Name("jsonSchemaDialect");
        json.String("https://spec.openapis.org/oas/3.2/dialect/2025-09-17");
        WriteServers(json, options.Profile);
        WritePaths(json, operations, options);
        json.Name("components");
        json.BeginObject();
        WriteSchemas(json, schemas, operations, options);
        WriteResponses(json);
        WriteSecuritySchemes(json, options.Profile);
        json.EndObject();
        json.EndObject();
        return json.ToString() + "\n";
    }

    private static void WriteServers(JsonText json, DocumentProfile profile)
    {
        // Omit servers unless the profile supplies them. Never bake localhost or a port.
        if (profile.Servers.Count == 0)
        {
            return;
        }

        json.Name("servers");
        json.BeginArray();
        foreach (var server in profile.Servers)
        {
            json.BeginObject();
            json.Name("url");
            json.String(server.Url);
            if (!string.IsNullOrEmpty(server.Description))
            {
                json.Name("description");
                json.String(server.Description!);
            }

            json.EndObject();
        }

        json.EndArray();
    }

    private static void WritePaths(
        JsonText json,
        IReadOnlyList<OperationModel> operations,
        DocumentOptions options
    )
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
                WriteOperation(json, operation, options);
            }

            json.EndObject();
        }

        json.EndObject();
    }

    private static void WriteOperation(
        JsonText json,
        OperationModel operation,
        DocumentOptions options
    )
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
                WriteSchemaRef(json, parameter.Schema, options);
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
            WriteSchemaRef(json, operation.Body, options);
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
            WriteSchemaRef(json, operation.Success, options);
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
            json.Name(options.Profile.SecuritySchemeName);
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

    private static void WriteSchemas(
        JsonText json,
        SchemaWalker schemas,
        IReadOnlyList<OperationModel> operations,
        DocumentOptions options
    )
    {
        json.Name("schemas");
        json.BeginObject();
        WriteProblemDetails(json, operations);
        WriteValidationProblemDetails(json);
        var names = new List<string>(schemas.Schemas.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (var name in names)
        {
            json.Name(name);
            WriteSchemaObject(json, schemas.Schemas[name], options);
        }

        var extra = new List<string>(options.Profile.ExtraSchemas.Keys);
        extra.Sort(StringComparer.Ordinal);
        foreach (var name in extra)
        {
            json.Name(name);
            options.Profile.ExtraSchemas[name].WriteTo(json);
        }

        json.EndObject();
    }

    private static void WriteSchemaObject(
        JsonText json,
        SchemaObject schema,
        DocumentOptions options
    )
    {
        json.BeginObject();
        if (schema.Kind == "enum")
        {
            json.Name("type");
            json.String(schema.EnumAsString ? "string" : "integer");
            json.Name("enum");
            json.BeginArray();
            if (schema.EnumAsString)
            {
                foreach (var name in schema.EnumNames)
                {
                    json.String(name);
                }
            }
            else
            {
                foreach (var value in schema.EnumValues)
                {
                    json.RawNumber(value);
                }
            }

            json.EndArray();
            json.Name("x-enum-varnames");
            json.Strings(schema.EnumNames);
            json.EndObject();
            return;
        }

        if (schema.Kind == "oneOf")
        {
            json.Name("oneOf");
            json.BeginArray();
            foreach (var item in schema.OneOf)
            {
                WriteSchemaRef(json, item, options);
            }

            json.EndArray();
            if (schema.IsUnion)
            {
                json.Name("x-union");
                json.Boolean(true);
            }

            if (schema.DiscriminatorProperty is not null)
            {
                json.Name("discriminator");
                json.BeginObject();
                json.Name("propertyName");
                json.String(schema.DiscriminatorProperty);
                json.Name("mapping");
                json.BeginObject();
                foreach (var mapping in schema.DiscriminatorMapping)
                {
                    json.Name(mapping.Key);
                    json.String("#/components/schemas/" + mapping.SchemaName);
                }

                json.EndObject();
                if (schema.DefaultMapping is not null)
                {
                    json.Name("defaultMapping");
                    json.String("#/components/schemas/" + schema.DefaultMapping);
                }

                json.EndObject();
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "template")
        {
            json.Name("type");
            json.String("object");
            json.Name("x-openendpoints-generic-template");
            json.BeginObject();
            json.Name("parameters");
            json.Strings(schema.TemplateParameters);
            json.EndObject();
            json.Name("$defs");
            json.BeginObject();
            foreach (var parameter in schema.TemplateParameters)
            {
                json.Name(parameter);
                json.BeginObject();
                json.Name("$dynamicAnchor");
                json.String(parameter);
                json.EndObject();
            }

            json.EndObject();
            WriteObjectShape(json, schema, options);
            json.EndObject();
            return;
        }

        json.Name("type");
        json.String("object");
        WriteObjectShape(json, schema, options);
        if (schema.GenericTemplate is not null)
        {
            json.Name("x-openendpoints-generic");
            json.BeginObject();
            json.Name("template");
            json.String(schema.GenericTemplate);
            json.Name("args");
            json.BeginArray();
            foreach (var arg in schema.GenericArgs)
            {
                WriteSchemaRef(json, arg, options);
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndObject();
    }

    private static void WriteObjectShape(
        JsonText json,
        SchemaObject schema,
        DocumentOptions options
    )
    {
        json.Name("properties");
        json.BeginObject();
        foreach (var property in schema.Properties)
        {
            json.Name(property.Name);
            WriteSchemaRef(json, property.Schema, options);
        }

        json.EndObject();
        if (schema.Required.Count > 0)
        {
            json.Name("required");
            json.Strings(schema.Required);
        }
    }

    private static void WriteSchemaRef(JsonText json, SchemaRef schema, DocumentOptions options)
    {
        if (schema.Kind == "literal" && schema.Literal is not null)
        {
            WriteLiteral(json, schema.Literal, schema.Nullable, options);
            return;
        }

        json.BeginObject();
        if (schema.Kind == "dynamicRef" && schema.DynamicAnchor is not null)
        {
            if (schema.Nullable)
            {
                json.Name("anyOf");
                json.BeginArray();
                json.BeginObject();
                json.Name("$dynamicRef");
                json.String("#" + schema.DynamicAnchor);
                json.EndObject();
                json.BeginObject();
                json.Name("type");
                json.String("null");
                json.EndObject();
                json.EndArray();
                WriteNullableExtras(json, true, options);
            }
            else
            {
                json.Name("$dynamicRef");
                json.String("#" + schema.DynamicAnchor);
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "oneOf" && schema.OneOf is not null)
        {
            json.Name("oneOf");
            json.BeginArray();
            foreach (var item in schema.OneOf)
            {
                WriteSchemaRef(json, item, options);
            }

            json.EndArray();
            json.Name("x-union");
            json.Boolean(true);
            json.EndObject();
            return;
        }

        if (schema.Kind == "ref" && schema.ComponentName is not null)
        {
            if (schema.Nullable)
            {
                json.Name("anyOf");
                json.BeginArray();
                json.BeginObject();
                WriteComponentRef(json, schema, options);
                json.EndObject();
                json.BeginObject();
                json.Name("type");
                json.String("null");
                json.EndObject();
                json.EndArray();
                WriteNullableExtras(json, true, options);
            }
            else
            {
                WriteComponentRef(json, schema, options);
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "array")
        {
            WriteType(json, "array", schema.Nullable, options);
            json.Name("items");
            if (schema.Item is not null)
            {
                WriteSchemaRef(json, schema.Item, options);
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
            WriteType(json, "object", schema.Nullable, options);
            json.Name("additionalProperties");
            if (schema.Additional is not null)
            {
                WriteSchemaRef(json, schema.Additional, options);
            }
            else
            {
                json.BeginObject();
                json.EndObject();
            }

            json.EndObject();
            return;
        }

        if (schema.Kind == "object")
        {
            WriteType(json, "object", schema.Nullable, options);
            if (schema.Properties is not null)
            {
                json.Name("properties");
                json.BeginObject();
                foreach (var property in schema.Properties)
                {
                    json.Name(property.Name);
                    WriteSchemaRef(json, property.Schema, options);
                }

                json.EndObject();
            }

            if (schema.ObjectRequired is { Count: > 0 })
            {
                json.Name("required");
                json.Strings(schema.ObjectRequired);
            }

            if (schema.GenericArgs is { Count: > 0 } && schema.GenericTemplate is not null)
            {
                json.Name("x-openendpoints-generic");
                json.BeginObject();
                json.Name("template");
                json.String(schema.GenericTemplate);
                json.Name("args");
                json.BeginArray();
                foreach (var arg in schema.GenericArgs)
                {
                    WriteSchemaRef(json, arg, options);
                }

                json.EndArray();
                json.EndObject();
            }

            json.EndObject();
            return;
        }

        if (schema.Type is not null)
        {
            WriteType(json, schema.Type, schema.Nullable, options);
        }

        if (schema.Format is not null)
        {
            json.Name("format");
            json.String(schema.Format);
        }

        if (schema.Minimum is not null)
        {
            json.Name("minimum");
            json.RawNumber(schema.Minimum);
        }

        if (schema.Maximum is not null)
        {
            json.Name("maximum");
            json.RawNumber(schema.Maximum);
        }

        if (schema.Pattern is not null)
        {
            json.Name("pattern");
            json.String(schema.Pattern);
        }

        if (schema.MaxLength is not null)
        {
            json.Name("maxLength");
            json.RawNumber(schema.MaxLength);
        }

        if (schema.ContentEncoding is not null)
        {
            json.Name("contentEncoding");
            json.String(schema.ContentEncoding);
        }

        if (schema.Const is not null)
        {
            json.Name("const");
            json.String(schema.Const);
        }

        if (schema.WireKind is not null)
        {
            json.Name("x-opentransport-kind");
            json.String(schema.WireKind);
        }

        if (schema.Exact)
        {
            json.Name("x-opentransport-exact");
            json.Boolean(true);
        }

        json.EndObject();
    }

    private static void WriteComponentRef(JsonText json, SchemaRef schema, DocumentOptions options)
    {
        var name = schema.ComponentName;
        if (name is null)
        {
            return;
        }

        json.Name("$ref");
        json.String("#/components/schemas/" + name);
        if (schema.GenericArgs is null || schema.GenericArgs.Count == 0)
        {
            return;
        }

        json.Name("x-openendpoints-generic");
        json.BeginObject();
        json.Name("template");
        json.String(name);
        json.Name("args");
        json.BeginArray();
        foreach (var arg in schema.GenericArgs)
        {
            WriteSchemaRef(json, arg, options);
        }

        json.EndArray();
        json.EndObject();
    }

    private static void WriteLiteral(
        JsonText json,
        JsonValue literal,
        bool nullable,
        DocumentOptions options
    )
    {
        if (literal.Kind != JsonKind.Object || literal.Object is null)
        {
            literal.WriteTo(json);
            return;
        }

        json.BeginObject();
        foreach (var pair in literal.Object)
        {
            json.Name(pair.Key);
            pair.Value.WriteTo(json);
        }

        if (nullable && !literal.Object.ContainsKey("type"))
        {
            WriteType(json, "object", true, options);
        }
        else if (nullable)
        {
            WriteNullableExtras(json, true, options);
        }

        json.EndObject();
    }

    private static void WriteType(
        JsonText json,
        string type,
        bool nullable,
        DocumentOptions options
    )
    {
        json.Name("type");
        if (nullable)
        {
            json.BeginArray();
            json.String(type);
            json.String("null");
            json.EndArray();
            WriteNullableExtras(json, true, options);
        }
        else
        {
            json.String(type);
        }
    }

    private static void WriteNullableExtras(JsonText json, bool nullable, DocumentOptions options)
    {
        if (nullable && options.Profile.LegacyNullableExtension)
        {
            json.Name("nullable");
            json.Boolean(true);
        }
    }

    private static void WriteProblemDetails(JsonText json, IReadOnlyList<OperationModel> operations)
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
        var names = ProblemTypeNames(operations);
        json.Strings(names);
        json.EndObject();
    }

    private static List<string> ProblemTypeNames(IReadOnlyList<OperationModel> operations)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal)
        {
            "ValidationError",
            "InternalServerError",
        };
        foreach (var operation in operations)
        {
            foreach (var code in operation.Endpoint.Problems)
            {
                names.Add(OutcomeName(code));
            }
        }

        return new List<string>(names);
    }

    private static string OutcomeName(int status)
    {
        switch (status)
        {
            case 400:
                return "BadRequest";
            case 401:
                return "Unauthorized";
            case 403:
                return "Forbidden";
            case 404:
                return "NotFound";
            case 408:
                return "RequestTimeout";
            case 409:
                return "Conflict";
            case 422:
                return "UnprocessableEntity";
            case 429:
                return "TooManyRequests";
            case 500:
                return "InternalServerError";
            default:
                return "Status" + status.ToString(CultureInfo.InvariantCulture);
        }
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

    private static void WriteSecuritySchemes(JsonText json, DocumentProfile profile)
    {
        json.Name("securitySchemes");
        json.BeginObject();
        if (profile.SecuritySchemes.Count == 0)
        {
            json.Name("bearer");
            json.BeginObject();
            json.Name("type");
            json.String("http");
            json.Name("scheme");
            json.String("bearer");
            json.EndObject();
        }
        else
        {
            var names = new List<string>(profile.SecuritySchemes.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (var name in names)
            {
                json.Name(name);
                profile.SecuritySchemes[name].WriteTo(json);
            }
        }

        json.EndObject();
    }
}
