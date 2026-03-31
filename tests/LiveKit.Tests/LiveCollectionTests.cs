namespace LiveKit.Tests;

public class LiveCollectionTests
{
    [Fact]
    public void Add_FiresChangedWithAddedItem()
    {
        var col = new LiveCollection<string>();
        CollectionChange<string>? lastChange = null;
        col.Changed += c => lastChange = c;

        col.Add("hello");

        Assert.NotNull(lastChange);
        Assert.Single(lastChange!.Value.Added);
        Assert.Equal("hello", lastChange.Value.Added[0]);
        Assert.Empty(lastChange.Value.Removed);
    }

    [Fact]
    public void Remove_FiresChangedWithRemovedItem()
    {
        var col = new LiveCollection<string>();
        col.Add("hello");

        CollectionChange<string>? lastChange = null;
        col.Changed += c => lastChange = c;

        col.Remove("hello");

        Assert.NotNull(lastChange);
        Assert.Empty(lastChange!.Value.Added);
        Assert.Single(lastChange.Value.Removed);
    }

    [Fact]
    public void Remove_NonExistent_ReturnsFalse_NoEvent()
    {
        var col = new LiveCollection<string>();
        int changeCount = 0;
        col.Changed += _ => changeCount++;

        var result = col.Remove("nope");
        Assert.False(result);
        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Clear_FiresSingleEventWithAllRemoved()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("b");
        col.Add("c");

        int changeCount = 0;
        CollectionChange<string>? lastChange = null;
        col.Changed += c =>
        {
            changeCount++;
            lastChange = c;
        };

        col.Clear();

        Assert.Equal(1, changeCount);
        Assert.Equal(3, lastChange!.Value.Removed.Count);
        Assert.Empty(lastChange.Value.Added);
        Assert.Equal(0, col.Count);
    }

    [Fact]
    public void Clear_Empty_DoesNotFire()
    {
        var col = new LiveCollection<string>();
        int changeCount = 0;
        col.Changed += _ => changeCount++;

        col.Clear();
        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Batch_BatchesMultipleAdds()
    {
        var col = new LiveCollection<int>();
        int changeCount = 0;
        CollectionChange<int>? lastChange = null;
        col.Changed += c =>
        {
            changeCount++;
            lastChange = c;
        };

        using (col.Batch())
        {
            col.Add(1);
            col.Add(2);
            col.Add(3);
        }

        Assert.Equal(1, changeCount);
        Assert.Equal(3, lastChange!.Value.Added.Count);
        Assert.Equal(3, col.Count);
    }

    [Fact]
    public void Batch_MixedAddRemove()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("b");

        int changeCount = 0;
        CollectionChange<string>? lastChange = null;
        col.Changed += c =>
        {
            changeCount++;
            lastChange = c;
        };

        using (col.Batch())
        {
            col.Remove("a");
            col.Add("c");
            col.Add("d");
        }

        Assert.Equal(1, changeCount);
        Assert.Single(lastChange!.Value.Removed);
        Assert.Equal(2, lastChange.Value.Added.Count);
    }

    [Fact]
    public void Batch_NoChanges_DoesNotFire()
    {
        var col = new LiveCollection<int>();
        int changeCount = 0;
        col.Changed += _ => changeCount++;

        using (col.Batch())
        {
        }

        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Batch_Nested_OnlyOutermostFires()
    {
        var col = new LiveCollection<int>();
        int changeCount = 0;
        col.Changed += _ => changeCount++;

        using (col.Batch())
        {
            col.Add(1);
            using (col.Batch())
            {
                col.Add(2);
                col.Add(3);
            }

            // inner batch ends — should NOT fire
            Assert.Equal(0, changeCount);
            col.Add(4);
        }

        Assert.Equal(1, changeCount); // only outermost fires
        Assert.Equal(4, col.Count);
    }

    [Fact]
    public void Batch_ClearInsideBatch()
    {
        var col = new LiveCollection<string>();
        col.Add("a");
        col.Add("b");

        CollectionChange<string>? lastChange = null;
        col.Changed += c => lastChange = c;

        using (col.Batch())
        {
            col.Clear();
            col.Add("c");
        }

        Assert.Equal(2, lastChange!.Value.Removed.Count);
        Assert.Single(lastChange.Value.Added);
        Assert.Single(col);
    }

    [Fact]
    public void AddRange_SingleEvent()
    {
        var col = new LiveCollection<int>();
        int changeCount = 0;
        CollectionChange<int>? lastChange = null;
        col.Changed += c => { changeCount++; lastChange = c; };

        col.AddRange(new[] { 1, 2, 3 });

        Assert.Equal(1, changeCount);
        Assert.Equal(3, lastChange!.Value.Added.Count);
        Assert.Equal(3, col.Count);
    }

    [Fact]
    public void RemoveRange_SingleEvent()
    {
        var col = new LiveCollection<string>();
        col.AddRange(new[] { "a", "b", "c" });

        int changeCount = 0;
        CollectionChange<string>? lastChange = null;
        col.Changed += c => { changeCount++; lastChange = c; };

        col.RemoveRange(new[] { "a", "c" });

        Assert.Equal(1, changeCount);
        Assert.Equal(2, lastChange!.Value.Removed.Count);
        Assert.Single(col);
    }

    [Fact]
    public void ReplaceAll_SingleEventWithRemovedAndAdded()
    {
        var col = new LiveCollection<string>();
        col.AddRange(new[] { "a", "b" });

        int changeCount = 0;
        CollectionChange<string>? lastChange = null;
        col.Changed += c => { changeCount++; lastChange = c; };

        col.ReplaceAll(new[] { "x", "y", "z" });

        Assert.Equal(1, changeCount);
        Assert.Equal(2, lastChange!.Value.Removed.Count);
        Assert.Equal(3, lastChange.Value.Added.Count);
        Assert.Equal(3, col.Count);
    }

    [Fact]
    public void ReplaceAll_EmptyToEmpty_NoEvent()
    {
        var col = new LiveCollection<int>();
        int changeCount = 0;
        col.Changed += _ => changeCount++;

        col.ReplaceAll(Array.Empty<int>());

        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Snapshot_ReturnsCopy()
    {
        var col = new LiveCollection<int>();
        col.AddRange(new[] { 1, 2, 3 });

        var snap = col.Snapshot();
        Assert.Equal(new[] { 1, 2, 3 }, snap);

        col.Add(4);
        Assert.Equal(3, snap.Count);
    }

    [Fact]
    public void Enumerable_ReturnsItems()
    {
        var col = new LiveCollection<int>();
        col.Add(1);
        col.Add(2);
        col.Add(3);

        Assert.Equal(new[] { 1, 2, 3 }, col.ToArray());
    }
}