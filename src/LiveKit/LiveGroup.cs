using System.Collections;

namespace LiveKit;

/// <summary>
/// Mutable implementation of <see cref="ILiveGroup{TKey,TItem}"/>.
/// <para><b>Auto-tracking:</b> subscribes to item.Changed at Add(), unsubscribes at Remove()/Replace().
/// When a Live value changes — group detects automatically, no manual notification needed.</para>
/// <para><b>Batching:</b> using(group.Batch()) accumulates changes. Only outermost batch fires event.
/// Nested batches are safe.</para>
/// <para><b>Key overwrite:</b> Add() with existing key overwrites. Old item is unsubscribed.</para>
/// <para><b>Multi-group:</b> one Live can be in multiple groups. All groups receive notifications.</para>
/// <para><b>Snapshot/Count:</b> reflect immediate state, even inside batch.</para>
/// <para>Not thread-safe. Concurrent access corrupts state (Dictionary is not thread-safe).</para>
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

    /// <inheritdoc/>
    public int Count => _items.Count;
    
    /// <inheritdoc/>
    public event Action<LiveGroupChange<TKey, TItem>>? Changed;

    /// <inheritdoc/>
    public TItem? this[TKey key] => _items.TryGetValue(key, out var item) ? item : default;

    // ── Add / Remove / Replace ─────────────────────────────

    /// <summary>
    /// Add item with key. Subscribes to item.Changed for auto-tracking.
    /// <para>If key exists, old item is unsubscribed and overwritten.</para>
    /// </summary>
    public void Add(TKey key, TItem item)
    {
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

    /// <summary>
    /// Remove item by key. Unsubscribes from item.Changed. Returns false if key not found.
    /// </summary>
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

    /// <summary>
    /// Replace item at key. Unsubscribes old, subscribes new. No-op if key not found.
    /// </summary>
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

    // ── Auto-tracking ──────────────────────────────────────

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

    // ── Batch ──────────────────────────────────────────────

    /// <summary>
    /// Start a batch. All changes accumulate until outermost batch ends.
    /// <para>Nested batches are safe. Inner Dispose does nothing.</para>
    /// </summary>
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

    /// <summary>Copy all current values to a dictionary. Reflects immediate state.</summary>
    public Dictionary<TKey, object?> Snapshot()
        => _items.ToDictionary(kv => kv.Key, kv => kv.Value.Value);

    // ── Cleanup ───────────────────────────────────────────

    /// <summary>
    /// Remove all external subscribers from Changed. Internal auto-tracking stays active.
    /// Subscribers are NOT notified about removal. New subscriptions work normally.
    /// </summary>
    public void DropAllSubscriptions() => Changed = null;


    // ── IEnumerable ────────────────────────────────────────

    public IEnumerator<KeyValuePair<TKey, TItem>> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Shortcut: LiveGroup with untyped <see cref="ILive"/> items. For mixed-type groups.
/// </summary>
public class LiveGroup<TKey> : LiveGroup<TKey, ILive> { }
