// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;

namespace OpenEndpoints.Generator;

internal sealed class SchemaRef
{
    internal static readonly SchemaRef Unsupported = new SchemaRef("unsupported");

    private SchemaRef(string kind)
    {
        Kind = kind;
    }

    internal string Kind { get; }

    internal string? Type { get; private set; }

    internal string? Format { get; private set; }

    internal string? ComponentName { get; private set; }

    internal bool Nullable { get; private set; }

    internal bool UniqueItems { get; private set; }

    internal bool IsMap { get; private set; }

    internal SchemaRef? Item { get; private set; }

    internal SchemaRef? Additional { get; private set; }

    internal string? DynamicAnchor { get; private set; }

    internal JsonValue? Literal { get; private set; }

    internal IReadOnlyList<SchemaRef>? OneOf { get; private set; }

    internal IReadOnlyList<SchemaRef>? GenericArgs { get; private set; }

    internal string? Const { get; private set; }

    internal IReadOnlyList<SchemaProperty>? Properties { get; private set; }

    internal IReadOnlyList<string>? ObjectRequired { get; private set; }

    internal string? GenericTemplate { get; private set; }

    /// <summary>The OpenTransport wire kind the schema projects (<c>x-opentransport-kind</c>).</summary>
    internal string? WireKind { get; private set; }

    /// <summary><c>x-opentransport-exact</c>: the value is exact, never a binary float.</summary>
    internal bool Exact { get; private set; }

    /// <summary><c>pattern</c>: the one text of a string kind (uuid, date, time, datetime).</summary>
    internal string? Pattern { get; private set; }

    /// <summary><c>maxLength</c> as JSON number text (the uri kind's bound in UTF-8 bytes of an ASCII text).</summary>
    internal string? MaxLength { get; private set; }

    /// <summary><c>minimum</c> as JSON number text (an integer kind's range).</summary>
    internal string? Minimum { get; private set; }

    /// <summary><c>maximum</c> as JSON number text.</summary>
    internal string? Maximum { get; private set; }

    /// <summary><c>contentEncoding</c> (the bytes kind: base64).</summary>
    internal string? ContentEncoding { get; private set; }

    /// <summary>
    /// The OpenAPI projection of an OpenTransport scalar kind, exactly the <c>openapi.schema</c> of
    /// that kind in the spec's <c>slots.json</c> (<c>SlotProjectionTests</c> compares every entry
    /// with the file): the type, format, range or pattern of the kind's one text, and the kind
    /// annotations. The generated binders read a parameter in that same text.
    /// </summary>
    internal static SchemaRef? Slot(string kind) =>
        kind switch
        {
            "string" => Projection("string", null, kind),
            "boolean" => Projection("boolean", null, kind),
            "int8" => Integer(kind, "int8", "-128", "127"),
            "int16" => Integer(kind, "int16", "-32768", "32767"),
            "int32" => Integer(kind, "int32", "-2147483648", "2147483647"),
            "int64" => Integer(kind, "int64", "-9223372036854775808", "9223372036854775807"),
            "int128" => Integer(
                kind,
                null,
                "-170141183460469231731687303715884105728",
                "170141183460469231731687303715884105727"
            ),
            "uint8" => Integer(kind, "uint8", "0", "255"),
            "uint16" => Integer(kind, "uint16", "0", "65535"),
            "uint32" => Integer(kind, "uint32", "0", "4294967295"),
            "uint64" => Integer(kind, "uint64", "0", "18446744073709551615"),
            "uint128" => Integer(kind, null, "0", "340282366920938463463374607431768211455"),
            "binary16" => Projection("number", null, kind, exact: true),
            "binary32" => Projection("number", "float", kind, exact: true),
            "binary64" => Projection("number", "double", kind, exact: true),
            "decimal128" => Projection("number", "decimal128", kind, exact: true),
            "uuid" => Projection(
                "string",
                "uuid",
                kind,
                pattern: "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$"
            ),
            "date" => Projection("string", "date", kind, pattern: "^[0-9]{4}-[0-9]{2}-[0-9]{2}$"),
            "time" => Projection(
                "string",
                "time",
                kind,
                pattern: "^[0-9]{2}:[0-9]{2}:[0-9]{2}\\.[0-9]{6}$"
            ),
            "datetime" => Projection(
                "string",
                "date-time",
                kind,
                pattern: "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\\.[0-9]{6}(Z|[+-][0-9]{2}:[0-9]{2})$"
            ),
            "uri" => Projection("string", "uri", kind, pattern: URI_PATTERN, maxLength: "8192"),
            "bytes" => new SchemaRef("primitive")
            {
                Type = "string",
                ContentEncoding = "base64",
                WireKind = kind,
            },
            _ => null,
        };

