using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Shared;
using vos.Tests.Shared;

namespace vos.Service.Tributary.Tests;

public class TributaryWebApplicationFactory : ServiceWebApplicationFactory<Program>
{
    // Null is the service's default. A cache test points it at a folder of its own so runs cannot see each other's files.
    public string? CacheDirectory { get; set; }

    // Null is the service's default, a clock that follows the broker's.
    public ModelClock? Clock { get; init; }

    protected override void AddSettings(IWebHostBuilder builder)
    {
        if (CacheDirectory != null) builder.UseSetting("CacheDirectory", CacheDirectory);
    }

    protected override void ReplaceServices(IServiceCollection services)
    {
        if (Clock != null) services.AddSingleton(Clock);
    }
}
