using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Documents;

public sealed class LoadedDocumentSource(IReadOnlyList<SourceDocument> documents)
    : IApiDocumentSource
{
    public IReadOnlyList<SourceDocument> Read(
        MergeOptions options,
        ICollection<MergeDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        return documents;
    }
}
