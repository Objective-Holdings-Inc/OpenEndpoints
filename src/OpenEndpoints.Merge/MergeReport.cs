using OpenEndpoints.Merge.CrossKind;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge;

public sealed class MergeReport
{
    public required IReadOnlyList<MergeDiagnostic> Diagnostics { get; init; }

    public required IReadOnlyList<EntityLink> EntityLinks { get; init; }

    public required IReadOnlyDictionary<string, int> PathCounts { get; init; }

    public required IReadOnlyDictionary<string, string> AppliedPolicies { get; init; }

    public bool HasErrors => Diagnostics.Any(static d => d.Severity == MergeSeverity.Error);
}
