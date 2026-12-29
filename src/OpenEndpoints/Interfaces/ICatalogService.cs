// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Interfaces;

/// <summary>
/// A catalog service: the id, path prefix and session mount of a set of hubs. Static members must
/// be constant expressions; otherwise the generator reports a diagnostic and writes no catalog.
/// </summary>
public interface ICatalogService
{
    /// <summary>The service id: lowercase words joined by hyphens.</summary>
    public static abstract string Id { get; }

    /// <summary>The path prefix of every operation of the service.</summary>
    public static abstract string Pattern { get; }

    /// <summary>The relative path of the service's WebTransport session.</summary>
    public static abstract string Mount { get; }

    /// <summary>The roles allowed to call; null inherits nothing (omits security).</summary>
    public static abstract IReadOnlyCollection<Enum>? Roles { get; }

    /// <summary>Free text for people; empty is omitted.</summary>
    public static virtual string Description => "";

    /// <summary>Registers the hubs of this service: each statement must be <c>Type.Register()</c>.</summary>
    public static abstract void RegisterHubs();
}
