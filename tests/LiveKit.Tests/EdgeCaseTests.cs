namespace LiveKit.Tests;

// ═══════════════════════════════════════════════════════════
// Live<T> edge cases
// ═══════════════════════════════════════════════════════════

public class LiveEdgeCases
{
    [Fact]
    public void NullValue_ToNonNull_FiresChanged()
    {
        var live = new Live<string?>(null);
        int count = 0;
        live.Changed += _ => count++;

        live.Value = "hello";
        Assert.Equal(1, count);
    }

    [Fact]
    public void NonNullValue_ToNull_FiresChanged()
    {
        var live = new Live<string?>("hello");
        int count = 0;
        live.Changed += _ => count++;

        live.Value = null;
        Assert.Equal(1, count);
        Assert.Null(live.Value);
    }

    [Fact]
    public void NullToNull_DoesNotFire()
    {
        var live = new Live<string?>(null);
        int count = 0;
        live.Changed += _ => count++;

        live.Value = null;
        Assert.Equal(0, count);
    }

    [Fact]
    public void DropAllSubscriptions_ThenNewSubscription_Works()
    {
        var live = new Live<int>(0);
        int count1 = 0, count2 = 0;
        live.Changed += _ => count1++;

        live.Value = 1;
        Assert.Equal(1, count1);

        live.DropAllSubscriptions();

        live.Changed += _ => count2++;
        live.Value = 2;
        Assert.Equal(1, count1);  // old dead
        Assert.Equal(1, count2);  // new alive
    }

    [Fact]
    public void ReferenceType_SameReference_DoesNotFire()
    {
        var obj = new object();
        var live = new Live<object>(obj);
        int count = 0;
        live.Changed += _ => count++;

        live.Value = obj;  // same reference
        Assert.Equal(0, count);
    }

    [Fact]
    public void ValueType_DefaultToDefault_DoesNotFire()
    {
        var live = new Live<int>(0);
        int count = 0;
        live.Changed += _ => count++;

        live.Value = 0;
        Assert.Equal(0, count);
    }
}

// ═══════════════════════════════════════════════════════════
// LiveCollection<T> edge cases
// ═══════════════════════════════════════════════════════════

public class LiveCollectionEdgeCases
{
    [Fact]
    public void AddSameItemTwice_BothAdded()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("a");  // duplicate
        Assert.Equal(2, col.Count);
    }

    [Fact]
    public void RemoveRange_WithMissingItems_RemovesOnlyExisting()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("b");

        CollectionChange<string>? lastChange = null;
        col.Changed += c => lastChange = c;

        col.RemoveRange(new[] { "a", "nonexistent", "b" });

        Assert.Equal(0, col.Count);
        Assert.Equal(2, lastChange!.Value.Removed.Count);  // only a and b
    }

    [Fact]
    public void CountDuringBatch_ReflectsImmediateState()
    {
        var col = new LiveCollection<int>();
        col.Add(1);

        using (col.Batch())
        {
            col.Add(2);
            Assert.Equal(2, col.Count);  // immediate, not deferred
            col.Remove(1);
            Assert.Equal(1, col.Count);
        }
    }

    [Fact]
    public void SnapshotDuringBatch_ReflectsImmediateState()
    {
        var col = new LiveCollection<int>();
        col.Add(1);

        using (col.Batch())
        {
            col.Add(2);
            var snap = col.Snapshot();
            Assert.Equal(new[] { 1, 2 }, snap);
        }
    }

    [Fact]
    public void ClearAddClear_InBatch()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("b");

        CollectionChange<string>? lastChange = null;
        col.Changed += c => lastChange = c;

        using (col.Batch())
        {
            col.Clear();        // removes a, b
            col.Add("c");       // adds c
            col.Clear();        // removes c
            col.Add("d");       // adds d
        }

        Assert.Single(col);
        Assert.Equal("d", col.First());
        // Removed: a, b, c. Added: c, d.
        Assert.True(lastChange!.Value.HasChanges);
    }

    [Fact]
    public void DropAllSubscriptions_ThenNewSubscription_Works()
    {
        var col = new LiveCollection<int>();
        int count = 0;
        col.Changed += _ => count++;

        col.Add(1);
        Assert.Equal(1, count);

        col.DropAllSubscriptions();
        col.Add(2);
        Assert.Equal(1, count);  // no event

        int count2 = 0;
        col.Changed += _ => count2++;
        col.Add(3);
        Assert.Equal(1, count2);  // new subscription works
    }

    [Fact]
    public void ReplaceAll_WithSameItems()
    {
        var col = new LiveCollection<string>();
        col.AddRange(new[] { "a", "b" });

        int changeCount = 0;
        col.Changed += _ => changeCount++;

        col.ReplaceAll(new[] { "a", "b" });  // same items

        // Still fires — items are re-added (value equality, not reference check on collection level)
        Assert.Equal(1, changeCount);
    }
}

