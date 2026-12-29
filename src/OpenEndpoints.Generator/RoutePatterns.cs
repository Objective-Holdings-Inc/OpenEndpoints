// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Text;

namespace OpenEndpoints.Generator;

/// <summary>
/// Combines group and endpoint patterns the way ASP.NET <c>MapGroup</c> does, and strips
/// route constraints so OpenAPI paths are <c>{Id}</c> with the constraint recorded beside them.
/// </summary>
internal static class RoutePatterns
{
    internal static string Combine(string left, string right)
    {
        var a = TrimSlashes(left);
        var b = TrimSlashes(right);
        if (a.Length == 0)
        {
            return "/" + b;
        }

        if (b.Length == 0)
        {
            return "/" + a;
        }

        return "/" + a + "/" + b;
    }

    internal static string OpenApiPath(string combined, IList<RouteParameter> parameters)
    {
        var builder = new StringBuilder();
        var i = 0;
        while (i < combined.Length)
        {
            var c = combined[i];
            if (c != '{')
            {
                builder.Append(c);
                i++;
                continue;
            }

            var close = combined.IndexOf('}', i + 1);
            if (close < 0)
            {
                builder.Append(combined, i, combined.Length - i);
                break;
            }

            var body = combined.Substring(i + 1, close - i - 1);
            var colon = body.IndexOf(':');
            var name = colon < 0 ? body : body.Substring(0, colon);
            var constraint = colon < 0 ? null : body.Substring(colon + 1);
            parameters.Add(new RouteParameter(name, constraint));
            builder.Append('{');
            builder.Append(name);
            builder.Append('}');
            i = close + 1;
        }

        return builder.ToString();
    }

    /// <summary>
    /// The key under which two route templates can match one request: a leading <c>~</c>, a
    /// leading or trailing slash and the case are ignored, as are the name and the constraint of a
    /// parameter, so <c>/A/{id:guid}</c>, <c>a/{x}/</c> and <c>~/a/{y}</c> have one key. ASP.NET
    /// ranks a constrained parameter above an unconstrained one, so the templates of two such
    /// routes are not always ambiguous; they are refused all the same, because one request can
    /// match both.
    /// </summary>
    internal static string CollisionKey(string template)
    {
        var trimmed = template.StartsWith("~", StringComparison.Ordinal)
            ? template.Substring(1)
            : template;
        var builder = new StringBuilder("/");
        var path = TrimSlashes(trimmed);
        var i = 0;
        while (i < path.Length)
        {
            var c = path[i];
            var close = c == '{' ? path.IndexOf('}', i + 1) : -1;
            if (close < 0)
            {
                builder.Append(char.ToLowerInvariant(c));
                i++;
                continue;
            }

            builder.Append("{}");
            i = close + 1;
        }

        return builder.ToString();
    }

    private static string TrimSlashes(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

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
}

internal readonly struct RouteParameter
{
    internal RouteParameter(string name, string? constraint)
    {
        Name = name;
        Constraint = constraint;
    }

    internal string Name { get; }

    internal string? Constraint { get; }
}
