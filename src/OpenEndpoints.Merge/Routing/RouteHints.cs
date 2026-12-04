namespace OpenEndpoints.Merge.Routing;

public sealed class RouteHints
{
    public IReadOnlyList<string>? Protocols { get; init; }

    public IReadOnlyList<string>? Hosts { get; init; }

    public long? RequestMicroseconds { get; init; }

    public long? IdleMicroseconds { get; init; }

    public long? MaxRequestBodyBytes { get; init; }

    public IReadOnlyList<string>? Policies { get; init; }

    public static RouteHints? FromExtension(System.Text.Json.Nodes.JsonNode? node)
    {
        if (node is not System.Text.Json.Nodes.JsonObject obj)
        {
            return null;
        }

        return new RouteHints
        {
            Protocols = ReadStringArray(obj, "protocols"),
            Hosts = ReadStringArray(obj, "hosts"),
            RequestMicroseconds = ReadInt64(obj, "timeouts", "requestMicroseconds"),
            IdleMicroseconds = ReadInt64(obj, "timeouts", "idleMicroseconds"),
            MaxRequestBodyBytes = ReadInt64(obj, "limits", "maxRequestBodyBytes"),
            Policies = ReadStringArray(obj, "policies"),
        };
    }

    private static string[]? ReadStringArray(System.Text.Json.Nodes.JsonObject obj, string name)
    {
        if (
            !obj.TryGetPropertyValue(name, out var node)
            || node is not System.Text.Json.Nodes.JsonArray array
        )
        {
            return null;
        }

        return array.Select(static n => n?.GetValue<string>() ?? string.Empty).ToArray();
    }

    private static long? ReadInt64(
        System.Text.Json.Nodes.JsonObject obj,
        string parent,
        string name
    )
    {
        if (
            !obj.TryGetPropertyValue(parent, out var node)
            || node is not System.Text.Json.Nodes.JsonObject nested
        )
        {
            return null;
        }

        if (!nested.TryGetPropertyValue(name, out var value) || value is null)
        {
            return null;
        }

        return value.GetValue<long>();
    }
}
