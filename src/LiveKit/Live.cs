namespace LiveKit;

/// <summary>
/// Mutable implementation of ILive&lt;T&gt;.
/// Consumers see ILive&lt;T&gt; (read-only). Owner sets Value directly.
/// By default, deduplicates (same value = no event). Set alwaysNotify to override.
/// Reentrant value changes (setting value inside Changed handler) throw InvalidOperationException.
/// </summary>
public class Live<T> : ILive<T>
{
    private T _value;
    private readonly bool _alwaysNotify;
    private bool _firing;

    public Live(T initialValue = default!, bool alwaysNotify = false)
    {
        _value = initialValue;
        _alwaysNotify = alwaysNotify;
    }

    public T Value
    {
        get => _value;
        set
        {
            if (!_alwaysNotify && EqualityComparer<T>.Default.Equals(_value, value))
                return;
            if (_firing)
                throw new InvalidOperationException(
                    $"Reentrant value change on Live<{typeof(T).Name}>. " +
                    "Cannot set Value inside a Changed handler.");
            _value = value;
            _firing = true;
            try
            {
                Changed?.Invoke(new LiveUpdate(this, value));
            }
            finally
            {
                _firing = false;
            }
        }
    }

    object? ILive.Value => Value;
    public Type ValueType => typeof(T);

    public event Action<LiveUpdate>? Changed;

    /// <summary>Drop all external subscriptions to this value's Changed event.</summary>
    public void DropAllSubscriptions() => Changed = null;
}
