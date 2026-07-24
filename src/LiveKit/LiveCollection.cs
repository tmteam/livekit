using System.Collections;

namespace LiveKit;

/// <summary>
/// Mutable implementation of <see cref="ILiveCollection{T}"/>.
/// Supports single-item and batched operations.
/// <para>Allows duplicates. Items are compared by reference (or Equals) for Remove.</para>
/// <para>Count and Snapshot reflect immediate state even inside batch. 
/// Changed event fires after batch ends.</para>
/// <para>Not thread-safe. Concurrent access corrupts state.</para>
/// </summary>
public class LiveCollection<T> : ILiveCollection<T>
{
    private readonly List<T> _items = new();
    private int _batchDepth;
    private List<T>? _pendingAdded;
    private List<T>? _pendingRemoved;

    /// <inheritdoc/>
    public int Count => _items.Count;

    /// <inheritdoc/>
    public event Action<CollectionChange<T>>? Changed;

    // ── Single-item operations ───────────────────────────────

    /// <summary>Add item. Fires Changed immediately (or accumulates in batch).</summary>
    public void Add(T item)
    {
        _items.Add(item);
        if (_batchDepth > 0)
            _pendingAdded!.Add(item);
        else
            Changed?.Invoke(CollectionChange<T>.OnlyAdded(item));
    }

    /// <summary>Remove first occurrence. Returns false if not found (no event).</summary>
    public bool Remove(T item)
    {
        var index = _items.IndexOf(item);
        if (index < 0)
            return false;

        var removedItem = _items[index];
        _items.RemoveAt(index);

        if (_batchDepth > 0)
            _pendingRemoved!.Add(removedItem);
        else
            Changed?.Invoke(CollectionChange<T>.OnlyRemoved(removedItem));
        return true;
    }

    /// <summary>Remove all items. No event if already empty.</summary>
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

    // ── Bulk operations (single event each) ──────────────────

    /// <summary>Add multiple items — one Changed event with all in Added[].</summary>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var materialized = items.ToArray();
        using (Batch())
            foreach (var item in materialized)
                Add(item);
    }

    /// <summary>Remove multiple items — one Changed event. Items not in collection are silently skipped.</summary>
    public void RemoveRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var materialized = items.ToArray();
        using (Batch())
            foreach (var item in materialized)
                Remove(item);
    }

    /// <summary>
    /// Replace entire contents atomically. One Changed event with Removed=[old] + Added=[new].
    /// </summary>
    public void ReplaceAll(IEnumerable<T> newItems)
    {
        ArgumentNullException.ThrowIfNull(newItems);
        var materialized = newItems.ToArray();
        using (Batch())
        {
            Clear();
            foreach (var item in materialized)
                Add(item);
        }
    }

    // ── Batch (nested-safe) ──────────────────────────────────

    /// <summary>
    /// Start a batch. Changes inside batch accumulate. Event fires when outermost batch ends.
    /// <para>Nested batches are safe — inner Dispose does nothing, only outermost fires.</para>
    /// </summary>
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
        if (_batchDepth <= 0)
            throw new InvalidOperationException("No active batch to end.");
        if (--_batchDepth > 0) return;

        var added = _pendingAdded!;
        var removed = _pendingRemoved!;
        _pendingAdded = null;
        _pendingRemoved = null;

        var change = new CollectionChange<T>(added, removed);
        if (change.HasChanges)
            Changed?.Invoke(change);
    }

    public sealed class BatchScope : IDisposable
    {
        private LiveCollection<T>? _owner;

        internal BatchScope(LiveCollection<T> owner)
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

    // ── Snapshot ──────────────────────────────────────────────

    /// <summary>Copy current items to a new list. Reflects immediate state (even inside batch).</summary>
    public List<T> Snapshot() => new List<T>(_items);

    // ── Cleanup ──────────────────────────────────────────────

    /// <summary>
    /// Remove all subscribers from Changed. Subscribers are NOT notified about removal.
    /// New subscriptions after this call work normally.
    /// </summary>
    public void DropAllSubscriptions() => Changed = null;


    // ── IEnumerable ──────────────────────────────────────────

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
