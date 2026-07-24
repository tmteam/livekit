namespace LiveKit;

/// <summary>
/// A computed (derived) live value that is also disposable.
/// Dispose to unsubscribe from all dependencies.
/// </summary>
public interface ILiveComputed<T> : ILive<T>, IDisposable { }

/// <summary>
/// Internal implementation of computed (derived) ILive value.
/// Created via <see cref="LiveComputedExtensions"/>. Not instantiated directly.
/// <para>Eager evaluation: computes immediately on creation and on each dependency change.</para>
/// <para>Dedup: if recomputed value equals previous — no Changed event, cascade stops.</para>
/// <para>Circular/reentrant dependency guard: throws only when this computed value
/// is entered again before its current computation finishes. Deep acyclic chains are supported.</para>
/// <para>IDisposable: unsubscribes from all dependencies.</para>
/// </summary>
internal class ComputedLive<T> : ILiveComputed<T>, ILiveChangeSignal
{
    private readonly Func<T> _compute;
    private readonly List<Subscription> _subscriptions = new();
    private T _value;
    private bool _computing;
    private bool _disposed;

    public T Value
    {
        get
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ComputedLive<T>));
            return _value;
        }
    }

    object? ILive.Value => Value;
    public Type ValueType => typeof(T);
    public event Action<LiveUpdate>? Changed;
    public event Action<T>? ValueChanged;
    public event Action? Invalidated;

    internal ComputedLive(Func<T> compute, IEnumerable<ILive> dependencies)
    {
        _compute = compute;
        _value = compute();

        try
        {
            foreach (var dep in dependencies.Distinct<ILive>(ReferenceEqualityComparer.Instance))
                _subscriptions.Add(dep.SubscribeInvalidated(Recompute));
        }
        catch
        {
            foreach (var subscription in _subscriptions)
                subscription.Dispose();
            _subscriptions.Clear();
            throw;
        }
    }

    internal ComputedLive(Func<T> compute, Func<Action, Subscription> subscribe)
    {
        _compute = compute;
        _value = compute();
        _subscriptions.Add(subscribe(Recompute));
    }

    private void Recompute()
    {
        if (_disposed) return;
        if (_computing)
            throw new InvalidOperationException(
                $"Circular or reentrant dependency detected in Computed<{typeof(T).Name}>.");

        _computing = true;
        try
        {
            var newValue = _compute();
            if (!EqualityComparer<T>.Default.Equals(_value, newValue))
            {
                _value = newValue;
                Invalidated?.Invoke();
                ValueChanged?.Invoke(newValue);
                var changed = Changed;
                if (changed != null)
                    changed(new LiveUpdate(this, newValue));
            }
        }
        finally
        {
            _computing = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var sub in _subscriptions)
            sub.Dispose();
        _subscriptions.Clear();
        Changed = null;
        ValueChanged = null;
        Invalidated = null;
    }
}

/// <summary>
/// Internal implementation of computed value derived from a collection + per-item selector.
/// Subscribes to collection changes AND to selector(item) for each item.
/// </summary>
internal class CollectionComputedLive<TItem, TResult> : ILiveComputed<TResult>, ILiveChangeSignal
{
    private readonly ILiveCollection<TItem> _source;
    private readonly Func<TItem, ILive>? _selector;
    private readonly Func<IEnumerable<TItem>, TResult> _aggregator;
    private readonly Dictionary<object, Queue<Subscription>> _itemSubscriptions =
        new(typeof(TItem).IsValueType
            ? EqualityComparer<object>.Default
            : ReferenceEqualityComparer.Instance);
    private Subscription? _collectionSub;
    private TResult _value;
    private bool _computing;
    private bool _disposed;

