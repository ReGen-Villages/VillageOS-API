namespace vos.Hypha.Https;

// Not safe for calls at the same time: whoever holds one locks around it.
internal sealed class LeastRecentlyUsed<TValue>(int most)
{
    private readonly Dictionary<string, LinkedListNode<(string Key, TValue Value)>> _byKey = new();
    private readonly LinkedList<(string Key, TValue Value)> _leastRecentlyUsedFirst = new();

    public int Count => _byKey.Count;

    public bool TryUse(string key, out TValue? value)
    {
        if (!_byKey.TryGetValue(key, out var node))
        {
            value = default;
            return false;
        }

        _leastRecentlyUsedFirst.Remove(node);
        _leastRecentlyUsedFirst.AddLast(node);
        value = node.Value.Value;
        return true;
    }

    public void Put(string key, TValue value)
    {
        if (_byKey.Remove(key, out var replaced)) _leastRecentlyUsedFirst.Remove(replaced);

        while (_byKey.Count >= most && _leastRecentlyUsedFirst.First is { } oldest)
        {
            _byKey.Remove(oldest.Value.Key);
            _leastRecentlyUsedFirst.RemoveFirst();
        }

        _byKey[key] = _leastRecentlyUsedFirst.AddLast((key, value));
    }
}
