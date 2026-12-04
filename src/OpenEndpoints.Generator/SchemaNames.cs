using System;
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
}
