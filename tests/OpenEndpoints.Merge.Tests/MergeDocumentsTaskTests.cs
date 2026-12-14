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
        );
}

internal sealed class RecordingBuildEngine : IBuildEngine
{
    public List<BuildErrorEventArgs> Errors { get; } = [];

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

    public void LogWarningEvent(BuildWarningEventArgs e) { }
}
