// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class RefRewriteTests
{
    [Test]
    public async Task RefsInResponsesParametersCallbacksDiscriminatorAndAllOf_AreRewritten()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Item"}}}}}}}},"components":{"schemas":{"Item":{"type":"object","properties":{"id":{"type":"string"}}}}}}
            """,
            order: 0
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "b", "version": "1" },
              "paths": {
                "/b": {
                  "post": {
                    "operationId": "B",
                    "parameters": [ { "name": "q", "in": "query", "schema": { "$ref": "#/components/schemas/Item" } } ],
                    "callbacks": {
                      "ping": {
                        "{$request.body#/url}": {
                          "post": {
                            "responses": {
                              "200": {
                                "description": "ok",
                                "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Item" } } }
                              }
                            }
                          }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "allOf": [ { "$ref": "#/components/schemas/Item" } ],
                              "discriminator": {
                                "propertyName": "kind",
                                "mapping": { "item": "#/components/schemas/Item" }
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Item": { "type": "object", "properties": { "id": { "type": "integer" } } }
                }
              }
            }
            """,
            order: 1
        );
        var result = new MergeEngine(
            new MergeOptions
            {
                Title = "Platform API",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
            }
        ).Merge([a, b]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(result.WriteOpenApiUtf8());
        await Assert.That(json).Contains("#/components/schemas/BillingItem");
        await Assert
            .That(json.Contains("#/components/schemas/Item", StringComparison.Ordinal))
            .IsTrue();
        var billingRefs =
            json.Split("#/components/schemas/BillingItem", StringSplitOptions.None).Length - 1;
        await Assert.That(billingRefs).IsGreaterThanOrEqualTo(4);
    }
}
