namespace MinimalEndpoints.Models;

public sealed record FileResponse
{
    public required Stream Stream { get; init; }
    public string? ContentType { get; init; }
    public required string FileName { get; init; }
    public string? FileToDeleteOnClose { get; init; }
    public Func<CancellationToken, ValueTask>? OnComplete { get; init; }
}
