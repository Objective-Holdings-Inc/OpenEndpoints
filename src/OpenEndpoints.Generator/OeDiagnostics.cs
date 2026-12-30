// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

/// <summary>
/// Generator diagnostics. Every one is an error. The message starts with the code name so tests
/// can match without parsing the whole string. Ids <c>OE0001</c> to <c>OE0010</c> are the S4
/// walking-skeleton set; <c>OE0035</c> and <c>OE0036</c> are the anonymous-operation rules
/// (OT-CAT-120), and <c>OE0037</c> is the OpenEndpoints fail-closed restriction refusing
/// <c>IsAnonymous => true</c> under non-empty effective <c>Roles</c>.
/// </summary>
internal static class OeDiagnostics
{
    private const string CATEGORY = "OpenEndpoints.OpenApi";
    private static readonly List<DiagnosticDescriptor> All = new List<DiagnosticDescriptor>();

    internal static readonly DiagnosticDescriptor PatternNotConstant = Create(
        "OE0001",
        "Endpoint Pattern is not a constant string",
        "pattern-not-constant: '{0}' Pattern must be a constant string"
    );

    internal static readonly DiagnosticDescriptor MethodNotConstant = Create(
        "OE0002",
        "Endpoint Method is not a constant EndpointMethods value",
        "method-not-constant: '{0}' Method must be a constant EndpointMethods value"
    );

    internal static readonly DiagnosticDescriptor NameNotConstant = Create(
        "OE0003",
        "Endpoint Name is not a constant string",
        "name-not-constant: '{0}' Name must be a constant string"
    );

    internal static readonly DiagnosticDescriptor DisplayNameNotConstant = Create(
        "OE0004",
        "Endpoint DisplayName is not a constant string",
        "display-name-not-constant: '{0}' DisplayName must be a constant string"
    );

    internal static readonly DiagnosticDescriptor DescriptionNotConstant = Create(
        "OE0005",
        "Endpoint Description is not a constant string",
        "description-not-constant: '{0}' Description must be a constant string"
    );

    internal static readonly DiagnosticDescriptor ProblemsNotConstant = Create(
        "OE0006",
        "Endpoint Problems is not a constant collection",
        "problems-not-constant: '{0}' Problems must be a constant collection of HttpStatusCode values"
    );

    internal static readonly DiagnosticDescriptor RolesNotConstant = Create(
        "OE0007",
        "Endpoint Roles is not a constant collection or null",
        "roles-not-constant: '{0}' Roles must be null or a constant collection of enum members"
    );

    internal static readonly DiagnosticDescriptor TagsOrObsoleteNotConstant = Create(
        "OE0008",
        "Endpoint Tags or IsObsolete is not a constant, or a group Pattern is not a constant",
        "tags-or-obsolete-not-constant: '{0}' {1} must be a constant"
    );

    internal static readonly DiagnosticDescriptor TypeNotDescribable = Create(
        "OE0009",
        "A type, path or schema cannot be described statically",
        "type-not-describable: {0}"
    );

    internal static readonly DiagnosticDescriptor RegistrationNotStatic = Create(
        "OE0010",
        "Group registration is not statically analyzable",
        "registration-not-static: '{0}' {1} is not statically analyzable; each statement must be Type.Register(builder)"
    );

    internal static readonly DiagnosticDescriptor SchemaNameCollision = Create(
        "OE0020",
        "Two types share one schema name",
        "schema-name-collision: '{0}' is used by '{1}' and '{2}'; give one [OpenApiSchemaName]"
    );

    internal static readonly DiagnosticDescriptor ProfileInvalid = Create(
        "OE0021",
        "openendpoints.profile.json is not valid",
        "{0}"
    );

    internal static readonly DiagnosticDescriptor MergedDocumentNotSingle = Create(
        "OE0022",
        "More than one, or an unreadable, AdditionalFiles item carries OpenEndpointsMerged",
        "merged-document-not-single: {0} AdditionalFiles items carry OpenEndpointsMerged and {1} of them can be read; exactly one readable item may carry it"
    );

    internal static readonly DiagnosticDescriptor InvalidSchemaName = Create(
        "OE0023",
        "An [OpenApiSchemaName] value is not a valid OpenAPI component key",
        "invalid-schema-name: [OpenApiSchemaName] must be a non-empty string matching ^[a-zA-Z0-9.\\-_]+$"
    );

    internal static readonly DiagnosticDescriptor HubMetadataNotConstant = Create(
        "OE0030",
        "Hub metadata is not a constant",
        "hub-metadata-not-constant: '{0}' {1} must be a constant"
    );