    /// <summary>
    /// The <c>pattern</c> of the <c>uri</c> kind: the grammar of <c>number-text.md</c> section 9 as an
    /// ECMA-262 expression, the <c>openapi.schema.pattern</c> of <c>uri</c> in the spec's
    /// <c>slots.json</c> (<c>SlotProjectionTests</c> compares it with the file).
    /// </summary>
    private const string URI_PATTERN = """
        ^(?![\s\S]*\n)(?!(?:[Dd][Aa][Tt][Aa]|[Ff][Ii][Ll][Ee]|[Mm][Aa][Ii][Ll][Tt][Oo]|[Nn][Ee][Tt]\.[Pp][Ii][Pp][Ee]|[Nn][Ee][Ww][Ss]|[Uu][Uu][Ii][Dd]|[Vv][Ss][Mm][Aa][Cc][Rr][Oo][Ss]):)[A-Za-z][A-Za-z0-9+\-.]{1,63}://(?:\[(?:(?:[0-9A-Fa-f]{1,4}:){6}(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|::(?:[0-9A-Fa-f]{1,4}:){5}(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:[0-9A-Fa-f]{1,4})?::(?:[0-9A-Fa-f]{1,4}:){4}(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:(?:[0-9A-Fa-f]{1,4}:){0,1}[0-9A-Fa-f]{1,4})?::(?:[0-9A-Fa-f]{1,4}:){3}(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:(?:[0-9A-Fa-f]{1,4}:){0,2}[0-9A-Fa-f]{1,4})?::(?:[0-9A-Fa-f]{1,4}:){2}(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:(?:[0-9A-Fa-f]{1,4}:){0,3}[0-9A-Fa-f]{1,4})?::[0-9A-Fa-f]{1,4}:(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:(?:[0-9A-Fa-f]{1,4}:){0,4}[0-9A-Fa-f]{1,4})?::(?:[0-9A-Fa-f]{1,4}:[0-9A-Fa-f]{1,4}|(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])(?:\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])){3})|(?:(?:[0-9A-Fa-f]{1,4}:){0,5}[0-9A-Fa-f]{1,4})?::[0-9A-Fa-f]{1,4}|(?:(?:[0-9A-Fa-f]{1,4}:){0,6}[0-9A-Fa-f]{1,4})?::)\]|(?![A-Za-z0-9.-]{254})[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*)(?::(?:0+|0*(?:[1-9][0-9]{0,3}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])))?(?:/(?:[A-Za-z0-9\-._~!$&'()*+,;=:@]|%[0-9A-Fa-f][0-9A-Fa-f])*)*(?:\?(?:(?:[A-Za-z0-9\-._~!$&'()*+,;=:@]|%[0-9A-Fa-f][0-9A-Fa-f])|[/?])*)?(?:#(?:(?:[A-Za-z0-9\-._~!$&'()*+,;=:@]|%[0-9A-Fa-f][0-9A-Fa-f])|[/?])*)?$
        """;

    /// <summary>The <c>decimal128</c> projection (a C# <c>decimal</c> and <c>Decimal128</c>, D11, D12).</summary>
    internal static SchemaRef Decimal128() => Slot("decimal128")!;

    private static SchemaRef Integer(string kind, string? format, string minimum, string maximum) =>
        new SchemaRef("primitive")
        {
            Type = "integer",
            Format = format,
            Minimum = minimum,
            Maximum = maximum,
            WireKind = kind,
            Exact = true,
        };

