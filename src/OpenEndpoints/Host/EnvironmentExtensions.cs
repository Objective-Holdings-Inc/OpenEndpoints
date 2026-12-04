using Microsoft.Extensions.Hosting;

namespace Shared.Extensions;

/// <summary>
/// Stand-in for the originating host's environment helper so the imported handler compiles
/// without that host. S2 replaces this with <c>OpenEndpointsOptions.DetailedErrors</c>.
/// </summary>
internal static class EnvironmentExtensions
{
    public static bool AllowsDetailedErrors(IHostEnvironment environment) =>
        environment.IsDevelopment()
        || string.Equals(environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);
}
