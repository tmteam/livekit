namespace LiveKit;

/// <summary>
/// Observable read-only collection with batched change notifications.
/// <para>Not thread-safe. All mutations and reads must happen on the same thread.</para>
/// </summary>
public interface ILiveCollection<T> : IEnumerable<T>
{
    /// <summary>Current number of items. Reflects immediate state (even inside batch).</summary>
    int Count { get; }

    /// <summary>
    /// Fires when items are added or removed.
    /// <para>Single event per mutation (or per batch). Carries Added[] and Removed[] lists.</para>
    /// <para>ReplaceAll generates Removed=[old items] + Added=[new items] in one event.</para>
    /// </summary>
    event Action<CollectionChange<T>> Changed;
}

/// <summary>
/// Event payload for <see cref="ILiveCollection{T}.Changed"/>.
/// Struct (zero allocations).
/// </summary>
public readonly struct CollectionChange<T>
{
    /// <summary>Items that were added in this change.</summary>
    public ChangeList<T> Added { get; }

    /// <summary>Items that were removed in this change.</summary>
    public ChangeList<T> Removed { get; }

    /// <summary>True if anything changed.</summary>
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0;

    internal CollectionChange(IReadOnlyList<T> added, IReadOnlyList<T> removed)
    {
        Added = new ChangeList<T>(added);
        Removed = new ChangeList<T>(removed);
    }

    internal static CollectionChange<T> OnlyAdded(T item) =>
        new(ChangeList<T>.Single(item), default);

    internal static CollectionChange<T> OnlyRemoved(T item) =>
        new(default, ChangeList<T>.Single(item));

    private CollectionChange(ChangeList<T> added, ChangeList<T> removed)
    {
        Added = added;
        Removed = removed;
    }
}
