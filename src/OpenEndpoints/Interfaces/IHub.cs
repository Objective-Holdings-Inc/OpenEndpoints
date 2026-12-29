// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Interfaces;

/// <summary>
/// A catalog hub: a root path whose operations are sub paths. Static members must be constant
/// expressions; otherwise the generator reports a diagnostic and writes no <c>services</c>.
/// </summary>
public interface IHub
{
    /// <summary>The hub id: lowercase words joined by hyphens.</summary>
    public static abstract string Id { get; }

    /// <summary>The hub's path segment.</summary>
    public static abstract string Pattern { get; }

    /// <summary>The roles allowed to call; null inherits the service.</summary>
    public static abstract IReadOnlyCollection<Enum>? Roles { get; }

    /// <summary>Free text for people; empty is omitted.</summary>
    public static virtual string Description => "";

    /// <summary>Discovery marker for <see cref="ICatalogService.RegisterHubs"/>.</summary>
    public static void Register() { }
}
