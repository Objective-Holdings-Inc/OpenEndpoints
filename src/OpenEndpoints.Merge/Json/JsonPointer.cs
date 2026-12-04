namespace OpenEndpoints.Merge.Json;

internal static class JsonPointer
{
    public static string Escape(string token) =>
        token
            .Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);
}