    private static SchemaRef Projection(
        string type,
        string? format,
        string kind,
        bool exact = false,
        string? pattern = null,
        string? maxLength = null
    ) =>
        new SchemaRef("primitive")
        {
            Type = type,
            Format = format,
            Pattern = pattern,
            MaxLength = maxLength,
            WireKind = kind,
            Exact = exact,
        };

    internal static SchemaRef Primitive(string type, string? format) =>
        new SchemaRef("primitive") { Type = type, Format = format };

    internal static SchemaRef Component(
        string name,
        IReadOnlyList<SchemaRef>? genericArgs = null
    ) => new SchemaRef("ref") { ComponentName = name, GenericArgs = genericArgs };

    internal static SchemaRef StringConst(string value) =>
        new SchemaRef("primitive") { Type = "string", Const = value };

    internal static SchemaRef Array(SchemaRef item, bool uniqueItems)
    {
        return new SchemaRef("array")
        {
            Type = "array",
            UniqueItems = uniqueItems,
            Item = item,
        };
    }

    internal static SchemaRef Map(SchemaRef additional)
    {
        return new SchemaRef("map")
        {
            Type = "object",
            IsMap = true,
            Additional = additional,
        };
    }

    internal static SchemaRef Dynamic(string anchor) =>
        new SchemaRef("dynamicRef") { DynamicAnchor = anchor };

    internal static SchemaRef FromLiteral(JsonValue schema) =>
        new SchemaRef("literal") { Literal = schema };

    internal static SchemaRef Union(IReadOnlyList<SchemaRef> oneOf) =>
        new SchemaRef("oneOf") { OneOf = oneOf };

    internal static SchemaRef Object(
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required,
        string? template = null,
        IReadOnlyList<SchemaRef>? genericArgs = null
    ) =>
        new SchemaRef("object")
        {
            Type = "object",
            Properties = properties,
            ObjectRequired = required,
            GenericTemplate = template,
            GenericArgs = genericArgs,
        };

    internal SchemaRef WithNullable(bool nullable)
    {
        if (!nullable)
        {
            return this;
        }

        return new SchemaRef(Kind)
        {
            Type = Type,
            Format = Format,
            ComponentName = ComponentName,
            Nullable = true,
            UniqueItems = UniqueItems,
            IsMap = IsMap,
            Item = Item,
            Additional = Additional,
            DynamicAnchor = DynamicAnchor,
            Literal = Literal,
            OneOf = OneOf,
            GenericArgs = GenericArgs,
            Const = Const,
            Properties = Properties,
            ObjectRequired = ObjectRequired,
            GenericTemplate = GenericTemplate,
            WireKind = WireKind,
            Exact = Exact,
            Pattern = Pattern,
            MaxLength = MaxLength,
            Minimum = Minimum,
            Maximum = Maximum,
            ContentEncoding = ContentEncoding,
        };
    }
}

internal sealed class SchemaObject
{
    internal string Name { get; }

    internal string Kind { get; }

    internal string ClrDisplay { get; }

    internal bool EnumAsString { get; }

    internal IReadOnlyList<string> EnumNames { get; }

    /// <summary>The member values as JSON number text: exact for every underlying type, <c>ulong</c> included.</summary>
    internal IReadOnlyList<string> EnumValues { get; }

    internal IReadOnlyList<SchemaProperty> Properties { get; }

    internal IReadOnlyList<string> Required { get; }

    internal IReadOnlyList<SchemaRef> OneOf { get; }

    internal string? DiscriminatorProperty { get; }

    internal IReadOnlyList<DiscriminatorMapping> DiscriminatorMapping { get; }

    internal string? DefaultMapping { get; }

    internal bool IsUnion { get; }

    internal string? GenericTemplate { get; }

    internal IReadOnlyList<SchemaRef> GenericArgs { get; }

    internal IReadOnlyList<string> TemplateParameters { get; }

