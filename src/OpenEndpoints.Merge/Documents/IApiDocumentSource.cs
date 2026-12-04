using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Documents;

public interface IApiDocumentSource
{
    IReadOnlyList<SourceDocument> Read(
        MergeOptions options,
        ICollection<MergeDiagnostic> diagnostics
    );
}
