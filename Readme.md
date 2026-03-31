# ChaosFramework.LiveKit — Specification

## What is this?

LiveKit is a small library of **observable primitives** — building blocks for reactive data flow.

Think of it as tiny Lego pieces: a value that notifies when it changes, a collection that tells you what was added or removed, a group of named values that can update in a batch.

Zero dependencies. No WPF, no Avalonia, no Rx. Just plain C# events and interfaces.

---

## Core Primitives

### `ILive<T>` — Observable Value

Holds a value. Notifies when it changes.

```csharp
ILive<string> name = ...;

// Pull — read anytime
string current = name.Value;

// Push — subscribe to changes
name.Subscribe(u => Console.WriteLine(u.Value));

// Push with initial — get current value immediately + all future changes
name.SubscribeWithCurrent(u => Console.WriteLine(u.Value));
// Prints current value right away, then on each change
```

**Rules:**
- `Value` is read-only for consumers. Only the owner sets it.
- Same value = no event (deduplication). Override with `alwaysNotify: true`.
- Setting value inside a Changed handler throws `InvalidOperationException`.
- Untyped access: `ILive<T>` is also `ILive` with `object? Value` and `Type ValueType`.

### `ILiveCollection<T>` — Observable Collection

Notifies when items are added or removed. Single event covers batch operations.

```csharp
ILiveCollection<Widget> widgets = ...;

// Pull
foreach (var w in widgets) Draw(w);
List<Widget> snap = widgets.Snapshot();

// Push
widgets.Subscribe(change =>
{
    foreach (var added in change.Added) CreateView(added);
    foreach (var removed in change.Removed) DestroyView(removed);
});
```

**Bulk operations** — single event each:
```csharp
collection.AddRange(items);
collection.RemoveRange(items);
collection.ReplaceAll(newItems);  // clear + add, one event
```

### `ILiveGroup<TKey>` — Keyed Group with Batch

A dictionary of observable values. Change 5 values, get 1 notification.

**Auto-tracking:** the group subscribes to each item's `Changed` event.
When a `Live<T>.Value` changes inside the group — the group knows automatically. No manual notification needed.

```csharp
// Model — just set values, group tracks automatically
var text = new Live<string>("");
var bg = new Live<cBrush>(cBrush.Blue);

var display = new LiveGroup<string>();
display.Add("text", text);
display.Add("background", bg);

// Batch — one event for multiple changes
using (display.Batch())
{
    text.Value = "25.3°C";    // group auto-detects
    bg.Value = cBrush.Red;    // group auto-detects
}
// Single event: Changed({ Updated: [("text",...), ("background",...)] })

// Pull
ILive? item = display["text"];
Dictionary<string, object?> snap = display.Snapshot();
```

**Typed groups** — when all items share a common interface:
```csharp
// All items are IProperty — no casting needed
var config = new LiveGroup<string, IProperty>();
config.Add("fontSize", fontSizeProp);
IProperty? prop = config["fontSize"];  // typed, no cast
prop.DisplayName;  // directly accessible
```

Shortcut: `LiveGroup<TKey>` = `LiveGroup<TKey, ILive>` for mixed types.

---

## Batching

### Why?

Without batching: 3 property changes = 3 events = 3 UI redraws.
With batching: 1 event = 1 redraw.

### Using pattern

```csharp
using (group.Batch())
{
    text.Value = "hello";      // accumulated
    bg.Value = Red;            // accumulated
    group.Add("new", newLive); // accumulated
}
// One event with everything
```

### Nested batches

Only the **outermost** fires. Safe for method A calling method B, both batching:

```csharp
using (group.Batch())       // outer
{
    text.Value = "a";
    using (group.Batch())   // inner — no fire on dispose
    {
        bg.Value = Red;
    }
    // still accumulating
}
// NOW fires
```

### Edge cases

- Update then Remove same item in batch → item removed from Updated list
- Update then Replace same item in batch → old item removed from Updated list
- Empty batch → no event

---

## Subscriptions and Lifecycle

### The problem: forgetting to unsubscribe = memory leak.

### `Subscribe` returns disposable

```csharp
using var sub = element.State.Subscribe(u => UpdateIcon());
// auto-unsubscribe at end of scope
```

### `SubscriptionBag` for multiple

```csharp
var bag = new SubscriptionBag();
element.State.Subscribe(u => UpdateIcon()).AddTo(bag);
element.Name.Subscribe(u => UpdateTitle()).AddTo(bag);
bag.Dispose();  // unsubscribe all
```

### `SubscribeNested` for dependent subscriptions

"When selection changes — subscribe to new, unsubscribe from old."

```csharp
var sub = selectedWidget.SubscribeNested((widget, bag) =>
{
    if (widget == null) { ClearGrid(); return; }
    widget.Configuration.Subscribe(c => RebuildGrid(c)).AddTo(bag);
    BuildGrid(widget.Configuration);
});
// Selection changes → old bag disposed → builder runs with new widget
// sub.Dispose() → everything cleaned up
```

### `DropAllSubscriptions` for model cleanup

```csharp
model.Text.DropAllSubscriptions();           // Live
model.DisplayValues.DropAllSubscriptions();  // LiveGroup
model.Children.DropAllSubscriptions();       // LiveCollection
```

---

## LiveUpdate — event payload

```csharp
public readonly struct LiveUpdate
{
    public ILive Source { get; }   // who fired
    public object? Value { get; } // new value
}
```

