// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Shared component naming. Default is the OpenTransport rule <c>Name_Arg_Arg</c>. The
/// <c>OfAnd</c> form is a profile setting so existing generated clients keep their names.
/// </summary>
internal static class SchemaNames
{
    internal const string Underscore = "Underscore";
    internal const string OfAnd = "OfAnd";

    internal static string Of(ITypeSymbol type, string genericNaming)
    {
        if (type is IArrayTypeSymbol array)
        {
            return Of(array.ElementType, genericNaming) + "Array";
        }

        if (type is not INamedTypeSymbol named)
        {
            return type.Name;
        }

        if (!named.IsGenericType)
        {
            return named.Name;
        }

        var arityTick = named.Name.IndexOf('`');
        var head = arityTick < 0 ? named.Name : named.Name.Substring(0, arityTick);
        var args = named.TypeArguments;
        if (string.Equals(genericNaming, OfAnd, StringComparison.Ordinal))
        {
            var ofAnd = new StringBuilder(head);
            for (var i = 0; i < args.Length; i++)
            {
                ofAnd.Append(i == 0 ? "Of" : "And");
                ofAnd.Append(Of(args[i], genericNaming));
            }

            return ofAnd.ToString();
        }

        var underscore = new StringBuilder(head);
        for (var i = 0; i < args.Length; i++)
        {
            underscore.Append('_');
            underscore.Append(Of(args[i], genericNaming));
        }

        return underscore.ToString();
    }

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

    internal static string Compose(
        string head,
        IReadOnlyList<ITypeSymbol> args,
        string genericNaming
    )
    {
        if (args.Count == 0)
        {
            return head;
        }

        var builder = new StringBuilder(head);
        if (string.Equals(genericNaming, OfAnd, StringComparison.Ordinal))
        {
            for (var i = 0; i < args.Count; i++)
            {
                builder.Append(i == 0 ? "Of" : "And");
                builder.Append(Of(args[i], genericNaming));
            }

            return builder.ToString();
        }

        for (var i = 0; i < args.Count; i++)
        {
            builder.Append('_');
            builder.Append(Of(args[i], genericNaming));
        }

        return builder.ToString();
    }

    internal static string Head(INamedTypeSymbol named)
    {
        var tick = named.Name.IndexOf('`');
        return tick < 0 ? named.Name : named.Name.Substring(0, tick);
    }
}
