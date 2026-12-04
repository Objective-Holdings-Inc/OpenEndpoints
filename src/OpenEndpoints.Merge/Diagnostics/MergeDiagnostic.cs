namespace OpenEndpoints.Merge.Diagnostics;

public sealed record MergeDiagnostic(
    string Code,
    MergeSeverity Severity,
    string Location,
    string Message,
    string? SourceA = null,
    string? SourceB = null,
    string? Diff = null
);
