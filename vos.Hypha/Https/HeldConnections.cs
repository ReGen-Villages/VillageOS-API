using vos.Hypha.Registry;
using vos.PlatformClient;

namespace vos.Hypha.Https;

public sealed class HeldConnection
{
    public HeldConnection(MyceliumClient client)
    {
        Client = client;
        Models = new ModelClients(client);
        Callers = new CallerSource(client, Models);
    }

    public MyceliumClient Client { get; }

    public ModelClients Models { get; }

    public CallerSource Callers { get; }

    public DateTime? HeldUntil => null;
}

public sealed class HeldConnections(int cap, Func<DateTime> clock)
{
    public int Count => 0;

    public HeldConnection For(string connection, Func<HeldConnection> hold) => hold();
}
