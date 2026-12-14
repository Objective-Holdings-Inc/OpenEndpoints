// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Abstractions;

/// <summary>
/// Includes this type in <c>components.schemas</c> even when no endpoint references it.
/// Complements profile <c>extraSchemas</c>.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum,
    Inherited = false,
    AllowMultiple = false
)]
public sealed class IncludeInOpenApiAttribute : Attribute;
