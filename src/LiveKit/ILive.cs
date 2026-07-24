namespace LiveKit;

/// <summary>
/// Internal allocation-free invalidation signal used to compose built-in LiveKit primitives.
/// Public consumers should use the typed or untyped Changed events.
/// </summary>
internal interface ILiveChangeSignal
{
    event Action Invalidated;
}

/// <summary>
/// Observable value (untyped). Read-only for consumers.
/// <para>Events fire on the thread that sets the value. Consumers must dispatch to UI thread if needed.</para>
/// <para>Not thread-safe. All reads and writes must happen on the same thread.
/// Concurrent access from multiple threads will corrupt internal state (torn reads, lost events).</para>
/// </summary>
public interface ILive
{
    /// <summary>Current value. Can be read at any time (pull).</summary>
    object? Value { get; }

    /// <summary>Runtime type of the value (e.g., typeof(int), typeof(string)).</summary>
    Type ValueType { get; }

    /// <summary>
    /// Fires when value changes. Carries <see cref="LiveUpdate"/> with Source and new Value.
    /// <para>Deduplication: by default, setting the same value does not fire.
    /// Comparison uses <c>EqualityComparer&lt;T&gt;.Default</c>
    /// (value equality for structs, reference equality for objects unless Equals is overridden).</para>
    /// </summary>
    event Action<LiveUpdate> Changed;
}

/// <summary>
/// Observable value (typed). Read-only for consumers.
/// <para>Inherits Changed event from <see cref="ILive"/> — single event, no double-firing.</para>
/// </summary>
public interface ILive<T> : ILive
{
    /// <summary>Current typed value. No boxing for value types when read through this property.</summary>
    new T Value { get; }

    /// <summary>
    /// Typed change notification. Unlike <see cref="ILive.Changed"/>, value types are not boxed.
    /// Prefer this event when the value type is known.
    /// </summary>
    event Action<T> ValueChanged;
}

/// <summary>
/// Event payload for <see cref="ILive.Changed"/>.
/// Struct (zero allocations). Extensible — add OldValue, Timestamp later without breaking consumers.
/// </summary>
public readonly struct LiveUpdate
{
    /// <summary>Which ILive fired this event. Useful when one handler watches multiple values.</summary>
    public ILive Source { get; }

    /// <summary>New value (boxed for value types).</summary>
    public object? Value { get; }

    public LiveUpdate(ILive source, object? value)
    {
        Source = source;
        Value = value;
    }
}
