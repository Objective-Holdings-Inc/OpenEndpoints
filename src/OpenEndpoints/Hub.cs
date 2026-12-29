// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Interfaces;

namespace OpenEndpoints;

/// <summary>
/// A catalog hub. <see cref="Register"/> is the discovery marker
/// <see cref="ICatalogService.RegisterHubs"/> names as <c>Type.Register()</c>.
/// </summary>
public abstract class Hub<TSelf>
    where TSelf : Hub<TSelf>, IHub
{
    /// <summary>Discovery marker for <see cref="ICatalogService.RegisterHubs"/>.</summary>
    public static void Register() { }
}