    internal static readonly DiagnosticDescriptor HubOperationMetadataNotConstant = Create(
        "OE0031",
        "Hub operation metadata is not a constant",
        "hub-operation-metadata-not-constant: '{0}' {1} must be a constant"
    );

    internal static readonly DiagnosticDescriptor CatalogServiceMetadataNotConstant = Create(
        "OE0032",
        "Catalog service metadata is not a constant",
        "catalog-service-metadata-not-constant: '{0}' {1} must be a constant"
    );

    internal static readonly DiagnosticDescriptor InvalidCatalogId = Create(
        "OE0033",
        "A catalog id is not lowercase words joined by hyphens",
        "invalid-catalog-id: '{0}' id '{1}' is not lowercase words joined by hyphens"
    );

    internal static readonly DiagnosticDescriptor InvalidTransports = Create(
        "OE0034",
        "A hub operation lists transports that OT-CAT-061 refuses",
        "invalid-transports: '{0}' ({1}) lists [{2}]; OT-CAT-061: {3}"
    );

    internal static readonly DiagnosticDescriptor RouteCollision = Create(
        "OE0038",
        "The route of a session-only hub operation is taken",
        "route-collision: '{0}' is a hub operation that lists no rest and answers 405 at '{1}', which is also {2}; OT-CAT-061: its composed path is still a route that no other operation may take"
    );

    internal static readonly DiagnosticDescriptor InvalidParameterType = Create(
        "OE0039",
        "A hub operation path parameter is not of a kind with a canonical text in a path",
        "invalid-parameter-type: '{0}' path parameter '{1}' is of type {2}; OT-CAT-062: a path parameter is a boolean, string, uuid, date, time, datetime, an integer kind or an enum, never nullable"
    );

    internal static readonly DiagnosticDescriptor InvalidContentType = Create(
        "OE0040",
        "Endpoint ContentType is not a constant valid media type",
        "invalid-content-type: '{0}' ContentType must be a constant media type in 'type/subtype' form with no wildcards, whitespace, or control characters"
    );

    internal static readonly DiagnosticDescriptor AnonymousOnPush = Create(
        "OE0035",
        "A push operation is marked anonymous",
        "anonymous-on-push: '{0}' is a push operation and cannot be anonymous; OT-CAT-120: the server calls a push and no client does",
        notConfigurable: true
    );

    internal static readonly DiagnosticDescriptor AnonymousOnRecord = Create(
        "OE0036",
        "An operation of a record hub is marked anonymous",
        "anonymous-on-record: '{0}' is an operation of record hub '{1}' and cannot be anonymous; OT-CAT-120: the read and write checks of a record judge the principal of the session",
        notConfigurable: true
    );

    internal static readonly DiagnosticDescriptor AnonymousWithRoles = Create(
        "OE0037",
        "An anonymous operation has effective roles",
        "anonymous-with-roles: '{0}' is anonymous but its effective Roles are [{1}]; OpenEndpoints refuses IsAnonymous => true under non-empty effective Roles, so the Roles of the hub (else of the service) must be null or empty",
        notConfigurable: true
    );

    internal static readonly DiagnosticDescriptor ParameterNotBindable = Create(
        "OE0301",
        "A request member cannot be bound from a route value, the query, a header or the form",
        "parameter-not-bindable: '{0}' member '{1}' of type '{2}' cannot be bound; use a string, bool, an integer or float kind, decimal, Decimal128, Guid, DateOnly, TimeOnly, DateTimeOffset, an enum, or a nullable of one",
        notConfigurable: true
    );

    internal static readonly DiagnosticDescriptor RequestNotConstructible = Create(
        "OE0302",
        "A request bound from parameters or a form cannot be built",
        "request-not-constructible: '{0}' request '{1}' needs a public parameterless constructor and public settable or init properties",
        notConfigurable: true
    );

    internal static IReadOnlyList<DiagnosticDescriptor> AllDescriptors => All;

    internal static Diagnostic Error(
        DiagnosticDescriptor descriptor,
        Location location,
        params object[] args
    ) => Diagnostic.Create(descriptor, location, args);

    /// <summary>
    /// A refusal that says why no catalog or document was written is
    /// <paramref name="notConfigurable"/>: a project cannot lower or suppress it in an editorconfig
    /// or a pragma (docs/diagnostics.md lists them).
    /// </summary>
    private static DiagnosticDescriptor Create(
        string id,
        string title,
        string message,
        bool notConfigurable = false
    )
    {
        var descriptor = new DiagnosticDescriptor(
            id,
            title,
            message,
            CATEGORY,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            customTags: notConfigurable ? [WellKnownDiagnosticTags.NotConfigurable] : []
        );
        All.Add(descriptor);
        return descriptor;
    }
}
