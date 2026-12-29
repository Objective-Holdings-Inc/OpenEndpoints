// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Declarative generator contract from <c>openendpoints.profile.json</c> (AdditionalFiles).
/// Consumer-specific wire forms live here, never in compiled OpenEndpoints defaults.
/// </summary>
internal sealed class DocumentProfile
{
    internal static readonly DocumentProfile Default = new DocumentProfile();

    internal string? Title { get; private set; }

    internal string? Description { get; private set; }

    internal string? Version { get; private set; }

    internal string PropertyNaming { get; private set; } = "camelCase";

    internal bool DataContract { get; private set; }

    internal bool LegacyNullableExtension { get; private set; }

    internal string SecuritySchemeName { get; private set; } = "bearer";

    internal IReadOnlyList<ProfileServer> Servers { get; private set; } =
        Array.Empty<ProfileServer>();

    internal IReadOnlyDictionary<string, JsonValue> SecuritySchemes { get; private set; } =
        new Dictionary<string, JsonValue>(StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, JsonValue> TypeMap { get; private set; } =
        new Dictionary<string, JsonValue>(StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, JsonValue> ExtraSchemas { get; private set; } =
        new Dictionary<string, JsonValue>(StringComparer.Ordinal);

    internal static bool TryLoad(
        string? json,
        Location location,
        IList<Diagnostic> diagnostics,
        out DocumentProfile profile
    )
    {
        profile = Default;
        if (json is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: the profile file could not be read"
                )
            );
            return false;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: the profile file is empty"
                )
            );
            return false;
        }

        if (!JsonValue.TryParse(json!, out var root, out var error))
        {
            diagnostics.Add(OeDiagnostics.Error(OeDiagnostics.ProfileInvalid, location, error));
            return false;
        }

        if (root.Kind != JsonKind.Object || root.Object is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: the profile must be a JSON object"
                )
            );
            return false;
        }

        var loaded = new DocumentProfile();
        if (
            root.TryGet("info", out var info)
            && info.Kind == JsonKind.Object
            && info.Object is not null
        )
        {
            loaded.Title = info.TryGet("title", out var title) ? title.AsString() : null;
            loaded.Description = info.TryGet("description", out var description)
                ? description.AsString()
                : null;
            loaded.Version = info.TryGet("version", out var version) ? version.AsString() : null;
        }
        else if (root.TryGet("info", out _))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: info must be an object"
                )
            );
            return false;
        }

        if (root.TryGet("genericNaming", out var naming))
        {
            var text = naming.AsString();
            if (text is not SchemaNames.Underscore)
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: genericNaming must be Underscore"
                    )
                );
                return false;
            }
        }

        if (root.TryGet("propertyNaming", out var propertyNaming))
        {
            var text = propertyNaming.AsString();
            if (text is not ("camelCase" or "PascalCase" or "asDeclared"))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: propertyNaming must be camelCase, PascalCase or asDeclared"
                    )
                );
                return false;
            }

            loaded.PropertyNaming = text;
        }

        if (root.TryGet("dataContract", out var dataContract))
        {
            var flag = dataContract.AsBool();
            if (flag is null)
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: dataContract must be a boolean"
                    )
                );
                return false;
            }

            loaded.DataContract = flag.Value;
        }

        if (root.TryGet("legacyNullableExtension", out var legacy))
        {
            var flag = legacy.AsBool();
            if (flag is null)
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: legacyNullableExtension must be a boolean"
                    )
                );
                return false;
            }

            loaded.LegacyNullableExtension = flag.Value;
        }

        if (root.TryGet("securitySchemeName", out var schemeName))
        {
            var text = schemeName.AsString();
            if (text is null || !SchemaNames.IsValidSchemaName(text))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: securitySchemeName must match ^[a-zA-Z0-9.\\-_]+$"
                    )
                );
                return false;
            }

            loaded.SecuritySchemeName = text;
        }

        if (root.TryGet("servers", out var servers))
        {
            if (servers.Kind != JsonKind.Array || servers.Array is null)
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.ProfileInvalid,
                        location,
                        "profile-invalid: servers must be an array"
                    )
                );
                return false;
            }

            var list = new List<ProfileServer>();
            foreach (var item in servers.Array)
            {
                if (
                    item.Kind != JsonKind.Object
                    || !item.TryGet("url", out var url)
                    || url.AsString() is not { Length: > 0 } urlText
                )
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.ProfileInvalid,
                            location,
                            "profile-invalid: each server needs a url string"
                        )
                    );
                    return false;
                }

                var description = item.TryGet("description", out var d) ? d.AsString() : null;
                list.Add(new ProfileServer(urlText, description));
            }

            loaded.Servers = list;
        }

        if (
            !TryMap(
                root,
                "securitySchemes",
                validateComponentKeys: true,
                location,
                diagnostics,
                out var schemes
            )
        )
        {
            return false;
        }

        loaded.SecuritySchemes = schemes;
        var schemeDeclared =
            schemes.Count == 0
                ? string.Equals(loaded.SecuritySchemeName, "bearer", StringComparison.Ordinal)
                : schemes.ContainsKey(loaded.SecuritySchemeName);
        if (!schemeDeclared)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: securitySchemeName must match a declared securitySchemes key"
                )
            );
            return false;
        }

        if (
            !TryMap(
                root,
                "typeMap",
                validateComponentKeys: false,
                location,
                diagnostics,
                out var typeMap
            )
        )
        {
            return false;
        }

        loaded.TypeMap = typeMap;
        if (
            !TryMap(
                root,
                "extraSchemas",
                validateComponentKeys: true,
                location,
                diagnostics,
                out var extra
            )
        )
        {
            return false;
        }

        loaded.ExtraSchemas = extra;
        profile = loaded;
        return true;
    }

    private static bool TryMap(
        JsonValue root,
        string name,
        bool validateComponentKeys,
        Location location,
        IList<Diagnostic> diagnostics,
        out IReadOnlyDictionary<string, JsonValue> map
    )
    {
        map = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
        if (!root.TryGet(name, out var node))
        {
            return true;
        }

        if (node.Kind != JsonKind.Object || node.Object is null)
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.ProfileInvalid,
                    location,
                    "profile-invalid: " + name + " must be an object"
                )
            );
            return false;
        }

        if (validateComponentKeys)
        {
            foreach (var key in node.Object.Keys)
            {
                if (!SchemaNames.IsValidSchemaName(key))
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.ProfileInvalid,
                            location,
                            "profile-invalid: " + name + " keys must match ^[a-zA-Z0-9.\\-_]+$"
                        )
                    );
                    return false;
                }
            }
        }

        map = node.Object;
        return true;
    }
}

internal readonly struct ProfileServer
{
    internal ProfileServer(string url, string? description)
    {
        Url = url;
        Description = description;
    }

    internal string Url { get; }

    internal string? Description { get; }
}