    public TResult Value
    {
        get
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CollectionComputedLive<TItem, TResult>));
            return _value;
        }
    }

    object? ILive.Value => Value;
    public Type ValueType => typeof(TResult);
    public event Action<LiveUpdate>? Changed;
    public event Action<TResult>? ValueChanged;
    public event Action? Invalidated;

    internal CollectionComputedLive(
        ILiveCollection<TItem> source,
        Func<TItem, ILive>? selector,
        Func<IEnumerable<TItem>, TResult> aggregator)
    {
        _source = source;
        _selector = selector;
        _aggregator = aggregator;
        _value = aggregator(source);

        try
        {
            if (_selector != null)
            {
                foreach (var item in source)
                    SubscribeToItem(item);
            }

            _collectionSub = source.Subscribe(OnCollectionChanged);
        }
        catch
        {
            DisposeSubscriptions();
            throw;
        }
    }

    private void OnCollectionChanged(CollectionChange<TItem> change)
    {
        if (_selector != null)
        {
            foreach (var removed in change.Removed)
                UnsubscribeFromItem(removed);
            foreach (var added in change.Added)
                SubscribeToItem(added);
        }

        Recompute();
    }

    private void SubscribeToItem(TItem item)
    {
        if (_selector == null || item == null) return;
        var live = _selector(item) ??
                   throw new InvalidOperationException("The item selector returned null.");
        var key = (object)item;
        if (!_itemSubscriptions.TryGetValue(key, out var subscriptions))
        {
            subscriptions = new Queue<Subscription>();
            _itemSubscriptions.Add(key, subscriptions);
        }
        subscriptions.Enqueue(live.SubscribeInvalidated(Recompute));
    }

    private void UnsubscribeFromItem(TItem item)
    {
        if (item == null) return;
        var key = (object)item;
        if (!_itemSubscriptions.TryGetValue(key, out var subscriptions))
            return;

        subscriptions.Dequeue().Dispose();
        if (subscriptions.Count == 0)
            _itemSubscriptions.Remove(key);
    }

    private void Recompute()
    {
        if (_disposed) return;
        if (_computing)
            throw new InvalidOperationException(
                $"Circular or reentrant dependency detected in collection Computed<{typeof(TResult).Name}>.");

        _computing = true;
        try
        {
            var newValue = _aggregator(_source);
            if (!EqualityComparer<TResult>.Default.Equals(_value, newValue))
            {
                _value = newValue;
                Invalidated?.Invoke();
                ValueChanged?.Invoke(newValue);
                var changed = Changed;
                if (changed != null)
                    changed(new LiveUpdate(this, newValue));
            }
        }
        finally
        {
            _computing = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeSubscriptions();
        Changed = null;
        ValueChanged = null;
        Invalidated = null;
    }

    private void DisposeSubscriptions()
    {
        _collectionSub?.Dispose();
        _collectionSub = null;
        foreach (var subscriptions in _itemSubscriptions.Values)
        {
            foreach (var subscription in subscriptions)
                subscription.Dispose();
        }
        _itemSubscriptions.Clear();
    }
}

