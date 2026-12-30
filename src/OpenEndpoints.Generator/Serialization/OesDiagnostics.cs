// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator.Serialization;

/// <summary>
/// The <c>OES</c> diagnostics emitted by the REST JSON serialization generator. Every one is an error.
/// Each message starts with the code name (<c>duplicate-order:</c>); <c>docs/diagnostics.md</c> lists
/// cause and fix of each id. Ids 0005, 0007, 0009 and 0021 are retired and never reused.
/// </summary>
public static class OesDiagnostics
{
    private const string CATEGORY = "OpenEndpoints.Serialization";
    private static readonly List<DiagnosticDescriptor> _all = [];

    /// <summary>A reachable type has no <c>[DataContract]</c>.</summary>
    public static readonly DiagnosticDescriptor ContractMissing = Create(
        "OES0001",
        "A type that crosses the wire is not a contract type",
        "contract-missing: '{0}' ({1}) has no [DataContract]; every type that crosses the wire is a contract type"
    );

    /// <summary><c>[DataContract]</c> carries an argument.</summary>
    public static readonly DiagnosticDescriptor ContractArgument = Create(
        "OES0002",
        "[DataContract] takes no argument",
        "contract-argument: [DataContract] of '{0}' sets {1}; the type id is the C# type name and no argument changes a form"
    );

    /// <summary>A public property is neither marked nor ignored.</summary>
    public static readonly DiagnosticDescriptor MemberUnmarked = Create(
        "OES0003",
        "A public property is neither a data member nor ignored",
        "member-unmarked: public property '{0}.{1}' has neither [DataMember] nor [IgnoreDataMember]; with a positional record write [property: DataMember]"
    );

    /// <summary><c>DataMember.Name</c> is refused.</summary>
    public static readonly DiagnosticDescriptor MemberName = Create(
        "OES0004",
        "[DataMember(Name = ...)] is refused",
        "member-name: [DataMember(Name = ...)] on '{0}.{1}' is refused; the wire name is the C# name with its first character lowered ('{2}')"
    );

    /// <summary><c>IsRequired</c> or <c>EmitDefaultValue</c> on a data member.</summary>
    public static readonly DiagnosticDescriptor MemberArgument = Create(
        "OES0006",
        "[DataMember] takes only Order",
        "member-argument: [DataMember({2})] on '{0}.{1}' is refused; every member is always written and always required"
    );

    /// <summary>A misuse of <c>[KnownType]</c> or of an abstract contract.</summary>
    public static readonly DiagnosticDescriptor KnownType = Create(
        "OES0008",
        "A union is declared wrongly",
        "known-type: {1} ('{0}')"
    );

    /// <summary><c>[EnumMember(Value = ...)]</c>.</summary>
    public static readonly DiagnosticDescriptor EnumMemberValue = Create(
        "OES0010",
        "[EnumMember(Value = ...)] is refused",
        "enum-member-value: [EnumMember(Value = ...)] on '{0}.{1}' is refused; an enum is written as its integer"
    );

    /// <summary><c>[CollectionDataContract]</c>.</summary>
    public static readonly DiagnosticDescriptor CollectionContract = Create(
        "OES0011",
        "[CollectionDataContract] is refused",
        "collection-contract: [CollectionDataContract] on '{0}' is refused; collections are the list and map kinds"
    );

    /// <summary>A serializer attribute of another library.</summary>
    public static readonly DiagnosticDescriptor ForeignAttribute = Create(
        "OES0012",
        "An attribute of another serializer is refused",
        "foreign-attribute: {1} on '{0}' is refused; nothing but the contract attributes may change a wire form"
    );

    /// <summary>A type that has no slot.</summary>
    public static readonly DiagnosticDescriptor NoSlot = Create(
        "OES0013",
        "A type has no wire kind",
        "no-slot: '{0}' at {1} has no wire kind; {2}"
    );

    /// <summary>Two contract types with one simple name.</summary>
    public static readonly DiagnosticDescriptor DuplicateTypeName = Create(
        "OES0014",
        "Two contract types have the same name",
        "duplicate-type-name: '{0}' and '{1}' are both named '{2}'; a type id is its simple name"
    );

    /// <summary>A contract record that is not sealed.</summary>
    public static readonly DiagnosticDescriptor NotSealed = Create(
        "OES0015",
        "A contract record is not sealed",
        "not-sealed: contract record '{0}' must be sealed; only an abstract union base is not"
    );

