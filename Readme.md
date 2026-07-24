# LiveKit — Observable Primitives

Zero-dependency library of reactive building blocks: observable values, collections, and keyed groups with batching.

## Primitives

### `ILive<T>` — Observable Value

```csharp
var name = new Live<string>("Alice");

// Pull
string current = name.Value;

// Push
name.Subscribe(u => Console.WriteLine(u.Value));        // untyped
name.Subscribe(val => Console.WriteLine(val));           // typed, no cast or boxing
name.SubscribeWithCurrent(val => Render(val));           // immediate + future

name.Value = "Bob";  // fires Changed
name.Value = "Bob";  // no event (dedup via EqualityComparer<T>.Default)
```

- Read-only `Value` for consumers. Owner sets it.
- Typed subscriptions use an allocation-free event path. Untyped updates box value types.
- Dedup by default. `alwaysNotify: true` to override.
- Reentrant set inside Changed handler → `InvalidOperationException`.
- Not thread-safe. Concurrent access corrupts internal state.

### `ILiveCollection<T>` — Observable Collection

```csharp
var widgets = new LiveCollection<Widget>();

widgets.Add(w1);                         // event: Added=[w1]
widgets.AddRange(new[] { w2, w3 });      // one event: Added=[w2, w3]
widgets.ReplaceAll(new[] { w4, w5 });    // one event: Removed=[w1,w2,w3] + Added=[w4,w5]

widgets.Subscribe(c =>
{
    foreach (var added in c.Added) CreateView(added);
    foreach (var removed in c.Removed) DestroyView(removed);
});

List<Widget> snap = widgets.Snapshot();  // copy, not affected by later changes
```

- Allows duplicates.
- `Count` and `Snapshot()` reflect immediate state (even inside batch).
- Bulk ops (`AddRange`, `RemoveRange`, `ReplaceAll`) fire single event.

### `ILiveGroup<TKey>` — Keyed Group with Batch

```csharp
var text = new Live<string>("");
var bg = new Live<cBrush>(cBrush.Blue);

var display = new LiveGroup<string>();
display.Add("text", text);
display.Add("background", bg);

// Auto-tracking: group detects item changes, no manual notify
using (display.Batch())
{
    text.Value = "25.3°C";   // group auto-detects
    bg.Value = cBrush.Red;   // group auto-detects
}
// One event: Changed({ Updated: [("text",...), ("background",...)] })

ILive? item = display["text"];                     // lookup by key
Dictionary<string, object?> snap = display.Snapshot(); // all values
```

- Auto-tracking: subscribes to item.Changed at `Add()`, unsubscribes at `Remove()`/`Replace()`.
- Add with an existing key reports `Replaced` and unsubscribes the old item.
- One `Live<T>` can be in multiple groups — all receive notifications.
- One `Live<T>` can also be stored under multiple keys in the same group; each key is tracked independently.
- Typed groups: `LiveGroup<string, IProperty>` — items typed without casting.
- Shortcut: `LiveGroup<TKey>` = `LiveGroup<TKey, ILive>`.

## Batching

```csharp
// Collection
using (collection.Batch())
{
    collection.Add(a);
    collection.Add(b);
    collection.Remove(c);
}
// One event: Added=[a,b], Removed=[c]

// Group — auto-tracked
using (group.Batch())
{
    text.Value = "hello";    // accumulated
    bg.Value = Red;          // accumulated
    group.Add("new", live);  // accumulated
}
// One event with all changes
```

- Nested batches safe — only outermost fires.
- Group batches report a net delta from the state at batch entry to the state at batch exit.
- Add then Remove of a new group key in the same batch produces no event.
- Update then Remove in same batch → item removed from Updated.
- Empty batch → no event.

## Subscriptions

```csharp
// Auto-unsubscribe on Dispose
using var sub = element.State.Subscribe(state => UpdateIcon(state));

// Bag for multiple
var bag = new SubscriptionBag();
element.State.Subscribe(s => ...).AddTo(bag);
element.Name.Subscribe(n => ...).AddTo(bag);
bag.Dispose();  // unsubscribe all

// Nested: when selection changes, auto-resubscribe
var sub = selectedWidget.SubscribeNested((widget, bag) =>
{
    if (widget == null) return;
    widget.Config.Subscribe(c => RebuildGrid(c)).AddTo(bag);
});
// Selection changes → old bag disposed → builder reruns
```

## Cleanup

```csharp
// Remove all subscribers but keep using the object
live.DropAllSubscriptions();
collection.DropAllSubscriptions();
group.DropAllSubscriptions();
```

Subscribers are NOT notified about removal. New subscriptions after this call work normally.
LiveKit's internal dependency tracking is not removed, so groups and computed values remain connected.

`DropAllSubscriptions()` is an escape hatch. Prefer disposing the `Subscription` or
`SubscriptionBag` owned by the consumer in normal lifetime management.

## Performance probe

Run the dependency-free microbenchmark:

```bash
dotnet run -c Release --project benchmarks/LiveKit.PerfProbe/LiveKit.PerfProbe.csproj
```

Single typed updates, collection add/remove notifications, built-in group propagation,
and typed computed chains are allocation-free after setup. Untyped value notifications
box value types. Batch payloads allocate storage proportional to the number of changed keys.

## Threading

Not thread-safe. All reads and writes must happen on the same thread.

Concurrent access from multiple threads will corrupt internal state:
- `Live<T>`: torn reads of `_value`, lost `Changed` invocations.
- `LiveCollection<T>`: corrupted `List<T>` (index out of range, lost items).
- `LiveGroup<TKey>`: corrupted `Dictionary` (data loss, infinite loops on resize).

Events fire on the thread that sets the value. UI dispatch is the consumer's responsibility.

## Type Hierarchy

```
Interfaces:
  ILive               — object? Value + Changed
  ILive<T> : ILive    — typed Value + allocation-free ValueChanged
  ILiveCollection<T>  — Count + Changed(CollectionChange)
  ILiveGroup<TKey, T> — indexer + Changed(LiveGroupChange)
  ILiveGroup<TKey>     = ILiveGroup<TKey, ILive>

Payloads (readonly structs):
  LiveUpdate                — Source + Value
  CollectionChange<T>       — Added[] + Removed[]
  LiveGroupChange<TKey, T>  — Updated[] + Added[] + Removed[] + Replaced[]
  ChangeList<T>             — allocation-free empty/single-item change list

Implementations:
  Live<T>              — value + dedup + reentrance guard
  LiveCollection<T>    — Add/Remove/Clear/AddRange/RemoveRange/ReplaceAll/Batch/Snapshot
  LiveGroup<TKey, T>   — Add/Remove/Replace/Batch/Snapshot + auto-tracking
  LiveGroup<TKey>       = LiveGroup<TKey, ILive>

Subscriptions:
  Subscription         — IDisposable
  SubscriptionBag      — collect + dispose all
  Extensions           — Subscribe, SubscribeWithCurrent, SubscribeNested, AddTo
```
