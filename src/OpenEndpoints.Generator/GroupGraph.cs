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
/// Walks <c>RegisterEndpoints</c> and <c>RegisterSubGroups</c>. Each statement must be
/// <c>Type.Register(builder);</c>. Anything else is <c>OE0010</c>.
/// </summary>
internal static class GroupGraph
{
    internal static GroupRegistration Read(
        INamedTypeSymbol group,
        Compilation compilation,
        IList<Diagnostic> diagnostics
    )
    {
        var location = group.Locations.Length == 0 ? Location.None : group.Locations[0];
        if (
            !ConstantMetadata.TryString(
                group,
                "Pattern",
                compilation,
                out var pattern,
                out var patternLocation
            )
        )
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.TagsOrObsoleteNotConstant,
                    patternLocation,
                    group.ToDisplayString(),
                    "Pattern"
                )
            );
            pattern = string.Empty;
        }

        var endpoints = ReadRegisterMethod(
            group,
            "RegisterEndpoints",
            compilation,
            diagnostics,
            location
        );
        var subGroups = ReadRegisterMethod(
            group,
            "RegisterSubGroups",
            compilation,
            diagnostics,
            location
        );
        return new GroupRegistration(group, pattern, endpoints, subGroups, location);
    }

    private static IReadOnlyList<INamedTypeSymbol> ReadRegisterMethod(
        INamedTypeSymbol group,
        string methodName,
        Compilation compilation,
        IList<Diagnostic> diagnostics,
        Location groupLocation
    )
    {
        var method = FindRegisterMethod(group, methodName);
        if (method is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.RegistrationNotStatic,
                    groupLocation,
                    group.ToDisplayString(),
                    methodName
                )
            );
            return Array.Empty<INamedTypeSymbol>();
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
            var body = syntax.Body;
            if (syntax.ExpressionBody is not null)
            {
                if (!TryRegisterCall(syntax.ExpressionBody.Expression, model, types))
                {
                    ok = false;
                }

                continue;
            }

            if (body is null)
            {
                ok = false;
                continue;
            }

            foreach (var statement in body.Statements)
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
            var location = method.Locations.Length == 0 ? groupLocation : method.Locations[0];
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.RegistrationNotStatic,
                    location,
                    group.ToDisplayString(),
                    methodName
                )
            );
            return Array.Empty<INamedTypeSymbol>();
        }

        return types;
    }

    private static IMethodSymbol? FindRegisterMethod(INamedTypeSymbol group, string methodName)
    {
        foreach (var member in group.GetMembers(methodName))
        {
            if (member is not IMethodSymbol candidate)
            {
                continue;
            }

            if (candidate.IsStatic && candidate.Parameters.Length == 1)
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

        if (invocation.ArgumentList.Arguments.Count != 1)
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
}

internal sealed class GroupRegistration
{
    internal GroupRegistration(
        INamedTypeSymbol type,
        string pattern,
        IReadOnlyList<INamedTypeSymbol> endpoints,
        IReadOnlyList<INamedTypeSymbol> subGroups,
        Location location
    )
    {
        Type = type;
        Pattern = pattern;
        Endpoints = endpoints;
        SubGroups = subGroups;
        Location = location;
    }

    internal INamedTypeSymbol Type { get; }

    internal string Pattern { get; }

    internal IReadOnlyList<INamedTypeSymbol> Endpoints { get; }

    internal IReadOnlyList<INamedTypeSymbol> SubGroups { get; }

    internal Location Location { get; }
}