    /// <summary>Two members of one level share an order.</summary>
    public static readonly DiagnosticDescriptor DuplicateOrder = Create(
        "OES0016",
        "Two members of one level have the same order",
        "duplicate-order: members {1} of '{0}' declare the same Order {2} at inheritance level {3}; a tie is never broken (OT-WIRE-523)"
    );

    /// <summary>A member has a negative order.</summary>
    public static readonly DiagnosticDescriptor NegativeOrder = Create(
        "OES0017",
        "A member has a negative order",
        "negative-order: member '{1}' of '{0}' declares Order {2}; an order is 0 or more (OT-WIRE-523)"
    );

    /// <summary>A wire name occurs twice in a chain.</summary>
    public static readonly DiagnosticDescriptor DuplicateMemberName = Create(
        "OES0018",
        "A wire name occurs twice in a hierarchy",
        "duplicate-member-name: wire name '{1}' occurs twice in the chain of '{0}' ({2}); hiding a base member and names that differ only in the first letter's case are included (OT-WIRE-523)"
    );

    /// <summary>A wire name that is not a wire name.</summary>
    public static readonly DiagnosticDescriptor InvalidMemberName = Create(
        "OES0019",
        "A wire name is not valid",
        "invalid-member-name: wire name '{1}' of '{0}' does not match ^[a-z][A-Za-z0-9]*$ (OT-WIRE-527)"
    );

    /// <summary>A case id that is not a wire name.</summary>
    public static readonly DiagnosticDescriptor InvalidCaseId = Create(
        "OES0020",
        "A union case id is not valid",
        "invalid-case-id: case id '{1}' of union '{0}' does not match ^[a-z][A-Za-z0-9]*$ (OT-WIRE-527)"
    );

    /// <summary>A data member that is not an init-only property.</summary>
    public static readonly DiagnosticDescriptor NotImmutableMember = Create(
        "OES0022",
        "A contract member is not immutable",
        "not-immutable-member: '{0}.{1}' {2}; a contract member is an init-only property"
    );

    /// <summary>A mutable collection or array.</summary>
    public static readonly DiagnosticDescriptor MutableCollection = Create(
        "OES0023",
        "A contract uses a mutable collection",
        "mutable-collection: '{0}' at {1} is a mutable collection; use {2}"
    );

    /// <summary>A contract class that is not a record.</summary>
    public static readonly DiagnosticDescriptor NotARecord = Create(
        "OES0024",
        "A contract type is not a record",
        "not-a-record: contract type '{0}' must be a record; a DTO is immutable"
    );

    /// <summary>A contract the generated code cannot construct.</summary>
    public static readonly DiagnosticDescriptor NotConstructible = Create(
        "OES0025",
        "A contract cannot be constructed by the generated code",
        "not-constructible: '{0}' {1}"
    );

    /// <summary>A map whose key is not a string or a uuid.</summary>
    public static readonly DiagnosticDescriptor InvalidMapKey = Create(
        "OES0026",
        "A map key is not a string or a uuid",
        "invalid-map-key: map key '{0}' at {1} is refused; a map key is a string or a uuid, System.Guid (OT-WIRE-514)"
    );

    /// <summary>A defect of the generator itself.</summary>
    public static readonly DiagnosticDescriptor InternalError = Create(
        "OES0027",
        "The generator failed",
        "internal-error: the generator failed and emitted nothing: {0}; this is a defect of the generator, not of the contract"
    );

    /// <summary>A generic that grows without bound.</summary>
    public static readonly DiagnosticDescriptor GenericTooDeep = Create(
        "OES0028",
        "A generic grows without bound",
        "generic-too-deep: closed generic '{0}' nests its type arguments more than {1} deep or has more than {2} closures; a generic whose member uses a larger version of itself (Box<Box<T>>) cannot be generated"
    );

    /// <summary>Every descriptor, in id order.</summary>
    public static IReadOnlyList<DiagnosticDescriptor> All => _all;

    private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
    {
        var descriptor = new DiagnosticDescriptor(
            id,
            title,
            messageFormat,
            CATEGORY,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            helpLinkUri: "https://github.com/Objective-Holdings-Inc/OpenEndpoints/blob/main/docs/diagnostics.md#"
                + "oes"
                + id.Substring(3)
        );
        _all.Add(descriptor);
        return descriptor;
    }
}
