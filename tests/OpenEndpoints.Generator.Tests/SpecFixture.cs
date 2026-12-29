// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Reflection;
using System.Text.Json;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// The spec repository checkout the test project resolved (OPENTRANSPORT_SPEC, else a sibling
/// folder) and the key-by-key comparison of an emitted catalog with one of its conformance
/// fixtures.
/// </summary>
internal static class SpecFixture
{
    internal static List<string> Differences(JsonElement fixture, JsonElement emitted, string at)
    {
        var differences = new List<string>();
        Compare(fixture, emitted, at, differences);
        return differences;
    }

    private static void Compare(
        JsonElement fixture,
        JsonElement emitted,
        string at,
        List<string> differences
    )
    {
        if (fixture.ValueKind != emitted.ValueKind)
        {
            differences.Add(
                $"{at}: fixture {fixture.GetRawText()}, emitted {emitted.GetRawText()}"
            );
            return;
        }

        switch (fixture.ValueKind)
        {
            case JsonValueKind.Object:
                var keys = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var property in fixture.EnumerateObject())
                {
                    keys.Add(property.Name);
                }

                foreach (var property in emitted.EnumerateObject())
                {
                    keys.Add(property.Name);
                }

                foreach (var key in keys)
                {
                    var inFixture = fixture.TryGetProperty(key, out var f);
                    var inEmitted = emitted.TryGetProperty(key, out var e);
                    if (inFixture && inEmitted)
                    {
                        Compare(f, e, at + "." + key, differences);
                    }
                    else
                    {
                        differences.Add(
                            inFixture
                                ? $"{at}.{key}: only in the fixture"
                                : $"{at}.{key}: only emitted ({e.GetRawText()})"
                        );
                    }
                }

                break;
            case JsonValueKind.Array:
                var a = fixture.EnumerateArray().ToArray();
                var b = emitted.EnumerateArray().ToArray();
                if (a.Length != b.Length)
                {
                    differences.Add($"{at}: fixture has {a.Length} items, emitted {b.Length}");
                }

                for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
                {
                    Compare(a[i], b[i], $"{at}[{i}]", differences);
                }

                break;
            default:
                if (fixture.GetRawText() != emitted.GetRawText())
                {
                    differences.Add(
                        $"{at}: fixture {fixture.GetRawText()}, emitted {emitted.GetRawText()}"
                    );
                }

                break;
        }
    }

    // The conformance/catalog fixture of that name in the spec checkout.
    internal static string Path(string name)
    {
        var root = typeof(SpecFixture)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(static a => a.Key == "OpenTransportSpec")
            ?.Value;
        if (string.IsNullOrEmpty(root))
        {
            throw new InvalidOperationException(
                "The spec repository was not found: set OPENTRANSPORT_SPEC to its path."
            );
        }

        var path = System.IO.Path.Combine(root, "conformance", "catalog", name);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"{root} has no conformance/catalog/{name}: set OPENTRANSPORT_SPEC to a spec checkout that holds it."
            );
        }

        return path;
    }
}
