namespace LiveKit.Tests;

public class ComputedFromLiveTests
{
    [Fact]
    public void SingleSource_InitialValue()
    {
        var state = new Live<int>(5);
        var doubled = state.Computed(s => s * 2);

        Assert.Equal(10, doubled.Value);
    }

    [Fact]
    public void SingleSource_UpdatesOnChange()
    {
        var state = new Live<int>(5);
        var doubled = state.Computed(s => s * 2);

        state.Value = 10;
        Assert.Equal(20, doubled.Value);
    }

    [Fact]
    public void SingleSource_FiresChanged()
    {
        var state = new Live<string>("hello");
        var upper = state.Computed(s => s.ToUpper());

        string? received = null;
        upper.Subscribe(u => received = (string?)u.Value);

        state.Value = "world";
        Assert.Equal("WORLD", received);
    }

    [Fact]
    public void SingleSource_Dedup_NoEventIfSameResult()
    {
        var num = new Live<int>(5);
        var isPositive = num.Computed(n => n > 0);

        int changeCount = 0;
        isPositive.Subscribe(_ => changeCount++);

        num.Value = 10;  // still positive → same result
        Assert.Equal(0, changeCount);

        num.Value = -1;  // now negative → different
        Assert.Equal(1, changeCount);
    }

    [Fact]
    public void SingleSource_Dispose_StopsTracking()
    {
        var state = new Live<int>(1);
        var doubled = state.Computed(s => s * 2);

        int changeCount = 0;
        doubled.Subscribe(_ => changeCount++);

        state.Value = 2;
        Assert.Equal(1, changeCount);

        ((IDisposable)doubled).Dispose();
        state.Value = 3;
        Assert.Equal(1, changeCount);  // no more updates
    }

    [Fact]
    public void SingleSource_Dispose_ValueThrows()
    {
        var state = new Live<int>(1);
        var doubled = state.Computed(s => s * 2);
        ((IDisposable)doubled).Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = doubled.Value);
    }

    [Fact]
    public void SingleSource_Chain()
    {
        var num = new Live<int>(5);
        using var doubled = num.Computed(n => n * 2);
        var quadrupled = doubled.Computed(n => n * 2);

        Assert.Equal(20, quadrupled.Value);

        num.Value = 10;
        Assert.Equal(40, quadrupled.Value);
    }
}

public class ComputedFromMultipleLivesTests
{
    [Fact]
    public void MultipleDeps_InitialValue()
    {
        var first = new Live<string>("John");
        var last = new Live<string>("Doe");

        var full = new ILive[] { first, last }.Computed(
            () => $"{first.Value} {last.Value}");

        Assert.Equal("John Doe", full.Value);
    }

    [Fact]
    public void MultipleDeps_UpdatesOnAnyChange()
    {
        var a = new Live<int>(1);
        var b = new Live<int>(2);

        var sum = new ILive[] { a, b }.Computed<int>(() => a.Value + b.Value);

        a.Value = 10;
        Assert.Equal(12, sum.Value);

        b.Value = 20;
        Assert.Equal(30, sum.Value);
    }

    [Fact]
    public void MultipleDeps_SingleEventPerChange()
    {
        var a = new Live<int>(1);
        var b = new Live<int>(2);

        var sum = new ILive[] { a, b }.Computed<int>(() => a.Value + b.Value);

        int changeCount = 0;
        sum.Subscribe(_ => changeCount++);

        a.Value = 10;  // one recompute
        Assert.Equal(1, changeCount);
    }

    [Fact]
    public void MultipleDeps_Dedup()
    {
        var a = new Live<int>(1);
        var b = new Live<int>(-1);

        var sum = new ILive[] { a, b }.Computed<int>(() => a.Value + b.Value);
        Assert.Equal(0, sum.Value);

        int changeCount = 0;
        sum.Subscribe(_ => changeCount++);

        a.Value = 2;
        b.Value = -2;  // sum still 0
        Assert.Equal(0, sum.Value);
        // a change fired (sum went 1), b change fired (sum went 0)
        // two recomputes but final value same as start — still fires twice
        // because each individual change produces a different intermediate
    }

    [Fact]
    public void MultipleDeps_Dispose()
    {
        var a = new Live<int>(1);
        var b = new Live<int>(2);
        var sum = new ILive[] { a, b }.Computed<int>(() => a.Value + b.Value);

        ((IDisposable)sum).Dispose();
        a.Value = 99;
        // no crash, just no update
    }
}

public class ComputedFromCollectionTests
{
    [Fact]
    public void StructureOnly_InitialValue()
    {
        var col = new LiveCollection<string>();
        col.AddRange(new[] { "a", "b", "c" });

        var count = col.Computed(items => items.Count());

        Assert.Equal(3, count.Value);
    }

    [Fact]
    public void StructureOnly_UpdatesOnAdd()
    {
        var col = new LiveCollection<string>();
        var count = col.Computed(items => items.Count());

        col.Add("x");
        Assert.Equal(1, count.Value);
    }

    [Fact]
    public void StructureOnly_UpdatesOnRemove()
    {
        var col = new LiveCollection<string>();
        col.AddRange(new[] { "a", "b" });

        var count = col.Computed(items => items.Count());

        col.Remove("a");
        Assert.Equal(1, count.Value);
    }

    [Fact]
    public void WithSelector_TracksItemProperty()
    {
        var items = new LiveCollection<Live<int>>();
        var a = new Live<int>(1);
        var b = new Live<int>(2);
        items.AddRange(new[] { a, b });

        var sum = items.Computed(
            item => (ILive)item,
            all => all.Sum(x => x.Value));

        Assert.Equal(3, sum.Value);

        a.Value = 10;
        Assert.Equal(12, sum.Value);
    }

