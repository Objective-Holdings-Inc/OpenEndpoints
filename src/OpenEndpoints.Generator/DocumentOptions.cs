// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Generator;

/// <summary>MSBuild-visible options the generator reads. Title and version come from the project.</summary>
internal sealed class DocumentOptions
{
    internal DocumentOptions(bool enabled, string title, string version, string? genericNaming)
        : this(enabled, title, version, genericNaming, DocumentProfile.Default) { }

    internal DocumentOptions(
        bool enabled,
        string title,
        string version,
        string? genericNaming,
        DocumentProfile profile,
        bool runtimeEnabled = false,
        string? profilePath = null
    )
    {
        RuntimeEnabled = runtimeEnabled;
        Enabled = enabled;
        Title = title;
        Version = version;
        Profile = profile;
        ProfilePath = profilePath is { Length: > 0 } ? profilePath : null;
        GenericNamingOverride = string.IsNullOrWhiteSpace(genericNaming) ? null : genericNaming;
    }

    /// <summary>Optional <c>OpenEndpointsGenericNaming</c> MSBuild value; only <see cref="SchemaNames.Underscore"/> is accepted.</summary>
    internal string? GenericNamingOverride { get; }

    /// <summary>Optional <c>OpenEndpointsProfile</c> MSBuild value; when set, a profile file must be supplied.</summary>
    internal string? ProfilePath { get; }

    internal bool Enabled { get; }

    internal string Title { get; }

    internal string Version { get; }

    internal DocumentProfile Profile { get; }

    /// <summary><c>OpenEndpointsRuntime</c>: write the codecs, handlers and registration pair.</summary>
    internal bool RuntimeEnabled { get; }
}
