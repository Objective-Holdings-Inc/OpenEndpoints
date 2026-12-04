using Json.Schema;

namespace OpenEndpoints.Merge.Tests;

internal static class SchemaFiles
{
    private static readonly object Gate = new();
    private static JsonSchema? _openApi;
    private static JsonSchema? _routes;

    public static JsonSchema OpenApi32()
    {
        lock (Gate)
        {
            return _openApi ??= JsonSchema.FromText(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Schemas", "openapi-3.2.json")
                )
            );
        }
    }

    public static JsonSchema RouteTableV1()
    {
        lock (Gate)
        {
            return _routes ??= JsonSchema.FromText(
                File.ReadAllText(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        "Schemas",
                        "openendpoints.routes.v1.json"
                    )
                )
            );
        }
    }
}