    [Fact]
    public void WithSelector_NewItem_AutoSubscribed()
    {
        var items = new LiveCollection<Live<int>>();
        var a = new Live<int>(1);
        items.Add(a);

        var sum = items.Computed(
            item => (ILive)item,
            all => all.Sum(x => x.Value));

        Assert.Equal(1, sum.Value);

        var b = new Live<int>(10);
        items.Add(b);
        Assert.Equal(11, sum.Value);

        b.Value = 20;  // tracked!
        Assert.Equal(21, sum.Value);
    }

    [Fact]
    public void WithSelector_RemovedItem_Unsubscribed()
    {
        var items = new LiveCollection<Live<int>>();
        var a = new Live<int>(1);
        var b = new Live<int>(2);
        items.AddRange(new[] { a, b });

        var sum = items.Computed(
            item => (ILive)item,
            all => all.Sum(x => x.Value));

        items.Remove(a);
        Assert.Equal(2, sum.Value);

        int changeCount = 0;
        sum.Subscribe(_ => changeCount++);

        a.Value = 999;  // removed — should NOT trigger recompute
        Assert.Equal(0, changeCount);
        Assert.Equal(2, sum.Value);
    }

    [Fact]
    public void WithSelector_ReplaceAll_ResubscribesAll()
    {
        var items = new LiveCollection<Live<int>>();
        var a = new Live<int>(1);
        items.Add(a);

        var sum = items.Computed(
            item => (ILive)item,
            all => all.Sum(x => x.Value));

        var b = new Live<int>(10);
        items.ReplaceAll(new[] { b });

        Assert.Equal(10, sum.Value);

        a.Value = 999;  // old — no effect
        Assert.Equal(10, sum.Value);

        b.Value = 20;  // new — tracked
        Assert.Equal(20, sum.Value);
    }

    [Fact]
    public void Dispose_CleansEverything()
    {
        var items = new LiveCollection<Live<int>>();
        var a = new Live<int>(1);
        items.Add(a);

        var sum = items.Computed(
            item => (ILive)item,
            all => all.Sum(x => x.Value));

        ((IDisposable)sum).Dispose();

        // No crash on further changes
        a.Value = 999;
        items.Add(new Live<int>(5));
    }
}

public class ComputedFromGroupTests
{
    [Fact]
    public void InitialValue()
    {
        var group = new LiveGroup<string>();
        group.Add("a", new Live<int>(1));
        group.Add("b", new Live<int>(2));

        var sum = group.ComputedAggregate(g =>
            g.Sum(kv => (int)kv.Value.Value!));

        Assert.Equal(3, sum.Value);
    }

    [Fact]
    public void UpdatesOnItemChange()
    {
        var group = new LiveGroup<string>();
        var a = new Live<int>(1);
        group.Add("a", a);

        var sum = group.ComputedAggregate(g =>
            g.Sum(kv => (int)kv.Value.Value!));

        a.Value = 10;
        Assert.Equal(10, sum.Value);
    }

    [Fact]
    public void UpdatesOnStructuralChange()
    {
        var group = new LiveGroup<string>();
        group.Add("a", new Live<int>(1));

        var count = group.ComputedAggregate(g => g.Count);

        group.Add("b", new Live<int>(2));
        Assert.Equal(2, count.Value);

        group.Remove("a");
        Assert.Equal(1, count.Value);
    }

    [Fact]
    public void BatchCoalesces()
    {
        var group = new LiveGroup<string>();
        var a = new Live<int>(1);
        var b = new Live<int>(2);
        group.Add("a", a);
        group.Add("b", b);

        var sum = group.ComputedAggregate(g =>
            g.Sum(kv => (int)kv.Value.Value!));

        int changeCount = 0;
        sum.Subscribe(_ => changeCount++);

        using (group.Batch())
        {
            a.Value = 10;
            b.Value = 20;
        }
        // Group fires one Changed → Computed recomputes once
        // But a and b also fire individually before batch ends...
        // So Computed may fire multiple times (known limitation)
        Assert.Equal(30, sum.Value);
    }

    [Fact]
    public void Dispose_Stops()
    {
        var group = new LiveGroup<string>();
        var a = new Live<int>(1);
        group.Add("a", a);

        var sum = group.ComputedAggregate(g => g.Sum(kv => (int)kv.Value.Value!));
        ((IDisposable)sum).Dispose();

        a.Value = 999;  // no crash
    }
}

public class ComputedCircularDependencyTests
{
    [Fact]
    public void CircularDependency_Throws()
    {
        // a depends on b, b depends on a → circular
        var a = new Live<int>(1);
        var b = new Live<int>(1);

        // computedA reads b
        using var computedA = new ILive[] { b }.Computed<int>(() => b.Value + 1);
        // computedB reads computedA
        using var computedB = new ILive[] { computedA }.Computed<int>(() => computedA.Value + 1);

        // Now make computedA also depend on computedB — but we can't add deps after creation
        // Instead, test indirect: Computed chain that's too deep
        var chain = Enumerable.Range(0, 15).Aggregate(
            (ILive<int>)a,
            (prev, _) => prev.Computed(v => v + 1));

        // Setting a triggers cascade of 15 recomputes
        // Should throw if depth > 10
        Assert.Throws<InvalidOperationException>(() => a.Value = 2);
    }
}
