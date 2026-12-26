namespace vos.Hypha.Https;

// Until protocol 2025-11-25 an application declares that it draws views only in its first request, and this server keeps no session.
public sealed class ConnectionsThatDrawViews(int most = ConnectionsThatDrawViews.MostRemembered)
{
    public const int MostRemembered = 10_000;

    private readonly LeastRecentlyUsed<bool> _byConnection = new(most);
    private readonly Lock _changing = new();

    public void Remember(string connection, bool drawsViews)
    {
        lock (_changing) _byConnection.Put(connection, drawsViews);
    }

    public bool Draws(string connection)
    {
        lock (_changing) return _byConnection.TryUse(connection, out var drawsViews) && drawsViews;
    }
}
