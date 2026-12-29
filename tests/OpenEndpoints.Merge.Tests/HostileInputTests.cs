// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;
using TUnit.Core.Enums;

namespace OpenEndpoints.Merge.Tests;

public sealed class HostileInputTests
{
    [Test]
    public async Task DuplicateJsonKeys_AreRefused()
    {
        var json =
            """{"openapi":"3.2.0","openapi":"3.1.0","info":{"title":"a","version":"1"},"paths":{}}""";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.DuplicateJsonKey);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    [Arguments("__proto__")]
    [Arguments("constructor")]
    [Arguments("prototype")]
    public async Task PrototypePollutionKeys_AreRefused(string key)
    {
        var json =
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"a\",\"version\":\"1\"},\""
            + key
            + "\":{\"x\":1},\"paths\":{}}";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.PrototypePollutionKey);
            await Assert.That(ex.Diagnostic.Location).IsEqualTo("/" + key);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task DeepNesting_IsRefused()
    {
        var builder = new StringBuilder();
        const int DEPTH = 300;
        for (var i = 0; i < DEPTH; i++)
        {
            builder.Append("{\"a\":");
        }

        builder.Append('1');
        for (var i = 0; i < DEPTH; i++)
        {
            builder.Append('}');
        }

        var thrown = false;
        try
        {
            StrictJsonParser.Parse(builder.ToString(), MergeOptions.Default, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert
                .That(ex.Diagnostic.Code is OemCodes.NestingTooDeep or OemCodes.InvalidJson)
                .IsTrue();
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task TruncatedJson_IsInvalidJson_NotNestingTooDeep()
    {
        var truncated = """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{""";
        var ex = await Assert
            .That(() => StrictJsonParser.Parse(truncated, MergeOptions.Default, "trunc"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
    }

    [Test]
    public async Task TrueDepthOverflow_IsNestingTooDeep()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 4,
        };
        var objEx = await Assert
            .That(() =>
                StrictJsonParser.Parse("""{"a":{"b":{"c":{"d":{"e":1}}}}}"""u8, options, "deep-obj")
            )
            .Throws<MergeParseException>();
        await Assert.That(objEx!.Diagnostic.Code).IsEqualTo(OemCodes.NestingTooDeep);

        var arrEx = await Assert
            .That(() => StrictJsonParser.Parse("[[[[[1]]]]]"u8, options, "deep-arr"))
            .Throws<MergeParseException>();
        await Assert.That(arrEx!.Diagnostic.Code).IsEqualTo(OemCodes.NestingTooDeep);
    }

    [Test]
    public async Task TruncatedJsonAtMaxDepth_IsInvalidJson_NotNestingTooDeep()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 1,
        };
        var ex = await Assert
            .That(() => StrictJsonParser.Parse("{"u8, options, "trunc-d1"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

        var propEx = await Assert
            .That(() => StrictJsonParser.Parse("""{"a":"""u8, options, "trunc-prop-d1"))
            .Throws<MergeParseException>();
        await Assert.That(propEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
    }

    [Test]
    public async Task HugeDocument_IsRefused()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 64,
        };
        var json =
            """{"openapi":"3.2.0","info":{"title":"this-title-is-too-long-for-the-limit","version":"1"},"paths":{}}""";
        var thrown = false;
        try
        {
            StrictJsonParser.Parse(json, options, "x");
        }
        catch (MergeParseException ex)
        {
            thrown = true;
            await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task RefCycle_IsRefused()
    {
        var input = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = StrictJsonParser.Parse(
                """
                {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok"}}}}},"components":{"schemas":{"A":{"$ref":"#/components/schemas/B"},"B":{"$ref":"#/components/schemas/A"}}}}
                """u8,
                MergeOptions.Default,
                "orders"
            ),
        };
        var result = new MergeEngine(new MergeOptions { Title = "t", Version = "1" }).Merge([
            input,
        ]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.RefCycle))
            .IsTrue();
    }

    [Test]
    public async Task RefCycle_WithMatchingCatalogType_DoesNotOverflow()
    {
        var openApi = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = StrictJsonParser.Parse(
                """
                {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Item"}}}}}}}},"components":{"schemas":{"Item":{"$ref":"#/components/schemas/Item"}}}}
                """u8,
                MergeOptions.Default,
                "orders"
            ),
        };
        var catalog = SampleDocuments.Catalog("orders", "Item");
        var result = new MergeEngine(new MergeOptions { Title = "t", Version = "1" }).Merge([
            openApi,
            catalog,
        ]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.RefCycle))
            .IsTrue();
    }

