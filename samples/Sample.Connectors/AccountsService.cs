using OpenEndpoints.Interfaces;

namespace Sample.Connectors;

public sealed class AccountsService : ICatalogService
{
    public static string Id => "accounts";

    public static string Pattern => "v1";

    public static string Mount => "accounts/.well-known/accounts";

    public static IReadOnlyCollection<Enum>? Roles => null;

    public static string Description =>
        "Stands in for a catalog that a producer emits: one service, one hub and one duplex operation.";

    public static void RegisterHubs()
    {
        ConnectorsHub.Register();
    }
}
