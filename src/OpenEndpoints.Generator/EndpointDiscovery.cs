// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenEndpoints.Generator;

internal static class EndpointDiscovery
{
    internal const string EndpointInterface = "OpenEndpoints.Interfaces.IEndpoint";
    internal const string GroupInterface = "OpenEndpoints.Interfaces.IGroup";
    internal const string EndpointBase = "OpenEndpoints.Endpoints.EndpointBase";
    internal const string CatalogServiceInterface = "OpenEndpoints.Interfaces.ICatalogService";
    internal const string HubInterface = "OpenEndpoints.Interfaces.IHub";
    internal const string HubOperationInterface = "OpenEndpoints.Interfaces.IHubOperation";

    internal static bool IsTypeDeclaration(SyntaxNode node) =>
        node is ClassDeclarationSyntax or RecordDeclarationSyntax or StructDeclarationSyntax;

    internal static INamedTypeSymbol? AsEndpoint(GeneratorSyntaxContext context)
    {
        if (context.Node is not TypeDeclarationSyntax syntax)
        {
            return null;
        }

        if (
            context.SemanticModel.GetDeclaredSymbol(syntax) is not INamedTypeSymbol type
            || type.IsAbstract
            || type.IsGenericType
        )
        {
            return null;
        }

        return Implements(type, EndpointInterface) ? type : null;
    }

    internal static INamedTypeSymbol? AsGroup(GeneratorSyntaxContext context)
    {
        if (context.Node is not TypeDeclarationSyntax syntax)
        {
            return null;
        }

        if (context.SemanticModel.GetDeclaredSymbol(syntax) is not INamedTypeSymbol type)
        {
            return null;
        }

        return ImplementsGeneric(type, GroupInterface) ? type : null;
    }

    internal static INamedTypeSymbol? AsCatalogService(GeneratorSyntaxContext context)
    {
        if (context.Node is not TypeDeclarationSyntax syntax)
        {
            return null;
        }

        if (
            context.SemanticModel.GetDeclaredSymbol(syntax) is not INamedTypeSymbol type
            || type.IsAbstract
            || type.IsGenericType
        )
        {
            return null;
        }

        return Implements(type, CatalogServiceInterface) ? type : null;
    }

    internal static bool Implements(INamedTypeSymbol type, string metadataName)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (string.Equals(iface.ToDisplayString(), metadataName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool ImplementsGeneric(INamedTypeSymbol type, string metadataName)
    {
        foreach (var iface in type.AllInterfaces)
        {
            var constructed = iface.OriginalDefinition;
            if (
                string.Equals(
                    constructed.ToDisplayString(),
                    metadataName + "<TSelf>",
                    StringComparison.Ordinal
                )
                || string.Equals(
                    constructed.ToDisplayString(),
                    metadataName,
                    StringComparison.Ordinal
                )
            )
            {
                return true;
            }
        }

        return false;
    }

    internal static bool DerivesFrom(INamedTypeSymbol type, string metadataName)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (
                string.Equals(
                    current.OriginalDefinition.ToDisplayString(),
                    metadataName,
                    StringComparison.Ordinal
                )
            )
            {
                return true;
            }
        }

        return false;
    }
}
