namespace LiveKit;

/// <summary>
/// Auto-unsubscribe on Dispose. Created via extension methods (<see cref="LiveExtensions"/>).
/// <para>Double dispose is safe (no-op).</para>
/// </summary>
public sealed class Subscription : IDisposable
{
    private Action? _dispose;

    internal Subscription(Action dispose) => _dispose = dispose;

    public void Dispose()
    {
        var dispose = _dispose;
        _dispose = null;
        dispose?.Invoke();
    }
}

/// <summary>
/// Collects multiple subscriptions for batch disposal.
/// <para>Adding to a disposed bag throws <see cref="ObjectDisposedException"/>.</para>
/// <para>Subscriptions are disposed in order of addition.</para>
/// </summary>
public class SubscriptionBag : IDisposable
{
    private readonly List<IDisposable> _items = new();
    private bool _disposed;

    public void Add(IDisposable subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        if (_disposed)
        {
            subscription.Dispose();
            throw new ObjectDisposedException(nameof(SubscriptionBag));
        }
        _items.Add(subscription);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        List<Exception>? errors = null;
        foreach (var item in _items)
        {
            try
            {
                item.Dispose();
            }
            catch (Exception error)
            {
                (errors ??= new List<Exception>()).Add(error);
            }
        }
        _items.Clear();
        if (errors != null)
            throw new AggregateException("One or more subscriptions failed to dispose.", errors);
    }
}

/// <summary>
/// Extension methods for subscribing to LiveKit primitives.
/// </summary>
public static class LiveExtensions
{
    internal static Subscription SubscribeInvalidated(this ILive source, Action handler)
    {
        if (source is ILiveChangeSignal signal)
        {
            signal.Invalidated += handler;
            return new Subscription(() => signal.Invalidated -= handler);
        }

        void OnChanged(LiveUpdate _) => handler();
        source.Changed += OnChanged;
        return new Subscription(() => source.Changed -= OnChanged);
    }

    /// <summary>Subscribe to future changes only (untyped).</summary>
    public static Subscription Subscribe(this ILive source, Action<LiveUpdate> handler)
    {
        source.Changed += handler;
        return new Subscription(() => source.Changed -= handler);
    }

    /// <summary>
    /// Subscribe and immediately call handler with current value, then on all future changes.
    /// <para>Warning: handler is called synchronously during this method. Avoid calling
    /// from constructors before full initialization.</para>
    /// </summary>
    public static Subscription SubscribeWithCurrent(this ILive source, Action<LiveUpdate> handler)
    {
        source.Changed += handler;
        var subscription = new Subscription(() => source.Changed -= handler);
        try
        {
            handler(new LiveUpdate(source, source.Value));
            return subscription;
        }
        catch
        {
            subscription.Dispose();
            throw;
        }
    }

    /// <summary>Subscribe to typed value changes — handler receives T directly, no casting.</summary>
    public static Subscription Subscribe<T>(this ILive<T> source, Action<T> handler)
    {
        source.ValueChanged += handler;
        return new Subscription(() => source.ValueChanged -= handler);
    }

    /// <summary>
    /// Subscribe with current value replay (typed). Handler receives T directly.
    /// <para>Warning: handler is called synchronously during this method.</para>
    /// </summary>
    public static Subscription SubscribeWithCurrent<T>(this ILive<T> source, Action<T> handler)
    {
        source.ValueChanged += handler;
        var subscription = new Subscription(() => source.ValueChanged -= handler);
        try
        {
            handler(source.Value);
            return subscription;
        }
        catch
        {
            subscription.Dispose();
            throw;
        }
    }

    /// <summary>Subscribe to collection changes (add/remove).</summary>
    public static Subscription Subscribe<T>(
        this ILiveCollection<T> source, Action<CollectionChange<T>> handler)
    {
        source.Changed += handler;
        return new Subscription(() => source.Changed -= handler);
    }

    /// <summary>Subscribe to group changes (update/add/remove/replace).</summary>
    public static Subscription Subscribe<TKey, TItem>(
        this ILiveGroup<TKey, TItem> source, Action<LiveGroupChange<TKey, TItem>> handler)
        where TKey : notnull
        where TItem : ILive
    {
        source.Changed += handler;
        return new Subscription(() => source.Changed -= handler);
    }

    /// <summary>
    /// Subscribe to ILive with automatic inner subscription management.
    /// When value changes, previous inner bag is disposed and builder runs with new value + fresh bag.
    /// <para>Builder is called immediately with current value.</para>
    /// <para>Dispose the returned IDisposable to clean up outer + current inner subscriptions.</para>
    /// </summary>
    public static IDisposable SubscribeNested<T>(
        this ILive<T> source,
        Action<T, SubscriptionBag> builder)
    {
        var innerBag = new SubscriptionBag();

        void OnChanged(T value)
        {
            innerBag.Dispose();
            innerBag = new SubscriptionBag();
            try
            {
                builder(value, innerBag);
            }
            catch
            {
                innerBag.Dispose();
                innerBag = new SubscriptionBag();
                throw;
            }
        }

        try
        {
            builder(source.Value, innerBag);
        }
        catch
        {
            innerBag.Dispose();
            throw;
        }

        var outerSub = source.Subscribe((Action<T>)OnChanged);

        return new NestedSubscription(outerSub, () => innerBag.Dispose());
    }

    /// <summary>
    /// Syntactic sugar: <c>source.Subscribe(handler).AddTo(bag)</c>
    /// instead of <c>bag.Add(source.Subscribe(handler))</c>.
    /// </summary>
    public static T AddTo<T>(this T subscription, SubscriptionBag bag) where T : IDisposable
    {
        bag.Add(subscription);
        return subscription;
    }
}

internal sealed class NestedSubscription : IDisposable
{
    private Subscription? _outer;
    private Action? _disposeInner;

    public NestedSubscription(Subscription outer, Action disposeInner)
    {
        _outer = outer;
        _disposeInner = disposeInner;
    }

    public void Dispose()
    {
        _outer?.Dispose();
        _disposeInner?.Invoke();
        _outer = null;
        _disposeInner = null;
    }
}
