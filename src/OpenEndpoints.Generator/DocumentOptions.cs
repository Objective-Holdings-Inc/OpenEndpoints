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
    {
        Enabled = enabled;
        Title = title;
        Version = version;
        Profile = profile;
        GenericNamingOverride = string.IsNullOrWhiteSpace(genericNaming) ? null : genericNaming;
        GenericNaming = GenericNamingOverride ?? profile.GenericNaming;
    }

    internal string? GenericNamingOverride { get; }

    internal bool Enabled { get; }

    internal string Title { get; }

    internal string Version { get; }

    /// <summary><see cref="SchemaNames.Underscore"/> or <see cref="SchemaNames.OfAnd"/>.</summary>
    internal string GenericNaming { get; }

    internal DocumentProfile Profile { get; }
}