// ═══════════════════════════════════════════════════════════
// LiveGroup edge cases
// ═══════════════════════════════════════════════════════════

public class LiveGroupEdgeCases
{
    [Fact]
    public void AddSameKeyTwice_OverwritesPrevious_UnsubscribesOld()
    {
        var group = new LiveGroup<string>();
        var old = new Live<string>("red");
        var replacement = new Live<string>("blue");

        group.Add("bg", old);
        group.Add("bg", replacement);  // overwrites

        int changeCount = 0;
        group.Changed += _ => changeCount++;

        old.Value = "green";  // old should NOT fire group Changed
        Assert.Equal(0, changeCount);

        replacement.Value = "yellow";  // new SHOULD fire
        Assert.Equal(1, changeCount);
        Assert.Equal(1, group.Count);
    }

    [Fact]
    public void AddThenRemove_SameKey_InBatch()
    {
        var group = new LiveGroup<string>();

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            group.Add("bg", new Live<string>("red"));
            group.Remove("bg");
        }

        // Added then removed = net zero? Or both in lists?
        Assert.Equal(0, group.Count);
        Assert.True(lastChange!.Value.HasChanges);
    }

    [Fact]
    public void RemoveThenAdd_SameKey_InBatch()
    {
        var group = new LiveGroup<string>();
        group.Add("bg", new Live<string>("red"));

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        var newItem = new Live<string>("blue");
        using (group.Batch())
        {
            group.Remove("bg");
            group.Add("bg", newItem);
        }

        Assert.Equal(1, group.Count);
        Assert.Same(newItem, group["bg"]);
        Assert.True(lastChange!.Value.HasChanges);
    }

    [Fact]
    public void Replace_NonExistentKey_NoOp()
    {
        var group = new LiveGroup<string>();
        int changeCount = 0;
        group.Changed += _ => changeCount++;

        group.Replace("nonexistent", new Live<int>(42));

        Assert.Equal(0, changeCount);
        Assert.Equal(0, group.Count);
    }

    [Fact]
    public void Replace_WithSameItem()
    {
        var group = new LiveGroup<string>();
        var item = new Live<string>("hello");
        group.Add("text", item);

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        group.Replace("text", item);  // replace with itself

        Assert.NotNull(lastChange);
        Assert.Single(lastChange!.Value.Replaced);
        Assert.Equal(1, group.Count);
    }

    [Fact]
    public void OneLive_InTwoGroups_BothReceiveEvents()
    {
        var shared = new Live<int>(0);
        var group1 = new LiveGroup<string>();
        var group2 = new LiveGroup<string>();

        group1.Add("val", shared);
        group2.Add("val", shared);

        int count1 = 0, count2 = 0;
        group1.Changed += _ => count1++;
        group2.Changed += _ => count2++;

        shared.Value = 42;

        Assert.Equal(1, count1);
        Assert.Equal(1, count2);
    }

    [Fact]
    public void SnapshotDuringBatch_ReflectsImmediateState()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        using (group.Batch())
        {
            text.Value = "world";
            var snap = group.Snapshot();
            Assert.Equal("world", snap["text"]);  // immediate
        }
    }

    [Fact]
    public void CountDuringBatch_ReflectsImmediateState()
    {
        var group = new LiveGroup<string>();
        group.Add("a", new Live<int>(1));

        using (group.Batch())
        {
            group.Add("b", new Live<int>(2));
            Assert.Equal(2, group.Count);
            group.Remove("a");
            Assert.Equal(1, group.Count);
        }
    }

    [Fact]
    public void DropAllSubscriptions_AutoTrackingStillWorks_ButNoExternalNotification()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");
        group.Add("text", text);

        int externalCount = 0;
        group.Changed += _ => externalCount++;

        text.Value = "world";
        Assert.Equal(1, externalCount);

        group.DropAllSubscriptions();

        // Auto-tracking still fires internally (group still subscribed to item),
        // but no external Changed subscribers to notify
        text.Value = "!";
        Assert.Equal(1, externalCount);

        // New external subscriber works
        int newCount = 0;
        group.Changed += _ => newCount++;
        text.Value = "again";
        Assert.Equal(1, newCount);
    }

    [Fact]
    public void BatchAutoTracking_ItemAddedDuringBatch_IsTracked()
    {
        var group = new LiveGroup<string>();
        var text = new Live<string>("hello");

        LiveGroupChange<string, ILive>? lastChange = null;
        group.Changed += c => lastChange = c;

        using (group.Batch())
        {
            group.Add("text", text);
            text.Value = "world";  // should be tracked even though just added
        }

        Assert.True(lastChange!.Value.HasChanges);
        Assert.Single(lastChange.Value.Added);
        // Updated may or may not contain "text" — it was just added AND updated
    }
}

