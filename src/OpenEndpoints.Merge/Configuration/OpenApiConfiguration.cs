namespace OpenEndpoints.Merge.Configuration;

public record OpenApiConfiguration
{
    public required IEnumerable<string> Sources { get; init; }
    public required string Output { get; init; }
    public required string Clients { get; init; }
    public required string Title { get; init; }
    public required string Version { get; init; }
    public required IEnumerable<string> ServerUrls { get; init; }
    public static string Section => "OpenApi";
}
