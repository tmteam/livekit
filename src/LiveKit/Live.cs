namespace LiveKit;

/// <summary>
/// Mutable implementation of <see cref="ILive{T}"/>. Owner sets Value, consumers observe via Changed.
/// <para>Deduplication: same value = no event (using <c>EqualityComparer&lt;T&gt;.Default</c>).
/// Override with <c>alwaysNotify: true</c> in constructor.</para>
/// <para>Reentrance guard: setting Value inside a Changed handler throws <see cref="InvalidOperationException"/>.</para>
/// <para>Not thread-safe. Concurrent read/write from different threads corrupts state.</para>
/// </summary>
public class Live<T> : ILive<T>, ILiveChangeSignal
{
    private T _value;
    private readonly bool _alwaysNotify;
    private readonly IEqualityComparer<T> _comparer;
    private bool _firing;

    /// <param name="initialValue">Starting value.</param>
    /// <param name="alwaysNotify">If true, fires Changed even when new value equals old.</param>
    /// <param name="comparer">Optional equality comparer used for deduplication.</param>
    public Live(
        T initialValue = default!,
        bool alwaysNotify = false,
        IEqualityComparer<T>? comparer = null)
    {
        _value = initialValue;
        _alwaysNotify = alwaysNotify;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    /// <summary>
    /// Get or set the value. Setter fires Changed if value differs (or alwaysNotify is true).
    /// <para>Setting value inside a Changed handler throws InvalidOperationException.</para>
    /// </summary>
    public T Value
    {
        get => _value;
        set
        {
            if (!_alwaysNotify && _comparer.Equals(_value, value))
                return;
            if (_firing)
                throw new InvalidOperationException(
                    $"Reentrant value change on Live<{typeof(T).Name}>. " +
                    "Cannot set Value inside a Changed handler.");
            _value = value;
            _firing = true;
            try
            {
                Invalidated?.Invoke();
                ValueChanged?.Invoke(value);
                var changed = Changed;
                if (changed != null)
                    changed(new LiveUpdate(this, value));
            }
            finally
            {
                _firing = false;
            }
        }
    }

    object? ILive.Value => Value;

    /// <inheritdoc/>
    public Type ValueType => typeof(T);

    /// <inheritdoc/>
    public event Action<LiveUpdate>? Changed;

    /// <inheritdoc/>
    public event Action<T>? ValueChanged;

    event Action ILiveChangeSignal.Invalidated
    {
        add => Invalidated += value;
        remove => Invalidated -= value;
    }

    private event Action? Invalidated;

    /// <summary>
    /// Remove all subscribers from Changed event. Subscribers are NOT notified about removal.
    /// New subscriptions after this call work normally.
    /// </summary>
    public void DropAllSubscriptions()
    {
        Changed = null;
        ValueChanged = null;
    }

}