// ═══════════════════════════════════════════════════════════
// Subscription edge cases
// ═══════════════════════════════════════════════════════════

public class SubscriptionEdgeCases
{
    [Fact]
    public void SubscribeNested_NullInitialValue_BuilderCalledWithNull()
    {
        var selected = new Live<string?>(null);
        string? captured = "not called";

        using var sub = selected.SubscribeNested((val, bag) =>
        {
            captured = val;
        });

        Assert.Null(captured);  // builder was called with null
    }

    [Fact]
    public void SubscribeNested_DoubleDispose_Safe()
    {
        var selected = new Live<string>("a");
        var sub = selected.SubscribeNested((val, bag) => { });

        sub.Dispose();
        sub.Dispose();  // should not throw
    }

    [Fact]
    public void SubscribeNested_ValueChangesToSame_StillRebuilds()
    {
        var selected = new Live<string>("a", alwaysNotify: true);
        int buildCount = 0;

        using var sub = selected.SubscribeNested((val, bag) =>
        {
            buildCount++;
        });

        Assert.Equal(1, buildCount);  // initial

        selected.Value = "a";  // same value but alwaysNotify
        Assert.Equal(2, buildCount);  // rebuilt
    }

    [Fact]
    public void Subscription_DoubleDispose_Safe()
    {
        var live = new Live<int>(0);
        var sub = live.Subscribe(_ => { });
        sub.Dispose();
        sub.Dispose();  // should not throw
    }

    [Fact]
    public void SubscriptionBag_DisposeInOrder()
    {
        var order = new List<int>();
        var bag = new SubscriptionBag();

        bag.Add(new TestDisposable(() => order.Add(1)));
        bag.Add(new TestDisposable(() => order.Add(2)));
        bag.Add(new TestDisposable(() => order.Add(3)));

        bag.Dispose();

        Assert.Equal(new[] { 1, 2, 3 }, order);
    }

    private class TestDisposable : IDisposable
    {
        private readonly Action _onDispose;
        public TestDisposable(Action onDispose) => _onDispose = onDispose;
        public void Dispose() => _onDispose();
    }
}