/// <summary>
/// Internal implementation of computed value derived from a group.
/// Group already auto-tracks item changes, so we just subscribe to group.Changed.
/// </summary>
internal class GroupComputedLive<TKey, TItem, TResult> : ILiveComputed<TResult>, ILiveChangeSignal
    where TKey : notnull
    where TItem : ILive
{
    private readonly ILiveGroup<TKey, TItem> _source;
    private readonly Func<ILiveGroup<TKey, TItem>, TResult> _compute;
    private TResult _value;
    private bool _computing;
    private bool _disposed;

    public TResult Value
    {
        get
        {
            if (_disposed) throw new ObjectDisposedException(nameof(GroupComputedLive<TKey, TItem, TResult>));
            return _value;
        }
    }

    object? ILive.Value => Value;
    public Type ValueType => typeof(TResult);
    public event Action<LiveUpdate>? Changed;
    public event Action<TResult>? ValueChanged;
    public event Action? Invalidated;

    internal GroupComputedLive(ILiveGroup<TKey, TItem> source, Func<ILiveGroup<TKey, TItem>, TResult> compute)
    {
        _source = source;
        _compute = compute;
        _value = compute(source);
        source.Changed += OnGroupChanged;
    }

    private void OnGroupChanged(LiveGroupChange<TKey, TItem> _) => Recompute();

    private void Recompute()
    {
        if (_disposed) return;
        if (_computing)
            throw new InvalidOperationException(
                $"Circular or reentrant dependency detected in group Computed<{typeof(TResult).Name}>.");

        _computing = true;
        try
        {
            var newValue = _compute(_source);
            if (!EqualityComparer<TResult>.Default.Equals(_value, newValue))
            {
                _value = newValue;
                Invalidated?.Invoke();
                ValueChanged?.Invoke(newValue);
                var changed = Changed;
                if (changed != null)
                    changed(new LiveUpdate(this, newValue));
            }
        }
        finally
        {
            _computing = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _source.Changed -= OnGroupChanged;
        Changed = null;
        ValueChanged = null;
        Invalidated = null;
    }
}

/// <summary>
/// Extension methods for creating computed (derived) live values.
/// <para>All computed values are ILive&lt;T&gt; + IDisposable. Dispose to unsubscribe from dependencies.</para>
/// <para>Selector/compute functions must be pure — do not read .Value of Live objects
/// not listed in dependencies. Hidden dependencies will not trigger recomputation.</para>
/// </summary>
public static class LiveComputedExtensions
{
    /// <summary>
    /// Derive a new value from a single source. Recomputes when source changes.
    /// <code>var color = state.Computed(s => s == Alarm ? Red : Green);</code>
    /// </summary>
    public static ILiveComputed<TResult> Computed<T, TResult>(
        this ILive<T> source,
        Func<T, TResult> selector)
        => new ComputedLive<TResult>(
            () => selector(source.Value),
            recompute => source.SubscribeInvalidated(recompute));

    /// <summary>
    /// Derive a new value from multiple sources. Recomputes when any dependency changes.
    /// <para>The deps array MUST contain all ILive objects whose .Value is read inside compute.
    /// Missing dependencies = silent bugs (value not updated).</para>
    /// <code>var color = new[] { state, quality }.Computed(() => CalcColor(state.Value, quality.Value));</code>
    /// </summary>
    public static ILiveComputed<T> Computed<T>(
        this IEnumerable<ILive> deps,
        Func<T> compute)
        => new ComputedLive<T>(compute, deps);

    /// <summary>
    /// Derive a value from collection structure (add/remove). Recomputes when items are added or removed.
    /// <para>Does NOT track changes to properties of items. For that, use the overload with selector.</para>
    /// <code>var count = widgets.Computed(items => items.Count());</code>
    /// </summary>
    public static ILiveComputed<TResult> Computed<TItem, TResult>(
        this ILiveCollection<TItem> source,
        Func<IEnumerable<TItem>, TResult> aggregator)
        => new CollectionComputedLive<TItem, TResult>(source, null, aggregator);

    /// <summary>
    /// Derive a value from collection structure + a property of each item.
    /// Recomputes when items are added/removed OR when selector(item) changes for any item.
    /// <para>Selector must be stable: same item → same ILive instance every time.</para>
    /// <code>
    /// var worstState = children.Computed(
    ///     child => child.State,
    ///     items => items.Max(c => c.State.Value));
    /// </code>
    /// </summary>
    public static ILiveComputed<TResult> Computed<TItem, TResult>(
        this ILiveCollection<TItem> source,
        Func<TItem, ILive> selector,
        Func<IEnumerable<TItem>, TResult> aggregator)
        => new CollectionComputedLive<TItem, TResult>(source, selector, aggregator);

    /// <summary>
    /// Derive a value from a group. Recomputes when any item in the group changes (auto-tracked).
    /// <code>var allValid = config.Computed(g => g.All(kv => IsValid(kv.Value)));</code>
    /// </summary>
    public static ILiveComputed<TResult> ComputedAggregate<TKey, TItem, TResult>(
        this ILiveGroup<TKey, TItem> source,
        Func<ILiveGroup<TKey, TItem>, TResult> compute)
        where TKey : notnull
        where TItem : ILive
        => new GroupComputedLive<TKey, TItem, TResult>(source, compute);
}
