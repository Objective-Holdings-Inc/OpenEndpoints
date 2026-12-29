// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge;

public sealed class MergeResult
{
    public JsonObject? OpenApi { get; init; }

    public JsonObject? Catalog { get; init; }

    public RouteTable? RouteTable { get; init; }

    public required MergeReport Report { get; init; }

    public bool Succeeded => !Report.HasErrors;

    public byte[] WriteOpenApiUtf8()
    {
        if (OpenApi is null)
        {
            throw new InvalidOperationException("Merge did not produce an OpenAPI document.");
        }

        return DeterministicJson.Write(OpenApi, indented: true);
    }

    public byte[] WriteCatalogUtf8()
    {
        if (Catalog is null)
        {
            throw new InvalidOperationException("Merge did not produce a catalog.");
        }

        return DeterministicJson.Write(Catalog, indented: true);
    }

    public byte[] WriteRouteTableUtf8()
    {
        if (RouteTable is null)
        {
            throw new InvalidOperationException("Merge did not produce a route table.");
        }

        return DeterministicJson.Write(RouteTable.ToJson(), indented: true);
    }

    public byte[] WriteReportUtf8() => DeterministicJson.Write(Report.ToJson(), indented: true);
}
