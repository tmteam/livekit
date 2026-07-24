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
    where TKey : notnull
    where TItem : ILive
{
    private readonly Dictionary<TKey, TItem> _items = new();
    private readonly Dictionary<TKey, ItemChangeSubscription> _itemChangedSubscriptions = new();
    private readonly Dictionary<TKey, BatchOriginal> _batchOriginalItems = new();
    private readonly HashSet<TKey> _batchUpdatedKeys = new();
    private int _batchDepth;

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
        ArgumentNullException.ThrowIfNull(item);
        if (_items.TryGetValue(key, out var existing))
        {
            if (ReferenceEquals(existing, item))
                return;

            CaptureBatchOriginal(key);
            UnsubscribeFromItem(key, existing);
            _items[key] = item;
            SubscribeToItem(key, item);

            if (_batchDepth > 0)
                _batchUpdatedKeys.Remove(key);
            else
                Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyReplaced(key, existing, item));
            return;
        }

        CaptureBatchOriginal(key);
        _items.Add(key, item);
        SubscribeToItem(key, item);

        if (_batchDepth == 0)
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyAdded(key, item));
    }

    /// <summary>
    /// Remove item by key. Unsubscribes from item.Changed. Returns false if key not found.
    /// </summary>
    public bool Remove(TKey key)
    {
        if (!_items.TryGetValue(key, out var item))
            return false;

        CaptureBatchOriginal(key);
        UnsubscribeFromItem(key, item);
        _items.Remove(key);

        if (_batchDepth > 0)
            _batchUpdatedKeys.Remove(key);
        else
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyRemoved(key, item));
        return true;
    }

    /// <summary>
    /// Replace item at key. Unsubscribes old and subscribes new.
    /// Returns false if the key is missing or already references the same item.
    /// </summary>
    public bool Replace(TKey key, TItem newItem)
    {
        ArgumentNullException.ThrowIfNull(newItem);
        if (!_items.TryGetValue(key, out var oldItem))
            return false;
        if (ReferenceEquals(oldItem, newItem))
            return false;

        CaptureBatchOriginal(key);
        UnsubscribeFromItem(key, oldItem);
        _items[key] = newItem;
        SubscribeToItem(key, newItem);

        if (_batchDepth > 0)
            _batchUpdatedKeys.Remove(key);
        else
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyReplaced(key, oldItem, newItem));
        return true;
    }

    // ── Auto-tracking ──────────────────────────────────────

    private void SubscribeToItem(TKey key, TItem item)
    {
        if (item is ILiveChangeSignal signal)
        {
            Action handler = () => OnItemChanged(key, item);
            _itemChangedSubscriptions.Add(key, new ItemChangeSubscription(handler, null));
            signal.Invalidated += handler;
        }
        else
        {
            Action<LiveUpdate> handler = update =>
            {
                if (ReferenceEquals(update.Source, item))
                    OnItemChanged(key, item);
            };
            _itemChangedSubscriptions.Add(key, new ItemChangeSubscription(null, handler));
            item.Changed += handler;
        }
    }

    private void UnsubscribeFromItem(TKey key, TItem item)
    {
        if (!_itemChangedSubscriptions.Remove(key, out var subscription))
            return;
        if (subscription.SignalHandler != null && item is ILiveChangeSignal signal)
            signal.Invalidated -= subscription.SignalHandler;
        if (subscription.UpdateHandler != null)
            item.Changed -= subscription.UpdateHandler;
    }

    private void OnItemChanged(TKey key, TItem item)
    {
        if (!_items.TryGetValue(key, out var current) || !ReferenceEquals(current, item))
            return;

        if (_batchDepth > 0)
            _batchUpdatedKeys.Add(key);
        else
            Changed?.Invoke(LiveGroupChange<TKey, TItem>.OnlyUpdated(key, item));
    }

    private readonly record struct ItemChangeSubscription(
        Action? SignalHandler,
        Action<LiveUpdate>? UpdateHandler);

    private readonly record struct BatchOriginal(bool Existed, TItem? Item);

    private void CaptureBatchOriginal(TKey key)
    {
        if (_batchDepth == 0 || _batchOriginalItems.ContainsKey(key))
            return;

        _batchOriginalItems.Add(
            key,
            _items.TryGetValue(key, out var item)
                ? new BatchOriginal(true, item)
                : new BatchOriginal(false, default));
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
            _batchOriginalItems.Clear();
            _batchUpdatedKeys.Clear();
        }
    }

    private void EndBatch()
    {
        if (_batchDepth <= 0)
            throw new InvalidOperationException("No active batch to end.");
        if (--_batchDepth > 0) return;

        var originalItems = _batchOriginalItems;
        var updatedKeys = _batchUpdatedKeys;
        var updated = new List<(TKey, TItem)>(updatedKeys.Count);
        var added = new List<(TKey, TItem)>();
        var removed = new List<(TKey, TItem)>();
        var replaced = new List<(TKey, TItem, TItem)>();

        foreach (var (key, original) in originalItems)
        {
            var existsNow = _items.TryGetValue(key, out var currentItem);

            if (!original.Existed)
            {
                if (existsNow)
                    added.Add((key, currentItem!));
                continue;
            }

            var oldItem = original.Item!;
            if (!existsNow)
                removed.Add((key, oldItem));
            else if (!ReferenceEquals(oldItem, currentItem))
                replaced.Add((key, oldItem, currentItem!));
            else if (updatedKeys.Contains(key))
                updated.Add((key, currentItem!));
        }

        foreach (var key in updatedKeys)
        {
            if (originalItems.ContainsKey(key))
                continue;
            if (_items.TryGetValue(key, out var item))
                updated.Add((key, item));
        }

        var change = new LiveGroupChange<TKey, TItem>(
            updated, added, removed, replaced);
        _batchOriginalItems.Clear();
        _batchUpdatedKeys.Clear();

        if (change.HasChanges)
            Changed?.Invoke(change);
    }

    public sealed class BatchScope : IDisposable
    {
        private LiveGroup<TKey, TItem>? _owner;

        internal BatchScope(LiveGroup<TKey, TItem> owner)
        {
            _owner = owner;
            owner.StartBatch();
        }

        public void Dispose()
        {
            var owner = _owner;
            if (owner == null) return;
            _owner = null;
            owner.EndBatch();
        }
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
public class LiveGroup<TKey> : LiveGroup<TKey, ILive>
    where TKey : notnull
{ }
