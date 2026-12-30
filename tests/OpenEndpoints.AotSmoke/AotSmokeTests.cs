// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Generated;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;

namespace OpenEndpoints.AotSmoke;

/// <summary>
/// The D8 guard: calls every endpoint kind of the running host (response, request-response with a
/// JSON body, parameters from route, query and header, request with no response, file, request
/// file, form, validation failure, outcome problems, a thrown exception, the embedded document) and
/// checks the status, the body, and that each body validates against the generated document. The
/// same checks run under the JIT (<c>dotnet run</c>) and in the Native AOT binary.
/// </summary>
internal static class AotSmokeTests
{
    private static readonly string ItemId = Known.ItemId.ToString(
        "D",
        CultureInfo.InvariantCulture
    );

    internal static async Task<IReadOnlyList<string>> PublishedBinaryServesEveryEndpointKind(
        Uri baseAddress,
        CancellationToken cancellationToken
    )
    {
        var failures = new List<string>();
        using var client = new HttpClient { BaseAddress = baseAddress };
        using var document = JsonDocument.Parse(OpenEndpointsDocument.Json);
        var contract = new DocumentContract(document.RootElement);

        async Task Check(
            string name,
            HttpRequestMessage request,
            int status,
            string? path,
            Func<string, string?>? body = null
        )
        {
            using (request)
            {
                using var response = await client.SendAsync(request, cancellationToken);
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                if ((int)response.StatusCode != status)
                {
                    failures.Add(
                        $"{name}: status {(int)response.StatusCode}, expected {status}: {text}"
                    );
                    return;
                }

                if (body?.Invoke(text) is { } bodyFailure)
                {
                    failures.Add($"{name}: {bodyFailure}");
                    return;
                }

                if (path is not null)
                {
                    var media = response.Content.Headers.ContentType?.MediaType ?? "";
                    var error = contract.Validate(
                        path,
                        request.Method.Method.ToLowerInvariant(),
                        status,
                        media,
                        text
                    );
                    if (error is not null)
                    {
                        failures.Add($"{name}: does not match the document: {error}");
                    }
                }
            }
        }

        await Check("response", Get("/health"), 200, "/health", static b =>
            Same(b, """{"ok":true}""")
        );
        await Check("response list", Get("/items"), 200, "/items", b =>
            Same(
                b,
                $$"""{"items":[{"id":"{{ItemId}}","name":"Ada","count":2,"note":null}],"total":1}"""
            )
        );
        await Check(
            "request body",
            Post("/items", """{"count":3,"name":"Bo"}"""),
            202,
            "/items",
            b => Same(b, $$"""{"id":"{{ItemId}}","name":"Bo","count":3,"note":null}""")
        );
        await Check(
            "validation failure",
            Post("/items", """{"count":3,"name":""}"""),
            422,
            "/items",
            static b => Problem(b, "ValidationError", 422, "name")
        );
        await Check(
            "outcome problem",
            Post("/items", """{"count":3,"name":"Taken"}"""),
            409,
            "/items",
            static b => Problem(b, "Conflict", 409, null)
        );
        await Check(
            "members out of the one wire order",
            Post("/items", """{"name":"Bo","count":3}"""),
            422,
            "/items",
            static b => Problem(b, "ValidationError", 422, "body")
        );
        await Check(
            "refused body",
            Post("/items", """{"count":"3","name":"Bo"}"""),
            422,
            "/items",
            static b => Problem(b, "ValidationError", 422, "body")
        );
        await Check(
            "route, query and header",
            Get($"/items/{ItemId}?verbose=true&view=1", ("X-Tenant", "t1")),
            200,
            "/items/{id}",
            b =>
                Same(
                    b,
                    $$"""{"id":"{{ItemId}}","name":"Ada","count":2,"note":"view=Full;tenant=t1"}"""
                )
        );
        await Check(
            "not found outcome",
            Get($"/items/{Guid.Empty:D}"),
            404,
            "/items/{id}",
            static b => Problem(b, "NotFound", 404, null)
        );
        await Check(
            "bad query value",
            Get($"/items/{ItemId}?verbose=yes"),
            422,
            "/items/{id}",
            static b => Problem(b, "ValidationError", 422, "verbose")
        );
        CheckCatalogMerge(failures);
        await Check(
            "an integer enum by name is refused: the document says its values",
            Get($"/items/{ItemId}?view=Full"),
            422,
            "/items/{id}",
            static b => Problem(b, "ValidationError", 422, "view")
        );
        await Check(
            "request without response",
            new HttpRequestMessage(HttpMethod.Delete, $"/items/{ItemId}"),
            202,
            "/items/{id}",
            static b => Same(b, "{}")
        );
        await Check("request file", Get($"/items/{ItemId}/file"), 200, null, b =>
            b == "item " + ItemId ? null : "body " + b
        );
        await Check("file", Get("/report"), 200, null, static b =>
            b == "report" ? null : "body " + b
        );
        await Check("form", Upload("Cy", "four"), 202, "/uploads", b =>
            Same(b, $$"""{"id":"{{ItemId}}","name":"Cy","count":4,"note":null}""")
        );
        await Check("thrown exception, detail off", Get("/fail"), 500, "/fail", static b =>
            b.Contains(FailEndpoint.SECRET, StringComparison.Ordinal)
                ? "the exception text reached the client"
                : null
        );

        // Request parameters against the document: what a client built from it sends is accepted,
        // and what the document refuses is refused by the handler too.
        foreach (
            var (name, text, valid) in new[]
            {
                ("id", ItemId, true),
                ("verbose", "true", true),
                ("view", "1", true),
                ("view", "Full", false),
                ("verbose", "yes", false),
            }
        )
        {
            var error = contract.ValidateParameter("/items/{id}", "get", name, text);
            if ((error is null) != valid)
            {
                failures.Add(
                    $"parameter {name}={text}: the document says {(error ?? "valid")}, expected {(valid ? "valid" : "refused")}"
                );
            }
        }

        // decimal is the decimal128 slot: written exactly, the scale kept, refused on read outside
        // System.Decimal's range or precision (OpenTransport.NET-archive#180, spec P81).
        foreach (
            var body in new[]
            {
                """{"amount":1.50,"discount":null,"tiers":[1.5,0]}""",
                """{"amount":79228162514264337593543950335,"discount":-79228162514264337593543950335,"tiers":[]}""",
                """{"amount":1E-28,"discount":1.5,"tiers":[1.50,1.500]}""",
            }
        )
        {
            await Check("decimal round trip " + body, Post("/quotes", body), 202, "/quotes", b =>
                b == body ? null : "body " + b
            );
        }

        foreach (
            var body in new[]
            {
                """{"amount":1E+3,"discount":null,"tiers":[]}""",
                """{"amount":79228162514264337593543950336,"discount":null,"tiers":[]}""",
                """{"amount":1E-29,"discount":null,"tiers":[]}""",
            }
        )
        {
            await Check(
                "decimal outside System.Decimal is refused " + body,
                Post("/quotes", body),
                422,
                "/quotes",
                static b =>
                    Problem(b, "ValidationError", 422, "body")
                    ?? (
                        b.Contains("Range", StringComparison.Ordinal)
                            ? null
                            : "reason is not Range: " + b
                    )
            );
        }

        using (
            var first = await client.GetAsync(
                new Uri("/openapi.json", UriKind.Relative),
                cancellationToken
            )
        )
        {
            var bytes = await first.Content.ReadAsByteArrayAsync(cancellationToken);
            var expected = SHA256.HashData(Encoding.UTF8.GetBytes(OpenEndpointsDocument.Json));
            var etag = first.Headers.ETag;
            if (
                first.StatusCode != HttpStatusCode.OK
                || !SHA256.HashData(bytes).AsSpan().SequenceEqual(expected)
                || etag is null
            )
            {
                failures.Add($"document: status {(int)first.StatusCode}, hash or ETag differs");
            }
            else
            {
                using var again = Get("/openapi.json");
                again.Headers.IfNoneMatch.Add(etag);
                using var second = await client.SendAsync(again, cancellationToken);
                if (second.StatusCode != HttpStatusCode.NotModified)
                {
                    failures.Add(
                        $"document: If-None-Match answered {(int)second.StatusCode}, expected 304"
                    );
                }
            }
        }

        foreach (
            var (method, path) in new[]
            {
                ("GET", "/v1/local/latest"),
                ("POST", "/v1/local/follow"),
            }
        )
        {
            await Check(
                $"session-only hub operation {method} {path}",
                new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative)),
                405,
                null,
                static b =>
                    Same(
                        b,
                        """{"type":"https://opentransport.dev/problems/not-allowed","title":"not-allowed","status":405}"""
                    )
            );
        }

        await Check("unknown path below a hub", Get("/v1/local/unknown"), 404, null);

        return failures;
    }

    private static HttpRequestMessage Get(string path, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return request;
    }

    private static HttpRequestMessage Post(string path, string json) =>
        new(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static HttpRequestMessage Upload(string name, string file)
    {
        var form = new MultipartFormDataContent { { new StringContent(name), "name" } };
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(file));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(bytes, "file", "f.txt");
        return new HttpRequestMessage(HttpMethod.Post, new Uri("/uploads", UriKind.Relative))
        {
            Content = form,
        };
    }

    private static string? Same(string actual, string expected)
    {
        using var a = JsonDocument.Parse(actual);
        using var e = JsonDocument.Parse(expected);
        return JsonElement.DeepEquals(a.RootElement, e.RootElement)
            ? null
            : $"body {actual}, expected {expected}";
    }

    private static string? Problem(string body, string type, int status, string? errorField)
    {
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        if (!root.TryGetProperty("type", out var t) || t.GetString() != type)
        {
            return $"problem type is not {type}: {body}";
        }

        if (!root.TryGetProperty("status", out var s) || s.GetInt32() != status)
        {
            return $"problem status is not {status}: {body}";
        }

        if (
            errorField is not null
            && (
                !root.TryGetProperty("errors", out var errors)
                || !errors.TryGetProperty(errorField, out _)
            )
        )
        {
            return $"problem has no error for {errorField}: {body}";
        }

        return null;
    }

    private static void CheckCatalogMerge(List<string> failures)
    {
        var options = new MergeOptions { Title = "AotSmoke", Version = "0.1.0" };
        var valid = new MergeInput
        {
            ServiceId = "smoke",
            Kind = DocumentKindNames.OpenTransport,
            Document = JsonNode
                .Parse(
                    """
                    {"format":"1.0","info":{"title":"Smoke","version":"1.0"},"types":[{"name":"Ack","entry":"object","members":[]}],"services":[{"id":"smoke","pattern":"smoke","hubs":[],"operations":[{"name":"Ping","pattern":"ping","shape":"unary","method":"GET","transports":["rest"],"parameters":[],"response":"Ack","problems":[]}]}]}
                    """
                )!
                .AsObject(),
        };
        var ok = new MergeEngine(options).Merge([valid]);
        if (!ok.Succeeded)
        {
            failures.Add(
                $"catalog merge (valid): failed with {string.Join("; ", ok.Report.Diagnostics.Select(static d => $"{d.Code} {d.Message}"))}"
            );
        }

        var invalid = new MergeInput
        {
            ServiceId = "smoke",
            Kind = DocumentKindNames.OpenTransport,
            Document = JsonNode
                .Parse(
                    """
                    {"format":"1.0","info":{"title":"Smoke","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[{"name":"x","type":"Missing","position":0}]}],"services":[]}
                    """
                )!
                .AsObject(),
        };
        var refused = new MergeEngine(options).Merge([invalid]);
        if (
            refused.Succeeded
            || !refused.Report.Diagnostics.Any(static d =>
                d.Code == OemCodes.InvalidCatalog
                && d.Message.StartsWith("unknown-type:", StringComparison.Ordinal)
            )
        )
        {
            failures.Add("catalog merge (invalid): expected OEM1120 unknown-type refusal");
        }
    }
}
