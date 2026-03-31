namespace LiveKit;

/// <summary>
/// Observable value (untyped). Read-only for consumers.
/// Events fire on the calling thread — consumers are responsible for UI dispatch.
/// </summary>
public interface ILive
{
    object? Value { get; }
    Type ValueType { get; }
    event Action<LiveUpdate> Changed;
}

/// <summary>
/// Observable value (typed). Read-only for consumers.
/// Shares Changed event with ILive — single notification per update.
/// </summary>
public interface ILive<T> : ILive
{
    new T Value { get; }
}

/// <summary>
/// Describes a value change — source and new value.
/// Extensible: add OldValue, Timestamp, ChangeReason later without breaking consumers.
/// </summary>
public readonly struct LiveUpdate
{
    public ILive Source { get; }
    public object? Value { get; }

    public LiveUpdate(ILive source, object? value)
    {
        Source = source;
        Value = value;
    }
}