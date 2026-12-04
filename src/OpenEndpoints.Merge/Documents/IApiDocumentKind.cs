using System.Text.Json.Nodes;

namespace OpenEndpoints.Merge.Documents;

public interface IApiDocumentKind
{
    string Kind { get; }

    bool Recognizes(JsonNode root);

    NormalizedDocument Normalize(SourceDocument source, MergeOptions options);
}
