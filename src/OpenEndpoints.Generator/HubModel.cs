// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

internal sealed class CatalogServiceModel
{
    internal CatalogServiceModel(
        INamedTypeSymbol type,
        string id,
        string pattern,
        string mount,
        IReadOnlyList<string>? roles,
        string description,
        IReadOnlyList<INamedTypeSymbol> hubs,
        Location location
    )
    {
        Type = type;
        Id = id;
        Pattern = pattern;
        Mount = mount;
        Roles = roles;
        Description = description;
        Hubs = hubs;
        Location = location;
        ResolvedHubs = System.Array.Empty<HubModel>();
    }

    internal INamedTypeSymbol Type { get; }

    internal string Id { get; }

    internal string Pattern { get; }

    internal string Mount { get; }

    internal IReadOnlyList<string>? Roles { get; }

    internal string Description { get; }

    internal IReadOnlyList<INamedTypeSymbol> Hubs { get; }

    internal IReadOnlyList<HubModel> ResolvedHubs { get; set; }

    internal Location Location { get; }
}

internal sealed class HubModel
{
    internal HubModel(
        INamedTypeSymbol type,
        string id,
        string pattern,
        IReadOnlyList<string>? roles,
        string description,
        ITypeSymbol? recordType,
        ITypeSymbol? patchType,
        IReadOnlyList<HubOperationModel> operations,
        Location location
    )
    {
        Type = type;
        Id = id;
        Pattern = pattern;
        Roles = roles;
        Description = description;
        RecordType = recordType;
        PatchType = patchType;
        Operations = operations;
        Location = location;
    }

    internal INamedTypeSymbol Type { get; }

    internal string Id { get; }

    internal string Pattern { get; }

    internal IReadOnlyList<string>? Roles { get; }

    internal string Description { get; }

    internal ITypeSymbol? RecordType { get; }

    internal ITypeSymbol? PatchType { get; }

    internal IReadOnlyList<HubOperationModel> Operations { get; }

    internal Location Location { get; }
}

internal sealed class HubOperationModel
{
    internal HubOperationModel(
        INamedTypeSymbol type,
        string name,
        string pattern,
        string shape,
        string method,
        IReadOnlyList<string> transports,
        IReadOnlyList<int> problems,
        ITypeSymbol? parameters,
        ITypeSymbol request,
        ITypeSymbol response,
        string? requestExpression,
        string responseExpression,
        IReadOnlyList<HubPathParameter> pathParameters,
        bool anonymous,
        Location location
    )
    {
        Type = type;
        Name = name;
        Pattern = pattern;
        Shape = shape;
        Method = method;
        Transports = transports;
        Problems = problems;
        Parameters = parameters;
        Request = request;
        Response = response;
        RequestExpression = requestExpression;
        ResponseExpression = responseExpression;
        PathParameters = pathParameters;
        Anonymous = anonymous;
        Location = location;
    }

    internal INamedTypeSymbol Type { get; }

    internal string Name { get; }

    internal string Pattern { get; }

    internal string Shape { get; }

    internal string Method { get; }

    internal IReadOnlyList<string> Transports { get; }

    internal IReadOnlyList<int> Problems { get; }

    internal ITypeSymbol? Parameters { get; }

    internal ITypeSymbol Request { get; }

    internal ITypeSymbol Response { get; }

    internal string? RequestExpression { get; }

    internal string ResponseExpression { get; }

    internal IReadOnlyList<HubPathParameter> PathParameters { get; }

    internal bool Anonymous { get; }

    internal Location Location { get; }
}

internal sealed class HubPathParameter
{
    internal HubPathParameter(string name, string type, ITypeSymbol symbol)
    {
        Name = name;
        Type = type;
        Symbol = symbol;
    }

    internal string Name { get; }

    internal string Type { get; }

    internal ITypeSymbol Symbol { get; }
}
