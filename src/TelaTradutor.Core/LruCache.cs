namespace TelaTradutor.Core;

/// <summary>Cache pequeno e seguro entre threads, com descarte do item menos usado.</summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    private readonly int _capacity;
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map = new();
    private readonly LinkedList<(TKey Key, TValue Value)> _order = new();
    private readonly object _gate = new();

    public LruCache(int capacity) => _capacity = Math.Max(1, capacity);

    public int Count { get { lock (_gate) return _map.Count; } }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }
        value = default!;
        return false;
    }

    public void Add(TKey key, TValue value)
    {
        lock (_gate)
        {
            if (_map.Remove(key, out var old)) _order.Remove(old);
            _map[key] = _order.AddFirst((key, value));
            while (_map.Count > _capacity)
            {
                var last = _order.Last!;
                _order.RemoveLast();
                _map.Remove(last.Value.Key);
            }
        }
    }

    public void Remove(TKey key)
    {
        lock (_gate)
            if (_map.Remove(key, out var node)) _order.Remove(node);
    }

    /// <summary>Copia do conteudo, do mais antigo ao mais recente.</summary>
    public List<(TKey Key, TValue Value)> Export()
    {
        lock (_gate) return _order.Reverse().ToList();
    }

    public void Clear()
    {
        lock (_gate) { _map.Clear(); _order.Clear(); }
    }
}
