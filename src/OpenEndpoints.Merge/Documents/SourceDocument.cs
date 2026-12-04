using System.Text.Json.Nodes;

namespace OpenEndpoints.Merge.Documents;

public sealed class SourceDocument
{
    public required string ServiceId { get; init; }

    public required string Kind { get; init; }

    public required JsonNode Root { get; init; }

    public string? Path { get; init; }

    public string? MountPrefix { get; init; }

    public string? Destination { get; init; }

    public int Order { get; init; }

    public bool StripPrefix { get; init; } = true;

    public Routing.RouteHints? RouteHints { get; init; }
}
