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

    internal IReadOnlyList<int> EnumValues { get; }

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
        IReadOnlyList<int> enumValues,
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
        IReadOnlyList<int> values,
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
            Array.Empty<int>(),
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
            Array.Empty<int>(),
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
            Array.Empty<int>(),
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
            Array.Empty<int>(),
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
