using OpenEndpoints.Extensions;
using OpenEndpoints.Generated;

namespace Sample.Gateway;

/// <summary>
/// The gateway serves the document merged at compile time from the assembly: no service is
/// running, nothing is fetched over HTTP and no file is read.
/// </summary>
public static class GatewayApp
{
    public const string DOCUMENT_PATH = "/openapi.json";

    public static WebApplication Create(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        var app = builder.Build();
        app.MapOpenEndpointsDocument(DOCUMENT_PATH, OpenEndpointsMergedDocument.Utf8);
        return app;
    }
}
