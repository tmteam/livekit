namespace LiveKit.Tests;

public class LiveGroupTests
{
    [Fact]
    public void Add_FiresChangedWithAddedItem()
    {
        var group = new LiveGroup<string>();
        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        var bg = new Live<string>("red");
        group.Add("bg", bg);

        Assert.Single(lastChange!.Value.Added);
        Assert.Equal("bg", lastChange.Value.Added[0].Key);
        Assert.Same(bg, lastChange.Value.Added[0].Item);
        Assert.Empty(lastChange.Value.Removed);
        Assert.Empty(lastChange.Value.Updated);
    }

    [Fact]
    public void Remove_FiresChangedWithRemovedItem()
    {
        var group = new LiveGroup<string>();
        var bg = new Live<string>("red");
        group.Add("bg", bg);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        group.Remove("bg");

        Assert.Single(lastChange!.Value.Removed);
        Assert.Equal("bg", lastChange.Value.Removed[0].Key);
    }

    [Fact]
    public void Remove_NonExistent_ReturnsFalse_NoEvent()
    {
        var group = new LiveGroup<string>();
        int changeCount = 0;
        group.Changed += _ => changeCount++;

        Assert.False(group.Remove("nope"));
        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Replace_SwapsItemInPlace()
    {
        var group = new LiveGroup<string>();
        var old = new Live<string>("red");
        group.Add("bg", old);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        var replacement = new Live<string>("blue");
        group.Replace("bg", replacement);

        Assert.Single(lastChange!.Value.Replaced);
        Assert.Same(old, lastChange.Value.Replaced[0].OldItem);
        Assert.Same(replacement, lastChange.Value.Replaced[0].NewItem);
        Assert.Same(replacement, group["bg"]);
    }

    [Fact]
    public void Indexer_FindsByKey()
    {
        var group = new LiveGroup<string>();
        var bg = new Live<string>("red");
        var fg = new Live<string>("white");
        group.Add("background", bg);
        group.Add("foreground", fg);

        Assert.Same(bg, group["background"]);
        Assert.Same(fg, group["foreground"]);
        Assert.Null(group["nonexistent"]);
    }

    [Fact]
    public void ItemChanged_OutsideBatch_FiresImmediately()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        text.Value = "world";

        Assert.Single(lastChange!.Value.Updated);
        Assert.Equal("text", lastChange.Value.Updated[0].Key);
    }

    [Fact]
    public void Batch_AccumulatesAllChanges()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        var bg = new Live<string>("red");
        group.Add("text", text);
        group.Add("bg", bg);

        int changeCount = 0;
        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => { changeCount++; lastChange = c; };

        using (group.Batch())
        {
            text.Value = "world";
            bg.Value = "blue";
            group.Add("fg", new Live<string>("white"));
        }

