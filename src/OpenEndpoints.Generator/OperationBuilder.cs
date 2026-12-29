// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

internal static class OperationBuilder
{
    internal static OperationModel Build(
        EndpointModel endpoint,
        string composedPattern,
        SchemaWalker schemas,
        List<Diagnostic>? diagnostics = null
    )
    {
        var routeParameters = new List<RouteParameter>();
        var path = RoutePatterns.OpenApiPath(composedPattern, routeParameters);
        var routeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parameters = new List<ParameterModel>();
        foreach (var route in routeParameters)
        {
            routeNames.Add(route.Name);
            // A route value bound to a request member is that member's kind (the generated binder
            // reads its wire text); an unbound route value is described by its constraint.
            var member =
                endpoint.Request is not null && endpoint.UsesParameters
                    ? FindProperty(endpoint.Request, route.Name)
                    : null;
            if (
                diagnostics is not null
                && member is not null
                && !RuntimeComposer.IsBindableParameterType(member.Type)
            )
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ParameterNotBindable,
                        member.Locations.Length == 0 ? endpoint.Location : member.Locations[0],
                        endpoint.Type.Name,
                        member.Name,
                        member.Type.ToDisplayString()
                    )
                );
            }

            var schema = member is null
                ? SchemaForConstraint(route.Constraint)
                : schemas
                    .Reference(
                        member.Type,
                        member.Locations.Length == 0 ? endpoint.Location : member.Locations[0]
                    )
                    .WithNullable(false);
            parameters.Add(new ParameterModel(route.Name, "path", required: true, schema));
        }

        SchemaRef? body = null;
        var bodyMedia = "application/json";
        if (endpoint.Request is not null)
        {
            if (endpoint.UsesForm)
            {
                body = schemas.Reference(endpoint.Request, endpoint.Location);
                bodyMedia = "multipart/form-data";
            }
            else if (endpoint.UsesBody)
            {
                body = schemas.Reference(endpoint.Request, endpoint.Location);
            }
            else
            {
                foreach (var member in PublicProperties(endpoint.Request))
                {
                    if (routeNames.Contains(member.Name))
                    {
                        continue;
                    }

                    var location = FromLocation(member, out var name);
                    if (
                        diagnostics is not null
                        && !RuntimeComposer.IsBindableParameterType(member.Type)
                    )
                    {
                        diagnostics.Add(
                            OeDiagnostics.Error(
                                OeDiagnostics.ParameterNotBindable,
                                member.Locations.Length == 0
                                    ? endpoint.Location
                                    : member.Locations[0],
                                endpoint.Type.Name,
                                member.Name,
                                member.Type.ToDisplayString()
                            )
                        );
                    }

                    var schema = schemas.Reference(
                        member.Type,
                        member.Locations.Length == 0 ? endpoint.Location : member.Locations[0]
                    );
                    var required = !schema.Nullable;
                    parameters.Add(new ParameterModel(name, location, required, schema));
                }
            }
        }

        parameters.Sort(
            (a, b) =>
            {
                var byIn = string.CompareOrdinal(a.In, b.In);
                return byIn != 0 ? byIn : string.CompareOrdinal(a.Name, b.Name);
            }
        );

        SchemaRef? success = null;
        var successMedia = "application/json";
        if (endpoint.FileResponse)
        {
            success = SchemaRef.Primitive("string", "binary");
            successMedia = "application/octet-stream";
        }
        else if (endpoint.Response is not null)
        {
            success = schemas.Reference(endpoint.Response, endpoint.Location);
        }

        return new OperationModel(
            path,
            endpoint,
            parameters,
            body,
            bodyMedia,
            success,
            successMedia
        );
    }

    private static IEnumerable<IPropertySymbol> PublicProperties(ITypeSymbol type)
    {
        foreach (var member in type.GetMembers())
        {
            if (
                member is IPropertySymbol
                {
                    IsStatic: false,
                    IsIndexer: false,
                    DeclaredAccessibility: Accessibility.Public,
                    GetMethod: not null
                } property
            )
            {
                yield return property;
            }
        }
    }

    private static IPropertySymbol? FindProperty(ITypeSymbol type, string name)
    {
        foreach (var property in PublicProperties(type))
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property;
            }
        }

        return null;
    }

    private static string FromLocation(IPropertySymbol property, out string name)
    {
        name = SchemaNames.Property(property.Name);
        foreach (var attribute in property.GetAttributes())
        {
            var typeName = attribute.AttributeClass?.ToDisplayString();
            if (typeName == "Microsoft.AspNetCore.Mvc.FromHeaderAttribute")
            {
                name = Named(attribute, property.Name);
                return "header";
            }

            if (typeName == "Microsoft.AspNetCore.Mvc.FromQueryAttribute")
            {
                name = Named(attribute, SchemaNames.Property(property.Name));
                return "query";
            }
        }

        return "query";
    }

    private static string Named(AttributeData attribute, string fallback)
    {
        foreach (var pair in attribute.NamedArguments)
        {
            if (pair.Key == "Name" && pair.Value.Value is string text && text.Length > 0)
            {
                return text;
            }
        }

        return fallback;
    }

    private static SchemaRef SchemaForConstraint(string? constraint)
    {
        if (string.Equals(constraint, "guid", StringComparison.OrdinalIgnoreCase))
        {
            return SchemaRef.Primitive("string", "uuid");
        }

        if (string.Equals(constraint, "int", StringComparison.OrdinalIgnoreCase))
        {
            return SchemaRef.Primitive("integer", "int32");
        }

        if (string.Equals(constraint, "long", StringComparison.OrdinalIgnoreCase))
        {
            return SchemaRef.Primitive("integer", "int64");
        }

        if (string.Equals(constraint, "bool", StringComparison.OrdinalIgnoreCase))
        {
            return SchemaRef.Primitive("boolean", null);
        }

        return SchemaRef.Primitive("string", null);
    }
}
