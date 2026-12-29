// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Maps CLR types to OpenAPI 3.2 schemas: primitives, enums, collections, maps, DTOs,
/// profile type map, polymorphism, unions, generic templates, forms and files.
/// </summary>
internal sealed class SchemaWalker
{
    private readonly Dictionary<string, SchemaObject> _schemas = new Dictionary<
        string,
        SchemaObject
    >(StringComparer.Ordinal);
    private readonly HashSet<string> _templates = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> _invalidSchemaNameTypes = new HashSet<string>(
        StringComparer.Ordinal
    );
    private readonly IList<Diagnostic> _diagnostics;
    private readonly DocumentOptions _options;

    internal SchemaWalker(IList<Diagnostic> diagnostics, DocumentOptions options)
    {
        _diagnostics = diagnostics;
        _options = options;
    }

    internal IReadOnlyDictionary<string, SchemaObject> Schemas => _schemas;

    internal DocumentProfile Profile => _options.Profile;

    internal SchemaRef Reference(ITypeSymbol type, Location location)
    {
        var unwrapped = UnwrapNullable(type, out var nullable);
        if (TryTypeMap(unwrapped, out var mapped))
        {
            return mapped.WithNullable(nullable);
        }

        var primitive = Primitive(unwrapped);
        if (primitive is not null)
        {
            return primitive.WithNullable(nullable);
        }

        if (IsFormFileCollection(unwrapped))
        {
            return SchemaRef
                .Array(SchemaRef.Primitive("string", "binary"), uniqueItems: false)
                .WithNullable(nullable);
        }

        if (IsBinary(unwrapped))
        {
            return SchemaRef.Primitive("string", "binary").WithNullable(nullable);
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
            if (!ValidateSchemaNames(enumType, location))
            {
                return SchemaRef.Unsupported;
            }

            var enumName = NameOf(enumType);
            EnsureEnum(enumType, enumName, location);
            return SchemaRef.Component(enumName).WithNullable(nullable);
        }

        if (unwrapped is INamedTypeSymbol named)
        {
            if (IsEndpointResult(named))
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        location,
                        "EndpointResult is not a schema; it maps to ProblemDetails"
                    )
                );
                return SchemaRef.Unsupported;
            }

            if (IsOutcome(named))
            {
                return SchemaRef.Component("ProblemDetails").WithNullable(nullable);
            }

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
                            + "' is not statically describable (delegate, pointer, or runtime-only)"
                    )
                );
                return SchemaRef.Unsupported;
            }

            if (!ValidateSchemaNames(named, location))
            {
                return SchemaRef.Unsupported;
            }

            var name = NameOf(named);
            if (IsPolymorphic(named))
            {
                EnsurePolymorphic(named, name, location);
                return SchemaRef.Component(name).WithNullable(nullable);
            }

            if (IsUnion(named))
            {
                EnsureUnion(named, name, location);
                return SchemaRef.Component(name).WithNullable(nullable);
            }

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

    internal void Include(INamedTypeSymbol type, Location location) => Reference(type, location);

    internal bool TryReserveExtra(string name, string clrDisplay, Location location)
    {
        if (IsBuiltInSchema(name))
        {
            _diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.SchemaNameCollision,
                    location,
                    name,
                    "built-in " + name,
                    clrDisplay
                )
            );
            return false;
        }

        if (_schemas.TryGetValue(name, out var existing))
        {
            _diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.SchemaNameCollision,
                    location,
                    name,
                    existing.ClrDisplay,
                    clrDisplay
                )
            );
            return false;
        }

        return true;
    }

    internal static string NameOf(ITypeSymbol type) => SchemaNames.Of(type);

    private bool ValidateSchemaNames(ITypeSymbol type, Location location)
    {
        if (
            type
                is INamedTypeSymbol
                {
                    OriginalDefinition.SpecialType: SpecialType.System_Nullable_T
                } nullableValue
            && nullableValue.TypeArguments.Length == 1
        )
        {
            return ValidateSchemaNames(nullableValue.TypeArguments[0], location);
        }

        if (type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return ValidateSchemaNames(
                type.WithNullableAnnotation(NullableAnnotation.None),
                location
            );
        }

        if (type is IArrayTypeSymbol array)
        {
            return ValidateSchemaNames(array.ElementType, location);
        }

        if (type is not INamedTypeSymbol named)
        {
            return true;
        }

        var valid = true;
        var target = named.IsGenericType ? named.OriginalDefinition : named;
        if (
            SchemaNames.TryReadSchemaName(target, out var explicitName)
            && (explicitName is null || !SchemaNames.IsValidSchemaName(explicitName))
        )
        {
            valid = false;
            var key = target.ToDisplayString();
            if (_invalidSchemaNameTypes.Add(key))
            {
                var targetLocation = target.Locations.Length > 0 ? target.Locations[0] : location;
                _diagnostics.Add(
                    OeDiagnostics.Error(OeDiagnostics.InvalidSchemaName, targetLocation)
                );
            }
        }

        if (named.IsGenericType)
        {
            foreach (var argument in named.TypeArguments)
            {
                if (!ValidateSchemaNames(argument, location))
                {
                    valid = false;
                }
            }
        }

        return valid;
    }

    private static string TemplateName(INamedTypeSymbol definition) =>
        ReadSchemaName(definition) ?? SchemaNames.Head(definition);

    private void EnsureEnum(INamedTypeSymbol type, string name, Location location)
    {
        var reserved = Reserve(name, type.ToDisplayString(), location);
        if (reserved is false || reserved is null)
        {
            return;
        }

        var names = new List<string>();
        var values = new List<string>();
        foreach (var member in type.GetMembers())
        {
            if (
                member is IFieldSymbol { HasConstantValue: true, IsStatic: true } field
                && field.ConstantValue is not null
            )
            {
                names.Add(field.Name);
                // the exact value text: Convert.ToInt32 threw for a long or ulong value outside int
                values.Add(Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture)!);
            }
        }

        _schemas[name] = SchemaObject.Enum(
            name,
            type.ToDisplayString(),
            names,
            values,
            IsStringEnum(type)
        );
    }

    private void EnsureObject(INamedTypeSymbol type, string name, Location location)
    {
        var reserved = Reserve(name, type.ToDisplayString(), location);
        if (reserved is false)
        {
            return;
        }

        if (reserved is null)
        {
            return;
        }

        _schemas[name] = SchemaObject.Dto(
            name,
            type.ToDisplayString(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>()
        );
        var (properties, required) = ReadProperties(type, location, template: false);
        string? template = null;
        IReadOnlyList<SchemaRef> args = Array.Empty<SchemaRef>();
        if (type.IsGenericType && !type.IsUnboundGenericType)
        {
            template = ReadSchemaName(type.OriginalDefinition)
                ?? SchemaNames.Head(type.OriginalDefinition);
            var list = new List<SchemaRef>(type.TypeArguments.Length);
            foreach (var argument in type.TypeArguments)
            {
                list.Add(Reference(argument, location));
            }

            args = list;
            EnsureTemplate(type.OriginalDefinition, location);
        }

        _schemas[name] = SchemaObject.Dto(
            name,
            type.ToDisplayString(),
            properties,
            required,
            template,
            args
        );
    }

    private void EnsureTemplate(INamedTypeSymbol definition, Location location)
    {
        var name = TemplateName(definition);
        if (!_templates.Add(name))
        {
            return;
        }

        var reserved = Reserve(name, definition.ToDisplayString() + " template", location);
        if (reserved is false)
        {
            return;
        }

        var parameters = new List<string>();
        foreach (var parameter in definition.TypeParameters)
        {
            parameters.Add(parameter.Name);
        }

        var (properties, required) = ReadProperties(definition, location, template: true);
        _schemas[name] = SchemaObject.Template(
            name,
            definition.ToDisplayString(),
            parameters,
            properties,
            required
        );
    }

    private void EnsurePolymorphic(INamedTypeSymbol type, string name, Location location)
    {
        var reserved = Reserve(name, type.ToDisplayString(), location);
        if (reserved is false || reserved is null)
        {
            return;
        }

        _schemas[name] = SchemaObject.Dto(
            name,
            type.ToDisplayString(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>()
        );
        var propertyName = "$type";
        var mappings = new List<DiscriminatorMapping>();
        var oneOf = new List<SchemaRef>();
        foreach (var attribute in type.GetAttributes())
        {
            var attrName = attribute.AttributeClass?.ToDisplayString();
            if (attrName == "System.Text.Json.Serialization.JsonPolymorphicAttribute")
            {
                foreach (var pair in attribute.NamedArguments)
                {
                    if (
                        pair.Key == "TypeDiscriminatorPropertyName"
                        && pair.Value.Value is string text
                    )
                    {
                        propertyName = text;
                    }
                }
            }

            if (attrName != "System.Text.Json.Serialization.JsonDerivedTypeAttribute")
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length == 0)
            {
                continue;
            }

            if (attribute.ConstructorArguments[0].Value is not INamedTypeSymbol derived)
            {
                continue;
            }

            if (!ValidateSchemaNames(derived, location))
            {
                continue;
            }

            var derivedName = NameOf(derived);
            var key = derived.Name;
            if (attribute.ConstructorArguments.Length > 1)
            {
                var discriminator = attribute.ConstructorArguments[1].Value;
                key = discriminator is string s
                    ? s
                    : Convert.ToString(discriminator, CultureInfo.InvariantCulture) ?? derived.Name;
            }

            EnsureObject(derived, derivedName, location);
            AddDiscriminatorProperty(derivedName, propertyName, key);
            mappings.Add(new DiscriminatorMapping(key, derivedName));
            oneOf.Add(SchemaRef.Component(derivedName));
        }

        mappings.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        oneOf.Sort(
            (a, b) =>
                string.CompareOrdinal(
                    a.ComponentName ?? string.Empty,
                    b.ComponentName ?? string.Empty
                )
        );
        _schemas[name] = SchemaObject.Polymorphic(
            name,
            type.ToDisplayString(),
            oneOf,
            propertyName,
            mappings,
            defaultMapping: null
        );
    }

    private void EnsureUnion(INamedTypeSymbol type, string name, Location location)
    {
        var reserved = Reserve(name, type.ToDisplayString(), location);
        if (reserved is false || reserved is null)
        {
            return;
        }

        _schemas[name] = SchemaObject.Dto(
            name,
            type.ToDisplayString(),
            Array.Empty<SchemaProperty>(),
            Array.Empty<string>()
        );
        var oneOf = new List<SchemaRef>();
        foreach (var ctor in type.InstanceConstructors)
        {
            if (ctor.Parameters.Length != 1)
            {
                continue;
            }

            var caseType = ctor.Parameters[0].Type;
            oneOf.Add(Reference(caseType, location));
        }

        oneOf.Sort(
            (a, b) =>
                string.CompareOrdinal(
                    a.ComponentName ?? a.Type ?? string.Empty,
                    b.ComponentName ?? b.Type ?? string.Empty
                )
        );
        _schemas[name] = SchemaObject.Union(name, type.ToDisplayString(), oneOf);
    }

    private void AddDiscriminatorProperty(string schemaName, string propertyName, string value)
    {
        if (!_schemas.TryGetValue(schemaName, out var schema) || schema.Kind != "object")
        {
            return;
        }

        foreach (var property in schema.Properties)
        {
            if (string.Equals(property.Name, propertyName, StringComparison.Ordinal))
            {
                return;
            }
        }

        var properties = new List<SchemaProperty>(schema.Properties)
        {
            new SchemaProperty(propertyName, SchemaRef.StringConst(value)),
        };
        properties.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        var required = new List<string>(schema.Required);
        if (!required.Contains(propertyName))
        {
            required.Add(propertyName);
            required.Sort(StringComparer.Ordinal);
        }

        _schemas[schemaName] = SchemaObject.Dto(
            schema.Name,
            schema.ClrDisplay,
            properties,
            required,
            schema.GenericTemplate,
            schema.GenericArgs
        );
    }

    private (List<SchemaProperty> Properties, List<string> Required) ReadProperties(
        INamedTypeSymbol type,
        Location location,
        bool template
    )
    {
        var dataContract =
            _options.Profile.DataContract
            && HasAttribute(type, "System.Runtime.Serialization.DataContractAttribute");
        var properties = new List<SchemaProperty>();
        var required = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType)
            {
                break;
            }

            foreach (var member in current.GetMembers())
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

                if (dataContract && !TryDataMember(property, out _))
                {
                    continue;
                }

                var wire = WireName(property, dataContract);
                if (!seen.Add(wire))
                {
                    continue;
                }

                var schema = template
                    ? TemplateRef(property.Type, location)
                    : Reference(
                        property.Type,
                        property.Locations.Length == 0 ? location : property.Locations[0]
                    );
                properties.Add(new SchemaProperty(wire, schema));
                if (IsRequiredProperty(property, schema))
                {
                    required.Add(wire);
                }
            }
        }

        properties.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        required.Sort(StringComparer.Ordinal);
        return (properties, required);
    }

    private SchemaRef TemplateRef(ITypeSymbol type, Location location)
    {
        var unwrapped = UnwrapNullable(type, out var nullable);
        if (unwrapped is ITypeParameterSymbol parameter)
        {
            return SchemaRef.Dynamic(parameter.Name).WithNullable(nullable);
        }

        if (TryTypeMap(unwrapped, out var mapped))
        {
            return mapped.WithNullable(nullable);
        }

        var primitive = Primitive(unwrapped);
        if (primitive is not null)
        {
            return primitive.WithNullable(nullable);
        }

        if (IsFormFileCollection(unwrapped))
        {
            return SchemaRef
                .Array(SchemaRef.Primitive("string", "binary"), uniqueItems: false)
                .WithNullable(nullable);
        }

        if (IsBinary(unwrapped))
        {
            return SchemaRef.Primitive("string", "binary").WithNullable(nullable);
        }

        if (IsEnumerable(unwrapped, out var element))
        {
            return SchemaRef
                .Array(TemplateRef(element, location), uniqueItems: IsSet(unwrapped))
                .WithNullable(nullable);
        }

        if (IsMap(unwrapped, out var value))
        {
            return SchemaRef.Map(TemplateRef(value, location)).WithNullable(nullable);
        }

        if (unwrapped is INamedTypeSymbol named)
        {
            if (ContainsTypeParameter(named))
            {
                var definition = named.OriginalDefinition;
                EnsureTemplate(definition, location);
                var parameters = new List<string>(definition.TypeParameters.Length);
                foreach (var typeParameter in definition.TypeParameters)
                {
                    parameters.Add(typeParameter.Name);
                }

                var args = new List<SchemaRef>(named.TypeArguments.Length);
                foreach (var argument in named.TypeArguments)
                {
                    args.Add(TemplateRef(argument, location));
                }

                var (properties, required) = ReadProperties(definition, location, template: true);
                var bound = new List<SchemaProperty>(properties.Count);
                foreach (var property in properties)
                {
                    bound.Add(
                        new SchemaProperty(property.Name, Bind(property.Schema, parameters, args))
                    );
                }

                return SchemaRef
                    .Object(bound, required, TemplateName(definition), args)
                    .WithNullable(nullable);
            }

            return Reference(named, location).WithNullable(nullable);
        }

        return Reference(type, location);
    }

    private static SchemaRef Bind(
        SchemaRef schema,
        IReadOnlyList<string> parameters,
        IReadOnlyList<SchemaRef> args
    )
    {
        if (schema.Kind == "dynamicRef" && schema.DynamicAnchor is not null)
        {
            for (var i = 0; i < parameters.Count; i++)
            {
                if (string.Equals(schema.DynamicAnchor, parameters[i], StringComparison.Ordinal))
                {
                    var bound = args[i];
                    return schema.Nullable ? bound.WithNullable(true) : bound;
                }
            }

            return schema;
        }

        if (schema.Kind == "array" && schema.Item is not null)
        {
            return SchemaRef
                .Array(Bind(schema.Item, parameters, args), schema.UniqueItems)
                .WithNullable(schema.Nullable);
        }

        if (schema.Kind == "map" && schema.Additional is not null)
        {
            return SchemaRef
                .Map(Bind(schema.Additional, parameters, args))
                .WithNullable(schema.Nullable);
        }

        if (schema.Kind == "oneOf" && schema.OneOf is not null)
        {
            var items = new List<SchemaRef>(schema.OneOf.Count);
            foreach (var item in schema.OneOf)
            {
                items.Add(Bind(item, parameters, args));
            }

            return SchemaRef.Union(items).WithNullable(schema.Nullable);
        }

        if (schema.Kind == "object" && schema.Properties is not null)
        {
            var properties = new List<SchemaProperty>(schema.Properties.Count);
            foreach (var property in schema.Properties)
            {
                properties.Add(
                    new SchemaProperty(property.Name, Bind(property.Schema, parameters, args))
                );
            }

            IReadOnlyList<SchemaRef>? genericArgs = schema.GenericArgs;
            if (genericArgs is not null)
            {
                var boundArgs = new List<SchemaRef>(genericArgs.Count);
                foreach (var arg in genericArgs)
                {
                    boundArgs.Add(Bind(arg, parameters, args));
                }

                genericArgs = boundArgs;
            }

            return SchemaRef
                .Object(
                    properties,
                    schema.ObjectRequired ?? Array.Empty<string>(),
                    schema.GenericTemplate,
                    genericArgs
                )
                .WithNullable(schema.Nullable);
        }

        if (schema.Kind == "ref" && schema.GenericArgs is not null)
        {
            var boundArgs = new List<SchemaRef>(schema.GenericArgs.Count);
            foreach (var arg in schema.GenericArgs)
            {
                boundArgs.Add(Bind(arg, parameters, args));
            }

            return SchemaRef
                .Component(schema.ComponentName ?? string.Empty, boundArgs)
                .WithNullable(schema.Nullable);
        }

        return schema;
    }

    private static bool IsBuiltInSchema(string name) =>
        string.Equals(name, "ProblemDetails", StringComparison.Ordinal)
        || string.Equals(name, "ValidationProblemDetails", StringComparison.Ordinal);

    private bool? Reserve(string name, string clrDisplay, Location location)
    {
        if (IsBuiltInSchema(name))
        {
            _diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.SchemaNameCollision,
                    location,
                    name,
                    "built-in " + name,
                    clrDisplay
                )
            );
            return false;
        }

        if (_schemas.TryGetValue(name, out var existing))
        {
            if (!string.Equals(existing.ClrDisplay, clrDisplay, StringComparison.Ordinal))
            {
                _diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.SchemaNameCollision,
                        location,
                        name,
                        existing.ClrDisplay,
                        clrDisplay
                    )
                );
                return false;
            }

            return null;
        }

        return true;
    }

    private bool TryTypeMap(ITypeSymbol type, out SchemaRef schema)
    {
        schema = SchemaRef.Unsupported;
        var display = type.ToDisplayString();
        if (!_options.Profile.TypeMap.TryGetValue(display, out var literal))
        {
            return false;
        }

        schema = SchemaRef.FromLiteral(literal);
        return true;
    }

    private string WireName(IPropertySymbol property, bool dataContract)
    {
        if (dataContract && TryDataMember(property, out var dataName) && dataName.Length > 0)
        {
            return dataName;
        }

        foreach (var attribute in property.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            if (
                name == "System.Text.Json.Serialization.JsonPropertyNameAttribute"
                && attribute.ConstructorArguments.Length == 1
                && attribute.ConstructorArguments[0].Value is string jsonName
                && jsonName.Length > 0
            )
            {
                return jsonName;
            }
        }

        return SchemaNames.Property(property.Name, _options.Profile.PropertyNaming);
    }

    private static bool IsRequiredProperty(IPropertySymbol property, SchemaRef schema)
    {
        if (
            property.IsRequired
            || HasAttribute(property, "System.ComponentModel.DataAnnotations.RequiredAttribute")
        )
        {
            return true;
        }

        return !schema.Nullable && !IsNullableAnnotation(property.Type);
    }

    private static bool TryDataMember(IPropertySymbol property, out string name)
    {
        name = string.Empty;
        foreach (var attribute in property.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString()
                != "System.Runtime.Serialization.DataMemberAttribute"
            )
            {
                continue;
            }

            foreach (var pair in attribute.NamedArguments)
            {
                if (pair.Key == "Name" && pair.Value.Value is string text)
                {
                    name = text;
                }
            }

            return true;
        }

        return false;
    }

    private static string? ReadSchemaName(INamedTypeSymbol type) =>
        SchemaNames.ReadSchemaName(type);

    private static bool HasAttribute(ISymbol symbol, string display)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == display)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The schema of a scalar: the spec slot projection of its OpenTransport kind
    /// (<see cref="SchemaRef.Slot"/>), so a body, a parameter and the wire agree on its one text.
    /// A type with no kind is not a scalar here.
    /// </summary>
    private static SchemaRef? Primitive(ITypeSymbol type)
    {
        var naked = type.WithNullableAnnotation(NullableAnnotation.None);
        var kind = naked.SpecialType switch
        {
            SpecialType.System_String => "string",
            SpecialType.System_Boolean => "boolean",
            SpecialType.System_SByte => "int8",
            SpecialType.System_Int16 => "int16",
            SpecialType.System_Int32 => "int32",
            SpecialType.System_Int64 => "int64",
            SpecialType.System_Byte => "uint8",
            SpecialType.System_UInt16 => "uint16",
            SpecialType.System_UInt32 => "uint32",
            SpecialType.System_UInt64 => "uint64",
            SpecialType.System_Single => "binary32",
            SpecialType.System_Double => "binary64",
            SpecialType.System_Decimal => "decimal128",
            _ => naked.ToDisplayString() switch
            {
                "System.Int128" => "int128",
                "System.UInt128" => "uint128",
                "System.Half" => "binary16",
                "System.Numerics.Decimal128" => "decimal128",
                "System.Guid" => "uuid",
                "System.DateTimeOffset" => "datetime",
                "System.Uri" => "uri",
                "System.DateOnly" => "date",
                "System.TimeOnly" => "time",
                "byte[]" or "System.Byte[]" => "bytes",
                _ => null,
            },
        };

        return kind is null ? null : SchemaRef.Slot(kind);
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

        if (type.NullableAnnotation == NullableAnnotation.Annotated)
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

    private static bool IsBinary(ITypeSymbol type)
    {
        if (
            IsOrImplements(type, "System.IO.Stream")
            || IsOrImplements(type, "Microsoft.AspNetCore.Http.IFormFile")
        )
        {
            return true;
        }

        return false;
    }

    private static bool IsFormFileCollection(ITypeSymbol type)
    {
        return type.ToDisplayString() == "Microsoft.AspNetCore.Http.IFormFileCollection";
    }

    private static bool IsOrImplements(ITypeSymbol type, string display)
    {
        for (
            var current = type as INamedTypeSymbol;
            current is not null;
            current = current.BaseType
        )
        {
            if (current.ToDisplayString() == display)
            {
                return true;
            }
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (iface.ToDisplayString() == display)
            {
                return true;
            }
        }

        return type.ToDisplayString() == display;
    }

    private static bool IsForbidden(INamedTypeSymbol type)
    {
        var display = type.ToDisplayString();
        return display
                is "System.Delegate"
                    or "System.Type"
                    or "System.Reflection.MethodInfo"
                    or "object"
                    or "System.Object"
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
        foreach (var attribute in type.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString()
                == "System.Runtime.CompilerServices.UnionAttribute"
            )
            {
                return true;
            }
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (iface.ToDisplayString() == "System.Runtime.CompilerServices.IUnion")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEndpointResult(INamedTypeSymbol type)
    {
        var def = type.OriginalDefinition.ToDisplayString();
        if (
            def.StartsWith("OpenEndpoints.EndpointResult", StringComparison.Ordinal)
            || def.StartsWith("OpenEndpoints.EndpointSuccessResult", StringComparison.Ordinal)
        )
        {
            return true;
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (iface.Name is "IEndpointResponseUnion")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOutcome(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "OpenEndpoints.Abstractions.Outcome")
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsStringEnum(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString()
                != "System.Text.Json.Serialization.JsonConverterAttribute"
            )
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length == 0)
            {
                continue;
            }

            if (attribute.ConstructorArguments[0].Value is not INamedTypeSymbol converter)
            {
                continue;
            }

            var def = converter.OriginalDefinition.ToDisplayString();
            if (
                def
                is "System.Text.Json.Serialization.JsonStringEnumConverter"
                    or "System.Text.Json.Serialization.JsonStringEnumConverter<TEnum>"
            )
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsTypeParameter(ITypeSymbol type)
    {
        if (type is ITypeParameterSymbol)
        {
            return true;
        }

        if (type is IArrayTypeSymbol array)
        {
            return ContainsTypeParameter(array.ElementType);
        }

        if (type is INamedTypeSymbol named)
        {
            foreach (var argument in named.TypeArguments)
            {
                if (ContainsTypeParameter(argument))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
