// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

internal sealed class EndpointModel
{
    internal const string DEFAULT_FILE_CONTENT_TYPE = "application/octet-stream";

    internal EndpointModel(
        INamedTypeSymbol type,
        string pattern,
        string method,
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> tags,
        bool obsolete,
        IReadOnlyList<int> problems,
        IReadOnlyList<string>? roles,
        ITypeSymbol? request,
        ITypeSymbol? response,
        bool fileResponse,
        string fileContentType,
        Location location
    )
    {
        Type = type;
        Pattern = pattern;
        Method = method;
        Name = name;
        DisplayName = displayName;
        Description = description;
        Tags = tags;
        Obsolete = obsolete;
        Problems = problems;
        Roles = roles;
        Request = request;
        Response = response;
        FileResponse = fileResponse;
        FileContentType = fileContentType;
        Location = location;
    }

    internal INamedTypeSymbol Type { get; }

    internal string Pattern { get; }

    internal string Method { get; }

    internal string Name { get; }

    internal string DisplayName { get; }

    internal string Description { get; }

    internal IReadOnlyList<string> Tags { get; }

    internal bool Obsolete { get; }

    internal IReadOnlyList<int> Problems { get; }

    internal IReadOnlyList<string>? Roles { get; }

    internal ITypeSymbol? Request { get; }

    internal ITypeSymbol? Response { get; }

    internal bool FileResponse { get; }

    internal string FileContentType { get; }

    internal Location Location { get; }

    internal bool IsAnonymous => Roles is null;

    internal bool UsesForm => string.Equals(Method, "formpost", StringComparison.Ordinal);

    internal bool UsesBody => Method is "post" or "put" or "patch";

    internal bool UsesParameters => Method is "get" or "delete";

    internal string HttpMethod => UsesForm ? "post" : Method;

    internal int SuccessStatus => Method is "get" ? 200 : 202;
}
