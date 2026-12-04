using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Validation;

public interface IOpenApiDocumentValidator
{
    IReadOnlyList<MergeDiagnostic> Validate(JsonNode document);
}
