using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Maps CLR types to OpenAPI 3.2 schemas. S4: primitives, enums, collections, maps, DTO
/// objects. S5 extends this with profile, polymorphism, unions, generic templates, forms
/// and files.
/// </summary>
internal sealed class SchemaWalker
{
    private readonly Dictionary<string, SchemaObject> _schemas = new Dictionary<
        string,
        SchemaObject
    >(StringComparer.Ordinal);
    private readonly IList<Diagnostic> _diagnostics;
    private readonly string _genericNaming;

    internal SchemaWalker(IList<Diagnostic> diagnostics, string genericNaming)
    {
        _diagnostics = diagnostics;
        _genericNaming = genericNaming;
    }

    internal IReadOnlyDictionary<string, SchemaObject> Schemas => _schemas;

    internal SchemaRef Reference(ITypeSymbol type, Location location)
    {
        var unwrapped = UnwrapNullable(type, out var nullable);
        var primitive = Primitive(unwrapped);
        if (primitive is not null)
        {
            return primitive.WithNullable(nullable);
        }

        if (IsEnumerable(unwrapped, out var element))
        {
            var item = Reference(element, location);
            return SchemaRef.Array(item, uniqueItems: IsSet(unwrapped)).WithNullable(nullable);
        }

        if (IsMap(unwrapped, out var value))
        {
            var additional = Reference(value, location);
            return SchemaRef.Map(additional).WithNullable(nullable);
        }

        if (unwrapped.TypeKind == TypeKind.Enum && unwrapped is INamedTypeSymbol enumType)
        {
            var enumName = SchemaNames.Of(enumType, _genericNaming);
            EnsureEnum(enumType, enumName, location);
            return SchemaRef.Component(enumName).WithNullable(nullable);
        }

        if (unwrapped is INamedTypeSymbol named)
        {
            if (named.IsGenericType && named.IsUnboundGenericType)
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "open generic '" + named.ToDisplayString() + "' cannot be a schema"
                    )
                );
                return SchemaRef.Unsupported;
            }

            if (IsForbidden(named))
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "type '"
                            + named.ToDisplayString()
                            + "' is not statically describable (stream, delegate, pointer, or runtime-only)"
                    )
                );
                return SchemaRef.Unsupported;
            }

            if (IsPolymorphic(named))
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "polymorphic type '"
                            + named.ToDisplayString()
                            + "' needs the S5 schema engine"
                    )
                );
                return SchemaRef.Unsupported;
            }

            if (IsUnion(named))
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "union type '" + named.ToDisplayString() + "' needs the S5 schema engine"
                    )
                );
                return SchemaRef.Unsupported;
            }

            var name = SchemaNames.Of(named, _genericNaming);
            EnsureObject(named, name, location);
            return SchemaRef.Component(name).WithNullable(nullable);
        }

        _diagnostics.Add(
            OeDiagnostics.Error(
                OeDiagnostics.TypeNotDescribable,
                location,
                "type '" + type.ToDisplayString() + "' cannot be described"
            )
        );
        return SchemaRef.Unsupported;
    }

    private void EnsureEnum(INamedTypeSymbol type, string name, Location location)
    {
        if (_schemas.TryGetValue(name, out var existing))
        {
            if (
                !string.Equals(
                    existing.ClrDisplay,
                    type.ToDisplayString(),
                    StringComparison.Ordinal
                )
            )
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "schema name '"
                            + name
                            + "' is used by '"
                            + existing.ClrDisplay
                            + "' and '"
                            + type.ToDisplayString()
                            + "'; give one [OpenApiSchemaName]"
                    )
                );
            }

            return;
        }

        var names = new List<string>();
        var values = new List<int>();
        foreach (var member in type.GetMembers())
        {
            if (
                member is IFieldSymbol { HasConstantValue: true, IsStatic: true } field
                && field.ConstantValue is not null
            )
            {
                names.Add(field.Name);
                values.Add(
                    Convert.ToInt32(
                        field.ConstantValue,
                        System.Globalization.CultureInfo.InvariantCulture
                    )
                );
            }
        }

        _schemas[name] = SchemaObject.Enum(name, type.ToDisplayString(), names, values);
    }

    private void EnsureObject(INamedTypeSymbol type, string name, Location location)
    {
        if (_schemas.TryGetValue(name, out var existing))
        {
            if (
                !string.Equals(
                    existing.ClrDisplay,
                    type.ToDisplayString(),
                    StringComparison.Ordinal
                )
            )
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "schema name '"
                            + name
                            + "' is used by '"
                            + existing.ClrDisplay
                            + "' and '"
                            + type.ToDisplayString()
                            + "'; give one [OpenApiSchemaName]"
                    )
                );
            }

            return;
        }

        var placeholder = SchemaObject.Dto(
            name,
            type.ToDisplayString(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>()
        );
        _schemas[name] = placeholder;
        var properties = new List<SchemaProperty>();
        var required = new List<string>();
        foreach (var member in type.GetMembers())
        {
            if (member is not IPropertySymbol { IsStatic: false, IsIndexer: false } property)
            {
                continue;
            }

            if (
                property.DeclaredAccessibility != Accessibility.Public
                || property.GetMethod is null
            )
            {
                continue;
            }

            var wire = SchemaNames.Property(property.Name);
            var schema = Reference(
                property.Type,
                property.Locations.Length == 0 ? location : property.Locations[0]
            );
            properties.Add(new SchemaProperty(wire, schema));
            if (!schema.Nullable && !IsNullableAnnotation(property.Type))
            {
                required.Add(wire);
            }
        }

        properties.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        required.Sort(StringComparer.Ordinal);
        _schemas[name] = SchemaObject.Dto(name, type.ToDisplayString(), properties, required);
    }

    private static SchemaRef? Primitive(ITypeSymbol type)
    {
        var display = type.ToDisplayString();
        switch (display)
        {
            case "string":
            case "System.String":
                return SchemaRef.Primitive("string", null);
            case "bool":
            case "System.Boolean":
                return SchemaRef.Primitive("boolean", null);
            case "byte":
            case "System.Byte":
            case "sbyte":
            case "System.SByte":
            case "short":
            case "System.Int16":
            case "ushort":
            case "System.UInt16":
            case "int":
            case "System.Int32":
            case "uint":
            case "System.UInt32":
                return SchemaRef.Primitive("integer", "int32");
            case "long":
            case "System.Int64":
            case "ulong":
            case "System.UInt64":
                return SchemaRef.Primitive("integer", "int64");
            case "float":
            case "System.Single":
                return SchemaRef.Primitive("number", "float");
            case "double":
            case "System.Double":
                return SchemaRef.Primitive("number", "double");
            case "decimal":
            case "System.Decimal":
                return SchemaRef.Primitive("number", "decimal");
            case "System.Guid":
                return SchemaRef.Primitive("string", "uuid");
            case "System.DateTimeOffset":
                return SchemaRef.Primitive("string", "date-time");
            case "System.DateOnly":
                return SchemaRef.Primitive("string", "date");
            case "System.TimeOnly":
                return SchemaRef.Primitive("string", "time");
            case "System.Uri":
                return SchemaRef.Primitive("string", "uri");
            case "byte[]":
            case "System.Byte[]":
                return SchemaRef.Primitive("string", "byte");
            default:
                return null;
        }
    }

    private static ITypeSymbol UnwrapNullable(ITypeSymbol type, out bool nullable)
    {
        nullable = false;
        if (
            type
                is INamedTypeSymbol
                {
                    OriginalDefinition.SpecialType: SpecialType.System_Nullable_T
                } named
            && named.TypeArguments.Length == 1
        )
        {
            nullable = true;
            return named.TypeArguments[0];
        }

        if (type.NullableAnnotation == NullableAnnotation.Annotated && type.IsReferenceType)
        {
            nullable = true;
            return type.WithNullableAnnotation(NullableAnnotation.None);
        }

        return type;
    }

    private static bool IsNullableAnnotation(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated
        || type
            is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    private static bool IsEnumerable(ITypeSymbol type, out ITypeSymbol element)
    {
        element = null!;
        if (type is IArrayTypeSymbol array)
        {
            element = array.ElementType;
            return true;
        }

        if (type is not INamedTypeSymbol named || !named.IsGenericType)
        {
            return false;
        }

        var def = named.OriginalDefinition.ToDisplayString();
        if (
            def
                is "System.Collections.Generic.List<T>"
                    or "System.Collections.Generic.IList<T>"
                    or "System.Collections.Generic.IReadOnlyList<T>"
                    or "System.Collections.Generic.ICollection<T>"
                    or "System.Collections.Generic.IReadOnlyCollection<T>"
                    or "System.Collections.Generic.IEnumerable<T>"
                    or "System.Collections.Generic.HashSet<T>"
                    or "System.Collections.Generic.ISet<T>"
                    or "System.Collections.Generic.IReadOnlySet<T>"
            && named.TypeArguments.Length == 1
        )
        {
            element = named.TypeArguments[0];
            return true;
        }

        return false;
    }

    private static bool IsSet(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var def = named.OriginalDefinition.ToDisplayString();
        return def
            is "System.Collections.Generic.HashSet<T>"
                or "System.Collections.Generic.ISet<T>"
                or "System.Collections.Generic.IReadOnlySet<T>";
    }

    private static bool IsMap(ITypeSymbol type, out ITypeSymbol value)
    {
        value = null!;
        if (
            type is not INamedTypeSymbol { IsGenericType: true } named
            || named.TypeArguments.Length != 2
        )
        {
            return false;
        }

        var def = named.OriginalDefinition.ToDisplayString();
        if (
            def
            is not (
                "System.Collections.Generic.Dictionary<TKey, TValue>"
                or "System.Collections.Generic.IDictionary<TKey, TValue>"
                or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>"
            )
        )
        {
            return false;
        }

        var key = named.TypeArguments[0].ToDisplayString();
        if (key is not ("string" or "System.String"))
        {
            return false;
        }

        value = named.TypeArguments[1];
        return true;
    }

    private static bool IsForbidden(INamedTypeSymbol type)
    {
        var display = type.ToDisplayString();
        return display
                is "System.IO.Stream"
                    or "System.Delegate"
                    or "System.Type"
                    or "System.Reflection.MethodInfo"
            || type.TypeKind is TypeKind.Delegate or TypeKind.Pointer;
    }

    private static bool IsPolymorphic(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            if (
                name
                is "System.Text.Json.Serialization.JsonPolymorphicAttribute"
                    or "System.Text.Json.Serialization.JsonDerivedTypeAttribute"
            )
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUnion(INamedTypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (iface.Name is "IUnion" or "IEndpointResponseUnion")
            {
                return true;
            }
        }

        return type.IsRecord && type.TypeKind == TypeKind.Unknown;
    }
}

