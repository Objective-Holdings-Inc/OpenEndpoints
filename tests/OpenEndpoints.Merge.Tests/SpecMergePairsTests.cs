using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// The merge cases of the spec's <c>conformance/catalog/pairs.json</c> (OT-CAT-090, spec
/// <c>91583a7</c>), run through the engine with the fragments as <c>opentransport</c> sources
/// named <c>f0</c>, <c>f1</c>, and so on. A conflict of the merge is at the pointer of the vector,
/// the fragment index first; a refusal of one fragment (<c>schema</c>) is <c>OEM1120</c> at the
/// vector's pointer without the fragment index, with the source named in <c>SourceA</c>. A fragment
/// that this reader refuses before the merge (a format other than 1.0 or 1.1, <c>refusedByDesign</c>)
/// is refused all the same.
/// </summary>
public sealed class SpecMergePairsTests
{
    private static readonly Dictionary<string, string> MergeCodes = new(StringComparer.Ordinal)
    {
        ["merge-type-conflict"] = OemCodes.CatalogTypeConflict,
        ["merge-service-conflict"] = OemCodes.CatalogServiceConflict,
        ["merge-path-conflict"] = OemCodes.CatalogPathConflict,
        ["name-case-collision"] = OemCodes.IdGrammar,
        ["generated-name-collision"] = OemCodes.IdGrammar,
        ["parameter-shadows-type"] = OemCodes.IdGrammar,
    };

    public static IEnumerable<Func<(string Id, string Case)>> Cases()
    {
        using var document = JsonDocument.Parse(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Spec", "pairs.json"))
        );
        foreach (var element in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            if (element.GetProperty("kind"u8).GetString() == "merge")
            {
                var id = element.GetProperty("id"u8).GetString()!;
                var text = element.GetRawText();
                yield return () => (id, text);
            }
        }
    }

    [Test]
    [MethodDataSource(nameof(Cases))]
    public async Task A_merge_case_of_the_spec_has_its_findings(string id, string text)
    {
        var node = JsonNode.Parse(text)!.AsObject();
        var fragments = node["fragments"]!.AsArray();
        var inputs = new List<MergeInput>();
        for (var i = 0; i < fragments.Count; i++)
        {
            inputs.Add(
                new MergeInput
                {
                    ServiceId = "f" + i,
                    Kind = DocumentKindNames.OpenTransport,
                    Document = fragments[i]!.DeepClone(),
                }
            );
        }

        var result = new MergeEngine(
            new MergeOptions { Title = "Pair base", Version = "1.0.0" }
        ).Merge(inputs);

        var expect = node["expect"]!.AsArray();
        var refusedByDesign = node["refusedByDesign"] is JsonArray;
        var diagnostics = result.Report.Diagnostics;
        if (expect.Count == 0)
        {
            // No finding of the merge: the merge conflicts are absent (a fragment that holds an entry
            // that is no object is refused by the catalog check of this reader, as the spec says the
            // catalog check of the result refuses it).
            if (!refusedByDesign)
            {
                if (
                    string.Equals(id, "merge.same-service-identical", StringComparison.Ordinal)
                    || string.Equals(id, "merge.file-operation-identical", StringComparison.Ordinal)
                )
                {
                    // OpenEndpoints.Merge intentionally claims each mount once per source document
                    // (OEM1119), even for identical services across two fragments (docs/merge-rules.md).
                    await Assert
                        .That(diagnostics.All(static d => d.Code == OemCodes.DuplicateMount))
                        .IsTrue()
                        .Because(id);
                }
                else
                {
                    await Assert.That(result.Succeeded).IsTrue().Because(id);
                }
            }
            else if (
                string.Equals(
                    id,
                    "merge.pattern-of-astral-characters-at-the-limit-in-a-fragment",
                    StringComparison.Ordinal
                )
            )
            {
                await Assert
                    .That(
                        diagnostics.Any(static d =>
                            d.Code == OemCodes.InvalidCatalog
                            && d.Message.StartsWith("invalid-pattern:", StringComparison.Ordinal)
                        )
                    )
                    .IsTrue()
                    .Because(id);
            }

            await Assert
                .That(diagnostics.Any(d => MergeCodes.ContainsValue(d.Code)))
                .IsFalse()
                .Because(id);
            return;
        }

        foreach (var finding in expect)
        {
            var code = (string)finding!["code"]!;
            var path = (string)finding["path"]!;
            if (MergeCodes.TryGetValue(code, out var oem))
            {
                await Assert
                    .That(diagnostics.Any(d => d.Code == oem && d.Location == path))
                    .IsTrue()
                    .Because(id + ": " + code + " at " + path);
            }
            else if (code == "schema")
            {
                var slash = path.IndexOf('/', 1, StringComparison.Ordinal);
                var index = path[1..(slash < 0 ? path.Length : slash)];
                var rest = slash < 0 ? "/" : path[slash..];
                await Assert
                    .That(
                        diagnostics.Any(d =>
                            d.Location == rest
                            && d.SourceA == "f" + index
                            && d.Severity == MergeSeverity.Error
                        )
                    )
                    .IsTrue()
                    .Because(id + ": schema at " + path);
            }
            else
            {
                // merge-format: this reader accepts formats 1.0 and 1.1 and refuses mismatched or
                // unsupported formats (refusedByDesign).
                await Assert.That(refusedByDesign).IsTrue().Because(id);
                await Assert.That(result.Succeeded).IsFalse().Because(id);
            }
        }
    }
}
