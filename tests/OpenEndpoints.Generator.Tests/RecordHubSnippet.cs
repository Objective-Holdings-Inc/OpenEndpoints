// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Generator.Tests;

internal static class RecordHubSnippet
{
    internal const string Body = """
        using System.Runtime.Serialization;

        namespace Probe;

        [DataContract]
        public sealed record Note
        {
            [property: DataMember(Order = 0)]
            public Guid Id { get; init; }

            [property: DataMember(Order = 1)]
            public required string Title { get; init; }
        }

        [DataContract]
        public sealed record NotePatch
        {
            [property: DataMember(Order = 0)]
            public required string Title { get; init; }
        }

        public sealed class OpenParams
        {
            public Guid Id { get; init; }
        }

        public sealed class NotesService : ICatalogService
        {
            public static string Id => "notes";
            public static string Pattern => "v1";
            public static string Mount => "notes";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static void RegisterHubs()
            {
                NotesHub.Register();
            }
        }

        public sealed class NotesHub : Hub<NotesHub>, IRecordHub<Note, NotePatch>
        {
            public static string Id => "notes";
            public static string Pattern => "notes";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class OpenOperation : IHubOperation<OpenParams, NotePatch, Note>
            {
                public static string Name => "Open";
                public static string Pattern => "open/{id}";
                public static OperationShapes Shape => OperationShapes.Duplex;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems =>
                    [HttpStatusCode.Unauthorized, HttpStatusCode.NotFound];
                OPEN_MEMBERS
            }
            EXTRA_OPS
        }
        """;
}