internal sealed class SchemaRef
{
    internal static readonly SchemaRef Unsupported = new SchemaRef(
        "unsupported",
        null,
        null,
        null,
        false,
        false,
        false
    );

    private SchemaRef(
        string kind,
        string? type,
        string? format,
        string? component,
        bool nullable,
        bool uniqueItems,
        bool map
    )
    {
        Kind = kind;
        Type = type;
        Format = format;
        ComponentName = component;
        Nullable = nullable;
        UniqueItems = uniqueItems;
        IsMap = map;
        Item = null;
        Additional = null;
    }

    internal string Kind { get; }

    internal string? Type { get; }

    internal string? Format { get; }

    internal string? ComponentName { get; }

    internal bool Nullable { get; private set; }

    internal bool UniqueItems { get; }

    internal bool IsMap { get; }

    internal SchemaRef? Item { get; private set; }

    internal SchemaRef? Additional { get; private set; }

    internal static SchemaRef Primitive(string type, string? format) =>
        new SchemaRef("primitive", type, format, null, false, false, false);

    internal static SchemaRef Component(string name) =>
        new SchemaRef("ref", null, null, name, false, false, false);

    internal static SchemaRef Array(SchemaRef item, bool uniqueItems)
    {
        var schema = new SchemaRef("array", "array", null, null, false, uniqueItems, false);
        schema.Item = item;
        return schema;
    }

