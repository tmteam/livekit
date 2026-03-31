namespace LiveKit;

/// <summary>
/// Keyed group of observable values with batched change notifications.
/// TItem is the common interface for all items in the group (ILive, IProperty, IBinding, etc.)
/// </summary>
public interface ILiveGroup<TKey, TItem> : IEnumerable<KeyValuePair<TKey, TItem>>
    where TItem : ILive
{
    int Count { get; }
    TItem? this[TKey key] { get; }
    event Action<LiveGroupChange<TKey, TItem>> Changed;
}

/// <summary>
/// Shortcut: keyed group of ILive (untyped items).
/// </summary>
public interface ILiveGroup<TKey> : ILiveGroup<TKey, ILive> { }

/// <summary>
/// Describes what changed in a group — updated values, added, removed, replaced items.
/// Read-only for consumers. Created internally by LiveGroup.
/// </summary>
public readonly struct LiveGroupChange<TKey, TItem>
{
    public IReadOnlyList<(TKey Key, TItem Item)> Updated { get; }
    public IReadOnlyList<(TKey Key, TItem Item)> Added { get; }
    public IReadOnlyList<(TKey Key, TItem Item)> Removed { get; }
    public IReadOnlyList<(TKey Key, TItem OldItem, TItem NewItem)> Replaced { get; }

    public bool HasChanges =>
        Updated.Count > 0 || Added.Count > 0 ||
        Removed.Count > 0 || Replaced.Count > 0;

    internal LiveGroupChange(
        IReadOnlyList<(TKey, TItem)> updated,
        IReadOnlyList<(TKey, TItem)> added,
        IReadOnlyList<(TKey, TItem)> removed,
        IReadOnlyList<(TKey, TItem, TItem)>? replaced = null)
    {
        Updated = updated;
        Added = added;
        Removed = removed;
        Replaced = replaced ?? Array.Empty<(TKey, TItem, TItem)>();
    }

    internal static readonly IReadOnlyList<(TKey, TItem)> Empty = Array.Empty<(TKey, TItem)>();
    internal static readonly IReadOnlyList<(TKey, TItem, TItem)> EmptyReplaced = Array.Empty<(TKey, TItem, TItem)>();

    internal static LiveGroupChange<TKey, TItem> OnlyUpdated(TKey key, TItem item) =>
        new(new[] { (key, item) }, Empty, Empty, EmptyReplaced);
    internal static LiveGroupChange<TKey, TItem> OnlyAdded(TKey key, TItem item) =>
        new(Empty, new[] { (key, item) }, Empty, EmptyReplaced);
    internal static LiveGroupChange<TKey, TItem> OnlyRemoved(TKey key, TItem item) =>
        new(Empty, Empty, new[] { (key, item) }, EmptyReplaced);
    internal static LiveGroupChange<TKey, TItem> OnlyReplaced(TKey key, TItem oldItem, TItem newItem) =>
        new(Empty, Empty, Empty, new[] { (key, oldItem, newItem) });
}