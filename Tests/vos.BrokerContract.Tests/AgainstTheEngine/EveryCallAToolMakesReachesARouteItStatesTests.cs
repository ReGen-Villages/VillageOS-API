using System.IO.Pipelines;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class EveryCallAToolMakesReachesARouteItStatesTests : IClassFixture<TheEngine>
{
    // The shared client exchanges its key for a token before a tool's first call, whichever tool it is.
    private static readonly (string Method, string Path) TheClientsOwnTokenExchange = ("POST", TokenRoute.Path);

    private readonly TheEngine _engine;

    public EveryCallAToolMakesReachesARouteItStatesTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task Each_call_a_tool_makes_reaches_a_route_the_tool_states()
    {
        var made = await _engine.Admin.PostAsJsonAsync(
            "/api/auth/keys", new { Name = $"route check {Guid.NewGuid():N}", Role = "admin" });
        made.EnsureSuccessStatusCode();
        var key = (await made.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rawKey").GetString()!;
        // Never disposed, because disposing it would dispose the engine's transport, which every case shares.
        var calls = new RoutesTheToolCalled(_engine.Transport);
        var toServer = new Pipe();
        var toChatApplication = new Pipe();
        var builder = Host.CreateApplicationBuilder();
        builder.Services
            .AddPlatformServer(ServerProgram.ClientFor(TheEngine.Url, key, calls))
            .WithStreamServerTransport(toServer.Reader.AsStream(), toChatApplication.Writer.AsStream());
        using var host = builder.Build();
        await host.StartAsync();
        await using var chatApplication = await McpClient.CreateAsync(
            new StreamClientTransport(toServer.Writer.AsStream(), toChatApplication.Reader.AsStream()));
        var stated = EveryRouteMyceliumAnswersIsStatedByAToolOrExcludedTests.RoutesStatedByTheServersTools();

        var unstated = new List<string>();
        foreach (var tool in await chatApplication.ListToolsAsync())
        {
            calls.Forget();
            await chatApplication.CallToolAsync(tool.Name, EveryToolAKeyIsListedIsOneMyceliumLetsItCallTests.ArgumentsFor(tool.ProtocolTool));
            unstated.AddRange(calls.Called
                .Where(call => call != TheClientsOwnTokenExchange)
                .Where(call => !stated[tool.Name].Any(route => RouteCoverage.IsReachedBy(route, call)))
                .Select(call => $"{tool.Name} called {call.Method} {call.Path}"));
        }

        unstated.Should().BeEmpty();
        await host.StopAsync();
    }
}
