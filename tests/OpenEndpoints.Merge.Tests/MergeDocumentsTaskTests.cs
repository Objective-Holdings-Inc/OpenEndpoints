// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections;
using Microsoft.Build.Framework;
using OpenEndpoints.Merge.Build;
using OpenEndpoints.Merge.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;
using TaskItem = Microsoft.Build.Utilities.TaskItem;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// What the MSBuild task logs for a file it cannot read and for an output it cannot write: a code
/// and the name of the file, never the text of the exception, which names an absolute path; an
/// MSBuild log is kept and shared.
/// </summary>
public sealed class MergeDocumentsTaskTests
{
    [Test]
    public async Task A_document_that_cannot_be_read_is_OEM0004_and_names_no_absolute_path()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "task-locked-document");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(work);
        try
        {
            var document = Path.Combine(work, "orders.openapi.json");
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                document
            );
            var engine = new RecordingBuildEngine();
            bool succeeded;
            // An exclusive open in this process makes the read throw an IOException.
            using (new FileStream(document, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                succeeded = NewTask(work, engine, "orders.openapi.json").Execute();
            }

            await Assert.That(succeeded).IsFalse();
            var error = engine.Errors.Single();
            await Assert.That(error.Code).IsEqualTo(OemCodes.UnreadableFile);
            await Assert
                .That(error.Message)
                .IsEqualTo("File 'orders.openapi.json' could not be read.");
            await Assert.That(AnyPath(engine, work)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Test]
    public async Task An_output_folder_that_cannot_be_written_is_OEM0005_and_names_no_absolute_path()
    {
        var work = Path.Combine(AppContext.BaseDirectory, "task-blocked-output");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(work);
        try
        {
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                Path.Combine(work, "orders.openapi.json")
            );
            // A file where the output folder's parent should be: creating the folder fails.
            File.WriteAllText(Path.Combine(work, "blocked"), "a file");
            var engine = new RecordingBuildEngine();

            var succeeded = NewTask(work, engine, "orders.openapi.json", output: "blocked/out")
                .Execute();

            await Assert.That(succeeded).IsFalse();
            var error = engine.Errors.Single();
            await Assert.That(error.Code).IsEqualTo(OemCodes.WriteFailed);
            await Assert.That(error.Message).IsEqualTo("The merge output could not be written.");
            await Assert.That(AnyPath(engine, work)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R13 Security Nit #2 (updated R14 Quality Nit #1 & Security Nit N1):
    // MergeDocumentsTask.ParsePolicy refuses comma lists, numeric strings, padded whitespace,
    // whitespace-only, and overlong/CRLF strings with bounded OEM0003.
    [Test]
    public async Task Round13_invalid_policy_attributes_return_false_and_log_OEM0003()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-bad-policy-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                Path.Combine(work, "orders.openapi.json")
            );
            string[] badValues =
            [
                "Error, Prefix",
                "1",
                " prefix ",
                "   ",
                "bogus",
                new string('x', 200) + "\r\nFORGED",
            ];
            foreach (var badValue in badValues)
            {
                var schemaEngine = new RecordingBuildEngine();
                var schemaTask = NewTask(work, schemaEngine, "orders.openapi.json");
                schemaTask.OnSchemaConflict = badValue;
                var schemaOk = schemaTask.Execute();
                await Assert.That(schemaOk).IsFalse();
                var schemaErr = schemaEngine.Errors.Single(static e =>
                    e.Code == OemCodes.InvalidConfig
                );
                await Assert.That((schemaErr.Message ?? "").Length).IsLessThan(160);
                await Assert
                    .That((schemaErr.Message ?? "").Contains('\r', StringComparison.Ordinal))
                    .IsFalse();
                await Assert
                    .That((schemaErr.Message ?? "").Contains('\n', StringComparison.Ordinal))
                    .IsFalse();

                var opEngine = new RecordingBuildEngine();
                var opTask = NewTask(work, opEngine, "orders.openapi.json");
                opTask.OnOperationIdConflict = badValue;
                var opOk = opTask.Execute();
                await Assert.That(opOk).IsFalse();
                var opErr = opEngine.Errors.Single(static e => e.Code == OemCodes.InvalidConfig);
                await Assert.That((opErr.Message ?? "").Length).IsLessThan(160);
                await Assert
                    .That((opErr.Message ?? "").Contains('\r', StringComparison.Ordinal))
                    .IsFalse();
                await Assert
                    .That((opErr.Message ?? "").Contains('\n', StringComparison.Ordinal))
                    .IsFalse();
            }
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R14 Security Should S3 & Security Nit N2: MergeDocumentsTask strictly validates StripPrefix,
    // Order, RequestMicroseconds, IdleMicroseconds, and MaxRequestBodyBytes, and refuses NUL bytes
    // in ProjectDirectory, OutputDirectory, ItemSpec, and AllowedRoots with OEM0003.
    [Test]
    public async Task Round14_task_metadata_validation_and_nul_path_refusal()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r14-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                Path.Combine(work, "orders.openapi.json")
            );

            // S3 & R15 Quality Nit #1: invalid, whitespace-only, or whitespace-padded boolean / int / long metadata -> returns false + OEM0003.
            (string Key, string Value)[] badMetadata =
            [
                ("StripPrefix", "notabool"),
                ("StripPrefix", "   "),
                ("StripPrefix", " true "),
                ("Order", "abc"),
                ("Order", "   "),
                ("Order", " 1 "),
                ("RequestMicroseconds", "30s"),
                ("RequestMicroseconds", "   "),
                ("RequestMicroseconds", " 10 "),
                ("IdleMicroseconds", "30s"),
                ("IdleMicroseconds", "   "),
                ("MaxRequestBodyBytes", "10MB"),
                ("MaxRequestBodyBytes", "   "),
                ("MaxRequestBodyBytes", "99999999999999999999"),
            ];
            foreach (var (key, value) in badMetadata)
            {
                var engine = new RecordingBuildEngine();
                var meta = new Dictionary<string, string>
                {
                    ["ServiceId"] = "orders",
                    ["Kind"] = "openapi",
                    [key] = value,
                };
                var task = new MergeDocumentsTask
                {
                    BuildEngine = engine,
                    ProjectDirectory = work,
                    OutputDirectory = "out",
                    Documents = [new TaskItem("orders.openapi.json", meta)],
                };
                var ok = task.Execute();
                await Assert.That(ok).IsFalse();
                await Assert
                    .That(engine.Errors.Any(static e => e.Code == OemCodes.InvalidConfig))
                    .IsTrue();
            }

            // N2: NUL byte in ProjectDirectory, OutputDirectory, ItemSpec, and AllowedRoots -> OEM0003.
            var nulProjectEngine = new RecordingBuildEngine();
            var nulProjectTask = NewTask(work + "\0bad", nulProjectEngine, "orders.openapi.json");
            await Assert.That(nulProjectTask.Execute()).IsFalse();
            await Assert
                .That(nulProjectEngine.Errors.Any(static e => e.Code == OemCodes.InvalidConfig))
                .IsTrue();
            await Assert.That(AnyPath(nulProjectEngine, work)).IsFalse();

            var nulOutEngine = new RecordingBuildEngine();
            var nulOutTask = NewTask(work, nulOutEngine, "orders.openapi.json", output: "out\0bad");
            await Assert.That(nulOutTask.Execute()).IsFalse();
            await Assert
                .That(nulOutEngine.Errors.Any(static e => e.Code == OemCodes.InvalidConfig))
                .IsTrue();
            await Assert.That(AnyPath(nulOutEngine, work)).IsFalse();

            var nulSpecEngine = new RecordingBuildEngine();
            var nulSpecTask = NewTask(work, nulSpecEngine, "orders\0.openapi.json");
            await Assert.That(nulSpecTask.Execute()).IsFalse();
            await Assert
                .That(nulSpecEngine.Errors.Any(static e => e.Code == OemCodes.InvalidConfig))
                .IsTrue();
            await Assert.That(AnyPath(nulSpecEngine, work)).IsFalse();

            var nulRootsEngine = new RecordingBuildEngine();
            var nulRootsTask = NewTask(work, nulRootsEngine, "orders.openapi.json");
            nulRootsTask.AllowedRoots = "root\0bad";
            await Assert.That(nulRootsTask.Execute()).IsFalse();
            await Assert
                .That(nulRootsEngine.Errors.Any(static e => e.Code == OemCodes.InvalidConfig))
                .IsTrue();
            await Assert.That(AnyPath(nulRootsEngine, work)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R15 Security Should S2: BuildErrorEventArgs.File and BuildWarningEventArgs.File must never
    // disclose absolute machine paths (DiagnosticCap overflow summary, escaping OutputDirectory,
    // and missing ServiceId/Kind metadata with an absolute ItemSpec).
    [Test]
    public async Task Round15_task_file_field_never_discloses_absolute_paths()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r15-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            var ordersPath = Path.Combine(work, "orders.openapi.json");
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                ordersPath
            );

            // (a) >100 external $refs overflowing DiagnosticCap -> summary diagnostic has SourceA == null,
            // exercising FirstDisplayPath fallback; File must never disclose work directory.
            var schemas = new System.Text.StringBuilder();
            for (var i = 0; i < 110; i++)
            {
                if (i > 0)
                {
                    schemas.Append(',');
                }

                schemas.Append(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"\"S{i}\":{{\"$ref\":\"https://evil.test/s{i}\"}}"
                );
            }

            var floodPath = Path.Combine(work, "flood.openapi.json");
            File.WriteAllText(
                floodPath,
                "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"f\",\"version\":\"1.0.0\"},\"paths\":{},\"components\":{\"schemas\":{"
                    + schemas
                    + "}}}"
            );
            var floodEngine = new RecordingBuildEngine();
            var floodTask = NewTask(work, floodEngine, "flood.openapi.json");
            await Assert.That(floodTask.Execute()).IsFalse();
            await Assert
                .That(floodEngine.Errors.Any(static e => e.Code == OemCodes.ExternalRef))
                .IsTrue();
            await Assert.That(floodEngine.Errors[^1].File).IsEqualTo("flood.openapi.json");
            await Assert.That(AnyPath(floodEngine, work)).IsFalse();

            // (b) Escaping OutputDirectory -> OEM0001; neither Message nor File may contain work directory.
            var escapeEngine = new RecordingBuildEngine();
            var escapeTask = NewTask(
                work,
                escapeEngine,
                "orders.openapi.json",
                output: "../outside"
            );
            await Assert.That(escapeTask.Execute()).IsFalse();
            var escapeErr = escapeEngine.Errors.Single(static e => e.Code == OemCodes.PathEscape);
            await Assert.That(escapeErr.File).IsEqualTo("../outside");
            await Assert.That(Path.IsPathRooted(escapeErr.File)).IsFalse();
            await Assert.That(AnyPath(escapeEngine, work)).IsFalse();

            // (c) Missing ServiceId with an absolute ItemSpec -> OEM0003; File must not disclose absolute path.
            var missingMetaEngine = new RecordingBuildEngine();
            var missingMetaTask = new MergeDocumentsTask
            {
                BuildEngine = missingMetaEngine,
                ProjectDirectory = work,
                OutputDirectory = "out",
                Documents =
                [
                    new TaskItem(
                        ordersPath,
                        new Dictionary<string, string> { ["Kind"] = "openapi" }
                    ),
                ],
            };
            await Assert.That(missingMetaTask.Execute()).IsFalse();
            var metaErr = missingMetaEngine.Errors.Single(static e =>
                e.Code == OemCodes.InvalidConfig
            );
            await Assert.That(metaErr.File).IsEqualTo("orders.openapi.json");
            await Assert.That(AnyPath(missingMetaEngine, work)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R16 Quality Blocker #1 & Security Nit N1:
    // Non-"." relative ProjectDirectory resolves once (never doubled), and PathScope.Display bounds
    // long escaping paths in both BuildErrorEventArgs.File and BuildErrorEventArgs.Message.
    [Test]
    public async Task Round16_relative_project_directory_and_bounded_display_path()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r16-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            File.Copy(
                Path.Combine(
                    RepoRoot.Path,
                    "samples",
                    "Sample.Gateway",
                    "documents",
                    "orders.openapi.json"
                ),
                Path.Combine(work, "orders.openapi.json")
            );

            // Quality Blocker #1: non-"." relative ProjectDirectory must succeed without doubling.
            var relativeWork = Path.GetRelativePath(Environment.CurrentDirectory, work);
            await Assert.That(Path.IsPathRooted(relativeWork)).IsFalse();
            await Assert.That(relativeWork).IsNotEqualTo(".");

            var relEngine = new RecordingBuildEngine();
            var relTask = NewTask(relativeWork, relEngine, "orders.openapi.json");
            await Assert.That(relTask.Execute()).IsTrue();
            await Assert.That(relEngine.Errors.Count).IsEqualTo(0);

            // Security Nit N1: 10,000-char escaping OutputDirectory bounds BOTH File and Message.
            var longEngine = new RecordingBuildEngine();
            var longTask = NewTask(
                work,
                longEngine,
                "orders.openapi.json",
                output: "../" + new string('a', 10_000)
            );
            await Assert.That(longTask.Execute()).IsFalse();
            var longErr = longEngine.Errors.Single(static e => e.Code == OemCodes.PathEscape);
            await Assert.That(longErr.File!.Length).IsLessThanOrEqualTo(512);
            await Assert.That(longErr.Message!.Length).IsLessThanOrEqualTo(512);
            await Assert.That(AnyPath(longEngine, work)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R19 Security Nit N4: MergeDocumentsTask.LogDiagnostic bounds diagnostic.SourceA to <= 259 chars.
    [Test]
    public async Task Round19_task_bounds_long_sourceA_in_msbuild_file_field()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r19-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            var badVersionPath = Path.Combine(work, "bad.openapi.json");
            File.WriteAllText(
                badVersionPath,
                """{"openapi":"3.0.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            );
            var longServiceId = "svc-" + new string('z', 500);
            var engine = new RecordingBuildEngine();
            var task = new MergeDocumentsTask
            {
                BuildEngine = engine,
                ProjectDirectory = work,
                OutputDirectory = "out",
                Documents =
                [
                    new TaskItem(
                        "bad.openapi.json",
                        new Dictionary<string, string>
                        {
                            ["ServiceId"] = longServiceId,
                            ["Kind"] = "openapi",
                        }
                    ),
                ],
            };
            await Assert.That(task.Execute()).IsFalse();
            var err = engine.Errors.Single(static e => e.Code == OemCodes.VersionFloor);
            await Assert.That(err.File!.Length).IsLessThanOrEqualTo(259);
            await Assert.That(err.File.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Test]
    public async Task Round21_task_bounds_control_char_sourceA_post_escape_to_259()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r21-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            var badVersionPath = Path.Combine(work, "bad.openapi.json");
            File.WriteAllText(
                badVersionPath,
                """{"openapi":"3.0.0","info":{"title":"a","version":"1.0.0"},"paths":{}}"""
            );
            var evilServiceId = new string('\n', 100) + new string('\u202e', 100);
            var engine = new RecordingBuildEngine();
            var task = new MergeDocumentsTask
            {
                BuildEngine = engine,
                ProjectDirectory = work,
                OutputDirectory = "out",
                Documents =
                [
                    new TaskItem(
                        "bad.openapi.json",
                        new Dictionary<string, string>
                        {
                            ["ServiceId"] = evilServiceId,
                            ["Kind"] = "openapi",
                        }
                    ),
                ],
            };
            await Assert.That(task.Execute()).IsFalse();
            var err = engine.Errors.Single(static e => e.Code == OemCodes.VersionFloor);
            await Assert.That(err.File!.Length).IsLessThanOrEqualTo(259);
            await Assert.That(err.File.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(err.File.Contains('\n', StringComparison.Ordinal)).IsFalse();
            await Assert.That(err.File.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // R23 Quality Should #1 + Security Nit #4 + Quality Should #2:
    // MergeDocumentsTask.LogDiagnostic and PathScope preserve already-truncated 258-char "..."-ended
    // sources without double-truncating to "...." (both ServiceId and escaping OutputDirectory surrogate).
    [Test]
    public async Task Round23_task_preserves_258_char_truncated_source_and_escaping_output_surrogate()
    {
        var work = Path.Combine(
            AppContext.BaseDirectory,
            "task-r23-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(work);
        try
        {
            var badDoc = Path.Combine(work, "bad.openapi.json");
            File.WriteAllText(
                badDoc,
                """{"openapi":"3.1.0","info":{"title":"x","version":"1.0.0"},"paths":{}}"""
            );

            // ServiceId = 255 'a' + '\n' -> BoundedSource yields 255 'a' + "..." (length 258).
            var engine = new RecordingBuildEngine();
            var task = new MergeDocumentsTask
            {
                BuildEngine = engine,
                ProjectDirectory = work,
                OutputDirectory = "out",
                Documents =
                [
                    new TaskItem(
                        "bad.openapi.json",
                        new Dictionary<string, string>
                        {
                            ["ServiceId"] = new string('a', 255) + "\n",
                            ["Kind"] = "openapi",
                        }
                    ),
                ],
            };
            await Assert.That(task.Execute()).IsFalse();
            var err = engine.Errors.Single(static e => e.Code == OemCodes.VersionFloor);
            await Assert.That(err.File!.Length).IsEqualTo(258);
            await Assert.That(err.File.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(err.File.EndsWith("....", StringComparison.Ordinal)).IsFalse();

            // Escaping OutputDirectory hitting the 258-char surrogate boundary:
            // "../" (3) + 252 'a' (252) + surrogate pair (2) = 257 chars -> Display produces 255 + "..." = 258 chars.
            var escapeEngine = new RecordingBuildEngine();
            var escapeTask = NewTask(
                work,
                escapeEngine,
                "bad.openapi.json",
                output: "../" + new string('a', 252) + "\U0001F600"
            );
            await Assert.That(escapeTask.Execute()).IsFalse();
            var escapeErr = escapeEngine.Errors.Single(static e => e.Code == OemCodes.PathEscape);
            await Assert.That(escapeErr.File!.Length).IsEqualTo(258);
            await Assert.That(escapeErr.File.EndsWith("...", StringComparison.Ordinal)).IsTrue();
            await Assert.That(escapeErr.File.EndsWith("....", StringComparison.Ordinal)).IsFalse();
            await Assert.That(char.IsHighSurrogate(escapeErr.File[..^3][^1])).IsFalse();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private static MergeDocumentsTask NewTask(
        string work,
        RecordingBuildEngine engine,
        string document,
        string output = "out"
    ) =>
        new()
        {
            BuildEngine = engine,
            ProjectDirectory = work,
            OutputDirectory = output,
            Documents =
            [
                new TaskItem(
                    document,
                    new Dictionary<string, string>
                    {
                        ["ServiceId"] = "orders",
                        ["Kind"] = "openapi",
                    }
                ),
            ],
        };

    private static bool AnyPath(RecordingBuildEngine engine, string work) =>
        engine.Errors.Any(e =>
            (e.Message ?? "").Contains(work, StringComparison.Ordinal)
            || (e.File ?? "").Contains(work, StringComparison.Ordinal)
        )
        || engine.Warnings.Any(w =>
            (w.Message ?? "").Contains(work, StringComparison.Ordinal)
            || (w.File ?? "").Contains(work, StringComparison.Ordinal)
        );
}

internal sealed class RecordingBuildEngine : IBuildEngine
{
    public List<BuildErrorEventArgs> Errors { get; } = [];

    public List<BuildWarningEventArgs> Warnings { get; } = [];

    public bool ContinueOnError => false;

    public int LineNumberOfTaskNode => 0;

    public int ColumnNumberOfTaskNode => 0;

    public string ProjectFileOfTaskNode => "";

    public bool BuildProjectFile(
        string projectFileName,
        string[] targetNames,
        IDictionary globalProperties,
        IDictionary targetOutputs
    ) => false;

    public void LogCustomEvent(CustomBuildEventArgs e) { }

    public void LogErrorEvent(BuildErrorEventArgs e) => Errors.Add(e);

    public void LogMessageEvent(BuildMessageEventArgs e) { }

    public void LogWarningEvent(BuildWarningEventArgs e) => Warnings.Add(e);
}
