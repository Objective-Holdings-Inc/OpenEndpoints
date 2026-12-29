// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenEndpoints.Generator;

/// <summary>Reads static abstract members that must be constant expressions.</summary>
internal static class ConstantMetadata
{
    internal static bool TryString(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out string value,
        out Location location
    )
    {
        value = string.Empty;
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (!TryConstant(property, compilation, out var constant) || constant is not string text)
        {
            return false;
        }

        value = text;
        return true;
    }

    internal static bool TryBool(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out bool value,
        out Location location
    )
    {
        value = false;
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (!TryConstant(property, compilation, out var constant) || constant is not bool flag)
        {
            return false;
        }

        value = flag;
        return true;
    }

    internal static bool TryEnumName(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out string value,
        out Location location
    )
    {
        value = string.Empty;
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (!TryEnumMember(property, compilation, out var name))
        {
            return false;
        }

        value = name;
        return true;
    }

    internal static bool TryStringCollection(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out IReadOnlyList<string> values,
        out Location location
    )
    {
        values = System.Array.Empty<string>();
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (!TryCollection(property, compilation, out var items))
        {
            return false;
        }

        var list = new List<string>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not string text)
            {
                return false;
            }

            list.Add(text);
        }

        values = list;
        return true;
    }

    internal static bool TryStatusCodes(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out IReadOnlyList<int> values,
        out Location location
    )
    {
        values = System.Array.Empty<int>();
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (!TryCollection(property, compilation, out var items))
        {
            return false;
        }

        var list = new List<int>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            if (!AsInt(items[i], out var code))
            {
                return false;
            }

            list.Add(code);
        }

        values = list;
        return true;
    }

    internal static bool TryRoles(
        INamedTypeSymbol type,
        string member,
        Compilation compilation,
        out IReadOnlyList<string>? values,
        out Location location
    )
    {
        values = null;
        if (!TryProperty(type, member, out var property, out location))
        {
            return false;
        }

        if (TryConstant(property, compilation, out var constant) && constant is null)
        {
            return true;
        }

        if (!TryCollection(property, compilation, out var items))
        {
            return false;
        }

        var list = new List<string>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is string name)
            {
                list.Add(name);
                continue;
            }

            if (items[i] is IFieldSymbol field && field.ContainingType.TypeKind == TypeKind.Enum)
            {
                list.Add(field.Name);
                continue;
            }

            return false;
        }

        values = list;
        return true;
    }

    internal static bool TryProperty(
        INamedTypeSymbol type,
        string member,
        out IPropertySymbol property,
        out Location location
    )
    {
        property = null!;
        location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
        foreach (var candidate in type.GetMembers(member))
        {
            if (candidate is IPropertySymbol { IsStatic: true } found)
            {
                property = found;
                location = found.Locations.Length == 0 ? location : found.Locations[0];
                return true;
            }
        }

        return false;
    }

    private static bool TryConstant(
        IPropertySymbol property,
        Compilation compilation,
        out object? value
    )
    {
        value = null;
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is not PropertyDeclarationSyntax syntax)
            {
                continue;
            }

            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            var expression = ExpressionOf(syntax);
            if (expression is null)
            {
                continue;
            }

            var constant = model.GetConstantValue(expression);
            if (constant.HasValue)
            {
                value = constant.Value;
                return true;
            }
        }

        return false;
    }

    private static bool TryEnumMember(
        IPropertySymbol property,
        Compilation compilation,
        out string name
    )
    {
        name = string.Empty;
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is not PropertyDeclarationSyntax syntax)
            {
                continue;
            }

            var expression = ExpressionOf(syntax);
            if (expression is null)
            {
                continue;
            }

            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            var symbol = model.GetSymbolInfo(expression).Symbol;
            if (symbol is IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } field)
            {
                name = field.Name;
                return true;
            }

            var constant = model.GetConstantValue(expression);
            if (constant.HasValue && property.Type.TypeKind == TypeKind.Enum)
            {
                name = constant.Value is null
                    ? string.Empty
                    : constant.Value.ToString() ?? string.Empty;
                foreach (var member in ((INamedTypeSymbol)property.Type).GetMembers())
                {
                    if (
                        member is IFieldSymbol enumField
                        && enumField.HasConstantValue
                        && Equals(enumField.ConstantValue, constant.Value)
                    )
                    {
                        name = enumField.Name;
                        return true;
                    }
                }

                return name.Length > 0;
            }
        }

        return false;
    }

    private static bool TryCollection(
        IPropertySymbol property,
        Compilation compilation,
        out IReadOnlyList<object?> items
    )
    {
        items = System.Array.Empty<object?>();
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is not PropertyDeclarationSyntax syntax)
            {
                continue;
            }

            var expression = ExpressionOf(syntax);
            if (expression is null)
            {
                continue;
            }

            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            if (expression is CollectionExpressionSyntax collection)
            {
                var list = new List<object?>(collection.Elements.Count);
                foreach (var element in collection.Elements)
                {
                    if (element is not ExpressionElementSyntax expressionElement)
                    {
                        return false;
                    }

                    if (!TryElement(model, expressionElement.Expression, out var item))
                    {
                        return false;
                    }

                    list.Add(item);
                }

                items = list;
                return true;
            }

            if (expression is ImplicitArrayCreationExpressionSyntax implicitArray)
            {
                return TryInitializer(model, implicitArray.Initializer, out items);
            }

            if (expression is ArrayCreationExpressionSyntax array && array.Initializer is not null)
            {
                return TryInitializer(model, array.Initializer, out items);
            }

            if (
                expression is ObjectCreationExpressionSyntax creation
                && creation.Initializer is not null
            )
            {
                return TryInitializer(model, creation.Initializer, out items);
            }

            if (
                expression is InvocationExpressionSyntax invocation
                && model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method
                && method.Name == "Empty"
                && method.ContainingType?.Name == "Array"
            )
            {
                items = System.Array.Empty<object?>();
                return true;
            }
        }

        return false;
    }

    private static bool TryInitializer(
        SemanticModel model,
        InitializerExpressionSyntax initializer,
        out IReadOnlyList<object?> items
    )
    {
        var list = new List<object?>(initializer.Expressions.Count);
        foreach (var expression in initializer.Expressions)
        {
            if (!TryElement(model, expression, out var item))
            {
                items = System.Array.Empty<object?>();
                return false;
            }

            list.Add(item);
        }

        items = list;
        return true;
    }

    private static bool TryElement(
        SemanticModel model,
        ExpressionSyntax expression,
        out object? item
    )
    {
        item = null;
        var symbol = model.GetSymbolInfo(expression).Symbol;
        if (symbol is IFieldSymbol field)
        {
            item = field;
            if (field.HasConstantValue)
            {
                item = field;
            }

            return true;
        }

        var constant = model.GetConstantValue(expression);
        if (constant.HasValue)
        {
            item = constant.Value;
            return true;
        }

        return false;
    }

    private static ExpressionSyntax? ExpressionOf(PropertyDeclarationSyntax syntax)
    {
        if (syntax.ExpressionBody is not null)
        {
            return syntax.ExpressionBody.Expression;
        }

        if (syntax.Initializer is not null)
        {
            return syntax.Initializer.Value;
        }

        if (syntax.AccessorList is null)
        {
            return null;
        }

        foreach (var accessor in syntax.AccessorList.Accessors)
        {
            if (!accessor.IsKind(SyntaxKind.GetAccessorDeclaration))
            {
                continue;
            }

            if (accessor.ExpressionBody is not null)
            {
                return accessor.ExpressionBody.Expression;
            }

            if (
                accessor.Body is { Statements: { Count: 1 } statements }
                && statements[0] is ReturnStatementSyntax { Expression: { } returned }
            )
            {
                return returned;
            }
        }

        return null;
    }

    private static bool AsInt(object? value, out int number)
    {
        number = 0;
        switch (value)
        {
            case int i:
                number = i;
                return true;
            case IFieldSymbol { HasConstantValue: true } field
                when AsInt(field.ConstantValue, out number):
                return true;
            case System.Enum:
                number = System.Convert.ToInt32(value, CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }
}