    [Test]
    public async Task FileEscape_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var allowed = Path.Combine(AppContext.BaseDirectory, "allowed-root");
        Directory.CreateDirectory(allowed);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = Path.Combine(AppContext.BaseDirectory, "escaped.json"),
            },
        ]);
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1",
            AllowedRoots = [allowed],
        };
        source.Read(options, diagnostics);
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task EmptyAllowedRoots_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var root = Path.Combine(AppContext.BaseDirectory, "empty-root");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "doc.json");
        File.WriteAllText(
            file,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{}}"""
        );
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = file,
            },
        ]);
        source.Read(new MergeOptions { Title = "t", Version = "1" }, diagnostics);
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task SymlinkOutsideRoot_IsOem0001()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var allowed = Path.Combine(AppContext.BaseDirectory, "symlink-root");
        var outside = Path.Combine(AppContext.BaseDirectory, "symlink-outside");
        Directory.CreateDirectory(allowed);
        Directory.CreateDirectory(outside);
        var secret = Path.Combine(outside, "secret.json");
        File.WriteAllText(
            secret,
            """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{}}"""
        );
        var link = Path.Combine(allowed, "inside.json");
        if (File.Exists(link) || Directory.Exists(link))
        {
            File.Delete(link);
        }

        File.CreateSymbolicLink(link, secret);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = link,
            },
        ]);
        source.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1",
                AllowedRoots = [allowed],
            },
            diagnostics
        );
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();
    }

    [Test]
    public async Task MissingFile_IsOem0002()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var root = Path.Combine(AppContext.BaseDirectory, "missing-root");
        Directory.CreateDirectory(root);
        var source = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "x",
                Kind = DocumentKindNames.OpenApi,
                Path = Path.Combine(root, "nope.json"),
            },
        ]);
        source.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1",
                AllowedRoots = [root],
            },
            diagnostics
        );
        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.MissingFile)).IsTrue();
    }

    // R9 Blocker #4: StrictJsonParser tracks path lazily without quadratic pointer allocations,
    // and bounds/escapes error pointers and key names when throwing MergeParseException.
    [Test]
    public async Task StrictJsonParser_deep_nesting_with_large_keys_avoids_quadratic_allocations_and_bounds_errors()
    {
        const int DEPTH = 256;
        var keyBody = new string('k', 16_000);
        var sb = new StringBuilder(DEPTH * (16_016));
        for (var i = 0; i < DEPTH; i++)
        {
            sb.Append("{\"k")
                .Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append('_')
                .Append(keyBody)
                .Append("\":");
        }

        sb.Append('1');
        for (var i = 0; i < DEPTH; i++)
        {
            sb.Append('}');
        }

        var utf8 = Encoding.UTF8.GetBytes(sb.ToString());
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 256,
        };

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        var parsed = StrictJsonParser.Parse(utf8, options, "deep");
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        await Assert.That(parsed).IsNotNull();
        await Assert.That(allocatedBytes).IsLessThan(100_000_000L);

        // Deep prototype-pollution error pointer is capped at <= 259 chars without splitting surrogates.
        var deepEvil = new StringBuilder();
        var seg = new string('a', 29) + "\U0001F600";
        for (var i = 0; i < 15; i++)
        {
            deepEvil.Append("{\"").Append(seg).Append("\":");
        }

        deepEvil.Append("{\"__proto__\":1}");
        for (var i = 0; i < 15; i++)
        {
            deepEvil.Append('}');
        }

        var protoEx = await Assert
            .That(() => StrictJsonParser.Parse(deepEvil.ToString(), MergeOptions.Default, "evil"))
            .Throws<MergeParseException>();
        await Assert.That(protoEx!.Diagnostic.Code).IsEqualTo(OemCodes.PrototypePollutionKey);
        await Assert.That(protoEx.Diagnostic.Location.Length).IsLessThanOrEqualTo(259);
        await Assert.That(protoEx.Diagnostic.Location).EndsWith("...", StringComparison.Ordinal);

        // Duplicate key message bounds and escapes untrusted key names.
        var dupKey = "dup\\n\\u202e" + new string('x', 400);
        var dupJson = "{\"" + dupKey + "\":1,\"" + dupKey + "\":2}";
        var dupEx = await Assert
            .That(() => StrictJsonParser.Parse(dupJson, MergeOptions.Default, "dup"))
            .Throws<MergeParseException>();
        await Assert.That(dupEx!.Diagnostic.Code).IsEqualTo(OemCodes.DuplicateJsonKey);
        await Assert.That(dupEx.Diagnostic.Message.Length).IsLessThan(200);
        await Assert.That(dupEx.Diagnostic.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(dupEx.Diagnostic.Message).Contains("\\u202e", StringComparison.Ordinal);
        await Assert
            .That(dupEx.Diagnostic.Message.Contains('\n', StringComparison.Ordinal))
            .IsFalse();
        await Assert
            .That(dupEx.Diagnostic.Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
    }

    // R9 Nit #4: MergeConfiguration.Load refuses files larger than MaxDocumentBytes before
    // buffering the full file into memory.
    [Test]
    public async Task MergeConfiguration_Load_refuses_oversized_file_without_full_buffer_allocation()
    {
        var dir = Path.Combine(
            AppContext.BaseDirectory,
            "oversize-config-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "merge.json");
        try
        {
            using (var fs = File.Create(path))
            {
                fs.SetLength(MergeOptions.Default.MaxDocumentBytes + 1L);
            }

            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            var ex = await Assert
                .That(() => MergeConfiguration.Load(path))
                .Throws<MergeParseException>();
            var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
            await Assert.That(allocatedBytes).IsLessThan(1_000_000L);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    // R10 Nit #4: Surrogate pair straddling index 255/256 of formatted pointer backs off without
    // splitting the surrogate pair.
    [Test]
    public async Task StrictJsonParser_surrogate_pair_straddling_256_does_not_split()
    {
        // 8 segments of "/aaa...a" (1 + 31 = 32 chars each -> 8 * 32 = 256? Wait: 7 * 35 = 245,
        // plus "/" + 9 'a' + "\U0001F600" -> index 255 is high surrogate, index 256 is low surrogate!).
        var seg34 = new string('a', 34);
        var boundarySeg = new string('b', 9) + "\U0001F600" + "tail";
        var sb = new StringBuilder();
        for (var i = 0; i < 7; i++)
        {
            sb.Append("{\"").Append(seg34).Append("\":");
        }

        sb.Append("{\"").Append(boundarySeg).Append("\":{\"__proto__\":1}}");
        for (var i = 0; i < 7; i++)
        {
            sb.Append('}');
        }

        var ex = await Assert
            .That(() => StrictJsonParser.Parse(sb.ToString(), MergeOptions.Default, "surrogate"))
            .Throws<MergeParseException>();
        var loc = ex!.Diagnostic.Location;
        await Assert.That(ex.Diagnostic.Code).IsEqualTo(OemCodes.PrototypePollutionKey);
        await Assert.That(loc.Length).IsEqualTo(258);
        await Assert.That(loc).EndsWith("...", StringComparison.Ordinal);
        await Assert.That(char.IsHighSurrogate(loc[^4])).IsFalse();
    }

    // R10 Should #4, Nit #4 & Nit #6: MergeConfiguration.Parse rejects out-of-range
    // maxDocumentBytes, and ReadBoundedBytes refuses streaming overflow in both
    // MergeConfiguration.Load and FileDocumentSource.Read.
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(int.MaxValue)]
    public async Task MergeConfiguration_Parse_rejects_out_of_range_maxDocumentBytes(int value)
    {
        var json =
            "{\"title\":\"t\",\"version\":\"1.0\",\"maxDocumentBytes\":"
            + value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"documents\":[]}";
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var ex = await Assert
            .That(() => MergeConfiguration.Parse(node, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(ex.Diagnostic.Location).IsEqualTo("/maxDocumentBytes");
    }

    [Test]
    [RunOn(OS.Linux | OS.MacOs)]
    public async Task FileDocumentSource_and_MergeConfiguration_refuse_non_regular_files()
    {
        // /dev/zero is a character device (not a regular file); MergeConfiguration.Load must
        // refuse it before opening (OEM0004), and PathScope.ResolveFile must refuse it as well.
        var configEx = await Assert
            .That(() => MergeConfiguration.Load("/dev/zero"))
            .Throws<MergeParseException>();
        await Assert.That(configEx!.Diagnostic.Code).IsEqualTo(OemCodes.UnreadableFile);

        var devDiagnostics = new List<MergeDiagnostic>();
        var resolvedDev = PathScope.ResolveFile("/dev/zero", ["/dev"], devDiagnostics, "dev-zero");
        await Assert.That(resolvedDev).IsNull();
        await Assert
            .That(devDiagnostics.Any(static d => d.Code == OemCodes.UnreadableFile))
            .IsTrue();

        // A FIFO with no writer would block open() forever if not rejected by stat/S_ISREG first.
        var dir = Path.Combine(
            AppContext.BaseDirectory,
            "non-regular-fifo-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        var fifo = Path.Combine(dir, "pipe.json");
        try
        {
            using (
                var proc = System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo("mkfifo", fifo)
                    {
                        UseShellExecute = false,
                    }
                )!
            )
            {
                proc.WaitForExit();
                await Assert.That(proc.ExitCode).IsEqualTo(0);
            }

            var resolveDiags = new List<MergeDiagnostic>();
            var resolvedFifo = PathScope.ResolveFile(fifo, [dir], resolveDiags, "fifo");
            await Assert.That(resolvedFifo).IsNull();
            await Assert
                .That(resolveDiags.Any(static d => d.Code == OemCodes.UnreadableFile))
                .IsTrue();

            var sourceDiags = new List<MergeDiagnostic>();
            var source = new FileDocumentSource([
                new FileDocumentItem
                {
                    ServiceId = "svc",
                    Kind = DocumentKindNames.OpenApi,
                    Path = fifo,
                },
            ]);
            var docs = source.Read(
                new MergeOptions
                {
                    Title = "t",
                    Version = "1.0.0",
                    AllowedRoots = [dir],
                },
                sourceDiags
            );
            await Assert.That(docs.Count).IsEqualTo(0);
            await Assert
                .That(sourceDiags.Single(static d => d.Code == OemCodes.UnreadableFile).Message)
                .Contains("pipe.json", StringComparison.Ordinal);

            var fifoConfigEx = await Assert
                .That(() => MergeConfiguration.Load(fifo))
                .Throws<MergeParseException>();
            await Assert.That(fifoConfigEx!.Diagnostic.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(fifoConfigEx.Diagnostic.Message)
                .Contains("is not a regular file", StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Test]
    public async Task PathScope_distinguishes_failed_check_from_non_regular_file()
    {
        var dir = Path.Combine(
            AppContext.BaseDirectory,
            "regular-check-" + Guid.NewGuid().ToString("N")
        );
        var subDir = Path.Combine(dir, "subdir");
        var regularFile = Path.Combine(dir, "doc.json");
        var missingFile = Path.Combine(dir, "missing.json");
        Directory.CreateDirectory(subDir);
        try
        {
            File.WriteAllText(regularFile, "{}");

            await Assert
                .That(PathScope.CheckRegularFile(regularFile))
                .IsEqualTo(RegularFileCheckStatus.RegularFile);
            await Assert
                .That(PathScope.CheckRegularFile(subDir))
                .IsEqualTo(RegularFileCheckStatus.NotRegularFile);
            await Assert
                .That(PathScope.CheckRegularFile(missingFile))
                .IsEqualTo(RegularFileCheckStatus.CheckFailed);

            var dirDiagnostics = new List<MergeDiagnostic>();
            var resolvedDir = PathScope.ResolveFile(subDir, [dir], dirDiagnostics, "dir-source");
            await Assert.That(resolvedDir).IsNull();
            var dirDiag = dirDiagnostics.Single(static d => d.Code == OemCodes.UnreadableFile);
            await Assert
                .That(dirDiag.Message)
                .Contains("is not a regular file", StringComparison.Ordinal);
            await Assert.That(dirDiag.Message.Contains(dir, StringComparison.Ordinal)).IsFalse();

            var loadDirEx = await Assert
                .That(() => MergeConfiguration.Load(subDir))
                .Throws<MergeParseException>();
            await Assert.That(loadDirEx!.Diagnostic.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(loadDirEx.Diagnostic.Message)
                .Contains("is not a regular file", StringComparison.Ordinal);

            var missingReadEx = await Assert
                .That(() =>
                    MergeConfiguration.ReadBoundedBytes(missingFile, 1024, "missing.json", "s")
                )
                .Throws<MergeParseException>();
            await Assert.That(missingReadEx!.Diagnostic.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(missingReadEx.Diagnostic.Message)
                .Contains("could not be inspected", StringComparison.Ordinal);
            await Assert
                .That(
                    missingReadEx.Diagnostic.Message.Contains(
                        "is not a regular file",
                        StringComparison.Ordinal
                    )
                )
                .IsFalse();
            await Assert
                .That(missingReadEx.Diagnostic.Message.Contains(dir, StringComparison.Ordinal))
                .IsFalse();

            var notRegularDiag = PathScope.CreateRegularFileFailureDiagnostic(
                RegularFileCheckStatus.NotRegularFile,
                "a.json",
                "svc"
            );
            var checkFailedDiag = PathScope.CreateRegularFileFailureDiagnostic(
                RegularFileCheckStatus.CheckFailed,
                "a.json",
                "svc"
            );
            var unsupportedDiag = PathScope.CreateRegularFileFailureDiagnostic(
                RegularFileCheckStatus.UnsupportedPlatform,
                "a.json",
                "svc"
            );
            await Assert.That(notRegularDiag.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert.That(checkFailedDiag.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert.That(unsupportedDiag.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(notRegularDiag.Message)
                .Contains("is not a regular file", StringComparison.Ordinal);
            await Assert
                .That(checkFailedDiag.Message)
                .Contains("could not be inspected", StringComparison.Ordinal);
            await Assert
                .That(unsupportedDiag.Message)
                .Contains("could not be verified on this platform", StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Test]
    public async Task PathScope_ToWindowsExtendedPath_normalizes_long_drive_and_unc_paths()
    {
        const string SHORT_DRIVE = @"C:\repo\doc.json";
        await Assert.That(PathScope.ToWindowsExtendedPath(SHORT_DRIVE)).IsEqualTo(SHORT_DRIVE);

        var longTail = new string('a', 260) + @"\doc.json";
        var longDrive = @"C:\" + longTail;
        await Assert
            .That(PathScope.ToWindowsExtendedPath(longDrive))
            .IsEqualTo(@"\\?\C:\" + longTail);

        var longDriveForward = "C:/" + new string('a', 260) + "/doc.json";
        await Assert
            .That(PathScope.ToWindowsExtendedPath(longDriveForward))
            .IsEqualTo(@"\\?\C:\" + longTail);

        var alreadyExtendedDrive = @"\\?\C:\" + longTail;
        await Assert
            .That(PathScope.ToWindowsExtendedPath(alreadyExtendedDrive))
            .IsEqualTo(alreadyExtendedDrive);

        var longUnc = @"\\fileserver\share\" + longTail;
        await Assert
            .That(PathScope.ToWindowsExtendedPath(longUnc))
            .IsEqualTo(@"\\?\UNC\fileserver\share\" + longTail);

        var longUncForward = "//fileserver/share/" + new string('a', 260) + "/doc.json";
        await Assert
            .That(PathScope.ToWindowsExtendedPath(longUncForward))
            .IsEqualTo(@"\\?\UNC\fileserver\share\" + longTail);

        var alreadyExtendedUnc = @"\\?\UNC\fileserver\share\" + longTail;
        await Assert
            .That(PathScope.ToWindowsExtendedPath(alreadyExtendedUnc))
            .IsEqualTo(alreadyExtendedUnc);

        var longDevice = @"\\.\pipe\" + new string('p', 260);
        await Assert.That(PathScope.ToWindowsExtendedPath(longDevice)).IsEqualTo(longDevice);

        var longRelative = @"relative\" + longTail;
        await Assert.That(PathScope.ToWindowsExtendedPath(longRelative)).IsEqualTo(longRelative);
    }

    [Test]
    public async Task PathScope_ResolveRegularFileCheckDispatch_maps_supported_and_unsupported_platforms()
    {
        var linuxX64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: true,
            isMacOs: false,
            Architecture.X64
        );
        await Assert.That(linuxX64.Kind).IsEqualTo(NativeStatKind.LinuxStat);
        await Assert.That(linuxX64.BufferSize).IsEqualTo(144);
        await Assert.That(linuxX64.ModeOffset).IsEqualTo(24);
        await Assert.That(linuxX64.ModeByteWidth).IsEqualTo(4);
        await Assert.That(linuxX64.LinuxXStatVersion).IsEqualTo(1);

        var linuxArm64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: true,
            isMacOs: false,
            Architecture.Arm64
        );
        await Assert.That(linuxArm64.Kind).IsEqualTo(NativeStatKind.LinuxStat);
        await Assert.That(linuxArm64.BufferSize).IsEqualTo(128);
        await Assert.That(linuxArm64.ModeOffset).IsEqualTo(16);
        await Assert.That(linuxArm64.ModeByteWidth).IsEqualTo(4);
        await Assert.That(linuxArm64.LinuxXStatVersion).IsEqualTo(0);

        var macArm64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: false,
            isMacOs: true,
            Architecture.Arm64
        );
        await Assert.That(macArm64.Kind).IsEqualTo(NativeStatKind.MacOsStat);
        await Assert.That(macArm64.BufferSize).IsEqualTo(144);
        await Assert.That(macArm64.ModeOffset).IsEqualTo(4);
        await Assert.That(macArm64.ModeByteWidth).IsEqualTo(2);

        var macX64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: false,
            isMacOs: true,
            Architecture.X64
        );
        await Assert.That(macX64.Kind).IsEqualTo(NativeStatKind.MacOsStatInode64);
        await Assert.That(macX64.BufferSize).IsEqualTo(144);
        await Assert.That(macX64.ModeOffset).IsEqualTo(4);
        await Assert.That(macX64.ModeByteWidth).IsEqualTo(2);

        var winX64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: true,
            isLinux: false,
            isMacOs: false,
            Architecture.X64
        );
        await Assert.That(winX64.Kind).IsEqualTo(NativeStatKind.WindowsHandle);
        await Assert.That(winX64.BufferSize).IsEqualTo(52);

        var winArm64 = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: true,
            isLinux: false,
            isMacOs: false,
            Architecture.Arm64
        );
        await Assert.That(winArm64.Kind).IsEqualTo(NativeStatKind.WindowsHandle);

        var unsupportedLinux = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: true,
            isMacOs: false,
            Architecture.S390x
        );
        await Assert.That(unsupportedLinux.Kind).IsEqualTo(NativeStatKind.None);

        var unsupportedMac = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: false,
            isMacOs: true,
            Architecture.X86
        );
        await Assert.That(unsupportedMac.Kind).IsEqualTo(NativeStatKind.None);

        var unsupportedOs = PathScope.ResolveRegularFileCheckDispatch(
            isWindows: false,
            isLinux: false,
            isMacOs: false,
            Architecture.X64
        );
        await Assert.That(unsupportedOs.Kind).IsEqualTo(NativeStatKind.None);

        foreach (var dispatch in new[] { linuxX64, linuxArm64, macArm64, macX64 })
        {
            var regularBuf = new byte[dispatch.BufferSize];
            WriteMode(regularBuf, dispatch, 0x81A4u);
            await Assert
                .That(PathScope.ClassifyUnixStatBuffer(regularBuf, dispatch))
                .IsEqualTo(RegularFileCheckStatus.RegularFile);

            foreach (var nonRegMode in new[] { 0x11A4u, 0x21B6u, 0x41EDu, 0xC1EDu })
            {
                var nonRegBuf = new byte[dispatch.BufferSize];
                WriteMode(nonRegBuf, dispatch, nonRegMode);
                await Assert
                    .That(PathScope.ClassifyUnixStatBuffer(nonRegBuf, dispatch))
                    .IsEqualTo(RegularFileCheckStatus.NotRegularFile);
            }
        }

        await Assert
            .That(PathScope.ClassifyUnixStatBuffer(new byte[144], unsupportedLinux))
            .IsEqualTo(RegularFileCheckStatus.UnsupportedPlatform);
        await Assert
            .That(PathScope.ClassifyUnixStatBuffer(new byte[16], linuxX64))
            .IsEqualTo(RegularFileCheckStatus.UnsupportedPlatform);

        static void WriteMode(byte[] buffer, RegularFileCheckDispatch dispatch, uint mode)
        {
            if (dispatch.ModeByteWidth == 2)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(
                    buffer.AsSpan(dispatch.ModeOffset, 2),
                    (ushort)mode
                );
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(
                    buffer.AsSpan(dispatch.ModeOffset, 4),
                    mode
                );
            }
        }
    }

    [Test]
    public async Task PathScope_WindowsProbeFileFlags_enforces_anonymous_sqos_and_backup_semantics()
    {
        var flags = PathScope.WindowsProbeFileFlags;
        // FILE_FLAG_BACKUP_SEMANTICS (0x02000000) | SECURITY_SQOS_PRESENT (0x00100000) | SECURITY_ANONYMOUS (0x00000000).
        await Assert.That(flags).IsEqualTo(0x02100000u);
    }

    // R11 Should #3, Should #4, Should #5 & Nit #4: Trailing JSON tokens refused, undefined enum
    // policies refused, maxDocumentBytes exact boundaries (1, 128 MiB, 128 MiB + 1), ReadBoundedBytes
    // boundary values (-1, 0, int.MaxValue), and MergeConfiguration.Load path non-disclosure.
    [Test]
    public async Task Round11_parser_config_and_bounded_reader_edge_cases()
    {
        // Trailing JSON tokens refused.
        foreach (var trailing in new[] { "{} 123", "{}{}" })
        {
            var trailingEx = await Assert
                .That(() => StrictJsonParser.Parse(trailing, MergeOptions.Default, "trail"))
                .Throws<MergeParseException>();
            await Assert.That(trailingEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
        }

        // Undefined numeric enum value refused in MergeConfiguration.Parse.
        var badPolicyNode = System.Text.Json.Nodes.JsonNode.Parse(
            """{"title":"t","version":"1.0","onSchemaConflict":"999","documents":[]}"""u8
        )!;
        var policyEx = await Assert
            .That(() => MergeConfiguration.Parse(badPolicyNode, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(policyEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);

        // Exact maxDocumentBytes boundaries: 1 and 128 MiB accepted; 128 MiB + 1 refused.
        var minCfg = MergeConfiguration.Parse(
            System.Text.Json.Nodes.JsonNode.Parse(
                """{"title":"t","version":"1.0","maxDocumentBytes":1,"documents":[]}"""u8
            )!,
            RepoRoot.Path,
            "merge.json"
        );
        await Assert.That(minCfg.Options.MaxDocumentBytes).IsEqualTo(1);

        var maxValidJson =
            "{\"title\":\"t\",\"version\":\"1.0\",\"maxDocumentBytes\":"
            + MergeConfiguration.MAX_DOCUMENT_BYTES.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
            + ",\"documents\":[]}";
        var maxCfg = MergeConfiguration.Parse(
            System.Text.Json.Nodes.JsonNode.Parse(maxValidJson)!,
            RepoRoot.Path,
            "merge.json"
        );
        await Assert
            .That(maxCfg.Options.MaxDocumentBytes)
            .IsEqualTo(MergeConfiguration.MAX_DOCUMENT_BYTES);

        var overMaxJson =
            "{\"title\":\"t\",\"version\":\"1.0\",\"maxDocumentBytes\":"
            + (MergeConfiguration.MAX_DOCUMENT_BYTES + 1).ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
            + ",\"documents\":[]}";
        var overMaxEx = await Assert
            .That(() =>
                MergeConfiguration.Parse(
                    System.Text.Json.Nodes.JsonNode.Parse(overMaxJson)!,
                    RepoRoot.Path,
                    "merge.json"
                )
            )
            .Throws<MergeParseException>();
        await Assert.That(overMaxEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);

        // MergeConfiguration.Load path non-disclosure + direct ReadBoundedBytes (-1, 0, int.MaxValue).
        var dir = Path.Combine(
            AppContext.BaseDirectory,
            "cfg-nodisclose-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        var missingPath = Path.Combine(dir, "nope.json");
        var smallPath = Path.Combine(dir, "small.json");
        try
        {
            var missingEx = await Assert
                .That(() => MergeConfiguration.Load(missingPath))
                .Throws<MergeParseException>();
            await Assert.That(missingEx!.Diagnostic.Code).IsEqualTo(OemCodes.MissingFile);
            await Assert
                .That(missingEx.Diagnostic.Message.Contains(dir, StringComparison.Ordinal))
                .IsFalse();
            await Assert
                .That(missingEx.Diagnostic.Message)
                .Contains("nope.json", StringComparison.Ordinal);

            File.WriteAllText(smallPath, "{}");
            var negEx = await Assert
                .That(() => MergeConfiguration.ReadBoundedBytes(smallPath, -1, "small.json", "s"))
                .Throws<MergeParseException>();
            await Assert.That(negEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);

            var zeroEx = await Assert
                .That(() => MergeConfiguration.ReadBoundedBytes(smallPath, 0, "small.json", "s"))
                .Throws<MergeParseException>();
            await Assert.That(zeroEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);

            var okBytes = MergeConfiguration.ReadBoundedBytes(
                smallPath,
                int.MaxValue,
                "small.json",
                "s"
            );
            await Assert.That(Encoding.UTF8.GetString(okBytes)).IsEqualTo("{}");
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    // R12 Quality Should #1, Security Should #1, Security Should #2 & Security Nit #2:
    // JSON null root refused across StrictJsonParser/MergeConfiguration.Load/FileDocumentSource,
    // lone surrogate & raw invalid UTF-8 mapped to OEM1004, exact enum names in ReadPolicy,
    // and bounded/escaped RefuseUnknown diagnostics.
    [Test]
    public async Task Round12_strict_json_utf8_surrogate_null_root_policy_and_unknown_key_checks()
    {
        // 1. JSON "null" root refused cleanly with OEM1004.
        var nullEx = await Assert
            .That(() => StrictJsonParser.Parse("null"u8, MergeOptions.Default, "null-root"))
            .Throws<MergeParseException>();
        await Assert.That(nullEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
        await Assert.That(nullEx.Diagnostic.Location).IsEqualTo("/");

        // 2. Lone surrogate \ud800 in JSON string value and JSON property key mapped to OEM1004.
        var valSurrogateEx = await Assert
            .That(() =>
                StrictJsonParser.Parse("""{"a":"\ud800"}"""u8, MergeOptions.Default, "val-sur")
            )
            .Throws<MergeParseException>();
        await Assert.That(valSurrogateEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
        await Assert.That(valSurrogateEx.Diagnostic.Location).IsEqualTo("/a");

        var keySurrogateEx = await Assert
            .That(() =>
                StrictJsonParser.Parse("""{"\ud800":"x"}"""u8, MergeOptions.Default, "key-sur")
            )
            .Throws<MergeParseException>();
        await Assert.That(keySurrogateEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
        await Assert.That(keySurrogateEx.Diagnostic.Location).IsEqualTo("/");

        // 3. Raw invalid UTF-8 bytes in JSON value and key mapped to OEM1004.
        var badUtf8Val = new byte[]
        {
            (byte)'{',
            (byte)'"',
            (byte)'a',
            (byte)'"',
            (byte)':',
            (byte)'"',
            0xFF,
            (byte)'"',
            (byte)'}',
        };
        var utf8ValEx = await Assert
            .That(() => StrictJsonParser.Parse(badUtf8Val, MergeOptions.Default, "bad-utf8-val"))
            .Throws<MergeParseException>();
        await Assert.That(utf8ValEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

        var badUtf8Key = new byte[]
        {
            (byte)'{',
            (byte)'"',
            0xFF,
            (byte)'"',
            (byte)':',
            (byte)'1',
            (byte)'}',
        };
        var utf8KeyEx = await Assert
            .That(() => StrictJsonParser.Parse(badUtf8Key, MergeOptions.Default, "bad-utf8-key"))
            .Throws<MergeParseException>();
        await Assert.That(utf8KeyEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

        // 4. MergeConfiguration.Load & FileDocumentSource.Read with "null", lone surrogate, and raw invalid UTF-8.
        var dir = Path.Combine(
            AppContext.BaseDirectory,
            "r12-parser-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        try
        {
            var nullFile = Path.Combine(dir, "null.json");
            File.WriteAllText(nullFile, "null");
            var cfgNullEx = await Assert
                .That(() => MergeConfiguration.Load(nullFile))
                .Throws<MergeParseException>();
            await Assert.That(cfgNullEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

            var fileSrcNull = new FileDocumentSource([
                new FileDocumentItem
                {
                    ServiceId = "svc",
                    Kind = DocumentKindNames.OpenApi,
                    Path = nullFile,
                },
            ]);
            var fileOpts = new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                AllowedRoots = [dir],
            };
            var fileDiags = new List<MergeDiagnostic>();
            var fileDocs = fileSrcNull.Read(fileOpts, fileDiags);
            await Assert.That(fileDocs.Count).IsEqualTo(0);
            await Assert.That(fileDiags.Any(static d => d.Code == OemCodes.InvalidJson)).IsTrue();

            var surFile = Path.Combine(dir, "surrogate.json");
            File.WriteAllText(surFile, """{"title":"\ud800","version":"1","documents":[]}""");
            var cfgSurEx = await Assert
                .That(() => MergeConfiguration.Load(surFile))
                .Throws<MergeParseException>();
            await Assert.That(cfgSurEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

            var utf8File = Path.Combine(dir, "badutf8.json");
            File.WriteAllBytes(utf8File, badUtf8Val);
            var cfgUtf8Ex = await Assert
                .That(() => MergeConfiguration.Load(utf8File))
                .Throws<MergeParseException>();
            await Assert.That(cfgUtf8Ex!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        // 5. Security Should #2: exact enum names only (refuse comma list, numeric, padded whitespace).
        foreach (var badPolicy in new[] { "Error, Prefix", "1", " prefix " })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(
                "{\"title\":\"t\",\"version\":\"1.0\",\"onSchemaConflict\":\""
                    + badPolicy
                    + "\",\"documents\":[]}"
            )!;
            var policyEx = await Assert
                .That(() => MergeConfiguration.Parse(node, RepoRoot.Path, "merge.json"))
                .Throws<MergeParseException>();
            await Assert.That(policyEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        }

        // 6. Security Nit #2: RefuseUnknown bounds and escapes unknown property keys.
        var evilProp = "bad\n\u202e" + new string('P', 200);
        var unknownObj = new System.Text.Json.Nodes.JsonObject
        {
            ["title"] = "t",
            ["version"] = "1.0",
            ["documents"] = new System.Text.Json.Nodes.JsonArray(),
            [evilProp] = "x",
        };
        var unkEx = await Assert
            .That(() => MergeConfiguration.Parse(unknownObj, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(unkEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(unkEx.Diagnostic.Location.Length).IsLessThan(120);
        await Assert.That(unkEx.Diagnostic.Location).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(unkEx.Diagnostic.Location).Contains("\\u202e", StringComparison.Ordinal);
        await Assert
            .That(unkEx.Diagnostic.Message.Contains('\n', StringComparison.Ordinal))
            .IsFalse();
        await Assert
            .That(unkEx.Diagnostic.Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(unkEx.Diagnostic.Message.Length).IsLessThan(160);

        // 7. Security Nit #1: HashingUtf8Buffer throws OutOfMemoryException past Array.MaxLength.
        using var hasher = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256
        );
        var hashBuf = new DeterministicJson.HashingUtf8Buffer(hasher);
        await Assert
            .That(() => hashBuf.GetSpan(Array.MaxLength + 1))
            .Throws<OutOfMemoryException>();

        // 8. Security Nit #4: OS-independent non-seekable Stream overflow check.
        using var nonSeekable = new NonSeekableRepeatingStream(1024);
        var streamEx = await Assert
            .That(() =>
                MergeConfiguration.ReadBoundedBytes(nonSeekable, 64, "stream.json", "stream")
            )
            .Throws<MergeParseException>();
        await Assert.That(streamEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
        await Assert.That(nonSeekable.BytesRead).IsLessThanOrEqualTo(65);
    }

    // R13 Security Nit #1: StrictJsonParser.Parse(string, ...) refuses raw UTF-16 lone surrogates
    // with OEM1004 and oversized strings with OEM1008 without UTF-8 replacement or over-allocation.
    [Test]
    public async Task Round13_strict_json_string_overload_surrogate_and_size_limit()
    {
        var rawSurrogateJson = string.Concat("{\"a\":\"", '\uD800', "\"}");
        var surrogateEx = await Assert
            .That(() => StrictJsonParser.Parse(rawSurrogateJson, MergeOptions.Default, "raw-utf16"))
            .Throws<MergeParseException>();
        await Assert.That(surrogateEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidJson);

        var tightOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 32,
        };
        var bigStr = new string('a', 100);
        var sizeEx = await Assert
            .That(() => StrictJsonParser.Parse(bigStr, tightOpts, "big-str"))
            .Throws<MergeParseException>();
        await Assert.That(sizeEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
    }

    // R14 Security Should S2, Quality Nit #2 & Security Nit N2:
    // StrictJsonParser multi-byte UTF-8 GetByteCount check, character vs byte wording,
    // InvariantCulture formatting under sv-SE, and NUL-byte filesystem path refusal in MergeConfiguration.
    [Test]
    [NotInParallel]
    public async Task Round14_strict_json_multibyte_utf8_invariant_culture_and_nul_config_paths()
    {
        var tightOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = 32,
        };

        // 20 CJK chars (<= 32 chars) = 60 UTF-8 bytes (> 32 bytes) -> OEM1008 reporting "60 bytes".
        var cjk = new string('\u4E2D', 20);
        var cjkEx = await Assert
            .That(() => StrictJsonParser.Parse(cjk, tightOpts, "cjk"))
            .Throws<MergeParseException>();
        await Assert.That(cjkEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
        await Assert.That(cjkEx.Diagnostic.Message).Contains("60 bytes", StringComparison.Ordinal);

        // 100 ASCII chars (> 32) -> OEM1008 reporting "characters" (not claiming 100 bytes).
        var asciiEx = await Assert
            .That(() => StrictJsonParser.Parse(new string('a', 100), tightOpts, "ascii"))
            .Throws<MergeParseException>();
        await Assert.That(asciiEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
        await Assert
            .That(asciiEx.Diagnostic.Message)
            .Contains("characters", StringComparison.Ordinal);

        // Negative MaxDocumentBytes under sv-SE culture formats ASCII "-1" (never U+2212).
        var negOpts = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxDocumentBytes = -1,
        };
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture =
                System.Globalization.CultureInfo.GetCultureInfo("sv-SE");
            var negSpanEx = await Assert
                .That(() => StrictJsonParser.Parse("{}"u8, negOpts, "neg-span"))
                .Throws<MergeParseException>();
            await Assert.That(negSpanEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
            await Assert
                .That(negSpanEx.Diagnostic.Message)
                .Contains("-1", StringComparison.Ordinal);
            await Assert
                .That(negSpanEx.Diagnostic.Message.Contains('\u2212', StringComparison.Ordinal))
                .IsFalse();

            var negStrEx = await Assert
                .That(() => StrictJsonParser.Parse(new string('{', 1) + "}", negOpts, "neg-str"))
                .Throws<MergeParseException>();
            await Assert.That(negStrEx!.Diagnostic.Code).IsEqualTo(OemCodes.DocumentTooLarge);
            await Assert.That(negStrEx.Diagnostic.Message).Contains("-1", StringComparison.Ordinal);
            await Assert
                .That(negStrEx.Diagnostic.Message.Contains('\u2212', StringComparison.Ordinal))
                .IsFalse();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
        }

        // Security Nit N2: NUL in documents[0].path and allowedRoots[0] -> OEM0003 (no ArgumentException).
        var nulPathNode = System.Text.Json.Nodes.JsonNode.Parse(
            """{"title":"t","version":"1.0","documents":[{"serviceId":"s","kind":"openapi","path":"a\u0000b"}]}"""u8
        )!;
        var nulPathEx = await Assert
            .That(() => MergeConfiguration.Parse(nulPathNode, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(nulPathEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(nulPathEx.Diagnostic.Message.Contains('\0', StringComparison.Ordinal))
            .IsFalse();

        var nulRootNode = System.Text.Json.Nodes.JsonNode.Parse(
            """{"title":"t","version":"1.0","allowedRoots":["a\u0000b"],"documents":[]}"""u8
        )!;
        var nulRootEx = await Assert
            .That(() => MergeConfiguration.Parse(nulRootNode, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(nulRootEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(nulRootEx.Diagnostic.Message.Contains('\0', StringComparison.Ordinal))
            .IsFalse();
    }

    // R15 Security Nit N1: MergeConfiguration.Load and MergeDriver.Run route configPath and
    // outputDirectory through ResolveConfiguredPath so NUL bytes produce OEM0003 / ExitIo
    // rather than an uncaught ArgumentException.
    [Test]
    public async Task Round15_merge_configuration_load_and_driver_refuse_nul_paths()
    {
        var loadEx = await Assert
            .That(() => MergeConfiguration.Load("merge\0.json"))
            .Throws<MergeParseException>();
        await Assert.That(loadEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(loadEx.Diagnostic.Message.Contains('\0', StringComparison.Ordinal))
            .IsFalse();

        using var cfgWriter = new StringWriter();
        var cfgExit = MergeDriver.Run("merge\0.json", "out", cfgWriter);
        await Assert.That(cfgExit).IsEqualTo(MergeDriver.ExitIo);
        var cfgOut = cfgWriter.ToString();
        await Assert.That(cfgOut).Contains(OemCodes.InvalidConfig, StringComparison.Ordinal);
        await Assert.That(cfgOut.Contains('\0', StringComparison.Ordinal)).IsFalse();

        var work = Path.Combine(
            AppContext.BaseDirectory,
            "driver-r15-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            var cfgPath = Path.Combine(work, "merge.json");
            File.WriteAllText(cfgPath, """{"title":"t","version":"1.0.0","documents":[]}""");
            using var outWriter = new StringWriter();
            var outExit = MergeDriver.Run(cfgPath, "out\0bad", outWriter);
            await Assert.That(outExit).IsEqualTo(MergeDriver.ExitIo);
            var outText = outWriter.ToString();
            await Assert.That(outText).Contains(OemCodes.InvalidConfig, StringComparison.Ordinal);
            await Assert.That(outText.Contains('\0', StringComparison.Ordinal)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R16 Quality Blocker #1, Security Should S2, Security Nit N2 & N3:
    // Relative baseDirectory is not doubled in AllowedRoots, IPv4-mapped IPv6 loopback/unspecified
    // and *.localhost are rejected by InjectedServerAddress.IsLoopback, MergeDriver bounds/defaults
    // config filename, and MergeSession.Write validates outputDirectory with OEM0003.
    [Test]
    public async Task Round16_relative_base_loopback_display_filename_and_session_write_nul()
    {
        // Quality Blocker #1: MergeConfiguration.Parse with relative "sub/proj" and omitted allowedRoots.
        var minimalCfg = System.Text.Json.Nodes.JsonNode.Parse(
            """{"title":"t","version":"1.0.0","documents":[]}"""u8
        )!;
        var parsedCfg = MergeConfiguration.Parse(minimalCfg, "sub/proj", "merge.json");
        await Assert
            .That(parsedCfg.Options.AllowedRoots!.Single())
            .IsEqualTo(Path.GetFullPath("sub/proj"));

        // Security Should S2: IPv4-mapped IPv6 loopback/unspecified and *.localhost rejected.
        string[] forbiddenServers =
        [
            "http://[::ffff:127.0.0.1]:8080",
            "http://[::ffff:0.0.0.0]:8080",
            "http://api.localhost:8080",
            "https://sub.api.localhost/v1",
        ];
        foreach (var bad in forbiddenServers)
        {
            await Assert.That(InjectedServerAddress.IsLoopback(bad)).IsTrue();
            await Assert.That(InjectedServerAddress.IsForbidden(bad)).IsTrue();

            var opts = new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = [bad],
            };
            var srvRes = new MergeEngine(opts).Merge([
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
                ),
            ]);
            await Assert.That(srvRes.Succeeded).IsFalse();
            await Assert
                .That(srvRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
                .IsTrue();

            var pathSrvRes = new MergeEngine(SampleDocuments.Options()).Merge([
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    $$"""
                    {
                      "openapi": "3.2.0",
                      "info": { "title": "a", "version": "1.0.0" },
                      "paths": {
                        "/items": {
                          "servers": [{ "url": "{{bad}}" }],
                          "get": { "operationId": "GetItems", "responses": { "200": { "description": "ok" } } }
                        }
                      }
                    }
                    """
                ),
            ]);
            await Assert.That(pathSrvRes.Succeeded).IsFalse();
            await Assert
                .That(
                    pathSrvRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback)
                )
                .IsTrue();
        }

        await Assert.That(InjectedServerAddress.IsLoopback("https://api.example.com")).IsFalse();

        // Security Nit N2: MergeConfiguration.DisplayFileName and MergeDriver bound long filenames and default "/" or NUL.
        var boundedName = MergeConfiguration.DisplayFileName(new string('a', 5_000) + ".json");
        await Assert.That(boundedName.Length).IsLessThanOrEqualTo(256);
        await Assert.That(boundedName.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(MergeConfiguration.DisplayFileName("/")).IsEqualTo("config");
        await Assert.That(MergeConfiguration.DisplayFileName("a\0b")).IsEqualTo("config");

        using var rootSw = new StringWriter();
        var rootExit = MergeDriver.Run("/", "out", rootSw);
        await Assert.That(rootExit).IsEqualTo(MergeDriver.ExitIo);
        await Assert.That(rootSw.ToString()).Contains("'config'", StringComparison.Ordinal);

        var longMissing = new string('a', 5_000) + ".json";
        using var longSw = new StringWriter();
        var longExit = MergeDriver.Run(longMissing, "out", longSw);
        await Assert.That(longExit).IsEqualTo(MergeDriver.ExitIo);
        await Assert.That(longSw.ToString().Length).IsLessThanOrEqualTo(512);

        // Security Nit N3: MergeSession.Write with NUL in outputDirectory throws MergeParseException(OEM0003).
        var validRes = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(validRes.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(validRes.WriteOpenApiUtf8())).IsTrue();
        var writeEx = await Assert
            .That(() => MergeSession.Write(validRes, "out\0bad"))
            .Throws<MergeParseException>();
        await Assert.That(writeEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(writeEx.Diagnostic.Message.Contains('\0', StringComparison.Ordinal))
            .IsFalse();
    }

    // R17 Security Should S4, Security Nit N2 & Security Nit N3:
    // IDN loopback normalization (U+3002 ideographic dot & fullwidth localhost), PathScope /
    // FileDocumentSource NUL path/root refusal with OEM0003, and whitespace destination normalization.
    [Test]
    public async Task Round17_idn_loopback_pathscope_nul_and_whitespace_destination()
    {
        // S4: IDN loopback hosts rejected by InjectedServerAddress.IsLoopback and MergeEngine.
        string[] idnLoopbacks =
        [
            "http://api\u3002localhost",
            "http://localhost\u3002",
            "http://\uff4c\uff4f\uff43\uff41\uff4c\uff48\uff4f\uff53\uff54",
        ];
        foreach (var bad in idnLoopbacks)
        {
            await Assert.That(InjectedServerAddress.IsLoopback(bad)).IsTrue();
            var res = new MergeEngine(
                new MergeOptions
                {
                    Title = "t",
                    Version = "1.0.0",
                    Servers = [bad],
                }
            ).Merge([
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
                ),
            ]);
            await Assert.That(res.Succeeded).IsFalse();
            await Assert
                .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.BakedLoopback))
                .IsTrue();
        }

        // N2: PathScope.ResolveFile / ResolveDirectory and FileDocumentSource.Read refuse NUL with OEM0003.
        var fileDiags = new List<MergeDiagnostic>();
        await Assert
            .That(PathScope.ResolveFile("a\0b", [RepoRoot.Path], fileDiags, "alpha"))
            .IsNull();
        await Assert.That(fileDiags.Any(static d => d.Code == OemCodes.InvalidConfig)).IsTrue();

        var dirDiags = new List<MergeDiagnostic>();
        await Assert
            .That(PathScope.ResolveDirectory("a\0b", [RepoRoot.Path], dirDiags, "alpha"))
            .IsNull();
        await Assert.That(dirDiags.Any(static d => d.Code == OemCodes.InvalidConfig)).IsTrue();

        var rootDiags = new List<MergeDiagnostic>();
        await Assert
            .That(
                PathScope.ResolveFile(
                    Path.Combine(RepoRoot.Path, "README.md"),
                    ["root\0bad"],
                    rootDiags,
                    "alpha"
                )
            )
            .IsNull();
        await Assert.That(rootDiags.Any(static d => d.Code == OemCodes.InvalidConfig)).IsTrue();

        var srcDiags = new List<MergeDiagnostic>();
        var src = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Path = "a\0b",
            },
        ]);
        var docs = src.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                AllowedRoots = [RepoRoot.Path],
            },
            srcDiags
        );
        await Assert.That(docs.Count).IsEqualTo(0);
        await Assert.That(srcDiags.Any(static d => d.Code == OemCodes.InvalidConfig)).IsTrue();

        // N3: Whitespace-only "destination" in merge.json normalizes to null.
        var cfgNode = System.Text.Json.Nodes.JsonNode.Parse(
            """{"title":"t","version":"1.0.0","documents":[{"serviceId":"alpha","kind":"openapi","path":"a.json","destination":"   "}]}"""u8
        )!;
        var parsed = MergeConfiguration.Parse(cfgNode, RepoRoot.Path, "merge.json");
        await Assert.That(parsed.Documents.Single().Destination).IsNull();
    }

    // R18 Security Should S4 & S5:
    // Backslash authority-confusion and userinfo rejected by InjectedServerAddress.IsLoopback,
    // userinfo redacted from OEM1117, whitespace MergeInput.Destination normalized to ServiceId,
    // dangling symlinks refused by PathScope.ResolveDirectory (OEM0001), and pre-existing output
    // file symlinks refused by MergeSession.Write (OEM0005) without touching victim files.
    [Test]
    public async Task Round18_authority_confusion_userinfo_dangling_symlinks_and_destination()
    {
        // S4a: Backslash authority confusion and userinfo rejected.
        string[] hostileUrls =
        [
            "http://127.0.0.1\\@example.com",
            "http://user:supersecret@example.com",
            "https://example.com\\path",
            "https://user@example.com/v1",
        ];
        foreach (var bad in hostileUrls)
        {
            await Assert.That(InjectedServerAddress.IsLoopback(bad)).IsTrue();
            await Assert.That(InjectedServerAddress.IsForbidden(bad)).IsTrue();
        }

        // S4b: OEM1117 never echoes embedded credentials from MergeOptions.Servers.
        var credRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = ["https://user:supersecret@example.com"],
            }
        ).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(credRes.Succeeded).IsFalse();
        var credDiag = credRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.BakedLoopback
        );
        await Assert.That(credDiag.SourceA).IsNull();
        await Assert
            .That(credDiag.Message.Contains("supersecret", StringComparison.Ordinal))
            .IsFalse();

        // S4c: Whitespace MergeInput.Destination normalizes to ServiceId for both OpenAPI and OpenTransport.
        var oaWs = new MergeInput
        {
            ServiceId = "alpha",
            Kind = DocumentKindNames.OpenApi,
            Destination = "   ",
            Document = (System.Text.Json.Nodes.JsonObject)
                System.Text.Json.Nodes.JsonNode.Parse(
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}"""u8
                )!,
        };
        var oaWsRes = new MergeEngine(SampleDocuments.Options()).Merge([oaWs]);
        await Assert.That(oaWsRes.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(oaWsRes.WriteOpenApiUtf8())).IsTrue();
        await Assert.That(oaWsRes.RouteTable!.Services.Single().Destination).IsEqualTo("alpha");

        var otWs = new MergeInput
        {
            ServiceId = "notes",
            Kind = DocumentKindNames.OpenTransport,
            Destination = " \t ",
            Document = SampleDocuments
                .Catalog("notes", "Note", mount: "notes/.well-known/ot")
                .Document,
        };
        var otWsRes = new MergeEngine(SampleDocuments.Options()).Merge([otWs]);
        await Assert.That(otWsRes.Succeeded).IsTrue();
        await Assert.That(otWsRes.RouteTable!.Services.Single().Destination).IsEqualTo("notes");

        // S5: Dangling absolute & relative symlinks rejected by PathScope.ResolveDirectory (OEM0001),
        // and pre-existing output-file symlink rejected by MergeSession.Write (OEM0005) without clobbering victim.
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "r18-symlink-" + Guid.NewGuid().ToString("N")
        );
        var project = Path.Combine(work, "proj");
        var outside = Path.Combine(work, "outside");
        Directory.CreateDirectory(project);
        Directory.CreateDirectory(outside);
        try
        {
            var absLink = Path.Combine(project, "abs-dangling");
            var relLink = Path.Combine(project, "rel-dangling");
            File.CreateSymbolicLink(absLink, Path.Combine(outside, "nonexistent-abs"));
            File.CreateSymbolicLink(relLink, "../outside/nonexistent-rel");

            var absDiags = new List<MergeDiagnostic>();
            await Assert
                .That(PathScope.ResolveDirectory(absLink, [project], absDiags, "alpha"))
                .IsNull();
            await Assert.That(absDiags.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();

            var relDiags = new List<MergeDiagnostic>();
            await Assert
                .That(PathScope.ResolveDirectory(relLink, [project], relDiags, "alpha"))
                .IsNull();
            await Assert.That(relDiags.Any(static d => d.Code == OemCodes.PathEscape)).IsTrue();

            var outDir = Path.Combine(project, "out");
            Directory.CreateDirectory(outDir);
            var victim = Path.Combine(outside, "victim.txt");
            File.WriteAllText(victim, "untouched");
            File.CreateSymbolicLink(Path.Combine(outDir, MergeSession.ReportFileName), victim);

            var writeEx = await Assert
                .That(() => MergeSession.Write(oaWsRes, outDir))
                .Throws<MergeParseException>();
            await Assert.That(writeEx!.Diagnostic.Code).IsEqualTo(OemCodes.WriteFailed);
            await Assert
                .That(writeEx.Diagnostic.Message.Contains(work, StringComparison.Ordinal))
                .IsFalse();
            await Assert.That(File.ReadAllText(victim)).IsEqualTo("untouched");
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R19 Security B1/S1, S2, S4, S6 & N3:
    // POSIX-realpath component walker (escaping intermediate symlink, dangling chain, .. crossing
    // symlinked parent, symlink loop, 41-hop chain -> OEM0001), atomic output write (no .tmp left,
    // symlink refused with OEM0005), control/interior-whitespace URL rejection + trimming + query/frag
    // redaction + SourceA==null on OEM1117, OEM1006 prototype pollution on MergeInput and custom
    // IApiDocumentKind Catalog, and whitespace Destination normalization for custom kinds.
    [Test]
    public async Task Round19_realpath_symlinks_atomic_write_controls_proto_and_custom_kind()
    {
        // B1/S1: Symlink traversal traps in PathScope.ResolveFile and ResolveDirectory.
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "r19-realpath-" + Guid.NewGuid().ToString("N")
        );
        var project = Path.Combine(work, "proj");
        var outside = Path.Combine(work, "outside");
        var outsideNested = Path.Combine(outside, "nested");
        Directory.CreateDirectory(project);
        Directory.CreateDirectory(outsideNested);
        try
        {
            // (a) esc -> outside, link -> esc/sub (dangling & existing) -> OEM0001.
            var esc = Path.Combine(project, "esc");
            File.CreateSymbolicLink(esc, outside);
            var linkDangling = Path.Combine(project, "link-dangling");
            File.CreateSymbolicLink(linkDangling, "esc/missing-sub");

            var d1 = new List<MergeDiagnostic>();
            await Assert
                .That(PathScope.ResolveDirectory(linkDangling, [project], d1, "alpha"))
                .IsNull();
            await Assert.That(d1.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            var d2 = new List<MergeDiagnostic>();
            await Assert.That(PathScope.ResolveFile(linkDangling, [project], d2, "alpha")).IsNull();
            await Assert.That(d2.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            var existingOutsideFile = Path.Combine(outside, "secret.json");
            File.WriteAllText(existingOutsideFile, "{}");
            var linkExisting = Path.Combine(project, "link-existing");
            File.CreateSymbolicLink(linkExisting, "esc/secret.json");
            var d3 = new List<MergeDiagnostic>();
            await Assert.That(PathScope.ResolveFile(linkExisting, [project], d3, "alpha")).IsNull();
            await Assert.That(d3.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            // (b) .. crossing a symlinked parent (both direct path and symlink target).
            var sublink = Path.Combine(project, "sublink");
            File.CreateSymbolicLink(sublink, outsideNested);
            var d4 = new List<MergeDiagnostic>();
            await Assert
                .That(
                    PathScope.ResolveFile(
                        Path.Combine(sublink, "..", "secret.json"),
                        [project],
                        d4,
                        "alpha"
                    )
                )
                .IsNull();
            await Assert.That(d4.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            var viaTargetDotDot = Path.Combine(project, "via-dotdot");
            File.CreateSymbolicLink(viaTargetDotDot, "sublink/../secret.json");
            var d5 = new List<MergeDiagnostic>();
            await Assert
                .That(PathScope.ResolveFile(viaTargetDotDot, [project], d5, "alpha"))
                .IsNull();
            await Assert.That(d5.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            // (c) Symlink loop -> OEM0001.
            var loopA = Path.Combine(project, "loop-a");
            var loopB = Path.Combine(project, "loop-b");
            File.CreateSymbolicLink(loopA, "loop-b");
            File.CreateSymbolicLink(loopB, "loop-a");
            var d6 = new List<MergeDiagnostic>();
            await Assert.That(PathScope.ResolveDirectory(loopA, [project], d6, "alpha")).IsNull();
            await Assert.That(d6.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            // (d) 41-hop symlink chain inside project -> OEM0001.
            var chainLeaf = Path.Combine(project, "chain-leaf.json");
            File.WriteAllText(chainLeaf, "{}");
            var prevTarget = "chain-leaf.json";
            for (var i = 1; i <= 41; i++)
            {
                var hopName =
                    "hop-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                File.CreateSymbolicLink(Path.Combine(project, hopName), prevTarget);
                prevTarget = hopName;
            }

            var d7 = new List<MergeDiagnostic>();
            await Assert
                .That(
                    PathScope.ResolveFile(Path.Combine(project, prevTarget), [project], d7, "alpha")
                )
                .IsNull();
            await Assert.That(d7.Any(static x => x.Code == OemCodes.PathEscape)).IsTrue();

            // S2: Clean atomic write leaves zero .tmp files; pre-existing openapi.json symlink fails OEM0005.
            var okRes = new MergeEngine(SampleDocuments.Options()).Merge([
                SampleDocuments.FromJson(
                    "alpha",
                    DocumentKindNames.OpenApi,
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
                ),
            ]);
            await Assert.That(okRes.Succeeded).IsTrue();
            await Assert.That(SchemaFiles.OpenApi32().IsValid(okRes.WriteOpenApiUtf8())).IsTrue();

            var cleanOut = Path.Combine(project, "clean-out");
            MergeSession.Write(okRes, cleanOut);
            await Assert.That(Directory.GetFiles(cleanOut, "*.tmp").Length).IsEqualTo(0);
            await Assert
                .That(File.Exists(Path.Combine(cleanOut, MergeSession.OpenApiFileName)))
                .IsTrue();

            var linkOut = Path.Combine(project, "link-out");
            Directory.CreateDirectory(linkOut);
            var victim = Path.Combine(outside, "victim-oa.json");
            File.WriteAllText(victim, "untouched");
            File.CreateSymbolicLink(Path.Combine(linkOut, MergeSession.OpenApiFileName), victim);
            var symEx = await Assert
                .That(() => MergeSession.Write(okRes, linkOut))
                .Throws<MergeParseException>();
            await Assert.That(symEx!.Diagnostic.Code).IsEqualTo(OemCodes.WriteFailed);
            await Assert.That(File.ReadAllText(victim)).IsEqualTo("untouched");
            await Assert.That(Directory.GetFiles(linkOut, "*.tmp").Length).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }

        // S4: Control chars, interior whitespace, trimmed servers, SourceA==null on OEM1117, ?/# redaction on OEM1112.
        string[] controlAndSpaceUrls =
        [
            "https://example.com/a\r\nb",
            "https://example.com/a\tb",
            "https://example.com /v1",
            "https://example.com\n/v1",
            "\nhttps://example.com",
        ];
        foreach (var bad in controlAndSpaceUrls)
        {
            await Assert.That(InjectedServerAddress.IsLoopback(bad)).IsTrue();
        }

        var trimmedOptsRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = ["  https://api.example.test  "],
            }
        ).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(trimmedOptsRes.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(trimmedOptsRes.WriteOpenApiUtf8()))
            .IsTrue();
        await Assert
            .That(trimmedOptsRes.OpenApi!["servers"]![0]!["url"]!.GetValue<string>())
            .IsEqualTo("https://api.example.test");

        var redactOptsRes = new MergeEngine(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                Servers = ["https://127.0.0.1/my-secret-path"],
            }
        ).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(redactOptsRes.Succeeded).IsFalse();
        var redactDiag = redactOptsRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.BakedLoopback
        );
        await Assert.That(redactDiag.SourceA).IsNull();
        await Assert
            .That(redactDiag.Message.Contains("my-secret-path", StringComparison.Ordinal))
            .IsFalse();

        var paddedLoopbackRes = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"servers":[{"url":"  http://127.0.0.1:8080  "}],"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}"""
            ),
        ]);
        await Assert.That(paddedLoopbackRes.Succeeded).IsFalse();
        await Assert
            .That(
                paddedLoopbackRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.BakedLoopback
                )
            )
            .IsTrue();

        var queryRedactRes = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.FromJson(
                "alpha",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{"/a":{"servers":[{"url":"  https://api.example.test/v1?api_key=topsecret#frag  "}],"get":{"operationId":"GetA","responses":{"200":{"description":"ok"}}}}}}"""
            ),
        ]);
        await Assert.That(queryRedactRes.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(queryRedactRes.WriteOpenApiUtf8()))
            .IsTrue();
        var keptDiag = queryRedactRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.AbsoluteServerKept
        );
        await Assert
            .That(keptDiag.Message.Contains("topsecret", StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(keptDiag.Message.Contains("frag", StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(
                queryRedactRes.OpenApi!["paths"]!["/alpha/a"]!["servers"]![0]![
                    "url"
                ]!.GetValue<string>()
            )
            .IsEqualTo("https://api.example.test/v1?api_key=topsecret#frag");

        // S6: Prototype pollution key __proto__ rejected on direct MergeInput and custom IApiDocumentKind Catalog.
        var protoDoc = new System.Text.Json.Nodes.JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = "a",
                ["version"] = "1.0.0",
                ["__proto__"] = "evil",
            },
            ["paths"] = new System.Text.Json.Nodes.JsonObject(),
        };
        var protoRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Document = protoDoc,
            },
        ]);
        await Assert.That(protoRes.Succeeded).IsFalse();
        await Assert
            .That(
                protoRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        var protoCatalog = (System.Text.Json.Nodes.JsonObject)
            SampleDocuments
                .Catalog("notes", "Note", mount: "notes/.well-known/ot")
                .Document.DeepClone();
        protoCatalog["info"]!["__proto__"] = "evil";
        var customProtoEngine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new CustomCatalogPlugin(protoCatalog, destination: "notes")]
        );
        var customProtoRes = customProtoEngine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "notes",
                    Kind = "custom-cat",
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
            ])
        );
        await Assert.That(customProtoRes.Succeeded).IsFalse();
        await Assert
            .That(
                customProtoRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        // N3: Custom IApiDocumentKind returning whitespace-only Destination normalizes to ServiceId.
        var cleanCatalog = (System.Text.Json.Nodes.JsonObject)
            SampleDocuments
                .Catalog("notes", "Note", mount: "notes/.well-known/ot")
                .Document.DeepClone();
        var customWsEngine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new CustomCatalogPlugin(cleanCatalog, destination: "   ")]
        );
        var customWsRes = customWsEngine.Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "notes",
                    Kind = "custom-cat",
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
            ])
        );
        await Assert.That(customWsRes.Succeeded).IsTrue();
        await Assert.That(customWsRes.RouteTable!.Services.Single().Destination).IsEqualTo("notes");
    }

    private sealed class CustomCatalogPlugin(
        System.Text.Json.Nodes.JsonObject catalog,
        string destination
    ) : IApiDocumentKind
    {
        public string Kind => "custom-cat";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                Catalog = catalog,
                MountPrefix = "/" + source.ServiceId,
                Destination = destination,
                StripPrefix = true,
                Diagnostics = [],
            };
    }

    [Test]
    public async Task Round20_prototype_pollution_catalog_source_custom_kind_and_yarp()
    {
        // S3: Direct OpenTransportDocumentKind.Normalize rejects nested __proto__ with OEM1006.
        var directCat = new OpenEndpoints.Merge.Catalog.OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenTransport,
                Root = new System.Text.Json.Nodes.JsonObject
                {
                    ["format"] = "1.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                        ["__proto__"] = "evil",
                    },
                    ["types"] = new System.Text.Json.Nodes.JsonArray(),
                    ["services"] = new System.Text.Json.Nodes.JsonArray(),
                },
            },
            MergeOptions.Default
        );
        await Assert
            .That(directCat.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();
        await Assert.That(directCat.Catalog).IsNull();

        // N2: MergeEngine.Merge(IApiDocumentSource) rejects Root containing __proto__ with OEM1006.
        var srcRes = new MergeEngine(SampleDocuments.Options()).Merge(
            new InlineSource([
                new SourceDocument
                {
                    ServiceId = "alpha",
                    Kind = DocumentKindNames.OpenApi,
                    Root = new System.Text.Json.Nodes.JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new System.Text.Json.Nodes.JsonObject
                        {
                            ["title"] = "a",
                            ["version"] = "1.0.0",
                            ["__proto__"] = "evil",
                        },
                        ["paths"] = new System.Text.Json.Nodes.JsonObject(),
                    },
                },
            ])
        );
        await Assert.That(srcRes.Succeeded).IsFalse();
        await Assert
            .That(
                srcRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey)
            )
            .IsTrue();

        // N2: Custom IApiDocumentKind returning OpenApi containing __proto__ -> OEM1006.
        var customOpenApiRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds:
            [
                new CustomOpenApiPlugin(
                    new System.Text.Json.Nodes.JsonObject
                    {
                        ["openapi"] = "3.2.0",
                        ["info"] = new System.Text.Json.Nodes.JsonObject
                        {
                            ["title"] = "a",
                            ["version"] = "1.0.0",
                            ["__proto__"] = "evil",
                        },
                        ["paths"] = new System.Text.Json.Nodes.JsonObject(),
                    }
                ),
            ]
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "custom-oa",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(customOpenApiRes.Succeeded).IsFalse();
        await Assert
            .That(
                customOpenApiRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        // N1: ServiceId or Destination matching prototype-pollution keys -> OEM1006 in MergeEngine.
        var protoSvcIdRes = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.FromJson(
                "__proto__",
                DocumentKindNames.OpenApi,
                """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            ),
        ]);
        await Assert.That(protoSvcIdRes.Succeeded).IsFalse();
        await Assert
            .That(
                protoSvcIdRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        var protoDestRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenApi,
                Destination = "constructor",
                Document = StrictJsonParser.Parse(
                    """{"openapi":"3.2.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""u8,
                    MergeOptions.Default,
                    "alpha"
                ),
            },
        ]);
        await Assert.That(protoDestRes.Succeeded).IsFalse();
        await Assert
            .That(
                protoDestRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        // N1: YarpConfigRenderer.Render throws ArgumentException on prototype-pollution Destination or Service.
        var badDestTable = new OpenEndpoints.Merge.Routing.RouteTable
        {
            Services =
            [
                new OpenEndpoints.Merge.Routing.RouteServiceEntry
                {
                    Service = "alpha",
                    Destination = "__proto__",
                    Prefix = "/alpha",
                    StripPrefix = true,
                },
            ],
            Routes = [],
        };
        await Assert
            .That(() => OpenEndpoints.Merge.Yarp.YarpConfigRenderer.Render(badDestTable))
            .Throws<ArgumentException>();

        var badSvcTable = new OpenEndpoints.Merge.Routing.RouteTable
        {
            Services =
            [
                new OpenEndpoints.Merge.Routing.RouteServiceEntry
                {
                    Service = "constructor",
                    Destination = "alpha",
                    Prefix = "/alpha",
                    StripPrefix = true,
                },
            ],
            Routes = [],
        };
        await Assert
            .That(() => OpenEndpoints.Merge.Yarp.YarpConfigRenderer.Render(badSvcTable))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Round21_direct_kinds_unmasked_catalog_proto_and_custom_kind_mutations()
    {
        // N2: Direct OpenApiDocumentKind.Normalize rejects ServiceId / Destination matching prototype-pollution keys.
        var validOa = new System.Text.Json.Nodes.JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = "a",
                ["version"] = "1.0.0",
            },
            ["paths"] = new System.Text.Json.Nodes.JsonObject(),
        };
        var oaKind = new OpenEndpoints.Merge.OpenApi.OpenApiDocumentKind();
        var oaBadSvc = oaKind.Normalize(
            new SourceDocument
            {
                ServiceId = "__proto__",
                Kind = DocumentKindNames.OpenApi,
                Root = (System.Text.Json.Nodes.JsonObject)JsonTree.Clone(validOa)!,
            },
            MergeOptions.Default
        );
        await Assert.That(oaBadSvc.OpenApi).IsNull();
        await Assert
            .That(oaBadSvc.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        var oaBadDest = oaKind.Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Destination = "constructor",
                Kind = DocumentKindNames.OpenApi,
                Root = (System.Text.Json.Nodes.JsonObject)JsonTree.Clone(validOa)!,
            },
            MergeOptions.Default
        );
        await Assert.That(oaBadDest.OpenApi).IsNull();
        await Assert
            .That(oaBadDest.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        // N2: Direct OpenTransportDocumentKind.Normalize rejects ServiceId / Destination prototype-pollution keys
        // AND does not mask OEM1006 when CatalogSchema.Check also emits OEM1120.
        var validCat = new System.Text.Json.Nodes.JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = "a",
                ["version"] = "1.0.0",
            },
            ["types"] = new System.Text.Json.Nodes.JsonArray(),
            ["services"] = new System.Text.Json.Nodes.JsonArray(),
        };
        var otKind = new OpenEndpoints.Merge.Catalog.OpenTransportDocumentKind();
        var otBadSvc = otKind.Normalize(
            new SourceDocument
            {
                ServiceId = "__proto__",
                Kind = DocumentKindNames.OpenTransport,
                Root = (System.Text.Json.Nodes.JsonObject)JsonTree.Clone(validCat)!,
            },
            MergeOptions.Default
        );
        await Assert.That(otBadSvc.Catalog).IsNull();
        await Assert
            .That(otBadSvc.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        var otBadDest = otKind.Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Destination = "prototype",
                Kind = DocumentKindNames.OpenTransport,
                Root = (System.Text.Json.Nodes.JsonObject)JsonTree.Clone(validCat)!,
            },
            MergeOptions.Default
        );
        await Assert.That(otBadDest.Catalog).IsNull();
        await Assert
            .That(otBadDest.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        var unmaskedCat = otKind.Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenTransport,
                Root = new System.Text.Json.Nodes.JsonObject
                {
                    ["format"] = "1.0",
                    ["unknownTopKey"] = 1,
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                        ["__proto__"] = "evil",
                    },
                    ["types"] = new System.Text.Json.Nodes.JsonArray(),
                    ["services"] = new System.Text.Json.Nodes.JsonArray(),
                },
            },
            MergeOptions.Default
        );
        await Assert.That(unmaskedCat.Catalog).IsNull();
        await Assert
            .That(unmaskedCat.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();
        await Assert
            .That(unmaskedCat.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        // N3: Custom IApiDocumentKind mutating result.ServiceId or result.Destination to __proto__/constructor -> OEM1006.
        var mutSvcRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new MutatingIdentityPlugin("__proto__", "safe-dest")]
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "mut-id",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(mutSvcRes.Succeeded).IsFalse();
        await Assert
            .That(
                mutSvcRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        var mutDestRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new MutatingIdentityPlugin("alpha", "constructor")]
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "mut-id",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(mutDestRes.Succeeded).IsFalse();
        await Assert
            .That(
                mutDestRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Round22_plugin_diagnostics_direct_source_bounds_and_unmasked_catalog_proto()
    {
        var hugeSvc = "svc-" + new string('x', 500);

        // Q-S1/S3: Direct CheckFormat (OEM1106), RouteHints (OEM1004), and FileDocumentSource (OEM0002) bound SourceA.
        var badFmt = OpenEndpoints.Merge.Catalog.OpenTransportDocumentKind.CheckFormat(
            new System.Text.Json.Nodes.JsonObject { ["format"] = "2.0" },
            hugeSvc
        );
        await Assert.That(badFmt).IsNotNull();
        await Assert.That(badFmt!.SourceA!.Length).IsLessThanOrEqualTo(259);

        var hintDiags = new List<MergeDiagnostic>();
        OpenEndpoints.Merge.Routing.RouteHints.CheckValues(
            new OpenEndpoints.Merge.Routing.RouteHints { RequestMicroseconds = -1 },
            "/routeHints",
            hugeSvc,
            OemCodes.InvalidConfig,
            hintDiags
        );
        await Assert.That(hintDiags.Count).IsEqualTo(1);
        await Assert.That(hintDiags[0].SourceA!.Length).IsLessThanOrEqualTo(259);

        var fileDiags = new List<MergeDiagnostic>();
        var fileSrc = new FileDocumentSource([
            new FileDocumentItem
            {
                ServiceId = hugeSvc,
                Kind = DocumentKindNames.OpenApi,
                Path = Path.Combine(RepoRoot.Path, "does-not-exist-r22.json"),
            },
        ]);
        _ = fileSrc.Read(
            new MergeOptions
            {
                Title = "t",
                Version = "1.0.0",
                AllowedRoots = [RepoRoot.Path],
            },
            fileDiags
        );
        await Assert.That(fileDiags.Count).IsEqualTo(1);
        await Assert.That(fileDiags[0].Code).IsEqualTo(OemCodes.MissingFile);
        await Assert.That(fileDiags[0].SourceA!.Length).IsLessThanOrEqualTo(259);

        // Q-S1/S3: Plugin diagnostics (IApiDocumentSource / IApiDocumentKind / IOpenApiDocumentValidator)
        // and MergeReport.ToJson() bound Location, SourceA, and SourceB <= 259 with control chars escaped.
        var evilLoc = "/" + new string('\n', 300);
        var evilSource = new string('\u202e', 300);
        var pluginRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NoisyPluginKind(evilLoc, evilSource)],
            validator: new NoisyValidator(evilLoc, evilSource)
        ).Merge(new NoisyDocumentSource(evilLoc, evilSource));
        await Assert.That(pluginRes.Succeeded).IsFalse();
        foreach (var d in pluginRes.Report.Diagnostics)
        {
            await Assert.That(d.Location.Length).IsLessThanOrEqualTo(259);
            await Assert.That(d.Location.Contains('\n', StringComparison.Ordinal)).IsFalse();
            if (d.SourceA is not null)
            {
                await Assert.That(d.SourceA.Length).IsLessThanOrEqualTo(259);
            }

            if (d.SourceB is not null)
            {
                await Assert.That(d.SourceB.Length).IsLessThanOrEqualTo(259);
            }
        }

        var directReport = new MergeReport
        {
            Diagnostics =
            [
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    evilLoc,
                    "msg",
                    evilSource,
                    evilSource
                ),
            ],
            EntityLinks = [],
            PathCounts = new Dictionary<string, int>(StringComparer.Ordinal),
            AppliedPolicies = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        var reportJson = directReport.ToJson();
        var diagObj = reportJson["diagnostics"]![0]!.AsObject();
        await Assert.That(diagObj["location"]!.GetValue<string>().Length).IsLessThanOrEqualTo(259);
        await Assert
            .That(diagObj["location"]!.GetValue<string>().Contains('\n', StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(diagObj["sourceA"]!.GetValue<string>().Length).IsLessThanOrEqualTo(259);
        await Assert.That(diagObj["sourceB"]!.GetValue<string>().Length).IsLessThanOrEqualTo(259);

        // Preserve already-bounded 258-char "..."-ended Location/SourceA/SourceB without "...." double truncation.
        var bounded258 = "/" + new string('p', 254) + "...";
        var boundedSrc258 = new string('s', 255) + "...";
        var preserveReport = new MergeReport
        {
            Diagnostics =
            [
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    bounded258,
                    "msg",
                    boundedSrc258,
                    boundedSrc258
                ),
            ],
            EntityLinks = [],
            PathCounts = new Dictionary<string, int>(StringComparer.Ordinal),
            AppliedPolicies = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        var preserveObj = preserveReport.ToJson()["diagnostics"]![0]!.AsObject();
        await Assert.That(preserveObj["location"]!.GetValue<string>()).IsEqualTo(bounded258);
        await Assert.That(preserveObj["sourceA"]!.GetValue<string>()).IsEqualTo(boundedSrc258);
        await Assert.That(preserveObj["sourceB"]!.GetValue<string>()).IsEqualTo(boundedSrc258);

        // N2: Concurrent OEM1106 + OEM1006, and concurrent OEM1120 + double.NaN + OEM1006 in OpenTransportDocumentKind.Normalize.
        var otKind = new OpenEndpoints.Merge.Catalog.OpenTransportDocumentKind();
        var badFmtProto = otKind.Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenTransport,
                Root = new System.Text.Json.Nodes.JsonObject
                {
                    ["format"] = "2.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                        ["__proto__"] = "evil",
                    },
                    ["types"] = new System.Text.Json.Nodes.JsonArray(),
                    ["services"] = new System.Text.Json.Nodes.JsonArray(),
                },
            },
            MergeOptions.Default
        );
        await Assert.That(badFmtProto.Catalog).IsNull();
        await Assert
            .That(badFmtProto.Diagnostics.Any(static d => d.Code == OemCodes.CatalogFormat))
            .IsTrue();
        await Assert
            .That(badFmtProto.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();

        // LIFO stack pops last-added property first, so place double.NaN AFTER info to ensure
        // NonScalarValue is visited before __proto__ and does NOT mask OEM1006.
        var nanAndProto = otKind.Normalize(
            new SourceDocument
            {
                ServiceId = "alpha",
                Kind = DocumentKindNames.OpenTransport,
                Root = new System.Text.Json.Nodes.JsonObject
                {
                    ["format"] = "1.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                        ["__proto__"] = "evil",
                    },
                    ["types"] = new System.Text.Json.Nodes.JsonArray(),
                    ["services"] = new System.Text.Json.Nodes.JsonArray(),
                    ["unknownTop"] = System.Text.Json.Nodes.JsonValue.Create(double.NaN),
                },
            },
            MergeOptions.Default
        );
        await Assert.That(nanAndProto.Catalog).IsNull();
        await Assert
            .That(nanAndProto.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();
        await Assert
            .That(nanAndProto.Diagnostics.Any(static d => d.Code == OemCodes.PrototypePollutionKey))
            .IsTrue();
    }

    // R23 Security Should #2, Quality Should #1, Security Should #3, Quality Should #2:
    // NormalizeBounded enforces strict +3 slack only for "..."-ended values and maxLength >= 0;
    // MergeEngine and MergeReport.ToJson() bound/escape plugin Code, Message, and Diff while
    // preserving intentional '\n' line breaks in Diff and 258-char "..."-ended SourceA values.
    [Test]
    public async Task Round23_normalize_bounded_strictness_and_plugin_code_message_diff_bounds()
    {
        // Strict NormalizeBounded lengths 257-259 (without vs with "...") and maxLength = 0 / < 0.
        foreach (var len in new[] { 257, 258, 259 })
        {
            var raw = new string('a', len);
            var normalizedRaw = DiagnosticText.NormalizeBounded(raw, 256);
            await Assert.That(normalizedRaw).IsEqualTo(new string('a', 256) + "...");

            var ellipsis = new string('a', len - 3) + "...";
            var normalizedEllipsis = DiagnosticText.NormalizeBounded(ellipsis, 256);
            await Assert.That(normalizedEllipsis).IsEqualTo(ellipsis);
        }

        await Assert
            .That(DiagnosticText.NormalizeBounded(new string('a', 257) + "...", 256))
            .IsEqualTo(new string('a', 256) + "...");
        await Assert.That(DiagnosticText.NormalizeBounded("", 0)).IsEqualTo("");
        await Assert.That(DiagnosticText.NormalizeBounded("...", 0)).IsEqualTo("...");
        await Assert.That(DiagnosticText.NormalizeBounded("abc", 0)).IsEqualTo("...");
        await Assert.That(DiagnosticText.NormalizeBounded("a", -1)).IsEqualTo("...");

        // 258-char "..."-ended SourceA passes through MergeEngine and MergeReport.ToJson() intact.
        var src258 = new string('s', 255) + "...";
        var preserveEngineRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NoisyPluginKind("/" + new string('p', 254) + "...", src258)],
            validator: new NoisyValidator("/" + new string('v', 254) + "...", src258)
        ).Merge(new NoisyDocumentSource("/" + new string('d', 254) + "...", src258));
        await Assert.That(preserveEngineRes.Succeeded).IsFalse();
        foreach (var d in preserveEngineRes.Report.Diagnostics)
        {
            await Assert.That(d.SourceA).IsEqualTo(src258);
            await Assert.That(d.SourceB).IsEqualTo(src258);
            await Assert.That(d.Location.Length).IsEqualTo(258);
            await Assert.That(d.Location.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(d.Location.EndsWith("....", StringComparison.Ordinal)).IsFalse();
        }

        // Hostile plugin Code, Message, and Diff are bounded and escaped in MergeEngine and MergeReport.ToJson().
        var evilCode = new string('C', 80) + "\r\n\u202e";
        var evilMsg = new string('M', 2200) + "\n\u202e";
        var evilLongDiff = "A: " + new string('x', 100) + "\nB: " + new string('y', 2200);
        var evilCtrlDiff = "A: ok\nB: bad\r\t\u202e";

        var hostilePluginRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new HostileFieldsPluginKind(evilCode, evilMsg, evilCtrlDiff)],
            validator: new HostileFieldsValidator(evilCode, evilMsg, evilLongDiff)
        ).Merge(new HostileFieldsDocumentSource(evilCode, evilMsg, evilLongDiff));
        await Assert.That(hostilePluginRes.Succeeded).IsFalse();
        await Assert.That(hostilePluginRes.Report.Diagnostics.Count).IsEqualTo(3);

        foreach (var d in hostilePluginRes.Report.Diagnostics)
        {
            await Assert.That(d.Code.Length).IsLessThanOrEqualTo(67);
            await Assert.That(d.Code.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(d.Code.Contains('\r', StringComparison.Ordinal)).IsFalse();
            await Assert.That(d.Code.Contains('\n', StringComparison.Ordinal)).IsFalse();
            await Assert.That(d.Code.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

            await Assert.That(d.Message.Length).IsLessThanOrEqualTo(2051);
            await Assert.That(d.Message.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(d.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
            await Assert.That(d.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

            await Assert.That(d.Diff).IsNotNull();
            await Assert.That(d.Diff!.Length).IsLessThanOrEqualTo(2051);
            await Assert.That(d.Diff.Contains('\n', StringComparison.Ordinal)).IsTrue();
            await Assert.That(d.Diff.Contains('\r', StringComparison.Ordinal)).IsFalse();
            await Assert.That(d.Diff.Contains('\t', StringComparison.Ordinal)).IsFalse();
            await Assert.That(d.Diff.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        }

        var ctrlDiag = hostilePluginRes.Report.Diagnostics.Single(static d =>
            d.Diff!.Contains("\\u000d", StringComparison.Ordinal)
        );
        await Assert.That(ctrlDiag.Diff).IsEqualTo("A: ok\nB: bad\\u000d\\u0009\\u202e");

        // Direct MergeReport.ToJson() mirrors the exact same bounds and escaping on Code, Message, and Diff.
        var directHostileReport = new MergeReport
        {
            Diagnostics =
            [
                new MergeDiagnostic(
                    evilCode,
                    MergeSeverity.Error,
                    "/",
                    evilMsg,
                    Diff: evilLongDiff
                ),
                new MergeDiagnostic("OK", MergeSeverity.Warning, "/", "ok", Diff: evilCtrlDiff),
            ],
            EntityLinks = [],
            PathCounts = new Dictionary<string, int>(StringComparer.Ordinal),
            AppliedPolicies = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        var directArr = directHostileReport.ToJson()["diagnostics"]!.AsArray();
        var longJson = directArr[0]!.AsObject();
        await Assert.That(longJson["code"]!.GetValue<string>().Length).IsLessThanOrEqualTo(67);
        await Assert
            .That(longJson["code"]!.GetValue<string>().EndsWith("...", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(longJson["message"]!.GetValue<string>().Length).IsLessThanOrEqualTo(2051);
        await Assert
            .That(longJson["message"]!.GetValue<string>().EndsWith("...", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(longJson["diff"]!.GetValue<string>().Length).IsLessThanOrEqualTo(2051);
        await Assert
            .That(longJson["diff"]!.GetValue<string>().Contains('\n', StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(longJson["diff"]!.GetValue<string>().EndsWith("...", StringComparison.Ordinal))
            .IsTrue();

        var ctrlJson = directArr[1]!.AsObject();
        await Assert
            .That(ctrlJson["diff"]!.GetValue<string>())
            .IsEqualTo("A: ok\nB: bad\\u000d\\u0009\\u202e");
    }

    // R24 Security Should #1: MergeEngine bounds and escapes registered kind names in OEM1012
    // (including when many kinds are registered) and in the duplicate-kind ArgumentException.
    [Test]
    public async Task Round24_unknown_and_duplicate_kind_diagnostics_bound_and_escape_kind_names()
    {
        var evilKindName = "x\r\n\u001b[31m\u202e" + new string('k', 5000);
        var res = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NamedStubKind(evilKindName)]
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(res.Succeeded).IsFalse();
        var unknown = res.Report.Diagnostics.Single(static d => d.Code == OemCodes.UnknownKind);
        await Assert.That(unknown.Message.Length).IsLessThanOrEqualTo(2051);
        await Assert.That(unknown.Message.Contains('\r', StringComparison.Ordinal)).IsFalse();
        await Assert.That(unknown.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(unknown.Message.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await Assert.That(unknown.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();

        // Many registered kinds still cap the assembled OEM1012 message at <= 2051 chars.
        var manyKinds = Enumerable
            .Range(0, 60)
            .Select(i =>
                (IApiDocumentKind)
                    new NamedStubKind(
                        "kind-"
                            + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "-"
                            + new string('z', 50)
                    )
            )
            .ToArray();
        var manyRes = new MergeEngine(SampleDocuments.Options(), extraKinds: manyKinds).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(manyRes.Succeeded).IsFalse();
        var manyUnknown = manyRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.UnknownKind
        );
        await Assert.That(manyUnknown.Message.Length).IsLessThanOrEqualTo(2051);
        await Assert.That(manyUnknown.Message.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        // Duplicate-kind ArgumentException also bounds and escapes kind.Kind.
        var dupEx = (ArgumentException?)null;
        try
        {
            _ = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new NamedStubKind(evilKindName), new NamedStubKind(evilKindName)]
            );
        }
        catch (ArgumentException ex)
        {
            dupEx = ex;
        }

        await Assert.That(dupEx).IsNotNull();
        await Assert.That(dupEx!.Message.Length).IsLessThan(200);
        await Assert.That(dupEx.Message.Contains('\r', StringComparison.Ordinal)).IsFalse();
        await Assert.That(dupEx.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(dupEx.Message.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
        await Assert.That(dupEx.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
    }

    // R25 Security Nit #1: OEM1012 stops on whole registered-kind entries so it never splits a \uXXXX escape.
    [Test]
    public async Task Round25_unknown_kind_message_never_splits_unicode_escape()
    {
        var extraKinds = Enumerable
            .Range(0, 6)
            .Select(i =>
                (IApiDocumentKind)
                    new NamedStubKind(
                        "k"
                            + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + new string('\r', 62)
                    )
            )
            .ToArray();
        var res = new MergeEngine(SampleDocuments.Options(), extraKinds: extraKinds).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(res.Succeeded).IsFalse();
        var unknown = res.Report.Diagnostics.Single(static d => d.Code == OemCodes.UnknownKind);
        await Assert.That(unknown.Message.Length).IsLessThanOrEqualTo(2051);
        await Assert.That(unknown.Message.EndsWith(", ...", StringComparison.Ordinal)).IsTrue();
        await Assert
            .That(unknown.Message.EndsWith("\\u000...", StringComparison.Ordinal))
            .IsFalse();
        var reportMsg = res.Report.ToJson()["diagnostics"]![0]!["message"]!.GetValue<string>();
        await Assert.That(reportMsg).IsEqualTo(unknown.Message);
    }

    // R25 Security Nit #1: OEM1012 stops on whole entries so it never produces "...." / "......" double ellipsis.
    [Test]
    public async Task Round25_unknown_kind_message_never_produces_double_ellipsis()
    {
        var extraKinds = Enumerable
            .Range(0, 35)
            .Select(i =>
                (IApiDocumentKind)
                    new NamedStubKind(
                        "k"
                            + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)
                            + new string('z', 65)
                    )
            )
            .ToArray();
        var res = new MergeEngine(SampleDocuments.Options(), extraKinds: extraKinds).Merge([
            new MergeInput
            {
                ServiceId = new string('a', 12),
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(res.Succeeded).IsFalse();
        var unknown = res.Report.Diagnostics.Single(static d => d.Code == OemCodes.UnknownKind);
        await Assert.That(unknown.Message.Length).IsLessThanOrEqualTo(2051);
        await Assert.That(unknown.Message.EndsWith(", ...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(unknown.Message.Contains("....", StringComparison.Ordinal)).IsFalse();
    }

    // R25 Security Nit #2: Null custom IApiDocumentKind.Kind produces ArgumentException / OEM1012 instead of NullReferenceException.
    [Test]
    public async Task Round25_null_custom_kind_does_not_throw_NullReferenceException()
    {
        var dupEx = (ArgumentException?)null;
        try
        {
            _ = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new NamedStubKind(null!), new NamedStubKind(null!)]
            );
        }
        catch (ArgumentException ex)
        {
            dupEx = ex;
        }

        await Assert.That(dupEx).IsNotNull();

        var res = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NamedStubKind(null!)]
        ).Merge([
            new MergeInput
            {
                ServiceId = "a",
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(res.Succeeded).IsFalse();
        await Assert
            .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.UnknownKind))
            .IsTrue();
    }

    // R26 Quality Should #1: Null, empty, and whitespace Kind on MergeInput and SourceDocument
    // emit OEM1012 without throwing ArgumentNullException / ArgumentException or matching a blank custom kind.
    [Test]
    public async Task Round26_null_or_blank_kind_emits_OEM1012_without_throwing()
    {
        foreach (var badKind in new string[] { null!, "", "   " })
        {
            var inputRes = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new NamedStubKind("")]
            ).Merge([
                new MergeInput
                {
                    ServiceId = "alpha",
                    Kind = badKind,
                    Document = new System.Text.Json.Nodes.JsonObject(),
                },
            ]);
            await Assert.That(inputRes.Succeeded).IsFalse();
            await Assert
                .That(inputRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.UnknownKind))
                .IsTrue();

            var sourceRes = new MergeEngine(
                SampleDocuments.Options(),
                extraKinds: [new NamedStubKind("")]
            ).Merge(
                new InlineSource([
                    new SourceDocument
                    {
                        ServiceId = "alpha",
                        Kind = badKind,
                        Root = new System.Text.Json.Nodes.JsonObject(),
                    },
                ])
            );
            await Assert.That(sourceRes.Succeeded).IsFalse();
            await Assert
                .That(sourceRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.UnknownKind))
                .IsTrue();
        }
    }

    // R26 Quality Should #2: Null ServiceId on MergeInput / SourceDocument (across OEM1012, invalid tree,
    // built-in openapi, built-in opentransport) and null ServiceId / Kind returned by a custom IApiDocumentKind
    // complete cleanly without throwing ArgumentNullException or NullReferenceException.
    [Test]
    public async Task Round26_null_service_id_and_null_plugin_result_fields_complete_without_throwing()
    {
        var unknownRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = null!,
                Kind = "missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(unknownRes.Succeeded).IsFalse();
        await Assert
            .That(unknownRes.Report.Diagnostics.Any(static d => d.Code == OemCodes.UnknownKind))
            .IsTrue();

        var invalidTreeRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = null!,
                Kind = DocumentKindNames.OpenApi,
                Document = new System.Text.Json.Nodes.JsonObject { ["__proto__"] = "evil" },
            },
        ]);
        await Assert.That(invalidTreeRes.Succeeded).IsFalse();
        await Assert
            .That(
                invalidTreeRes.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.PrototypePollutionKey
                )
            )
            .IsTrue();

        var validOpenApi = new System.Text.Json.Nodes.JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = "a",
                ["version"] = "1.0.0",
            },
            ["paths"] = new System.Text.Json.Nodes.JsonObject
            {
                ["/ping"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["get"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["responses"] = new System.Text.Json.Nodes.JsonObject
                        {
                            ["200"] = new System.Text.Json.Nodes.JsonObject
                            {
                                ["description"] = "ok",
                            },
                        },
                    },
                },
            },
        };

        var openApiInputRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = null!,
                Kind = DocumentKindNames.OpenApi,
                Document = (System.Text.Json.Nodes.JsonObject)validOpenApi.DeepClone(),
            },
        ]);
        await Assert.That(openApiInputRes.Succeeded).IsTrue();

        var openApiSourceRes = new MergeEngine(SampleDocuments.Options()).Merge(
            new InlineSource([
                new SourceDocument
                {
                    ServiceId = null!,
                    Kind = DocumentKindNames.OpenApi,
                    Root = (System.Text.Json.Nodes.JsonObject)validOpenApi.DeepClone(),
                },
            ])
        );
        await Assert.That(openApiSourceRes.Succeeded).IsTrue();

        var catalogRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                ServiceId = null!,
                Kind = DocumentKindNames.OpenTransport,
                Document = new System.Text.Json.Nodes.JsonObject
                {
                    ["format"] = "1.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "c",
                        ["version"] = "1.0.0",
                    },
                    ["types"] = new System.Text.Json.Nodes.JsonArray(),
                    ["services"] = new System.Text.Json.Nodes.JsonArray(),
                },
            },
        ]);
        await Assert.That(catalogRes.Succeeded).IsTrue();

        var nullPluginRes = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NullFieldsPluginKind(validOpenApi)]
        ).Merge([
            new MergeInput
            {
                ServiceId = "alpha",
                Kind = "null-fields-kind",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(nullPluginRes.Succeeded).IsTrue();
        await Assert.That(nullPluginRes.Report.PathCounts.ContainsKey("")).IsTrue();
    }

    // R27 Security Should #1: Hoisting DocumentKindNames.Normalize(rawKind) outside FirstOrDefault
    // prevents O(_kinds.Count * rawKind.Length) Trim() allocations on unmatched padded kind names.
    [Test]
    public async Task Round27_unknown_padded_kind_normalizes_once_without_quadratic_allocation()
    {
        var extraKinds = Enumerable
            .Range(0, 200)
            .Select(i =>
                (IApiDocumentKind)
                    new NamedStubKind(
                        "custom-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    )
            )
            .ToArray();
        var engine = new MergeEngine(SampleDocuments.Options(), extraKinds: extraKinds);
        _ = engine.Merge([
            new MergeInput
            {
                ServiceId = "warmup",
                Kind = " missing",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);

        var paddedUnknownKind = " " + new string('x', 200_000);
        var input = new MergeInput
        {
            ServiceId = "alpha",
            Kind = paddedUnknownKind,
            Document = new System.Text.Json.Nodes.JsonObject(),
        };

        var before = GC.GetAllocatedBytesForCurrentThread();
        var res = engine.Merge([input]);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(res.Succeeded).IsFalse();
        await Assert
            .That(res.Report.Diagnostics.Any(static d => d.Code == OemCodes.UnknownKind))
            .IsTrue();
        await Assert.That(allocated).IsLessThan(10_000_000L);
    }

    // R27 Security Nit #2: Custom IApiDocumentKind returning null MountPrefix, Mounts, and Diagnostics
    // (including two documents sharing ServiceId so RouteTableBuilder.MergeService runs) completes cleanly.
    [Test]
    public async Task Round27_null_mount_prefix_mounts_and_diagnostics_from_plugin_complete_without_throwing()
    {
        var engine = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new NullCollectionsPluginKind()]
        );
        var res = engine.Merge([
            new MergeInput
            {
                ServiceId = "shared",
                Kind = "null-collections-kind",
                Path = "/first",
                Order = 0,
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
            new MergeInput
            {
                ServiceId = "shared",
                Kind = "null-collections-kind",
                Path = "/second",
                Order = 1,
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(res.Succeeded).IsTrue();
        var paths = res.OpenApi!["paths"]!.AsObject();
        await Assert.That(paths.ContainsKey("/first")).IsTrue();
        await Assert.That(paths.ContainsKey("/second")).IsTrue();
    }

    // R27 Security Nit #3: Multi-element tied-(Order, ServiceId) sort across null/empty ServiceId and
    // null/whitespace/openapi Kind in both Merge(inputs) and Merge(source), plus SourceA == "" checks.
    [Test]
    public async Task Round27_tied_order_service_id_sort_and_empty_source_a()
    {
        var validDoc = new System.Text.Json.Nodes.JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = "a",
                ["version"] = "1.0.0",
            },
            ["paths"] = new System.Text.Json.Nodes.JsonObject(),
        };

        var tiedInputsRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                Order = 0,
                ServiceId = null!,
                Kind = DocumentKindNames.OpenApi,
                Document = (System.Text.Json.Nodes.JsonObject)validDoc.DeepClone(),
            },
            new MergeInput
            {
                Order = 0,
                ServiceId = "",
                Kind = null!,
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
            new MergeInput
            {
                Order = 0,
                ServiceId = null!,
                Kind = "   ",
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(tiedInputsRes.Succeeded).IsFalse();
        var unknownFromInputs = tiedInputsRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.UnknownKind)
            .ToArray();
        await Assert.That(unknownFromInputs.Length).IsEqualTo(2);
        foreach (var d in unknownFromInputs)
        {
            await Assert.That(d.SourceA).IsEqualTo("");
        }

        var tiedSourceRes = new MergeEngine(SampleDocuments.Options()).Merge(
            new InlineSource([
                new SourceDocument
                {
                    Order = 0,
                    ServiceId = null!,
                    Kind = DocumentKindNames.OpenApi,
                    Root = (System.Text.Json.Nodes.JsonObject)validDoc.DeepClone(),
                },
                new SourceDocument
                {
                    Order = 0,
                    ServiceId = "",
                    Kind = null!,
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
                new SourceDocument
                {
                    Order = 0,
                    ServiceId = null!,
                    Kind = "   ",
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
            ])
        );
        await Assert.That(tiedSourceRes.Succeeded).IsFalse();
        var unknownFromSource = tiedSourceRes
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.UnknownKind)
            .ToArray();
        await Assert.That(unknownFromSource.Length).IsEqualTo(2);
        foreach (var d in unknownFromSource)
        {
            await Assert.That(d.SourceA).IsEqualTo("");
        }

        var invalidTreeRes = new MergeEngine(SampleDocuments.Options()).Merge([
            new MergeInput
            {
                Order = 0,
                ServiceId = null!,
                Kind = DocumentKindNames.OpenApi,
                Document = new System.Text.Json.Nodes.JsonObject { ["__proto__"] = "evil" },
            },
            new MergeInput
            {
                Order = 0,
                ServiceId = "",
                Kind = null!,
                Document = new System.Text.Json.Nodes.JsonObject(),
            },
        ]);
        await Assert.That(invalidTreeRes.Succeeded).IsFalse();
        var invalidTreeDiag = invalidTreeRes.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.PrototypePollutionKey
        );
        await Assert.That(invalidTreeDiag.SourceA).IsEqualTo("");
    }

    private sealed class NullCollectionsPluginKind : IApiDocumentKind
    {
        public string Kind => "null-collections-kind";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = new System.Text.Json.Nodes.JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                    },
                    ["paths"] = new System.Text.Json.Nodes.JsonObject
                    {
                        [source.Path ?? "/p"] = new System.Text.Json.Nodes.JsonObject
                        {
                            ["get"] = new System.Text.Json.Nodes.JsonObject
                            {
                                ["responses"] = new System.Text.Json.Nodes.JsonObject
                                {
                                    ["200"] = new System.Text.Json.Nodes.JsonObject
                                    {
                                        ["description"] = "ok",
                                    },
                                },
                            },
                        },
                    },
                },
                MountPrefix = null!,
                Destination = source.ServiceId,
                StripPrefix = true,
                Mounts = null!,
                Diagnostics = null!,
            };
    }

    private sealed class NullFieldsPluginKind(System.Text.Json.Nodes.JsonObject openApi)
        : IApiDocumentKind
    {
        public string Kind => "null-fields-kind";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = null!,
                Kind = null!,
                OpenApi = (System.Text.Json.Nodes.JsonObject)openApi.DeepClone(),
                MountPrefix = "/c",
                Destination = null!,
                StripPrefix = true,
                Diagnostics = [],
            };
    }

    private sealed class NamedStubKind(string kindName) : IApiDocumentKind
    {
        public string Kind => kindName;

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                MountPrefix = "/" + source.ServiceId,
                Destination = source.ServiceId,
                StripPrefix = true,
                Diagnostics = [],
            };
    }

    private sealed class HostileFieldsDocumentSource(string code, string message, string diff)
        : IApiDocumentSource
    {
        public IReadOnlyList<SourceDocument> Read(
            MergeOptions options,
            ICollection<MergeDiagnostic> diagnostics
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(code, MergeSeverity.Warning, "/", message, Diff: diff)
            );
            return
            [
                new SourceDocument
                {
                    ServiceId = "alpha",
                    Kind = "hostile-fields-kind",
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
            ];
        }
    }

    private sealed class HostileFieldsPluginKind(string code, string message, string diff)
        : IApiDocumentKind
    {
        public string Kind => "hostile-fields-kind";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = new System.Text.Json.Nodes.JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                    },
                    ["paths"] = new System.Text.Json.Nodes.JsonObject(),
                },
                MountPrefix = "/alpha",
                Destination = "alpha",
                StripPrefix = true,
                Diagnostics =
                [
                    new MergeDiagnostic(code, MergeSeverity.Warning, "/", message, Diff: diff),
                ],
            };
    }

    private sealed class HostileFieldsValidator(string code, string message, string diff)
        : OpenEndpoints.Merge.Validation.IOpenApiDocumentValidator
    {
        public IReadOnlyList<MergeDiagnostic> Validate(System.Text.Json.Nodes.JsonNode document) =>
            [new MergeDiagnostic(code, MergeSeverity.Error, "/", message, Diff: diff)];
    }

    private sealed class NoisyDocumentSource(string evilLoc, string evilSource) : IApiDocumentSource
    {
        public IReadOnlyList<SourceDocument> Read(
            MergeOptions options,
            ICollection<MergeDiagnostic> diagnostics
        )
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.RootExtensionDropped,
                    MergeSeverity.Warning,
                    evilLoc,
                    "source warning",
                    evilSource,
                    evilSource
                )
            );
            return
            [
                new SourceDocument
                {
                    ServiceId = "alpha",
                    Kind = "noisy-kind",
                    Root = new System.Text.Json.Nodes.JsonObject(),
                },
            ];
        }
    }

    private sealed class NoisyPluginKind(string evilLoc, string evilSource) : IApiDocumentKind
    {
        public string Kind => "noisy-kind";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = new System.Text.Json.Nodes.JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                    },
                    ["paths"] = new System.Text.Json.Nodes.JsonObject(),
                },
                MountPrefix = "/alpha",
                Destination = "alpha",
                StripPrefix = true,
                Diagnostics =
                [
                    new MergeDiagnostic(
                        OemCodes.RootExtensionDropped,
                        MergeSeverity.Warning,
                        evilLoc,
                        "kind warning",
                        evilSource,
                        evilSource
                    ),
                ],
            };
    }

    private sealed class NoisyValidator(string evilLoc, string evilSource)
        : OpenEndpoints.Merge.Validation.IOpenApiDocumentValidator
    {
        public IReadOnlyList<MergeDiagnostic> Validate(System.Text.Json.Nodes.JsonNode document) =>
            [
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    evilLoc,
                    "validator error",
                    evilSource,
                    evilSource
                ),
            ];
    }

    private sealed class MutatingIdentityPlugin(string emittedServiceId, string emittedDestination)
        : IApiDocumentKind
    {
        public string Kind => "mut-id";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = emittedServiceId,
                Kind = Kind,
                OpenApi = new System.Text.Json.Nodes.JsonObject
                {
                    ["openapi"] = "3.2.0",
                    ["info"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["title"] = "a",
                        ["version"] = "1.0.0",
                    },
                    ["paths"] = new System.Text.Json.Nodes.JsonObject(),
                },
                MountPrefix = "/alpha",
                Destination = emittedDestination,
                StripPrefix = true,
                Diagnostics = [],
            };
    }

    private sealed class InlineSource(IReadOnlyList<SourceDocument> docs) : IApiDocumentSource
    {
        public IReadOnlyList<SourceDocument> Read(
            MergeOptions options,
            ICollection<MergeDiagnostic> diagnostics
        ) => docs;
    }

    private sealed class CustomOpenApiPlugin(System.Text.Json.Nodes.JsonObject openApi)
        : IApiDocumentKind
    {
        public string Kind => "custom-oa";

        public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
            new()
            {
                ServiceId = source.ServiceId,
                Kind = Kind,
                OpenApi = openApi,
                MountPrefix = "/" + source.ServiceId,
                Destination = source.ServiceId,
                StripPrefix = true,
                Diagnostics = [],
            };
    }

    private sealed class NonSeekableRepeatingStream(int totalBytes) : Stream
    {
        private int _remaining = totalBytes;

        public int BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var toRead = Math.Min(count, _remaining);
            Array.Fill(buffer, (byte)'a', offset, toRead);
            _remaining -= toRead;
            BytesRead += toRead;
            return toRead;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