    private SchemaObject(
        string name,
        string kind,
        string clrDisplay,
        bool enumAsString,
        IReadOnlyList<string> enumNames,
        IReadOnlyList<string> enumValues,
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required,
        IReadOnlyList<SchemaRef> oneOf,
        string? discriminatorProperty,
        IReadOnlyList<DiscriminatorMapping> discriminatorMapping,
        string? defaultMapping,
        bool isUnion,
        string? genericTemplate,
        IReadOnlyList<SchemaRef> genericArgs,
        IReadOnlyList<string> templateParameters
    )
    {
        Name = name;
        Kind = kind;
        ClrDisplay = clrDisplay;
        EnumAsString = enumAsString;
        EnumNames = enumNames;
        EnumValues = enumValues;
        Properties = properties;
        Required = required;
        OneOf = oneOf;
        DiscriminatorProperty = discriminatorProperty;
        DiscriminatorMapping = discriminatorMapping;
        DefaultMapping = defaultMapping;
        IsUnion = isUnion;
        GenericTemplate = genericTemplate;
        GenericArgs = genericArgs;
        TemplateParameters = templateParameters;
    }

    internal static SchemaObject Enum(
        string name,
        string clr,
        IReadOnlyList<string> names,
        IReadOnlyList<string> values,
        bool asString
    ) =>
        new SchemaObject(
            name,
            "enum",
            clr,
            asString,
            names,
            values,
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>(),
            Array.Empty<SchemaRef>(),
            null,
            Array.Empty<DiscriminatorMapping>(),
            null,
            false,
            null,
            Array.Empty<SchemaRef>(),
            Array.Empty<string>()
        );

    internal static SchemaObject Dto(
        string name,
        string clr,
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required,
        string? genericTemplate = null,
        IReadOnlyList<SchemaRef>? genericArgs = null
    ) =>
        new SchemaObject(
            name,
            "object",
            clr,
            false,
            Array.Empty<string>(),
            Array.Empty<string>(),
            properties,
            required,
            Array.Empty<SchemaRef>(),
            null,
            Array.Empty<DiscriminatorMapping>(),
            null,
            false,
            genericTemplate,
            genericArgs ?? Array.Empty<SchemaRef>(),
            Array.Empty<string>()
        );

    internal static SchemaObject Polymorphic(
        string name,
        string clr,
        IReadOnlyList<SchemaRef> oneOf,
        string propertyName,
        IReadOnlyList<DiscriminatorMapping> mapping,
        string? defaultMapping
    ) =>
        new SchemaObject(
            name,
            "oneOf",
            clr,
            false,
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>(),
            oneOf,
            propertyName,
            mapping,
            defaultMapping,
            false,
            null,
            Array.Empty<SchemaRef>(),
            Array.Empty<string>()
        );

    internal static SchemaObject Union(string name, string clr, IReadOnlyList<SchemaRef> oneOf) =>
        new SchemaObject(
            name,
            "oneOf",
            clr,
            false,
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>(),
            oneOf,
            null,
            Array.Empty<DiscriminatorMapping>(),
            null,
            true,
            null,
            Array.Empty<SchemaRef>(),
            Array.Empty<string>()
        );

    internal static SchemaObject Template(
        string name,
        string clr,
        IReadOnlyList<string> parameters,
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required
    ) =>
        new SchemaObject(
            name,
            "template",
            clr,
            false,
            Array.Empty<string>(),
            Array.Empty<string>(),
            properties,
            required,
            Array.Empty<SchemaRef>(),
            null,
            Array.Empty<DiscriminatorMapping>(),
            null,
            false,
            name,
            Array.Empty<SchemaRef>(),
            parameters
        );
}

internal readonly struct SchemaProperty
{
    internal SchemaProperty(string name, SchemaRef schema)
    {
        Name = name;
        Schema = schema;
    }

    internal string Name { get; }

    internal SchemaRef Schema { get; }
}

internal readonly struct DiscriminatorMapping
{
    internal DiscriminatorMapping(string key, string schemaName)
    {
        Key = key;
        SchemaName = schemaName;
    }

    internal string Key { get; }

    internal string SchemaName { get; }
}
