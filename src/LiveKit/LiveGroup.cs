using System.Collections;

namespace LiveKit;

/// <summary>
/// Mutable implementation of ILiveGroup with typed items.
/// Auto-subscribes to each item's Changed event — no manual NotifyItemUpdated needed.
/// Supports batched change notifications. Nested Batch() calls are safe.
/// Events fire on the calling thread.
/// </summary>
public class LiveGroup<TKey, TItem> : ILiveGroup<TKey, TItem>
    where TItem : ILive
{
    private readonly Dictionary<TKey, TItem> _items = new();
    private readonly Dictionary<ILive, TKey> _reverseMap = new();
    private int _batchDepth;
    private List<(TKey Key, TItem Item)>? _batchUpdated;
    private List<(TKey Key, TItem Item)>? _batchAdded;
    private List<(TKey Key, TItem Item)>? _batchRemoved;
    private List<(TKey Key, TItem Old, TItem New)>? _batchReplaced;

    public int Count => _items.Count;
    public event Action<LiveGroupChange<TKey, TItem>>? Changed;

    public TItem? this[TKey key] => _items.TryGetValue(key, out var item) ? item : default;

    // ── Add / Remove / Replace ─────────────────────────────

    public void Add(TKey key, TItem item)
    {
        // If key already exists, unsubscribe from old item first
        if (_items.TryGetValue(key, out var existing))
        {
            existing.Changed -= OnItemChanged;
            _reverseMap.Remove(existing);
        }

        _items[key] = item;
        _reverseMap[item] = key;
        item.Changed += OnItemChanged;

        if (_batchDepth > 0)
            _batchAdded!.Add((key, item));
        else
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyAdded(key, item));
    }

    public bool Remove(TKey key)
    {
        if (!_items.TryGetValue(key, out var item))
            return false;

        item.Changed -= OnItemChanged;
        _items.Remove(key);
        _reverseMap.Remove(item);

        if (_batchDepth > 0)
        {
            _batchRemoved!.Add((key, item));
            _batchUpdated?.RemoveAll(u => EqualityComparer<TKey>.Default.Equals(u.Key, key));
        }
        else
        {
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyRemoved(key, item));
        }
        return true;
    }

    public void Replace(TKey key, TItem newItem)
    {
        if (!_items.TryGetValue(key, out var oldItem))
            return;

        oldItem.Changed -= OnItemChanged;
        _items[key] = newItem;
        _reverseMap.Remove(oldItem);
        _reverseMap[newItem] = key;
        newItem.Changed += OnItemChanged;

        if (_batchDepth > 0)
        {
            _batchReplaced!.Add((key, oldItem, newItem));
            _batchUpdated?.RemoveAll(u => EqualityComparer<TKey>.Default.Equals(u.Key, key));
        }
        else
        {
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyReplaced(key, oldItem, newItem));
        }
    }

    // ── Auto-tracking: item Changed → group knows ──────────

    private void OnItemChanged(LiveUpdate u)
    {
        if (u.Source is not TItem item) return;
        if (!_reverseMap.TryGetValue(item, out var key)) return;

        if (_batchDepth > 0)
        {
            if (!_batchUpdated!.Any(x => EqualityComparer<TKey>.Default.Equals(x.Key, key)))
                _batchUpdated.Add((key, item));
        }
        else
        {
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyUpdated(key, item));
        }
    }

    // ── Batch (nested-safe, using pattern) ─────────────────

    public BatchScope Batch() => new BatchScope(this);

    private void StartBatch()
    {
        if (_batchDepth++ == 0)
        {
            _batchUpdated = new();
            _batchAdded = new();
            _batchRemoved = new();
            _batchReplaced = new();
        }
    }

    private void EndBatch()
    {
        if (--_batchDepth > 0) return;

        var change = new LiveGroupChange<TKey, TItem>(
            _batchUpdated!, _batchAdded!, _batchRemoved!, _batchReplaced!);
        _batchUpdated = _batchAdded = _batchRemoved = null;
        _batchReplaced = null;

        if (change.HasChanges)
            Changed?.Invoke(change);
    }

    public readonly struct BatchScope : IDisposable
    {
        private readonly LiveGroup<TKey, TItem> _owner;
        internal BatchScope(LiveGroup<TKey, TItem> owner) { _owner = owner; _owner.StartBatch(); }
        public void Dispose() => _owner.EndBatch();
    }

    // ── Snapshot ───────────────────────────────────────────

    public Dictionary<TKey, object?> Snapshot()
        => _items.ToDictionary(kv => kv.Key, kv => kv.Value.Value);

    // ── Cleanup ───────────────────────────────────────────

    /// <summary>Drop all external subscriptions to this group's Changed event.</summary>
    public void DropAllSubscriptions() => Changed = null;

    // ── IEnumerable ────────────────────────────────────────

    public IEnumerator<KeyValuePair<TKey, TItem>> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Shortcut: LiveGroup with untyped ILive items.
/// </summary>
public class LiveGroup<TKey> : LiveGroup<TKey, ILive> { }
