namespace OpenEndpoints.Generator;

/// <summary>MSBuild-visible options the generator reads. Title and version come from the project.</summary>
internal sealed class DocumentOptions
{
    internal DocumentOptions(bool enabled, string title, string version, string? genericNaming)
    {
        Enabled = enabled;
        Title = title;
        Version = version;
        GenericNaming = genericNaming ?? SchemaNames.Underscore;
    }

    internal bool Enabled { get; }

    internal string Title { get; }

    internal string Version { get; }

    /// <summary><see cref="SchemaNames.Underscore"/> or <see cref="SchemaNames.OfAnd"/>.</summary>
    internal string GenericNaming { get; }
}
