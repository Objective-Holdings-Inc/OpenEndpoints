using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OpenEndpoints.Merge.Configuration;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace OpenEndpoints.Merge;

public static class OpenApiBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null, // Keep dictionary keys as-is
    };

    [RequiresUnreferencedCode(
        "Merge prototype binds configuration by reflection. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Merge prototype binds configuration by reflection. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    public static Task BuildAsync(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var config = configuration
            .GetRequiredSection(OpenApiConfiguration.Section)
            .Get<OpenApiConfiguration>()
            ?? throw new InvalidOperationException("The configuration section could not be bound.");
        return BuildAsync(config);
    }

    [RequiresUnreferencedCode(
        "Merge prototype deserializes YAML and object JSON. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Merge prototype deserializes YAML and object JSON. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    public static async Task BuildAsync(
        OpenApiConfiguration configuration,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // Load the files as JSON objects
        var jsonDocuments = await Task.WhenAll(
            configuration.Sources.Select(async s =>
            {
                var sDocument = await File.ReadAllTextAsync(
                    Environment.ExpandEnvironmentVariables(s),
                    cancellationToken
                );

                JsonDocument jsonDoc;
                if (
                    s.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                    || s.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                )
                {
                    var deserializer = new DeserializerBuilder()
                        .WithNamingConvention(CamelCaseNamingConvention.Instance)
                        .Build();
                    var yamlObject = deserializer.Deserialize(new StringReader(sDocument));
                    var serializer = new SerializerBuilder().JsonCompatible().Build();
                    var json = serializer.Serialize(yamlObject);
                    jsonDoc = JsonDocument.Parse(json);
                }
                else
                {
                    jsonDoc = JsonDocument.Parse(sDocument);
                }
                return (source: s, document: jsonDoc);
            })
        );

        var mergedDocument = MergeJsonDocuments(
            jsonDocuments,
            configuration.Title,
            configuration.Version,
            [.. configuration.ServerUrls]
        );

        await using var outputStream = new FileStream(
            Environment.ExpandEnvironmentVariables(configuration.Output),
            FileMode.Create,
            FileAccess.Write
        );
        await using var swDocument = new StreamWriter(outputStream);

        string output;
        if (
            configuration.Output.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
            || configuration.Output.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
        )
        {
            var yamlSerializer = new SerializerBuilder().JsonCompatible().Build();
            var yamlObject = JsonSerializer.Deserialize<object>(mergedDocument);
            output = yamlSerializer.Serialize(yamlObject);
        }
        else
        {
            output = mergedDocument;
        }

        await swDocument.WriteAsync(output.AsMemory(), cancellationToken);
        await swDocument.FlushAsync(cancellationToken);
        await outputStream.FlushAsync(cancellationToken);

        foreach (var (_, document) in jsonDocuments)
        {
            document.Dispose();
        }
    }

    [RequiresUnreferencedCode(
        "Merge prototype deserializes dynamic JSON. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Merge prototype deserializes dynamic JSON. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    public static async Task<string> BuildAsync(
        IHttpClientFactory httpClientFactory,
        IReadOnlyCollection<(string service, string serviceUrl)> sources,
        string title,
        string version,
        string[] serverUrls,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(sources);
        var httpClient = httpClientFactory.CreateClient("openapimerge");

        // Fetch each source independently so a merge still includes the services that are up.
        var fetched = await Task.WhenAll(
            sources.Select(
                async Task<(string source, JsonDocument? document, string? error)> (s) =>
                {
                    try
                    {
                        var sDocument = await httpClient
                            .GetStringAsync(new Uri(s.serviceUrl), cancellationToken)
                            .ConfigureAwait(false);

                        JsonDocument jsonDoc;
                        if (
                            s.serviceUrl.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                            || s.serviceUrl.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            var deserializer = new DeserializerBuilder()
                                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                                .Build();
                            var yamlObject = deserializer.Deserialize(new StringReader(sDocument));
                            var serializer = new SerializerBuilder().JsonCompatible().Build();
                            var json = serializer.Serialize(yamlObject);
                            jsonDoc = JsonDocument.Parse(json);
                        }
                        else
                        {
                            jsonDoc = JsonDocument.Parse(sDocument);
                        }

                        return (source: s.service, document: jsonDoc, error: null);
                    }
                    catch (OperationCanceledException)
                        when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                        when (ex is HttpRequestException or TaskCanceledException or JsonException)
                    {
                        return (source: s.service, document: null, error: ex.Message);
                    }
                }
            )
        );

        var jsonDocuments = fetched.Where(x => x.document is not null).ToArray();
        if (jsonDocuments.Length == 0)
        {
            var failures = string.Join(
                "; ",
                fetched.Select(x => $"{x.source}: {x.error ?? "unknown"}")
            );
            throw new InvalidOperationException(
                $"OpenAPI merge failed: no service documents were reachable. {failures}"
            );
        }

        try
        {
            return MergeJsonDocuments(
                jsonDocuments.Select(x => (x.source, x.document!)),
                title,
                version,
                serverUrls
            );
        }
        finally
        {
            foreach (var (_, document, _) in jsonDocuments)
            {
                document!.Dispose();
            }
        }
    }

    [RequiresUnreferencedCode(
        "Merge prototype serializes Dictionary<string, object>. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Merge prototype serializes Dictionary<string, object>. Rewrite in a later slice. See docs/aot-baseline.md."
    )]
    private static string MergeJsonDocuments(
        IEnumerable<(string source, JsonDocument document)> documents,
        string title,
        string version,
        string[] serverUrls
    )
    {
        var mergedDoc = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            // Set OpenAPI version and basic info
            ["openapi"] = "3.1.0",
            ["info"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["title"] = title,
                ["version"] = version,
            },

            // Set servers
            ["servers"] = serverUrls
                .Select(url => new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["url"] = url,
                })
                .ToArray(),
        };

        // Initialize main sections
        var allPaths = new Dictionary<string, object>(StringComparer.Ordinal);
        var allSchemas = new Dictionary<string, object>(StringComparer.Ordinal);
        var allParameters = new Dictionary<string, object>(StringComparer.Ordinal);
        var allResponses = new Dictionary<string, object>(StringComparer.Ordinal);
        var allRequestBodies = new Dictionary<string, object>(StringComparer.Ordinal);
        var allHeaders = new Dictionary<string, object>(StringComparer.Ordinal);
        var allSecuritySchemes = new Dictionary<string, object>(StringComparer.Ordinal);
        var allLinks = new Dictionary<string, object>(StringComparer.Ordinal);
        var allCallbacks = new Dictionary<string, object>(StringComparer.Ordinal);
        var allExamples = new Dictionary<string, object>(StringComparer.Ordinal);
        var allSecurity = new List<object>();

        var isFirstDoc = true;
        foreach (var (source, document) in documents)
        {
            var rootElement = document.RootElement;

            // Copy basic properties from first document only
            if (isFirstDoc)
            {
                if (rootElement.TryGetProperty("x-generator", out var generator))
                {
                    mergedDoc["x-generator"] = generator.GetString() ?? "";
                }

                // Copy info properties that weren't overridden
                if (rootElement.TryGetProperty("info", out var info))
                {
                    var infoDict = (Dictionary<string, object>)mergedDoc["info"];
                    foreach (var infoProp in info.EnumerateObject())
                    {
                        if (!infoDict.ContainsKey(infoProp.Name))
                        {
                            var value = JsonElementToObject(infoProp.Value);
                            if (value is not null)
                            {
                                infoDict[infoProp.Name] = value;
                            }
                        }
                    }
                }

                isFirstDoc = false;
            }

            // Merge paths with service prefix
            if (rootElement.TryGetProperty("paths", out var paths))
            {
                foreach (var pathProp in paths.EnumerateObject())
                {
                    var prefixedPath = string.IsNullOrEmpty(source)
                        ? pathProp.Name
                        : $"/{source}{pathProp.Name}";
                    var pathValue = JsonElementToObject(pathProp.Value);
                    if (pathValue is not null)
                    {
                        allPaths[prefixedPath] = pathValue;
                    }
                }
            }

            // Merge components with perfect fidelity
            if (rootElement.TryGetProperty("components", out var componentsElement))
            {
                // Schemas
                if (componentsElement.TryGetProperty("schemas", out var schemas))
                {
                    foreach (var schema in schemas.EnumerateObject())
                    {
                        // Only add if not already present (first one wins for identical names)
                        if (!allSchemas.ContainsKey(schema.Name))
                        {
                            var schemaValue = JsonElementToObject(schema.Value);
                            if (schemaValue is not null)
                            {
                                allSchemas[schema.Name] = schemaValue;
                            }
                        }
                    }
                }

                // Parameters
                if (componentsElement.TryGetProperty("parameters", out var parameters))
                {
                    foreach (var parameter in parameters.EnumerateObject())
                    {
                        if (!allParameters.ContainsKey(parameter.Name))
                        {
                            var paramValue = JsonElementToObject(parameter.Value);
                            if (paramValue is not null)
                            {
                                allParameters[parameter.Name] = paramValue;
                            }
                        }
                    }
                }

                // Responses
                if (componentsElement.TryGetProperty("responses", out var responses))
                {
                    foreach (var response in responses.EnumerateObject())
                    {
                        if (!allResponses.ContainsKey(response.Name))
                        {
                            var responseValue = JsonElementToObject(response.Value);
                            if (responseValue is not null)
                            {
                                allResponses[response.Name] = responseValue;
                            }
                        }
                    }
                }

                // Request Bodies
                if (componentsElement.TryGetProperty("requestBodies", out var requestBodies))
                {
                    foreach (var requestBody in requestBodies.EnumerateObject())
                    {
                        if (!allRequestBodies.ContainsKey(requestBody.Name))
                        {
                            var requestBodyValue = JsonElementToObject(requestBody.Value);
                            if (requestBodyValue is not null)
                            {
                                allRequestBodies[requestBody.Name] = requestBodyValue;
                            }
                        }
                    }
                }

                // Headers
                if (componentsElement.TryGetProperty("headers", out var headers))
                {
                    foreach (var header in headers.EnumerateObject())
                    {
                        if (!allHeaders.ContainsKey(header.Name))
                        {
                            var headerValue = JsonElementToObject(header.Value);
                            if (headerValue is not null)
                            {
                                allHeaders[header.Name] = headerValue;
                            }
                        }
                    }
                }

                // Security Schemes
                if (componentsElement.TryGetProperty("securitySchemes", out var securitySchemes))
                {
                    foreach (var securityScheme in securitySchemes.EnumerateObject())
                    {
                        if (!allSecuritySchemes.ContainsKey(securityScheme.Name))
                        {
                            var securitySchemeValue = JsonElementToObject(securityScheme.Value);
                            if (securitySchemeValue is not null)
                            {
                                allSecuritySchemes[securityScheme.Name] = securitySchemeValue;
                            }
                        }
                    }
                }

                // Links
                if (componentsElement.TryGetProperty("links", out var links))
                {
                    foreach (var link in links.EnumerateObject())
                    {
                        if (!allLinks.ContainsKey(link.Name))
                        {
                            var linkValue = JsonElementToObject(link.Value);
                            if (linkValue is not null)
                            {
                                allLinks[link.Name] = linkValue;
                            }
                        }
                    }
                }

                // Callbacks
                if (componentsElement.TryGetProperty("callbacks", out var callbacks))
                {
                    foreach (var callback in callbacks.EnumerateObject())
                    {
                        if (!allCallbacks.ContainsKey(callback.Name))
                        {
                            var callbackValue = JsonElementToObject(callback.Value);
                            if (callbackValue is not null)
                            {
                                allCallbacks[callback.Name] = callbackValue;
                            }
                        }
                    }
                }

                // Examples
                if (componentsElement.TryGetProperty("examples", out var examples))
                {
                    foreach (var example in examples.EnumerateObject())
                    {
                        if (!allExamples.ContainsKey(example.Name))
                        {
                            var exampleValue = JsonElementToObject(example.Value);
                            if (exampleValue is not null)
                            {
                                allExamples[example.Name] = exampleValue;
                            }
                        }
                    }
                }
            }

            // Merge security (use from first document that has it)
            if (allSecurity.Count == 0 && rootElement.TryGetProperty("security", out var security))
            {
                foreach (var securityItem in security.EnumerateArray())
                {
                    var securityValue = JsonElementToObject(securityItem);
                    if (securityValue is not null)
                    {
                        allSecurity.Add(securityValue);
                    }
                }
            }
        }

        // Build final document structure
        mergedDoc["paths"] = allPaths;

        var components = new Dictionary<string, object>(StringComparer.Ordinal);
        if (allSchemas.Count > 0)
        {
            components["schemas"] = allSchemas;
        }

        if (allParameters.Count > 0)
        {
            components["parameters"] = allParameters;
        }

        if (allResponses.Count > 0)
        {
            components["responses"] = allResponses;
        }

        if (allRequestBodies.Count > 0)
        {
            components["requestBodies"] = allRequestBodies;
        }

        if (allHeaders.Count > 0)
        {
            components["headers"] = allHeaders;
        }

        if (allSecuritySchemes.Count > 0)
        {
            components["securitySchemes"] = allSecuritySchemes;
        }

        if (allLinks.Count > 0)
        {
            components["links"] = allLinks;
        }

        if (allCallbacks.Count > 0)
        {
            components["callbacks"] = allCallbacks;
        }

        if (allExamples.Count > 0)
        {
            components["examples"] = allExamples;
        }

        if (components.Count > 0)
        {
            mergedDoc["components"] = components;
        }

        if (allSecurity.Count > 0)
        {
            mergedDoc["security"] = allSecurity;
        }

        return JsonSerializer.Serialize(mergedDoc, JsonOptions);
    }

    private static object? JsonElementToObject(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element
                .EnumerateObject()
                .DistinctBy(p => p.Name, StringComparer.Ordinal)
                .ToDictionary(
                    prop => prop.Name,
                    prop => JsonElementToObject(prop.Value),
                    StringComparer.Ordinal
                ),
            JsonValueKind.Array => element.EnumerateArray().Select(JsonElementToObject).ToArray(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt32(out var intValue)
                ? intValue
                : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Undefined => null,
            _ => element.ToString(),
        };
}
