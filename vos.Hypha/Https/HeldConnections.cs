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

    public DateTime? HeldUntil => Models.Held.Append(Client).Max(client => client.HeldUntil);
}

// A connection dropped here only exchanges its token again on its next call.
public sealed class HeldConnections(int cap, Func<DateTime> clock)
{
    private readonly LeastRecentlyUsed<HeldConnection> _byConnection = new(cap);
    private readonly Lock _changing = new();

    public int Count
    {
        get
        {
            lock (_changing) return _byConnection.Count;
        }
    }

    public HeldConnection For(string connection, Func<HeldConnection> hold)
    {
        lock (_changing)
        {
            if (_byConnection.TryUse(connection, out var held) && (held!.HeldUntil is not { } until || clock() < until))
                return held;

            var heldAnew = hold();
            _byConnection.Put(connection, heldAnew);
            return heldAnew;
        }
    }
}
