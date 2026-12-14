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
        DocumentProfile profile
    )
        : this(enabled, title, version, genericNaming, profile, false, title, "1.0") { }

    internal DocumentOptions(
        bool enabled,
        string title,
        string version,
        string? genericNaming,
        DocumentProfile profile,
        bool catalogEnabled,
        string catalogTitle,
        string catalogVersion,
        bool runtimeEnabled = false
    )
    {
        RuntimeEnabled = runtimeEnabled;
        Enabled = enabled;
        Title = title;
        Version = version;
        Profile = profile;
        GenericNamingOverride = string.IsNullOrWhiteSpace(genericNaming) ? null : genericNaming;
        GenericNaming = GenericNamingOverride ?? profile.GenericNaming;
        CatalogEnabled = catalogEnabled;
        CatalogTitle = string.IsNullOrWhiteSpace(catalogTitle) ? title : catalogTitle;
        CatalogVersion = string.IsNullOrWhiteSpace(catalogVersion) ? "1.0" : catalogVersion;
    }

    internal string? GenericNamingOverride { get; }

    internal bool Enabled { get; }

    internal string Title { get; }

    internal string Version { get; }

    /// <summary><see cref="SchemaNames.Underscore"/> or <see cref="SchemaNames.OfAnd"/>.</summary>
    internal string GenericNaming { get; }

    internal DocumentProfile Profile { get; }

    internal bool CatalogEnabled { get; }

    internal string CatalogTitle { get; }

    internal string CatalogVersion { get; }

    /// <summary><c>OpenEndpointsRuntime</c>: write the codecs, handlers and registration pair.</summary>
    internal bool RuntimeEnabled { get; }
}