        Assert.Equal(1, changeCount);
        Assert.Equal(2, lastChange!.Value.Updated.Count);
        Assert.Single(lastChange.Value.Added);
    }

    [Fact]
    public void Batch_MixedAddRemoveUpdate()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        var bg = new Live<string>("red");
        group.Add("text", text);
        group.Add("bg", bg);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            group.Remove("bg");
            group.Add("fg", new Live<string>("white"));
            text.Value = "world";
        }

        Assert.Single(lastChange!.Value.Updated);
        Assert.Single(lastChange.Value.Added);
        Assert.Single(lastChange.Value.Removed);
    }

    [Fact]
    public void Batch_NoChanges_DoesNotFire()
    {
        var group = new LiveGroup<string>();
        int changeCount = 0;
        group.Changed += _ => changeCount++;

        using (group.Batch()) { }

        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Batch_DuplicateUpdates_Deduplicated()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("a");
        group.Add("text", text);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            text.Value = "b";
            text.Value = "c";
            text.Value = "d";
        }

        Assert.Single(lastChange!.Value.Updated);
        Assert.Equal("d", text.Value);
    }

    [Fact]
    public void Batch_RemoveItem_CleansFromUpdated()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            text.Value = "world";
            group.Remove("text");
        }

        Assert.Empty(lastChange!.Value.Updated);
        Assert.Single(lastChange.Value.Removed);
    }

    [Fact]
    public void Batch_ReplaceItem_CleansFromUpdated()
    {
        var group = new LiveGroup<string>();
        var old = new Live<string>("red");
        group.Add("bg", old);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            old.Value = "green";
            group.Replace("bg", new Live<string>("blue"));
        }

        Assert.Empty(lastChange!.Value.Updated);
        Assert.Single(lastChange.Value.Replaced);
    }

    [Fact]
    public void Batch_Nested_OnlyOutermostFires()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("a");
        group.Add("text", text);

        int changeCount = 0;
        group.Changed += _ => changeCount++;

        using (group.Batch())
        {
            text.Value = "b";
            using (group.Batch())
            {
                group.Add("bg", new Live<string>("red"));
            }
            Assert.Equal(0, changeCount);
            text.Value = "c";
        }

        Assert.Equal(1, changeCount);
    }

    [Fact]
    public void Snapshot_ReturnsCurrentValues()
    {
        var group = new LiveGroup<string>();
        group.Add("text", new Live<string>("hello"));
        group.Add("count", new Live<int>(42));

        var snap = group.Snapshot();

        Assert.Equal("hello", snap["text"]);
        Assert.Equal(42, snap["count"]);
    }

    [Fact]
    public void Count_ReflectsState()
    {
        var group = new LiveGroup<string>();
        Assert.Equal(0, group.Count);

        group.Add("a", new Live<int>(1));
        Assert.Equal(1, group.Count);

        group.Add("b", new Live<int>(2));
        Assert.Equal(2, group.Count);

        group.Remove("a");
        Assert.Equal(1, group.Count);
    }

    [Fact]
    public void Enumerate_ReturnsAllKeys()
    {
        var group = new LiveGroup<string>();
        group.Add("a", new Live<int>(1));
        group.Add("b", new Live<int>(2));

        Assert.Equal(new[] { "a", "b" }, group.Select(kv => kv.Key).OrderBy(k => k).ToArray());
    }

    [Fact]
    public void Enumerable_IteratesKeyValuePairs()
    {
        var group = new LiveGroup<string>();
        group.Add("x", new Live<int>(10));
        group.Add("y", new Live<int>(20));

        var keys = group.Select(kv => kv.Key).OrderBy(k => k).ToArray();
        Assert.Equal(new[] { "x", "y" }, keys);
    }

    // ── Typed group tests ──────────────────────────────────

    // Simulate IProperty interface
    public interface ITestProperty : ILive
    {
        string DisplayName { get; }
        string Group { get; }
    }

    public class TestProperty<T> : Live<T>, ITestProperty
    {
        public string DisplayName { get; }
        public string Group { get; }

        public TestProperty(string displayName, string group, T initial = default!)
            : base(initial)
        {
            DisplayName = displayName;
            Group = group;
        }
    }

    [Fact]
    public void TypedGroup_ItemsAreTyped()
    {
        var group = new LiveGroup<string, ITestProperty>();
        var fontSize = new TestProperty<int>("Font Size", "Text", 14);
        var bgColor = new TestProperty<string>("Background", "Brushes", "#FF0000");

        group.Add("fontSize", fontSize);
        group.Add("background", bgColor);

        // Items are typed — no cast needed
        ITestProperty? prop = group["fontSize"];
        Assert.NotNull(prop);
        Assert.Equal("Font Size", prop!.DisplayName);
        Assert.Equal("Text", prop.Group);
        Assert.Equal(14, prop.Value);
    }

    [Fact]
    public void TypedGroup_ChangedCarriesTypedItems()
    {
        var group = new LiveGroup<string, ITestProperty>();
        var fontSize = new TestProperty<int>("Font Size", "Text", 14);
        group.Add("fontSize", fontSize);

        LiveGroupChange<string, ITestProperty>? lastChange = null;
        group.Changed += c => lastChange = c;

        fontSize.Value = 18;

        Assert.NotNull(lastChange);
        Assert.Single(lastChange!.Value.Updated);
        ITestProperty updated = lastChange.Value.Updated[0].Item;
        Assert.Equal("Font Size", updated.DisplayName); // typed — no cast
    }

    [Fact]
    public void TypedGroup_BatchWorks()
    {
        var group = new LiveGroup<string, ITestProperty>();
        var fontSize = new TestProperty<int>("Font Size", "Text", 14);
        var bgColor = new TestProperty<string>("Background", "Brushes", "#FF0000");
        group.Add("fontSize", fontSize);
        group.Add("background", bgColor);

        int changeCount = 0;
        LiveGroupChange<string, ITestProperty>? lastChange = null;
        group.Changed += c => { changeCount++; lastChange = c; };

        using (group.Batch())
        {
            fontSize.Value = 18;
            bgColor.Value = "#00FF00";
        }

        Assert.Equal(1, changeCount);
        Assert.NotNull(lastChange);
        Assert.Equal(2, lastChange!.Value.Updated.Count);

        // Both items are typed
        foreach (var (key, item) in lastChange.Value.Updated)
        {
            Assert.NotEmpty(item.DisplayName);
            Assert.NotEmpty(item.Group);
        }
    }

    [Fact]
    public void UntypedGroup_StillWorks()
    {
        // LiveGroup<string> = LiveGroup<string, ILive> — backward compatible
        var group = new LiveGroup<string>();
        group.Add("x", new Live<int>(1));
        group.Add("y", new Live<string>("hello"));

        Assert.Equal(2, group.Count);
        Assert.Equal(1, group["x"]!.Value);
        Assert.Equal("hello", group["y"]!.Value);
    }
}

