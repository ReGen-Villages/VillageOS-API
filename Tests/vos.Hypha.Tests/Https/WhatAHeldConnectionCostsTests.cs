using vos.Hypha.Https;
using vos.PlatformClient;
using vos.Tests.Shared;

namespace vos.Hypha.Tests.Https;

public class WhatAHeldConnectionCostsTests
{
    [MeasuredInALockTurnFact]
    public async Task The_memory_one_held_connection_keeps_is_measured()
    {
        const int connections = 1000;
        var now = new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Utc);
        var handler = new MockHttpMessageHandler(_ => TokenRoute.Granted(ServerUnderTest.TokenFor("editor")));
        var held = new HeldConnections(connections, () => now);

        var before = GC.GetTotalMemory(forceFullCollection: true);
        for (var connection = 0; connection < connections; connection++)
        {
            var person = $"access token of connection {connection}";
            await held.For($"connection {connection}", () => new HeldConnection(MyceliumClient.ForPerson(
                HttpsServerUnderTest.MyceliumUrl, HttpsServerUnderTest.ApiKey, () => person, handler, () => now,
                ServerProgram.Name))).Callers.ReadAsync();
        }
        var after = GC.GetTotalMemory(forceFullCollection: true);
        GC.KeepAlive(held);

        MeasuredInALockTurnFactAttribute.Write(
            $"MEASURED held connection: {(after - before) / connections} bytes each, over {held.Count} connections each holding one exchanged token and one caller");
    }
}
