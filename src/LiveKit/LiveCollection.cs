using System.Collections;

namespace LiveKit;

/// <summary>
/// Mutable implementation of ILiveCollection&lt;T&gt;.
/// Supports single-item and batched operations via Batch().
/// Events fire on the calling thread — consumers are responsible for UI dispatch.
/// </summary>
public class LiveCollection<T> : ILiveCollection<T>
{
    private readonly List<T> _items = new();
    private int _batchDepth;
    private List<T>? _pendingAdded;
    private List<T>? _pendingRemoved;

    public int Count => _items.Count;
    public event Action<CollectionChange<T>>? Changed;

    // ── Single-item operations (fire immediately outside batch) ──

    public void Add(T item)
    {
        _items.Add(item);
        if (_batchDepth > 0)
            _pendingAdded!.Add(item);
        else
            Changed?.Invoke(new CollectionChange<T>(new[] { item }, Array.Empty<T>()));
    }

    public bool Remove(T item)
    {
        if (!_items.Remove(item))
            return false;

        if (_batchDepth > 0)
            _pendingRemoved!.Add(item);
        else
            Changed?.Invoke(new CollectionChange<T>(Array.Empty<T>(), new[] { item }));
        return true;
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        var removed = _items.ToArray();
        _items.Clear();

        if (_batchDepth > 0)
            _pendingRemoved!.AddRange(removed);
        else
            Changed?.Invoke(new CollectionChange<T>(Array.Empty<T>(), removed));
    }

    // ── Bulk operations (single notification each) ────────────────

    /// <summary>Add multiple items — one event.</summary>
    public void AddRange(IEnumerable<T> items)
    {
        using (Batch())
            foreach (var item in items)
                Add(item);
    }

    /// <summary>Remove multiple items — one event.</summary>
    public void RemoveRange(IEnumerable<T> items)
    {
        using (Batch())
            foreach (var item in items)
                Remove(item);
    }

    /// <summary>Replace entire contents — one event with Removed (old) + Added (new).</summary>
    public void ReplaceAll(IEnumerable<T> newItems)
    {
        using (Batch())
        {
            Clear();
            foreach (var item in newItems)
                Add(item);
        }
    }

    // ── Batch operation (nested-safe, single notification) ───────

    public BatchScope Batch() => new BatchScope(this);

    private void StartBatch()
    {
        if (_batchDepth++ == 0)
        {
            _pendingAdded = new List<T>();
            _pendingRemoved = new List<T>();
        }
    }

    private void EndBatch()
    {
        if (--_batchDepth > 0)
            return;

        var added = _pendingAdded!;
        var removed = _pendingRemoved!;
        _pendingAdded = null;
        _pendingRemoved = null;

        var change = new CollectionChange<T>(added, removed);
        if (change.HasChanges)
            Changed?.Invoke(change);
    }

    public readonly struct BatchScope : IDisposable
    {
        private readonly LiveCollection<T> _owner;
        internal BatchScope(LiveCollection<T> owner) { _owner = owner; _owner.StartBatch(); }
        public void Dispose() => _owner.EndBatch();
    }

    // ── Snapshot ────────────────────────────────────────────────

    public List<T> Snapshot() => new List<T>(_items);

    // ── Cleanup ────────────────────────────────────────────────

    /// <summary>Drop all external subscriptions to this collection's Changed event.</summary>
    public void DropAllSubscriptions() => Changed = null;

    // ── IEnumerable ──────────────────────────────────────────────

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
