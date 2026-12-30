// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

internal static class EndpointReader
{
    internal static EndpointModel? Read(
        INamedTypeSymbol type,
        Compilation compilation,
        IList<Diagnostic> diagnostics
    )
    {
        var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
        var failed = false;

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
                OeDiagnostics.Error(OeDiagnostics.PatternNotConstant, patternLocation, type.Name)
            );
            failed = true;
            pattern = string.Empty;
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
                OeDiagnostics.Error(OeDiagnostics.MethodNotConstant, methodLocation, type.Name)
            );
            failed = true;
            methodName = "Get";
        }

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
                OeDiagnostics.Error(OeDiagnostics.NameNotConstant, nameLocation, type.Name)
            );
            failed = true;
            name = type.Name;
        }

        if (
            !ConstantMetadata.TryString(
                type,
                "DisplayName",
                compilation,
                out var displayName,
                out var displayLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.DisplayNameNotConstant,
                    displayLocation,
                    type.Name
                )
            );
            failed = true;
            displayName = name;
        }

        if (
            !ConstantMetadata.TryString(
                type,
                "Description",
                compilation,
                out var description,
                out var descriptionLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.DescriptionNotConstant,
                    descriptionLocation,
                    type.Name
                )
            );
            failed = true;
            description = string.Empty;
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
                OeDiagnostics.Error(OeDiagnostics.ProblemsNotConstant, problemsLocation, type.Name)
            );
            failed = true;
            problems = Array.Empty<int>();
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
                OeDiagnostics.Error(OeDiagnostics.RolesNotConstant, rolesLocation, type.Name)
            );
            failed = true;
            roles = null;
        }

        IReadOnlyList<string> tags = Array.Empty<string>();
        if (HasOwnOrDefault(type, "Tags"))
        {
            if (
                !ConstantMetadata.TryStringCollection(
                    type,
                    "Tags",
                    compilation,
                    out tags,
                    out var tagsLocation
                ) && HasOwnMember(type, "Tags")
            )
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TagsOrObsoleteNotConstant,
                        tagsLocation,
                        type.Name,
                        "Tags"
                    )
                );
                failed = true;
            }
        }

        var obsolete = false;
        if (HasOwnMember(type, "IsObsolete"))
        {
            if (
                !ConstantMetadata.TryBool(
                    type,
                    "IsObsolete",
                    compilation,
                    out obsolete,
                    out var obsoleteLocation
                )
            )
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TagsOrObsoleteNotConstant,
                        obsoleteLocation,
                        type.Name,
                        "IsObsolete"
                    )
                );
                failed = true;
            }
        }

        var method = HttpMethodName(methodName);
        ReadPayload(type, out var request, out var response, out var fileResponse);

        var fileContentType = EndpointModel.DEFAULT_FILE_CONTENT_TYPE;
        if (fileResponse && FindContentTypeDeclarer(type) is { } contentTypeDeclarer)
        {
            if (
                !ConstantMetadata.TryString(
                    contentTypeDeclarer,
                    "ContentType",
                    compilation,
                    out fileContentType,
                    out var contentTypeLocation
                ) || !IsValidMediaType(fileContentType)
            )
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.InvalidContentType,
                        contentTypeLocation,
                        type.Name
                    )
                );
                failed = true;
                fileContentType = EndpointModel.DEFAULT_FILE_CONTENT_TYPE;
            }
        }

        if (failed)
        {
            return null;
        }

        return new EndpointModel(
            type,
            pattern,
            method,
            name,
            displayName,
            description,
            tags,
            obsolete,
            problems,
            roles,
            request,
            response,
            fileResponse,
            fileContentType,
            location
        );
    }

    internal static void ReadPayload(
        INamedTypeSymbol type,
        out ITypeSymbol? request,
        out ITypeSymbol? response,
        out bool fileResponse
    )
    {
        request = null;
        response = null;
        fileResponse = false;
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var def = current.OriginalDefinition.ToDisplayString();
            if (
                def.StartsWith(
                    "OpenEndpoints.Endpoints.RequestResponseEndpoint",
                    StringComparison.Ordinal
                )
                && current.TypeArguments.Length == 3
            )
            {
                request = current.TypeArguments[1];
                response = current.TypeArguments[2];
                return;
            }

            if (
                def.StartsWith("OpenEndpoints.Endpoints.RequestEndpoint", StringComparison.Ordinal)
                && current.TypeArguments.Length == 2
            )
            {
                request = current.TypeArguments[1];
                return;
            }

            if (
                def.StartsWith("OpenEndpoints.Endpoints.ResponseEndpoint", StringComparison.Ordinal)
                && current.TypeArguments.Length == 2
            )
            {
                response = current.TypeArguments[1];
                return;
            }

            if (
                def.StartsWith(
                    "OpenEndpoints.Endpoints.RequestFileResponseEndpoint",
                    StringComparison.Ordinal
                )
                && current.TypeArguments.Length == 2
            )
            {
                request = current.TypeArguments[1];
                fileResponse = true;
                return;
            }

            if (
                def.StartsWith(
                    "OpenEndpoints.Endpoints.FileResponseEndpoint",
                    StringComparison.Ordinal
                )
            )
            {
                fileResponse = true;
                return;
            }
        }
    }

    private static string HttpMethodName(string enumName)
    {
        switch (enumName)
        {
            case "Get":
                return "get";
            case "Post":
                return "post";
            case "Put":
                return "put";
            case "Patch":
                return "patch";
            case "Delete":
                return "delete";
            case "Head":
                return "head";
            case "Options":
                return "options";
            case "FormPost":
                return "formpost";
            default:
                return enumName;
        }
    }

    private static INamedTypeSymbol? FindContentTypeDeclarer(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (
                current.SpecialType == SpecialType.System_Object
                || string.Equals(
                    current.OriginalDefinition.ToDisplayString(),
                    EndpointDiscovery.EndpointBase,
                    StringComparison.Ordinal
                )
            )
            {
                break;
            }

            if (HasOwnMember(current, "ContentType"))
            {
                return current;
            }
        }

        return null;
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

    private static bool HasOwnOrDefault(INamedTypeSymbol type, string name)
    {
        foreach (var member in type.GetMembers(name))
        {
            if (member is IPropertySymbol)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidMediaType(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        var slash = -1;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '/')
            {
                if (slash >= 0)
                {
                    return false;
                }

                slash = i;
                continue;
            }

            if (!IsTokenChar(c))
            {
                return false;
            }
        }

        return slash > 0 && slash < value.Length - 1;
    }

    private static bool IsTokenChar(char c) =>
        c switch
        {
            >= 'a' and <= 'z' => true,
            >= 'A' and <= 'Z' => true,
            >= '0' and <= '9' => true,
            '!'
            or '#'
            or '$'
            or '%'
            or '&'
            or '\''
            or '+'
            or '-'
            or '.'
            or '^'
            or '_'
            or '`'
            or '|'
            or '~' => true,
            _ => false,
        };
}
