using System.Net;
using System.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class OpenApiBuilderResilienceTests
{
    [Test]
    public async Task BuildAsync_SkipsUnreachableSources_AndMergesReachable()
    {
        var factory = new StubHttpClientFactory(
            new Dictionary<string, HttpResponseMessage>(StringComparer.OrdinalIgnoreCase)
            {
                ["https://health/help/v1/openapi.json"] = JsonResponse(
                    """{"openapi":"3.1.0","paths":{"/health/v1/ping":{"get":{"summary":"ping"}}}}"""
                ),
                ["https://banking/help/v1/openapi.json"] = new HttpResponseMessage(
                    HttpStatusCode.ServiceUnavailable
                ),
            }
        );

        var merged = await global::OpenEndpoints.Merge.OpenApiBuilder.BuildAsync(
            factory,
            [
                ("health", "https://health/help/v1/openapi.json"),
                ("banking", "https://banking/help/v1/openapi.json"),
            ],
            "Test API",
            "1.0.0",
            ["https://api.example.test"]
        );

        await Assert.That(merged).Contains("/health/v1/ping");
        await Assert.That(merged).Contains("Test API");
    }

    [Test]
    public async Task BuildAsync_Throws_WhenNoSourcesReachable()
    {
        var factory = new StubHttpClientFactory(
            new Dictionary<string, HttpResponseMessage>(StringComparer.OrdinalIgnoreCase)
            {
                ["https://banking/help/v1/openapi.json"] = new HttpResponseMessage(
                    HttpStatusCode.BadGateway
                ),
            }
        );

        async Task Act() =>
            await global::OpenEndpoints.Merge.OpenApiBuilder.BuildAsync(
                factory,
                [("banking", "https://banking/help/v1/openapi.json")],
                "Test API",
                "1.0.0",
                ["https://api.example.test"]
            );

        var ex = await Assert.That(Act).Throws<InvalidOperationException>();
        await Assert.That(ex!.Message).Contains("no service documents were reachable");
        await Assert.That(ex.Message).Contains("banking");
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHttpClientFactory(Dictionary<string, HttpResponseMessage> byUrl)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(new StubHandler(byUrl)) { Timeout = TimeSpan.FromSeconds(5) };
    }

    private sealed class StubHandler(Dictionary<string, HttpResponseMessage> byUrl)
        : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var url = request.RequestUri?.ToString() ?? string.Empty;
            if (!byUrl.TryGetValue(url, out var response))
            {
                response = new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            // Clone so multiple reads in parallel tests do not dispose shared content.
            var clone = new HttpResponseMessage(response.StatusCode);
            if (response.Content is not null)
            {
                var body = await response
                    .Content.ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);
                clone.Content = new StringContent(
                    body,
                    Encoding.UTF8,
                    response.Content.Headers.ContentType?.MediaType ?? "application/json"
                );
            }

            return clone;
        }
    }
}
