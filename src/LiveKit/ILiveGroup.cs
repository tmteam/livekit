namespace LiveKit;

/// <summary>
/// Keyed group of observable values with batched change notifications.
/// <para><typeparamref name="TItem"/> is the common interface for items (ILive, IProperty, IBinding, etc.)</para>
/// <para>Auto-tracking: group subscribes to each item's Changed event at Add(),
/// unsubscribes at Remove()/Replace(). If a Live value changes — group detects it automatically.</para>
/// <para>One Live can be in multiple groups — all groups receive notifications.</para>
/// <para>Not thread-safe. All mutations and reads must happen on the same thread.</para>
/// </summary>
public interface ILiveGroup<TKey, TItem> : IEnumerable<KeyValuePair<TKey, TItem>>
    where TItem : ILive
{
    /// <summary>Current number of items. Reflects immediate state (even inside batch).</summary>
    int Count { get; }
    
    /// <summary>Lookup by key. Returns null/default if key not found.</summary>
    TItem? this[TKey key] { get; }
    
    /// <summary>
    /// Fires on value updates, structural changes, or batch completion.
    /// <para>Outside batch: fires immediately on each change.</para>
    /// <para>Inside batch: accumulates, fires once when outermost batch ends.</para>
    /// <para>Edge cases: Update then Remove in same batch → item removed from Updated list.
    /// Update then Replace → old item removed from Updated list.</para>
    /// </summary>
    event Action<LiveGroupChange<TKey, TItem>> Changed;
}

/// <summary>
/// Shortcut: keyed group of <see cref="ILive"/> (untyped items, mixed types).
/// </summary>
public interface ILiveGroup<TKey> : ILiveGroup<TKey, ILive> { }

/// <summary>
/// Event payload for <see cref="ILiveGroup{TKey,TItem}.Changed"/>.
/// Struct (zero allocations). 
/// </summary>
public readonly struct LiveGroupChange<TKey, TItem>
{
    /// <summary>Items whose values changed (deduplicated within batch).</summary>
    public IReadOnlyList<(TKey Key, TItem Item)> Updated { get; }
    
    /// <summary>Items added to the group.</summary>
    public IReadOnlyList<(TKey Key, TItem Item)> Added { get; }
    
    /// <summary>Items removed from the group.</summary>
    public IReadOnlyList<(TKey Key, TItem Item)> Removed { get; }
    
    /// <summary>Items replaced in-place (same key, different item).</summary>
    public IReadOnlyList<(TKey Key, TItem OldItem, TItem NewItem)> Replaced { get; }

    /// <summary>True if anything changed.</summary>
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
