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
    private readonly Dictionary<string, LinkedListNode<(string Connection, HeldConnection Held)>> _byConnection = new();
    private readonly LinkedList<(string Connection, HeldConnection Held)> _leastRecentlyUsedFirst = new();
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
            if (_byConnection.TryGetValue(connection, out var node))
            {
                _leastRecentlyUsedFirst.Remove(node);
                if (node.Value.Held.HeldUntil is not { } until || clock() < until)
                {
                    _leastRecentlyUsedFirst.AddLast(node);
                    return node.Value.Held;
                }

                _byConnection.Remove(connection);
            }

            while (_byConnection.Count >= cap && _leastRecentlyUsedFirst.First is { } oldest)
            {
                _byConnection.Remove(oldest.Value.Connection);
                _leastRecentlyUsedFirst.RemoveFirst();
            }

            var held = hold();
            _byConnection[connection] = _leastRecentlyUsedFirst.AddLast((connection, held));
            return held;
        }
    }
}
