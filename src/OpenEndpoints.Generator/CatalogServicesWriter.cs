// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;

namespace OpenEndpoints.Generator;

/// <summary>
/// Writes catalog 1.0 <c>services</c>. Types come from the OpenTransport catalog writer; this
/// writer only fills hubs and operations.
/// </summary>
internal static class CatalogServicesWriter
{
    internal static void Write(JsonText json, IReadOnlyList<CatalogServiceModel> services)
    {
        if (services.Count == 0)
        {
            json.EmptyArray();
            return;
        }

        json.BeginArray();
        for (var i = 0; i < services.Count; i++)
        {
            WriteService(json, services[i]);
        }

        json.EndArray();
    }

    private static void WriteService(JsonText json, CatalogServiceModel service)
    {
        json.BeginObject();
        json.Name("id");
        json.String(service.Id);
        json.Name("pattern");
        json.String(service.Pattern);
        json.Name("mount");
        json.String(service.Mount);
        WriteSecurity(json, service.Roles);
        json.Name("hubs");
        WriteHubs(json, service);
        json.Name("operations");
        json.EmptyArray();
        if (service.Description.Length > 0)
        {
            json.Name("description");
            json.String(service.Description);
        }

        json.EndObject();
    }

    private static void WriteHubs(JsonText json, CatalogServiceModel service)
    {
        var hubs = service.ResolvedHubs;
        if (hubs.Count == 0)
        {
            json.EmptyArray();
            return;
        }

        json.BeginArray();
        for (var i = 0; i < hubs.Count; i++)
        {
            WriteHub(json, hubs[i]);
        }

        json.EndArray();
    }

    private static void WriteHub(JsonText json, HubModel hub)
    {
        json.BeginObject();
        json.Name("id");
        json.String(hub.Id);
        json.Name("pattern");
        json.String(hub.Pattern);
        WriteSecurity(json, hub.Roles);
        if (hub.RecordType is not null && hub.PatchType is not null)
        {
            json.Name("record");
            json.BeginObject();
            json.Name("type");
            json.String(
                OpenTransport.Serialization.Generator.TypeExpressions.From(hub.RecordType).Text
            );
            json.Name("patch");
            json.String(
                OpenTransport.Serialization.Generator.TypeExpressions.From(hub.PatchType).Text
            );
            json.EndObject();
        }

        json.Name("operations");
        json.BeginArray();
        for (var i = 0; i < hub.Operations.Count; i++)
        {
            WriteOperation(json, hub.Operations[i]);
        }

        json.EndArray();
        if (hub.Description.Length > 0)
        {
            json.Name("description");
            json.String(hub.Description);
        }

        json.EndObject();
    }

    private static void WriteOperation(JsonText json, HubOperationModel operation)
    {
        json.BeginObject();
        json.Name("name");
        json.String(operation.Name);
        json.Name("pattern");
        json.String(operation.Pattern);
        json.Name("shape");
        json.String(operation.Shape);
        json.Name("method");
        json.String(operation.Method);
        json.Name("transports");
        json.Strings(operation.Transports);
        json.Name("parameters");
        WriteParameters(json, operation.PathParameters);
        if (operation.RequestExpression is not null)
        {
            json.Name("request");
            json.String(operation.RequestExpression);
        }

        json.Name("response");
        json.String(operation.ResponseExpression);
        json.Name("problems");
        json.Numbers(operation.Problems);
        if (operation.Anonymous)
        {
            json.Name("security");
            json.BeginObject();
            json.Name("anonymous");
            json.Boolean(true);
            json.EndObject();
        }

        json.EndObject();
    }

    private static void WriteParameters(JsonText json, IReadOnlyList<HubPathParameter> parameters)
    {
        if (parameters.Count == 0)
        {
            json.EmptyArray();
            return;
        }

        json.BeginArray();
        for (var i = 0; i < parameters.Count; i++)
        {
            json.BeginObject();
            json.Name("name");
            json.String(parameters[i].Name);
            json.Name("type");
            json.String(parameters[i].Type);
            json.EndObject();
        }

        json.EndArray();
    }

    private static void WriteSecurity(JsonText json, IReadOnlyList<string>? roles)
    {
        if (roles is null)
        {
            return;
        }

        json.Name("security");
        json.BeginObject();
        json.Name("roles");
        json.Strings(roles);
        json.EndObject();
    }
}
