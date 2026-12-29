// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenEndpoints.Generator;

/// <summary>
/// Walks <c>RegisterHubs</c>. Each statement must be <c>Type.Register()</c>. Anything else is
/// <c>OE0010</c>. Nested types of a hub that implement <c>IHubOperation</c> are its operations.
/// </summary>
internal static class HubGraph
{
    internal static CatalogServiceModel? ReadService(
        INamedTypeSymbol type,
        Compilation compilation,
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
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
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
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
                    patternLocation,
                    type.Name,
                    "Pattern"
                )
            );
            failed = true;
            pattern = string.Empty;
        }

        if (
            !ConstantMetadata.TryString(
                type,
                "Mount",
                compilation,
                out var mount,
                out var mountLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
                    mountLocation,
                    type.Name,
                    "Mount"
                )
            );
            failed = true;
            mount = string.Empty;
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
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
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
                        OeDiagnostics.CatalogServiceMetadataNotConstant,
                        descriptionLocation,
                        type.Name,
                        "Description"
                    )
                );
                failed = true;
            }
        }

        var hubs = ReadRegisterMethod(type, "RegisterHubs", compilation, diagnostics, location);
        if (failed || hubs is null)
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

        var strippedPattern = StripSlash(pattern);
        var strippedMount = StripSlash(mount);
        if (
            !CatalogIds.IsPathPattern(strippedPattern)
            || strippedPattern.Length == 0
            || !CatalogIds.WithinPatternLimit(strippedPattern)
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
                    location,
                    type.Name,
                    "Pattern"
                )
            );
            return null;
        }

        if (!CatalogIds.IsMountPattern(strippedMount))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.CatalogServiceMetadataNotConstant,
                    location,
                    type.Name,
                    "Mount"
                )
            );
            return null;
        }

        return new CatalogServiceModel(
            type,
            id,
            strippedPattern,
            strippedMount,
            roles,
            description,
            hubs,
            location
        );
    }

    internal static IReadOnlyList<INamedTypeSymbol> NestedOperations(INamedTypeSymbol hub)
    {
        var list = new List<INamedTypeSymbol>();
        foreach (var member in hub.GetTypeMembers())
        {
            if (
                !member.IsAbstract
                && EndpointDiscovery.Implements(member, EndpointDiscovery.HubOperationInterface)
            )
            {
                list.Add(member);
            }
        }

        list.Sort((a, b) => string.CompareOrdinal(a.ToDisplayString(), b.ToDisplayString()));
        return list;
    }

    internal static string StripSlash(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && value[start] == '/')
        {
            start++;
        }

        while (end > start && value[end - 1] == '/')
        {
            end--;
        }

        return start == 0 && end == value.Length ? value : value.Substring(start, end - start);
    }

    private static List<INamedTypeSymbol>? ReadRegisterMethod(
        INamedTypeSymbol type,
        string methodName,
        Compilation compilation,
        IList<Diagnostic> diagnostics,
        Location typeLocation
    )
    {
        var method = FindZeroArgMethod(type, methodName);
        if (method is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.RegistrationNotStatic,
                    typeLocation,
                    type.ToDisplayString(),
                    methodName
                )
            );
            return null;
        }

        var types = new List<INamedTypeSymbol>();
        var ok = true;
        foreach (var reference in method.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is not MethodDeclarationSyntax syntax)
            {
                ok = false;
                continue;
            }

            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            if (syntax.ExpressionBody is not null)
            {
                if (!TryRegisterCall(syntax.ExpressionBody.Expression, model, types))
                {
                    ok = false;
                }

                continue;
            }

            if (syntax.Body is null)
            {
                ok = false;
                continue;
            }

            foreach (var statement in syntax.Body.Statements)
            {
                if (
                    statement is not ExpressionStatementSyntax expressionStatement
                    || !TryRegisterCall(expressionStatement.Expression, model, types)
                )
                {
                    ok = false;
                    break;
                }
            }
        }

        if (!ok)
        {
            var location = method.Locations.Length == 0 ? typeLocation : method.Locations[0];
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.RegistrationNotStatic,
                    location,
                    type.ToDisplayString(),
                    methodName
                )
            );
            return null;
        }

        return types;
    }

    private static IMethodSymbol? FindZeroArgMethod(INamedTypeSymbol type, string methodName)
    {
        foreach (var member in type.GetMembers(methodName))
        {
            if (member is IMethodSymbol { IsStatic: true, Parameters.Length: 0 } candidate)
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool TryRegisterCall(
        ExpressionSyntax expression,
        SemanticModel model,
        List<INamedTypeSymbol> types
    )
    {
        if (expression is not InvocationExpressionSyntax invocation)
        {
            return false;
        }

        if (invocation.ArgumentList.Arguments.Count != 0)
        {
            return false;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        if (!string.Equals(member.Name.Identifier.ValueText, "Register", StringComparison.Ordinal))
        {
            return false;
        }

        var symbol = model.GetSymbolInfo(member.Expression).Symbol;
        if (symbol is INamedTypeSymbol type)
        {
            types.Add(type);
            return true;
        }

        return false;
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

internal static class CatalogIds
{
    internal const int MAX_PATTERN_CODE_POINTS = 8192;

    internal static bool WithinPatternLimit(string pattern) =>
        CountCodePoints(pattern) <= MAX_PATTERN_CODE_POINTS;

    internal static bool IsReservedOperationName(string name) =>
        string.Equals(name, "Session", StringComparison.Ordinal);

    internal static bool IsReservedParameterName(string name) =>
        name is "request" or "cancellationToken" or "call" or "session";

    internal static bool IsKebab(string id)
    {
        if (id.Length == 0 || id[0] < 'a' || id[0] > 'z')
        {
            return false;
        }

        var i = 1;
        while (i < id.Length)
        {
            var c = id[i];
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                i++;
                continue;
            }

            if (c == '-' && i + 1 < id.Length && IsAlnum(id[i + 1]))
            {
                i += 2;
                continue;
            }

            return false;
        }

        return true;
    }

    internal static bool IsOperationName(string name) =>
        name.Length > 0 && name[0] is >= 'A' and <= 'Z' && RestAlnum(name, 1);

    internal static bool IsPathParameterName(string name) =>
        name.Length > 0 && name[0] is >= 'a' and <= 'z' && RestAlnum(name, 1);

    internal static bool IsPathPattern(string pattern)
    {
        if (pattern.Length == 0)
        {
            return true;
        }

        var start = 0;
        while (start < pattern.Length)
        {
            if (start > 0)
            {
                if (pattern[start] != '/')
                {
                    return false;
                }

                start++;
                if (start >= pattern.Length)
                {
                    return false;
                }
            }

            if (pattern[start] == '{')
            {
                var end = start + 1;
                if (end >= pattern.Length || pattern[end] is < 'a' or > 'z')
                {
                    return false;
                }

                end++;
                while (end < pattern.Length && IsAlnum(pattern[end]))
                {
                    end++;
                }

                if (end >= pattern.Length || pattern[end] != '}')
                {
                    return false;
                }

                start = end + 1;
                continue;
            }

            if (!IsAlnum(pattern[start]) && pattern[start] is not (>= 'A' and <= 'Z'))
            {
                return false;
            }

            start++;
            while (
                start < pattern.Length
                && (
                    IsAlnum(pattern[start])
                    || pattern[start] is (>= 'A' and <= 'Z') or '.' or '_' or '-'
                )
            )
            {
                start++;
            }
        }

        return true;
    }

    internal static bool IsMountPattern(string mount)
    {
        if (mount.Length == 0)
        {
            return false;
        }

        var start = 0;
        while (start < mount.Length)
        {
            if (start > 0)
            {
                if (mount[start] != '/')
                {
                    return false;
                }

                start++;
                if (start >= mount.Length)
                {
                    return false;
                }
            }

            if (mount[start] == '.')
            {
                start++;
                if (start >= mount.Length)
                {
                    return false;
                }
            }

            if (!IsAlnum(mount[start]) && mount[start] is not (>= 'A' and <= 'Z'))
            {
                return false;
            }

            start++;
            while (
                start < mount.Length
                && (
                    IsAlnum(mount[start])
                    || mount[start] is (>= 'A' and <= 'Z') or '.' or '_' or '-'
                )
            )
            {
                start++;
            }
        }

        return true;
    }

    internal static IReadOnlyList<string> BraceNames(string pattern)
    {
        var names = new List<string>();
        var i = 0;
        while (i < pattern.Length)
        {
            if (pattern[i] != '{')
            {
                i++;
                continue;
            }

            var end = i + 1;
            while (end < pattern.Length && pattern[end] != '}')
            {
                end++;
            }

            if (end >= pattern.Length)
            {
                break;
            }

            names.Add(pattern.Substring(i + 1, end - i - 1));
            i = end + 1;
        }

        return names;
    }

    private static bool RestAlnum(string name, int start)
    {
        for (var i = start; i < name.Length; i++)
        {
            if (!IsAlnum(name[i]) && name[i] is not (>= 'A' and <= 'Z'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAlnum(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9';

    private static int CountCodePoints(string text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (
                char.IsHighSurrogate(text[i])
                && i + 1 < text.Length
                && char.IsLowSurrogate(text[i + 1])
            )
            {
                i++;
            }

            count++;
        }

        return count;
    }
}