`Source` lets one handler watch multiple values. Struct = zero allocations.
Extensible: add `OldValue`, `Timestamp` later without breaking code.

---

## Type Hierarchy

```
Interfaces (read-only for consumers):
  ILive                    — object? Value + Changed event
  ILive<T> : ILive         — typed Value
  ILiveCollection<T>       — Count + Changed(CollectionChange)
  ILiveGroup<TKey, TItem>  — indexer + Changed(LiveGroupChange)
  ILiveGroup<TKey>          = ILiveGroup<TKey, ILive>

Event payloads (readonly structs):
  LiveUpdate               — Source + Value
  CollectionChange<T>      — Added[] + Removed[]
  LiveGroupChange<TKey,T>  — Updated[] + Added[] + Removed[] + Replaced[]

Mutable implementations (model-side):
  Live<T>                  — Value setter, DropAllSubscriptions
  LiveCollection<T>        — Add/Remove/Clear/AddRange/RemoveRange/ReplaceAll/Batch/Snapshot
  LiveGroup<TKey, TItem>   — Add/Remove/Replace/Batch/Snapshot, auto-tracking
  LiveGroup<TKey>           = LiveGroup<TKey, ILive>

Subscription helpers:
  Subscription             — IDisposable, auto-unsubscribe
  SubscriptionBag          — collect + dispose all
  Extensions               — Subscribe, SubscribeWithCurrent, SubscribeNested, AddTo
```

---

## Use Cases

### PropertyGrid follows selection

```csharp
var sub = selectedWidget.SubscribeNested((widget, bag) =>
{
    if (widget == null) { ClearGrid(); return; }
    widget.Configuration.Subscribe(c =>
    {
        foreach (var (key, item) in c.Updated) RefreshEditor(key);
        foreach (var (key, item) in c.Added) AddEditor(key, item);
        foreach (var (key, item) in c.Removed) RemoveEditor(key);
    }).AddTo(bag);
    BuildGrid(widget.Configuration);
});
```

### Canvas watches children

```csharp
logicNode.Children.Subscribe(change =>
{
    foreach (var added in change.Added) canvas.CreateWidget(added);
    foreach (var removed in change.Removed) canvas.RemoveWidget(removed);
});
```

### Widget model with batch display updates

```csharp
class TileNumberModel
{
    public Live<string> Text { get; } = new("");
    public Live<cBrush> Background { get; } = new(cBrush.Blue);
    public LiveGroup<string> DisplayValues { get; }

    public TileNumberModel()
    {
        DisplayValues = new LiveGroup<string>();
        DisplayValues.Add("text", Text);
        DisplayValues.Add("background", Background);
    }

    void OnValueFromAtom(double val)
    {
        using (DisplayValues.Batch())
        {
            Text.Value = Format(val);    // auto-tracked
            Background.Value = GetColor(val); // auto-tracked
        }
        // One event
    }
}
```

### Ninja view — push tracking + pull delta

```csharp
model.DisplayValues.Subscribe(change =>
{
    foreach (var (key, _) in change.Updated) _dirtyKeys.Add(key);
    _tick = clock.Increment();
});

// HTTP request — read typed fields directly
Dictionary<string, object>? GetDelta(long requestTick)
{
    if (_tick <= requestTick) return null;
    var result = new Dictionary<string, object>();
    foreach (var key in _dirtyKeys)
        result[key] = SerializeTyped(key, model);
    _dirtyKeys.Clear();
    return result;
}
```

### Headless test — pull only

```csharp
model.SimulateAtomValue(25.3);
Assert.Equal("T:25.3", model.Text.Value);
var snap = model.DisplayValues.Snapshot();
Assert.Equal("T:25.3", snap["text"]);
```

---

## Candidates (Future Ideas)

### Candidate 1: `LiveCompositeGroup` — merge multiple groups

```csharp
var combined = new LiveCompositeGroup<string>();
combined.Attach(widgetConfig);
combined.Attach(blockConfig);
```

### Candidate 2: `Computed` / `Map` — derived values

```csharp
var stateColor = Computed.From(element.State, s => s == Alarm ? Red : Green);
var tooltip = Computed.From(state, name, (s, n) => $"{n}: {s}");
```

### Candidate 3: Typed `LiveUpdate<T>` — avoid boxing

```csharp
interface ILive<T> { event Action<LiveUpdate<T>> TypedChanged; }
```

### Candidate 4: `SubscribeNested` for collections

```csharp
children.SubscribeNested(onAdded: (child, bag) =>
{
    child.State.Subscribe(u => UpdateIcon(child)).AddTo(bag);
});
```

### Candidate 5: Weak subscriptions

### Candidate 6: Dispatcher integration (UI layer extension)

### Candidate 7: `LiveScope` — structured subscriptions

```csharp
using var scope = new LiveScope();
var config = scope.Track(selectedWidget, w => w?.Configuration);
using var sub = config.Subscribe(change => RebuildGrid(change));
```

### Candidate 8: Version tracking for efficient delta

```csharp
public class Live<T> { public long Version { get; } }
// Ninja compares versions instead of values — no boxing
```

---

## Known Limitations

- **Reentrance forbidden** — setting value inside Changed handler throws.
- **Single-threaded** — no thread safety. Consumer dispatches to UI thread.
- **No backpressure** — consumer receives all events. Throttle in UI layer.
- **Boxing for value types** — `LiveUpdate.Value` is `object?`. See Candidate 3.
- **Subscriber order** — notification in subscription order. Don't rely on it.
