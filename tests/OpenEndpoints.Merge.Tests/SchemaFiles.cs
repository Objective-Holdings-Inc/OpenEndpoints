// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge.Tests;

internal static class SchemaFiles
{
    private static readonly object Gate = new();
    private static CompiledSchema? _openApi;
    private static CompiledSchema? _routes;

    public static CompiledSchema OpenApi32()
    {
        lock (Gate)
        {
            return _openApi ??= CompiledSchema.FromText(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Schemas", "openapi-3.2.json")
                )
            );
        }
    }

    public static CompiledSchema RouteTableV1()
    {
        lock (Gate)
        {
            return _routes ??= CompiledSchema.FromText(
                File.ReadAllText(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        "Schemas",
                        "openendpoints.routes.v1.json"
                    )
                )
            );
        }
    }
}
