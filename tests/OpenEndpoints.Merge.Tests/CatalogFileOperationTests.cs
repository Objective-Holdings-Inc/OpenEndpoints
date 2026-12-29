// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Catalog;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class CatalogFileOperationTests
{
    [Test]
    public async Task Valid_file_upload_and_download_in_format_1_1_pass()
    {
        var catalog = Format11Catalog(
            """
            [
              {
                "name": "UploadAttachments",
                "pattern": "{id}/attachments",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest", "websocket", "webtransport"],
                "parameters": [{ "name": "id", "type": "uuid" }],
                "request": "Contracts.Files.AttachmentNote",
                "response": "Contracts.Files.AttachmentList",
                "problems": [401, 413],
                "file": {
                  "mediaTypes": ["application/pdf", "image/png"],
                  "maxFileBytes": 10485760,
                  "maxTotalBytes": 20971520,
                  "minFiles": 1,
                  "maxFiles": 4
                }
              },
              {
                "name": "DownloadAttachment",
                "pattern": "{id}/download",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest", "websocket", "webtransport"],
                "parameters": [{ "name": "id", "type": "uuid" }],
                "problems": [401, 404],
                "file": {
                  "mediaTypes": ["application/pdf", "image/png"],
                  "maxBytes": 10485760,
                  "disposition": "attachment"
                }
              },
              {
                "name": "DownloadFiltered",
                "pattern": "download",
                "shape": "file-download",
                "method": "POST",
                "transports": ["rest"],
                "request": "Contracts.Files.Filter",
                "file": {
                  "mediaTypes": ["text/plain"],
                  "maxBytes": 1024,
                  "disposition": "inline"
                }
              }
            ]
            """
        );

        var diagnostics = Check(catalog);

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("file-download")]
    [Arguments("file-upload")]
    public async Task File_shapes_are_refused_in_format_1_0(string shape)
    {
        var catalog = Format11Catalog(
            $$"""
            [
              {
                "name": "Transfer",
                "pattern": "transfer",
                "shape": "{{shape}}",
                "method": "POST",
                "transports": ["rest"],
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );
        catalog["format"] = "1.0";

        var diagnostics = Check(catalog);

        await Assert
            .That(
                diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location == "/services/0/operations/0/shape"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task File_key_on_unary_operation_is_refused()
    {
        var catalog = Format11Catalog(
            """
            [
              {
                "name": "Get",
                "pattern": "get",
                "shape": "unary",
                "method": "GET",
                "transports": ["rest"],
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );

        var diagnostics = Check(catalog);

        await Assert
            .That(
                diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location == "/services/0/operations/0/file"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task File_download_with_response_is_refused()
    {
        var catalog = Format11Catalog(
            """
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "response": "Contracts.Files.Meta",
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );

        var diagnostics = Check(catalog);

        await Assert
            .That(diagnostics.Any(static d => d.Location == "/services/0/operations/0/response"))
            .IsTrue();
    }

    [Test]
    public async Task File_download_get_with_request_and_post_without_request_are_refused()
    {
        var getWithReq = Format11Catalog(
            """
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "request": "Contracts.Files.Filter",
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );
        var postWithoutReq = Format11Catalog(
            """
            [
              {
                "name": "PostFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "POST",
                "transports": ["rest"],
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );

        var postNullReq = Format11Catalog(
            """
            [
              {
                "name": "PostFileNull",
                "pattern": "file",
                "shape": "file-download",
                "method": "POST",
                "transports": ["rest"],
                "request": null,
                "file": { "mediaTypes": ["application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );
        var uploadBadReq = Format11Catalog(
            """
            [
              {
                "name": "UploadBadReq",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "request": 5,
                "response": "Contracts.Files.Ack",
                "file": { "mediaTypes": ["image/png"], "maxFileBytes": 10, "maxTotalBytes": 10 }
              }
            ]
            """
        );

        await Assert
            .That(
                Check(getWithReq).Any(static d => d.Location == "/services/0/operations/0/request")
            )
            .IsTrue();
        await Assert
            .That(Check(postWithoutReq).Any(static d => d.Location == "/services/0/operations/0"))
            .IsTrue();
        await Assert
            .That(
                Check(postNullReq).Any(static d => d.Location == "/services/0/operations/0/request")
            )
            .IsTrue();
        await Assert
            .That(
                Check(uploadBadReq)
                    .Any(static d => d.Location == "/services/0/operations/0/request")
            )
            .IsTrue();
    }

    [Test]
    [Arguments("text/html")]
    [Arguments("image/svg+xml")]
    [Arguments("application/javascript")]
    [Arguments("application/vnd.custom+xml")]
    [Arguments("multipart/x-mixed-replace")]
    public async Task File_download_active_media_types_are_refused(string mediaType)
    {
        var catalog = Format11Catalog(
            $$"""
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "file": { "mediaTypes": ["{{mediaType}}"], "maxBytes": 100 }
              }
            ]
            """
        );

        var diagnostics = Check(catalog);

        await Assert
            .That(
                diagnostics.Any(static d =>
                    d.Location == "/services/0/operations/0/file/mediaTypes/0"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task File_media_types_must_be_sorted_and_lowercase_without_wildcards()
    {
        var unsorted = Format11Catalog(
            """
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "file": { "mediaTypes": ["image/png", "application/pdf"], "maxBytes": 100 }
              }
            ]
            """
        );
        var wildcard = Format11Catalog(
            """
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "file": { "mediaTypes": ["image/*"], "maxBytes": 100 }
              }
            ]
            """
        );

        await Assert
            .That(
                Check(unsorted)
                    .Any(static d => d.Location == "/services/0/operations/0/file/mediaTypes")
            )
            .IsTrue();
        await Assert
            .That(
                Check(wildcard)
                    .Any(static d => d.Location == "/services/0/operations/0/file/mediaTypes/0")
            )
            .IsTrue();
    }

    [Test]
    public async Task File_upload_limits_and_count_ranges_are_enforced()
    {
        var badBytes = Format11Catalog(
            """
            [
              {
                "name": "Upload",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "response": "Contracts.Files.Ack",
                "file": {
                  "mediaTypes": ["image/png"],
                  "maxFileBytes": 200,
                  "maxTotalBytes": 100
                }
              }
            ]
            """
        );
        var badCount = Format11Catalog(
            """
            [
              {
                "name": "Upload",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "response": "Contracts.Files.Ack",
                "file": {
                  "mediaTypes": ["image/png"],
                  "maxFileBytes": 100,
                  "maxTotalBytes": 200,
                  "minFiles": 3,
                  "maxFiles": 2
                }
              }
            ]
            """
        );

        await Assert
            .That(
                Check(badBytes)
                    .Any(static d => d.Location == "/services/0/operations/0/file/maxTotalBytes")
            )
            .IsTrue();
        await Assert
            .That(Check(badCount).Any(static d => d.Location == "/services/0/operations/0/file"))
            .IsTrue();
    }

    [Test]
    public async Task File_download_invalid_disposition_is_refused()
    {
        var catalog = Format11Catalog(
            """
            [
              {
                "name": "GetFile",
                "pattern": "file",
                "shape": "file-download",
                "method": "GET",
                "transports": ["rest"],
                "file": {
                  "mediaTypes": ["application/pdf"],
                  "maxBytes": 100,
                  "disposition": "popup"
                }
              }
            ]
            """
        );

        var diagnostics = Check(catalog);

        await Assert
            .That(
                diagnostics.Any(static d =>
                    d.Location == "/services/0/operations/0/file/disposition"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task File_operations_constructed_with_int_JsonValue_pass_through_MergeEngine()
    {
        var catalog = new JsonObject
        {
            ["format"] = "1.1",
            ["info"] = new JsonObject { ["title"] = "Files", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "files",
                    ["pattern"] = "files",
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Download",
                            ["pattern"] = "download",
                            ["shape"] = "file-download",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest"),
                            ["parameters"] = new JsonArray(),
                            ["problems"] = new JsonArray(),
                            ["file"] = new JsonObject
                            {
                                ["mediaTypes"] = new JsonArray("application/x-my!#$&^_type"),
                                ["maxBytes"] = JsonValue.Create(100),
                            },
                        }
                    ),
                }
            ),
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "files",
                Kind = DocumentKindNames.OpenTransport,
                Document = catalog,
            },
        ]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["format"]!.GetValue<string>()).IsEqualTo("1.1");
    }

    [Test]
    public async Task Identical_and_conflicting_file_operations_merge_or_conflict()
    {
        var make = static (string sourceId, int maxBytes) =>
            new MergeInput
            {
                ServiceId = sourceId,
                Kind = DocumentKindNames.OpenTransport,
                Document = Format11Catalog(
                    $$"""
                    [
                      {
                        "name": "Download",
                        "pattern": "download",
                        "shape": "file-download",
                        "method": "GET",
                        "transports": ["rest"],
                        "parameters": [],
                        "problems": [],
                        "file": { "mediaTypes": ["application/pdf"], "maxBytes": {{maxBytes}} }
                      }
                    ]
                    """
                ),
            };
        var engine = new MergeEngine(SampleDocuments.Options());

        var same = engine.Merge([make("files-a", 100), make("files-b", 100)]);
        await Assert.That(same.Succeeded).IsTrue();

        var diff = engine.Merge([make("files-a", 100), make("files-b", 200)]);
        await Assert.That(diff.Succeeded).IsFalse();
        await Assert
            .That(
                diff.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogServiceConflict && d.Location == "/1/services/0"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task File_upload_allows_active_media_types_and_requires_non_null_response()
    {
        var activeUpload = Format11Catalog(
            """
            [
              {
                "name": "UploadHtml",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "response": "Contracts.Files.Ack",
                "file": { "mediaTypes": ["text/html"], "maxFileBytes": 100, "maxTotalBytes": 100 }
              }
            ]
            """
        );
        var nullResponse = Format11Catalog(
            """
            [
              {
                "name": "UploadNull",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "response": null,
                "file": { "mediaTypes": ["image/png"], "maxFileBytes": 100, "maxTotalBytes": 100 }
              }
            ]
            """
        );
        var missingResponse = Format11Catalog(
            """
            [
              {
                "name": "UploadMissing",
                "pattern": "upload",
                "shape": "file-upload",
                "method": "POST",
                "transports": ["rest"],
                "file": { "mediaTypes": ["image/png"], "maxFileBytes": 100, "maxTotalBytes": 100 }
              }
            ]
            """
        );

        await Assert.That(Check(activeUpload)).IsEmpty();
        await Assert
            .That(
                Check(nullResponse)
                    .Any(static d => d.Location == "/services/0/operations/0/response")
            )
            .IsTrue();
        await Assert
            .That(Check(missingResponse).Any(static d => d.Location == "/services/0/operations/0"))
            .IsTrue();
    }

    [Test]
    public async Task File_media_type_leading_punctuation_duplicate_and_overlong_are_refused()
    {
        var leadingDot = Format11Catalog(
            """
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"], "file": { "mediaTypes": [".a/-b"], "maxBytes": 10 } }]
            """
        );
        var duplicate = Format11Catalog(
            """
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"], "file": { "mediaTypes": ["image/png", "image/png"], "maxBytes": 10 } }]
            """
        );
        var longPart = new string('a', 128) + "/pdf";
        var tooLong = Format11Catalog(
            $$"""
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"], "file": { "mediaTypes": ["{{longPart}}"], "maxBytes": 10 } }]
            """
        );

        await Assert
            .That(
                Check(leadingDot)
                    .Any(static d => d.Location == "/services/0/operations/0/file/mediaTypes/0")
            )
            .IsTrue();
        await Assert
            .That(
                Check(duplicate)
                    .Any(static d => d.Location == "/services/0/operations/0/file/mediaTypes/1")
            )
            .IsTrue();
        await Assert
            .That(
                Check(tooLong)
                    .Any(static d => d.Location == "/services/0/operations/0/file/mediaTypes/0")
            )
            .IsTrue();
    }

    [Test]
    public async Task File_unknown_key_missing_file_method_rules_zero_and_overflow_limits_and_hub_ops_are_enforced()
    {
        var unknownKey = Format11Catalog(
            """
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"], "file": { "mediaTypes": ["image/png"], "maxBytes": 10, "extra": true } }]
            """
        );
        var missingFile = Format11Catalog(
            """
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"] }]
            """
        );
        var sessionMethod = Format11Catalog(
            """
            [{ "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["websocket", "webtransport"], "file": { "mediaTypes": ["image/png"], "maxBytes": 10 } }]
            """
        );
        var wrongRestMethod = Format11Catalog(
            """
            [{ "name": "U", "pattern": "u", "shape": "file-upload", "method": "GET", "transports": ["rest"], "response": "Contracts.Files.Ack", "file": { "mediaTypes": ["image/png"], "maxFileBytes": 10, "maxTotalBytes": 10 } }]
            """
        );
        var zeroAndOverflow = Format11Catalog(
            """
            [{ "name": "U", "pattern": "u", "shape": "file-upload", "method": "POST", "transports": ["rest"], "response": "Contracts.Files.Ack", "file": { "mediaTypes": ["image/png"], "maxFileBytes": 0, "maxTotalBytes": 9223372036854775808, "minFiles": 0, "maxFiles": 2147483648 } }]
            """
        );
        var hubOp = JsonNode
            .Parse(
                """
                {
                  "format": "1.1",
                  "info": { "title": "Files", "version": "1.0" },
                  "types": [],
                  "services": [
                    {
                      "id": "files",
                      "pattern": "files",
                      "hubs": [
                        {
                          "id": "docs",
                          "pattern": "docs",
                          "operations": [
                            { "name": "D", "pattern": "d", "shape": "file-download", "method": "GET", "transports": ["rest"], "file": { "mediaTypes": ["text/html"], "maxBytes": 10 } }
                          ]
                        }
                      ],
                      "operations": []
                    }
                  ]
                }
                """
            )!
            .AsObject();

        await Assert
            .That(
                Check(unknownKey)
                    .Any(static d => d.Location == "/services/0/operations/0/file/extra")
            )
            .IsTrue();
        await Assert
            .That(Check(missingFile).Any(static d => d.Location == "/services/0/operations/0/file"))
            .IsTrue();
        await Assert
            .That(
                Check(sessionMethod)
                    .Any(static d => d.Location == "/services/0/operations/0/method")
            )
            .IsTrue();
        await Assert
            .That(
                Check(wrongRestMethod)
                    .Any(static d => d.Location == "/services/0/operations/0/method")
            )
            .IsTrue();
        var limitDiags = Check(zeroAndOverflow);
        await Assert
            .That(
                limitDiags.Any(static d =>
                    d.Location == "/services/0/operations/0/file/maxFileBytes"
                )
            )
            .IsTrue();
        await Assert
            .That(
                limitDiags.Any(static d =>
                    d.Location == "/services/0/operations/0/file/maxTotalBytes"
                )
            )
            .IsTrue();
        await Assert
            .That(
                limitDiags.Any(static d => d.Location == "/services/0/operations/0/file/minFiles")
            )
            .IsTrue();
        await Assert
            .That(
                limitDiags.Any(static d => d.Location == "/services/0/operations/0/file/maxFiles")
            )
            .IsTrue();
        await Assert
            .That(
                Check(hubOp)
                    .Any(static d =>
                        d.Location == "/services/0/hubs/0/operations/0/file/mediaTypes/0"
                    )
            )
            .IsTrue();
    }

    private static List<MergeDiagnostic> Check(JsonObject catalog)
    {
        var diagnostics = new List<MergeDiagnostic>();
        CatalogSchema.Check(catalog, "files", diagnostics);
        return diagnostics;
    }

    private static JsonObject Format11Catalog(string operationsJson) =>
        JsonNode
            .Parse(
                $$"""
                {
                  "format": "1.1",
                  "info": { "title": "Files", "version": "1.0" },
                  "types": [],
                  "services": [
                    {
                      "id": "files",
                      "pattern": "files",
                      "hubs": [],
                      "operations": {{operationsJson}}
                    }
                  ]
                }
                """
            )!
            .AsObject();
}