// ── Additional tests ──

public class LiveAutoTrackingTests
{
    [Fact]
    public void AutoTracking_ItemChange_FiresGroupChanged()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        text.Value = "world";  // no manual notify needed!

        Assert.NotNull(lastChange);
        Assert.Single(lastChange!.Value.Updated);
        Assert.Equal("text", lastChange.Value.Updated[0].Key);
    }

    [Fact]
    public void AutoTracking_RemovedItem_NoLongerTracked()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);
        group.Remove("text");

        int changeCount = 0;
        group.Changed += _ => changeCount++;

        text.Value = "world";  // should NOT fire group Changed

        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void AutoTracking_ReplacedItem_OldUnsubscribed()
    {
        var group = new LiveGroup<string>();
        var old = new Live<string>("red");
        group.Add("bg", old);

        var replacement = new Live<string>("blue");
        group.Replace("bg", replacement);

        int changeCount = 0;
        group.Changed += _ => changeCount++;

        old.Value = "green";         // old item — should NOT fire
        Assert.Equal(0, changeCount);

        replacement.Value = "yellow"; // new item — SHOULD fire
        Assert.Equal(1, changeCount);
    }

    [Fact]
    public void AutoTracking_BatchCoalesces()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("a");
        var bg = new Live<string>("red");
        group.Add("text", text);
        group.Add("bg", bg);

        int changeCount = 0;
        group.Changed += _ => changeCount++;

        using (group.Batch())
        {
            text.Value = "b";
            bg.Value = "blue";
        }

        Assert.Equal(1, changeCount);  // one batch event, not two
    }
}

public class DropAllSubscriptionsTests
{
    [Fact]
    public void Live_DropAllSubscriptions()
    {
        var live = new Live<int>(0);
        int count = 0;
        live.Changed += _ => count++;

        live.Value = 1;
        Assert.Equal(1, count);

        live.DropAllSubscriptions();
        live.Value = 2;
        Assert.Equal(1, count);  // no more events
    }

    [Fact]
    public void LiveCollection_DropAllSubscriptions()
    {
        var col = new LiveCollection<string>();
        int count = 0;
        col.Changed += _ => count++;

        col.Add("a");
        Assert.Equal(1, count);

        col.DropAllSubscriptions();
        col.Add("b");
        Assert.Equal(1, count);
    }

    [Fact]
    public void LiveGroup_DropAllSubscriptions()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        int count = 0;
        group.Changed += _ => count++;

        text.Value = "world";
        Assert.Equal(1, count);

        group.DropAllSubscriptions();
        text.Value = "!";
        Assert.Equal(1, count);  // no more group events
    }
}
