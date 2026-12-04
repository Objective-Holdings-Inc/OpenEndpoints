using OpenEndpoints.Interfaces;

namespace Sample.Chat;

public sealed class ChatService : ICatalogService
{
    public static string Id => "chat";

    public static string Pattern => "v1";

    public static string Mount => "chat";

    public static IReadOnlyCollection<Enum>? Roles => null;

    public static void RegisterHubs()
    {
        MessagesHub.Register();
    }
}
