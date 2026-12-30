// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Shared component naming. Closed generics follow the OpenTransport rule <c>Name_Arg_Arg</c>
/// (OT-CAT-096).
/// </summary>
internal static class SchemaNames
{
    internal const string Underscore = "Underscore";

    internal static string Of(ITypeSymbol type)
    {
        if (
            type
                is INamedTypeSymbol
                {
                    OriginalDefinition.SpecialType: SpecialType.System_Nullable_T
                } nullableValue
            && nullableValue.TypeArguments.Length == 1
        )
        {
            return "Nullable_" + Of(nullableValue.TypeArguments[0]);
        }

        if (type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return "Nullable_" + Of(type.WithNullableAnnotation(NullableAnnotation.None));
        }

        if (type is IArrayTypeSymbol array)
        {
            if (
                array.Rank == 1
                && array.ElementType.SpecialType == SpecialType.System_Byte
                && array.ElementType.NullableAnnotation != NullableAnnotation.Annotated
            )
            {
                return "bytes";
            }

            return Of(array.ElementType) + "Array";
        }

        var kind = CatalogKind(type);
        if (kind is not null)
        {
            return kind;
        }

        if (type is not INamedTypeSymbol named)
        {
            return type.Name;
        }

        if (!named.IsGenericType)
        {
            return ReadSchemaName(named) ?? named.Name;
        }

        var head = ReadSchemaName(named.OriginalDefinition) ?? Head(named);
        return Compose(head, named.TypeArguments);
    }

    internal static string? ReadSchemaName(INamedTypeSymbol type) =>
        TryReadSchemaName(type, out var text) && text is not null && IsValidSchemaName(text)
            ? text
            : null;

    internal static bool TryReadSchemaName(INamedTypeSymbol type, out string? name)
    {
        foreach (var attribute in type.GetAttributes())
        {
            var attrName = attribute.AttributeClass?.ToDisplayString();
            if (
                attrName
                    is "OpenEndpoints.Abstractions.OpenApiSchemaNameAttribute"
                        or "OpenEndpoints.OpenApiSchemaNameAttribute"
                && attribute.ConstructorArguments.Length == 1
            )
            {
                name = attribute.ConstructorArguments[0].Value as string ?? string.Empty;
                return true;
            }
        }

        name = null;
        return false;
    }

    internal static bool IsValidSchemaName(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            var ok =
                (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9')
                || c == '.'
                || c == '-'
                || c == '_';
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private static string? CatalogKind(ITypeSymbol type) =>
        type.SpecialType switch
        {
            SpecialType.System_Boolean => "boolean",
            SpecialType.System_SByte => "int8",
            SpecialType.System_Int16 => "int16",
            SpecialType.System_Int32 => "int32",
            SpecialType.System_Int64 => "int64",
            SpecialType.System_Byte => "uint8",
            SpecialType.System_UInt16 => "uint16",
            SpecialType.System_UInt32 => "uint32",
            SpecialType.System_UInt64 => "uint64",
            SpecialType.System_Single => "binary32",
            SpecialType.System_Double => "binary64",
            SpecialType.System_Decimal => "decimal128",
            SpecialType.System_String => "string",
            _ => type.ToDisplayString() switch
            {
                "System.Int128" => "int128",
                "System.UInt128" => "uint128",
                "System.Half" => "binary16",
                "OpenEndpoints.Serialization.Binary128" => "binary128",
                "System.Numerics.Decimal32" => "decimal32",
                "System.Numerics.Decimal64" => "decimal64",
                "System.Numerics.Decimal128" => "decimal128",
                "System.Guid" => "uuid",
                "System.Uri" => "uri",
                "System.DateTimeOffset" => "datetime",
                "System.DateOnly" => "date",
                "System.TimeOnly" => "time",
                "System.TimeSpan" => "duration",
                "OpenEndpoints.Serialization.JsonNode" => "json",
                _ => null,
            },
        };

    internal static string Property(string clrName)
    {
        if (clrName.Length == 0)
        {
            return clrName;
        }

        var first = char.ToLowerInvariant(clrName[0]);
        if (clrName.Length == 1)
        {
            return first.ToString();
        }

        return first + clrName.Substring(1);
    }

    internal static string Property(string clrName, string policy)
    {
        if (
            string.Equals(policy, "PascalCase", StringComparison.Ordinal)
            || string.Equals(policy, "asDeclared", StringComparison.Ordinal)
        )
        {
            return clrName;
        }

        return Property(clrName);
    }

    internal static string Compose(string head, IReadOnlyList<ITypeSymbol> args)
    {
        if (args.Count == 0)
        {
            return head;
        }

        var builder = new StringBuilder(head);
        for (var i = 0; i < args.Count; i++)
        {
            builder.Append('_');
            builder.Append(Of(args[i]));
        }

        return builder.ToString();
    }

    internal static string Head(INamedTypeSymbol named)
    {
        var tick = named.Name.IndexOf('`');
        return tick < 0 ? named.Name : named.Name.Substring(0, tick);
    }
}
