// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Generator;

/// <summary>
/// Emits the catalog as a <c>const string</c>. The MSBuild extract target reads that constant
/// from the built assembly; the generator never writes a file.
/// </summary>
internal static class CatalogDocumentEmitter
{
    internal const string Namespace = "OpenEndpoints.Generated";
    internal const string TypeName = "OpenEndpointsCatalog";
    internal const string FieldName = "Json";
    internal const string HintName = "OpenEndpointsCatalog.g.cs";

    internal static string Source(string json) =>
        DocumentEmitter.SourceFor(Namespace, TypeName, FieldName, json);
}
