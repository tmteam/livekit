namespace LiveKit;

/// <summary>
/// Observable read-only collection with batched change notifications.
/// Single Changed event covers add, remove, and mixed operations.
/// </summary>
public interface ILiveCollection<T> : IEnumerable<T>
{
    int Count { get; }
    event Action<CollectionChange<T>> Changed;
}

/// <summary>
/// Describes what changed in a collection — added and/or removed items.
/// Read-only for consumers. Created internally by LiveCollection.
/// </summary>
public readonly struct CollectionChange<T>
{
    public IReadOnlyList<T> Added { get; }
    public IReadOnlyList<T> Removed { get; }
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0;

    internal CollectionChange(IReadOnlyList<T> added, IReadOnlyList<T> removed)
    {
        Added = added;
        Removed = removed;
    }
}