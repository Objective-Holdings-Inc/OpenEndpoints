using System.Net;
using OpenEndpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace Sample.Chat;

public sealed class MessagesHub : Hub<MessagesHub>, IHub
{
    public static string Id => "messages";

    public static string Pattern => "messages";

    public static IReadOnlyCollection<Enum>? Roles => null;

    public sealed class ChatOperation : IHubOperation<ChatParams, Message, Message>
    {
        public static string Name => "Chat";

        public static string Pattern => "chat/{id}";

        public static OperationShapes Shape => OperationShapes.Duplex;

        public static EndpointMethods Method => EndpointMethods.Get;

        public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];

        public static IReadOnlyCollection<HttpStatusCode> Problems =>
            [HttpStatusCode.Unauthorized, HttpStatusCode.NotFound];
    }
}
