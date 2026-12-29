// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using OpenTransport.Serialization.Generator;

namespace OpenEndpoints.Generator;

internal static class HubReader
{
    private static readonly HashSet<int> CatalogProblems =
    [
        400,
        401,
        403,
        404,
        409,
        413,
        422,
        429,
        503,
    ];

    internal static HubModel? Read(
        INamedTypeSymbol type,
        string servicePattern,
        Compilation compilation,
        IReadOnlyList<string>? serviceRoles,
        IList<Diagnostic> diagnostics
    )
    {
        var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
        var failed = false;

        if (
            !ConstantMetadata.TryString(type, "Id", compilation, out var id, out var idLocation)
            || id.Length == 0
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubMetadataNotConstant,
                    idLocation,
                    type.Name,
                    "Id"
                )
            );
            failed = true;
            id = string.Empty;
        }

        if (
            !ConstantMetadata.TryString(
                type,
                "Pattern",
                compilation,
                out var pattern,
                out var patternLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubMetadataNotConstant,
                    patternLocation,
                    type.Name,
                    "Pattern"
                )
            );
            failed = true;
            pattern = string.Empty;
        }

        if (
            !ConstantMetadata.TryRoles(
                type,
                "Roles",
                compilation,
                out var roles,
                out var rolesLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubMetadataNotConstant,
                    rolesLocation,
                    type.Name,
                    "Roles"
                )
            );
            failed = true;
            roles = null;
        }

        var description = string.Empty;
        if (HasOwnMember(type, "Description"))
        {
            if (
                !ConstantMetadata.TryString(
                    type,
                    "Description",
                    compilation,
                    out description,
                    out var descriptionLocation
                )
            )
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.HubMetadataNotConstant,
                        descriptionLocation,
                        type.Name,
                        "Description"
                    )
                );
                failed = true;
            }
        }

        ITypeSymbol? recordType = null;
        ITypeSymbol? patchType = null;
        foreach (var iface in type.AllInterfaces)
        {
            if (iface.OriginalDefinition.Name == "IRecordHub" && iface.TypeArguments.Length == 2)
            {
                recordType = iface.TypeArguments[0];
                patchType = iface.TypeArguments[1];
                break;
            }
        }

        var strippedPattern = HubGraph.StripSlash(pattern);
        var operations = new List<HubOperationModel>();
        foreach (var nested in HubGraph.NestedOperations(type))
        {
            var operation = ReadOperation(
                nested,
                servicePattern,
                strippedPattern,
                compilation,
                diagnostics
            );
            if (operation is null)
            {
                failed = true;
                continue;
            }

            operations.Add(operation);
        }

        foreach (var operation in operations)
        {
            if (
                !AnonymousAllowed(
                    operation,
                    type,
                    recordType is not null,
                    roles ?? serviceRoles,
                    diagnostics
                )
            )
            {
                failed = true;
            }
        }

        // OT-CAT-095: a non-push operation named OpenClientChannel clashes with the client
        // method generated for a hub that has a push operation.
        var hasPush = false;
        for (var i = 0; i < operations.Count; i++)
        {
            if (operations[i].Shape == "push")
            {
                hasPush = true;
                break;
            }
        }

        if (hasPush)
        {
            for (var i = 0; i < operations.Count; i++)
            {
                if (
                    operations[i].Shape != "push"
                    && string.Equals(
                        operations[i].Name,
                        "OpenClientChannel",
                        StringComparison.Ordinal
                    )
                )
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.HubOperationMetadataNotConstant,
                            operations[i].Location,
                            operations[i].Type.Name,
                            "Name"
                        )
                    );
                    failed = true;
                }
            }
        }

        if (failed)
        {
            return null;
        }

        if (!CatalogIds.IsKebab(id))
        {
            diagnostics.Add(
                OeDiagnostics.Error(OeDiagnostics.InvalidCatalogId, location, type.Name, id)
            );
            return null;
        }

        if (
            !CatalogIds.IsPathPattern(strippedPattern)
            || strippedPattern.Length == 0
            || !CatalogIds.WithinPatternLimit(strippedPattern)
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubMetadataNotConstant,
                    location,
                    type.Name,
                    "Pattern"
                )
            );
            return null;
        }

        if (operations.Count == 0)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubMetadataNotConstant,
                    location,
                    type.Name,
                    "operations"
                )
            );
            return null;
        }

        if (
            (recordType is not null || patchType is not null)
            && !TryRecordHub(type, recordType, patchType, operations, location, diagnostics)
        )
        {
            return null;
        }

        operations.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return new HubModel(
            type,
            id,
            strippedPattern,
            roles,
            description,
            recordType,
            patchType,
            operations,
            location
        );
    }

    internal static HubOperationModel? ReadOperation(
        INamedTypeSymbol type,
        string servicePattern,
        string hubPattern,
        Compilation compilation,
        IList<Diagnostic> diagnostics
    )
    {
        var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
        var failed = false;

        if (
            !ConstantMetadata.TryString(
                type,
                "Name",
                compilation,
                out var name,
                out var nameLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    nameLocation,
                    type.Name,
                    "Name"
                )
            );
            failed = true;
            name = type.Name;
        }

        if (
            !ConstantMetadata.TryString(
                type,
                "Pattern",
                compilation,
                out var pattern,
                out var patternLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    patternLocation,
                    type.Name,
                    "Pattern"
                )
            );
            failed = true;
            pattern = string.Empty;
        }

        if (
            !ConstantMetadata.TryEnumName(
                type,
                "Shape",
                compilation,
                out var shapeName,
                out var shapeLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    shapeLocation,
                    type.Name,
                    "Shape"
                )
            );
            failed = true;
            shapeName = "Duplex";
        }

        if (
            !ConstantMetadata.TryEnumName(
                type,
                "Method",
                compilation,
                out var methodName,
                out var methodLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    methodLocation,
                    type.Name,
                    "Method"
                )
            );
            failed = true;
            methodName = "Get";
        }

        if (
            !ConstantMetadata.TryStringCollection(
                type,
                "Transports",
                compilation,
                out var transports,
                out var transportsLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    transportsLocation,
                    type.Name,
                    "Transports"
                )
            );
            failed = true;
            transports = Array.Empty<string>();
        }

        if (
            !ConstantMetadata.TryStatusCodes(
                type,
                "Problems",
                compilation,
                out var problems,
                out var problemsLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    problemsLocation,
                    type.Name,
                    "Problems"
                )
            );
            failed = true;
            problems = Array.Empty<int>();
        }

        if (!TryAnonymous(type, compilation, out var anonymous, out var anonymousLocation))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    anonymousLocation,
                    type.Name,
                    "IsAnonymous"
                )
            );
            failed = true;
        }

        ITypeSymbol? parameters = null;
        ITypeSymbol? request = null;
        ITypeSymbol? response = null;
        foreach (var iface in type.AllInterfaces)
        {
            if (iface.OriginalDefinition.Name != "IHubOperation")
            {
                continue;
            }

            if (iface.TypeArguments.Length == 3)
            {
                parameters = iface.TypeArguments[0];
                request = iface.TypeArguments[1];
                response = iface.TypeArguments[2];
                break;
            }

            if (iface.TypeArguments.Length == 2)
            {
                request = iface.TypeArguments[0];
                response = iface.TypeArguments[1];
            }
        }

        if (request is null || response is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    type.Name,
                    "payload"
                )
            );
            failed = true;
        }

        if (failed)
        {
            return null;
        }

        if (!CatalogIds.IsOperationName(name) || CatalogIds.IsReservedOperationName(name))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    type.Name,
                    "Name"
                )
            );
            return null;
        }

        var filtered = new List<int>();
        foreach (var code in problems)
        {
            if (code is 405 or 500)
            {
                continue;
            }

            if (!CatalogProblems.Contains(code))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.HubOperationMetadataNotConstant,
                        location,
                        type.Name,
                        "Problems"
                    )
                );
                return null;
            }

            if (!filtered.Contains(code))
            {
                filtered.Add(code);
            }
        }

        filtered.Sort();
        var strippedPattern = HubGraph.StripSlash(pattern);
        if (
            !CatalogIds.IsPathPattern(strippedPattern)
            || !CatalogIds.WithinPatternLimit(strippedPattern)
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    type.Name,
                    "Pattern"
                )
            );
            return null;
        }

        var shape = ShapeName(shapeName);
        var method = CatalogMethod(methodName);
        if (method is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    type.Name,
                    "Method"
                )
            );
            return null;
        }

        var sorted = SortTransports(transports);
        if (!IsLegalHubTransports(shape, sorted))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.InvalidTransports,
                    location,
                    type.Name,
                    shape,
                    string.Join(", ", transports),
                    TransportRule(shape)
                )
            );
            return null;
        }

        var omitRequest = shape == "push" || (shape == "unary" && (method is "GET" or "DELETE"));
        var requestExpr = TypeExpressions.From(request!);
        var responseExpr = TypeExpressions.From(response!);
        if (
            requestExpr is InvalidExpr
            || responseExpr is InvalidExpr
            || (!omitRequest && requestExpr is NullableExpr)
            || responseExpr is NullableExpr
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    type.Name,
                    "payload"
                )
            );
            return null;
        }

        if (
            !TryPathParameters(
                type.Name,
                parameters,
                servicePattern,
                hubPattern,
                strippedPattern,
                location,
                diagnostics,
                out var pathParameters
            )
        )
        {
            return null;
        }

        return new HubOperationModel(
            type,
            name,
            strippedPattern,
            shape,
            method,
            sorted,
            filtered,
            parameters,
            request!,
            response!,
            omitRequest ? null : requestExpr.Text,
            responseExpr.Text,
            pathParameters,
            anonymous,
            location
        );
    }

    private static bool TryPathParameters(
        string typeName,
        ITypeSymbol? parameters,
        string servicePattern,
        string hubPattern,
        string operationPattern,
        Location location,
        IList<Diagnostic> diagnostics,
        out IReadOnlyList<HubPathParameter> pathParameters
    )
    {
        var braces = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var segmentPattern in new[] { servicePattern, hubPattern, operationPattern })
        {
            foreach (var brace in CatalogIds.BraceNames(segmentPattern))
            {
                if (!seen.Add(brace) || CatalogIds.IsReservedParameterName(brace))
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.HubOperationMetadataNotConstant,
                            location,
                            typeName,
                            "parameters"
                        )
                    );
                    pathParameters = Array.Empty<HubPathParameter>();
                    return false;
                }

                braces.Add(brace);
            }
        }

        var list = new List<HubPathParameter>(braces.Count);
        if (braces.Count == 0)
        {
            pathParameters = list;
            return true;
        }

        if (parameters is not INamedTypeSymbol named)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    typeName,
                    "parameters"
                )
            );
            pathParameters = Array.Empty<HubPathParameter>();
            return false;
        }

        foreach (var brace in braces)
        {
            var match = ParameterProperty(named, brace);
            if (match is null)
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.HubOperationMetadataNotConstant,
                        location,
                        typeName,
                        "parameters"
                    )
                );
                pathParameters = Array.Empty<HubPathParameter>();
                return false;
            }

            var expression = TypeExpressions.From(match.Type);
            if (!IsPathKind(expression, match.Type))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.InvalidParameterType,
                        location,
                        typeName,
                        brace,
                        expression.Text
                    )
                );
                pathParameters = Array.Empty<HubPathParameter>();
                return false;
            }

            list.Add(new HubPathParameter(brace, expression.Text, match.Type));
        }

        pathParameters = list;
        return true;
    }

    private static IPropertySymbol? ParameterProperty(INamedTypeSymbol type, string brace)
    {
        foreach (var member in type.GetMembers())
        {
            if (member is not IPropertySymbol property || property.IsStatic || property.IsIndexer)
            {
                continue;
            }

            if (
                string.Equals(
                    MemberOrdering.ToWireName(property.Name),
                    brace,
                    StringComparison.Ordinal
                )
            )
            {
                return property;
            }
        }

        return null;
    }

    private static bool IsPathKind(TypeExpr expression, ITypeSymbol symbol) =>
        expression switch
        {
            KindExpr kind => kind.Kind
                is "boolean"
                    or "string"
                    or "uuid"
                    or "date"
                    or "time"
                    or "datetime"
                    or "int8"
                    or "int16"
                    or "int32"
                    or "int64"
                    or "int128"
                    or "uint8"
                    or "uint16"
                    or "uint32"
                    or "uint64"
                    or "uint128",
            NamedExpr { Arguments.Count: 0 } => symbol
                is INamedTypeSymbol { TypeKind: TypeKind.Enum },
            _ => false,
        };

    private static bool IsLegalHubTransports(string shape, IReadOnlyList<string> transports)
    {
        // A hub operation lists the session pair, with rest before it only when it is also
        // exposed as REST; a duplex and a push are not projectable to REST.
        var session =
            transports.Count == 2
            && transports[0] == "websocket"
            && transports[1] == "webtransport";
        var withRest =
            transports.Count == 3
            && transports[0] == "rest"
            && transports[1] == "websocket"
            && transports[2] == "webtransport";
        return session || (withRest && shape is not ("duplex" or "push"));
    }

    /// <summary>What OT-CAT-061 requires of a hub operation of <paramref name="shape"/>.</summary>
    private static string TransportRule(string shape) =>
        shape is "duplex" or "push"
            ? "a "
                + shape
                + " operation is not projectable to REST and lists exactly the session pair: websocket, webtransport"
            : "a "
                + shape
                + " hub operation is on the session pair and may also list rest: websocket, webtransport or rest, websocket, webtransport";

    private static string ShapeName(string enumName) =>
        enumName switch
        {
            "Unary" => "unary",
            "ServerStream" => "server-stream",
            "ClientStream" => "client-stream",
            "Duplex" => "duplex",
            "Push" => "push",
            _ => "unary",
        };

    private static string? CatalogMethod(string enumName) =>
        enumName switch
        {
            "Get" => "GET",
            "Post" => "POST",
            "Patch" => "PATCH",
            "Delete" => "DELETE",
            _ => null,
        };

    private static bool TryRecordHub(
        INamedTypeSymbol hub,
        ITypeSymbol? recordType,
        ITypeSymbol? patchType,
        IReadOnlyList<HubOperationModel> operations,
        Location location,
        IList<Diagnostic> diagnostics
    )
    {
        if (
            !IsConcreteObject(recordType, out var recordNamed)
            || !IsConcreteObject(patchType, out var patchNamed)
            || SymbolEqualityComparer.Default.Equals(recordNamed, patchNamed)
            || !HasRootUuidId(recordNamed)
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    location,
                    hub.Name,
                    "record"
                )
            );
            return false;
        }

        HubOperationModel? open = null;
        for (var i = 0; i < operations.Count; i++)
        {
            if (operations[i].Name == "Open" && operations[i].Shape == "duplex")
            {
                open = operations[i];
                break;
            }
        }

        if (
            open is null
            || open.PathParameters.Count != 1
            || open.PathParameters[0].Name != "id"
            || open.PathParameters[0].Type != "uuid"
            || !SymbolEqualityComparer.Default.Equals(open.Request, patchNamed)
            || !SymbolEqualityComparer.Default.Equals(open.Response, recordNamed)
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.HubOperationMetadataNotConstant,
                    open?.Location ?? location,
                    open?.Type.Name ?? hub.Name,
                    "record"
                )
            );
            return false;
        }

        return true;
    }

    // The marker is what the operation type declares itself: the interface default (false) or an
    // own static property with a constant value. What the interface resolves to on the type is
    // asked, so an inherited member and an explicit implementation (which a lookup by name misses)
    // are unreadable, not silently false. So is any other member named IsAnonymous on the type or
    // a base type (a field, a constant, an instance member, a method): it reads as true in C# and
    // cannot implement the interface member.
    private static bool TryAnonymous(
        INamedTypeSymbol type,
        Compilation compilation,
        out bool anonymous,
        out Location location
    )
    {
        anonymous = false;
        location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
        IPropertySymbol? declared = null;
        foreach (var iface in type.AllInterfaces)
        {
            if (
                string.Equals(
                    iface.ToDisplayString(),
                    EndpointDiscovery.HubOperationInterface,
                    StringComparison.Ordinal
                )
            )
            {
                foreach (var member in iface.GetMembers("IsAnonymous"))
                {
                    declared = member as IPropertySymbol;
                }
            }
        }

        if (declared is null)
        {
            return true;
        }

        var implementation = type.FindImplementationForInterfaceMember(declared);
        var isDefault =
            implementation is null
            || SymbolEqualityComparer.Default.Equals(implementation, declared);
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers("IsAnonymous"))
            {
                if (isDefault || !SymbolEqualityComparer.Default.Equals(member, implementation))
                {
                    if (member.Locations.Length > 0)
                    {
                        location = member.Locations[0];
                    }

                    return false;
                }
            }
        }

        if (isDefault)
        {
            return true;
        }

        if (implementation!.Locations.Length > 0)
        {
            location = implementation.Locations[0];
        }

        if (
            implementation is not IPropertySymbol { ExplicitInterfaceImplementations.Length: 0 }
            || !SymbolEqualityComparer.Default.Equals(implementation.ContainingType, type)
        )
        {
            return false;
        }

        return ConstantMetadata.TryBool(
            type,
            "IsAnonymous",
            compilation,
            out anonymous,
            out location
        );
    }

    // OT-CAT-120 (OE0035, OE0036) and OpenEndpoints' fail-closed restriction refusing
    // IsAnonymous => true under non-empty effective Roles (OE0037): every rule that fails is
    // reported, so a push of a record hub gets both codes (anonymous-on-push-in-record-hub).
    private static bool AnonymousAllowed(
        HubOperationModel operation,
        INamedTypeSymbol hub,
        bool recordHub,
        IReadOnlyList<string>? effectiveRoles,
        IList<Diagnostic> diagnostics
    )
    {
        if (!operation.Anonymous)
        {
            return true;
        }

        var allowed = true;
        if (operation.Shape == "push")
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.AnonymousOnPush,
                    operation.Location,
                    operation.Type.Name
                )
            );
            allowed = false;
        }

        if (recordHub)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.AnonymousOnRecord,
                    operation.Location,
                    operation.Type.Name,
                    hub.Name
                )
            );
            allowed = false;
        }

        if (effectiveRoles is { Count: > 0 })
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.AnonymousWithRoles,
                    operation.Location,
                    operation.Type.Name,
                    string.Join(", ", effectiveRoles)
                )
            );
            allowed = false;
        }

        return allowed;
    }

    private static bool IsConcreteObject(ITypeSymbol? type, out INamedTypeSymbol named)
    {
        named = null!;
        if (
            type is not INamedTypeSymbol candidate
            || candidate.IsAbstract
            || candidate.IsUnboundGenericType
            || candidate.TypeParameters.Length > 0
        )
        {
            return false;
        }

        if (TypeExpressions.From(candidate) is not NamedExpr { Arguments.Count: 0 })
        {
            return false;
        }

        named = candidate;
        return true;
    }

    private static bool HasRootUuidId(INamedTypeSymbol type)
    {
        var chain = TypeWalker.Chain(type);
        if (chain.Count == 0)
        {
            return false;
        }

        var match = ParameterProperty(chain[0], "id");
        return match is not null && TypeExpressions.From(match.Type) is KindExpr { Kind: "uuid" };
    }

    private static List<string> SortTransports(IReadOnlyList<string> transports)
    {
        var list = new List<string>();
        foreach (var name in new[] { "rest", "websocket", "webtransport" })
        {
            foreach (var transport in transports)
            {
                if (
                    string.Equals(transport, name, StringComparison.Ordinal) && !list.Contains(name)
                )
                {
                    list.Add(name);
                }
            }
        }

        return list;
    }

    private static bool HasOwnMember(INamedTypeSymbol type, string name)
    {
        foreach (var member in type.GetMembers(name))
        {
            if (SymbolEqualityComparer.Default.Equals(member.ContainingType, type))
            {
                return true;
            }
        }

        return false;
    }
}
