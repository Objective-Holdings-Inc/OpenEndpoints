// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Abstractions;

/// <summary>
/// Pins the OpenAPI component name for a type. Required when two types would share one
/// simple name; adding a type must never silently rename an existing schema.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class
        | AttributeTargets.Struct
        | AttributeTargets.Enum
        | AttributeTargets.Interface,
    Inherited = false,
    AllowMultiple = false
)]
public sealed class OpenApiSchemaNameAttribute : Attribute
{
    public OpenApiSchemaNameAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