    internal static SchemaRef Map(SchemaRef additional)
    {
        var schema = new SchemaRef("map", "object", null, null, false, false, true);
        schema.Additional = additional;
        return schema;
    }

    internal SchemaRef WithNullable(bool nullable)
    {
        if (!nullable)
        {
            return this;
        }

        var copy = new SchemaRef(Kind, Type, Format, ComponentName, true, UniqueItems, IsMap)
        {
            Item = Item,
            Additional = Additional,
        };
        return copy;
    }
}

internal sealed class SchemaObject
{
    private SchemaObject(
        string name,
        string kind,
        string clrDisplay,
        IReadOnlyList<string> enumNames,
        IReadOnlyList<int> enumValues,
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required
    )
    {
        Name = name;
        Kind = kind;
        ClrDisplay = clrDisplay;
        EnumNames = enumNames;
        EnumValues = enumValues;
        Properties = properties;
        Required = required;
    }

    internal string Name { get; }

    internal string Kind { get; }

    internal string ClrDisplay { get; }

    internal IReadOnlyList<string> EnumNames { get; }

    internal IReadOnlyList<int> EnumValues { get; }

    internal IReadOnlyList<SchemaProperty> Properties { get; }

    internal IReadOnlyList<string> Required { get; }

    internal static SchemaObject Enum(
        string name,
        string clr,
        IReadOnlyList<string> names,
        IReadOnlyList<int> values
    ) =>
        new SchemaObject(
            name,
            "enum",
            clr,
            names,
            values,
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>()
        );

    internal static SchemaObject Dto(
        string name,
        string clr,
        IReadOnlyList<SchemaProperty> properties,
        IReadOnlyList<string> required
    ) =>
        new SchemaObject(
            name,
            "object",
            clr,
            Array.Empty<string>(),
            Array.Empty<int>(),
            properties,
            required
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
