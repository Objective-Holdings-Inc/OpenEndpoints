// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace OpenEndpoints.Runtime;

/// <summary>
/// The feature switch of the dynamic registration path: an endpoint without a generated handler
/// is mapped through ASP.NET's <c>RequestDelegateFactory</c> (reflection and run-time code), which
/// Native AOT and trimming cannot keep. A trimmed or AOT publish sets the switch to false (the
/// package's build targets do it), the trimmer then removes the path, and an endpoint without a
/// generated handler fails at registration with a message that names it.
/// </summary>
public static class DynamicRegistration
{
    internal const string SWITCH_NAME = "OpenEndpoints.DynamicRegistration.IsSupported";

    internal const string GUARDED =
        "The dynamic path runs only while DynamicRegistration.IsSupported is true. A trimmed or AOT publish sets "
        + "the feature switch OpenEndpoints.DynamicRegistration.IsSupported to false (build/OpenEndpoints.targets), "
        + "and the trimmer removes the branch; without dynamic code support the property is false as well.";

    /// <summary>
    /// Whether an endpoint without a generated handler may be mapped dynamically: true unless the
    /// application sets the switch <c>OpenEndpoints.DynamicRegistration.IsSupported</c> to false.
    /// The endpoint also needs dynamic code support (<see cref="RuntimeFeature.IsDynamicCodeSupported"/>).
    /// </summary>
    [FeatureSwitchDefinition(SWITCH_NAME)]
    public static bool IsSupported =>
        !AppContext.TryGetSwitch(SWITCH_NAME, out var enabled) || enabled;

    internal static InvalidOperationException NotGenerated(string endpoint) =>
        new(
            $"Endpoint '{endpoint}' has no generated handler and dynamic registration is off. "
                + "Set OpenEndpointsRuntime to true in the project that declares it and map it "
                + "through the generated MapOpenEndpoints()."
        );
}
