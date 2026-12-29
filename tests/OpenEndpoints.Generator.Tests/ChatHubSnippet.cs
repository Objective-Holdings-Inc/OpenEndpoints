// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Generator.Tests;

internal static class ChatHubSnippet
{
    internal const string Body = """
        using System.Runtime.Serialization;

        namespace Probe;

        [DataContract]
        public sealed record Message
        {
            [property: DataMember(Order = 0)]
            public Guid Id { get; init; }

            [property: DataMember(Order = 1)]
            public required string Text { get; init; }
        }

        public sealed class ChatParams
        {
            public Guid Id { get; init; }
        }

        public sealed class ChatService : ICatalogService
        {
            public static string Id => "chat";
            public static string Pattern => "v1";
            public static string Mount => SERVICE_MOUNT;
            public static IReadOnlyCollection<Enum>? Roles => SERVICE_ROLES;
            public static void RegisterHubs()
            {
                MessagesHub.Register();
            }
        }

        EXTRA_TYPES
        public sealed class MessagesHub : Hub<MessagesHub>, HUB_IFACES
        {
            public static string Id => HUB_ID;
            public static string Pattern => "messages";
            public static IReadOnlyCollection<Enum>? Roles => HUB_ROLES;

            public sealed class ChatOperation : IHubOperation<ChatParams, Message, Message>
            {
                public static string Name => "Chat";
                public static string Pattern => "chat/{id}";
                public static OperationShapes Shape => SHAPE;
                public static EndpointMethods Method => METHOD;
                public static IReadOnlyCollection<string> Transports => TRANSPORTS;
                public static IReadOnlyCollection<HttpStatusCode> Problems => PROBLEMS;
                CHAT_MEMBERS
            }
            EXTRA_OPS
        }
        """;
}
