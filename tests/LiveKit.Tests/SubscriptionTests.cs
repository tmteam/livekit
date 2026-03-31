namespace LiveKit.Tests;

public class SubscriptionTests
{
    [Fact]
    public void Subscribe_ReceivesEvents()
    {
        var live = new Live<int>(0);
        int received = 0;
        using var sub = live.Subscribe(u => received = (int)u.Value!);

        live.Value = 42;
        Assert.Equal(42, received);
    }

    [Fact]
    public void Subscribe_Dispose_StopsEvents()
    {
        var live = new Live<int>(0);
        int count = 0;
        var sub = live.Subscribe(_ => count++);

        live.Value = 1;
        Assert.Equal(1, count);

        sub.Dispose();
        live.Value = 2;
        Assert.Equal(1, count); // no more events
    }

    [Fact]
    public void SubscriptionBag_DisposesAll()
    {
        var a = new Live<int>(0);
        var b = new Live<string>("x");
        int countA = 0, countB = 0;

        var bag = new SubscriptionBag();
        bag.Add(a.Subscribe(_ => countA++));
        bag.Add(b.Subscribe(_ => countB++));

        a.Value = 1;
        b.Value = "y";
        Assert.Equal(1, countA);
        Assert.Equal(1, countB);

        bag.Dispose();

        a.Value = 2;
        b.Value = "z";
        Assert.Equal(1, countA); // stopped
        Assert.Equal(1, countB); // stopped
    }

    [Fact]
    public void SubscriptionBag_AddAfterDispose_Throws()
    {
        var bag = new SubscriptionBag();
        bag.Dispose();

        var live = new Live<int>(0);
        Assert.Throws<ObjectDisposedException>(() =>
            bag.Add(live.Subscribe(_ => { })));
    }

    [Fact]
    public void SubscriptionBag_DoubleDispose_Safe()
    {
        var bag = new SubscriptionBag();
        bag.Dispose();
        bag.Dispose(); // should not throw
    }

    [Fact]
    public void SubscribeNested_InitialBuilderCalled()
    {
        var selected = new Live<string>("first");
        string? captured = null;

        using var sub = selected.SubscribeNested((val, bag) =>
        {
            captured = val;
        });

        Assert.Equal("first", captured);
    }

    [Fact]
    public void SubscribeNested_ValueChange_RebuildsInner()
    {
        var selected = new Live<string>("a");
        var log = new List<string>();

        using var sub = selected.SubscribeNested((val, bag) =>
        {
            log.Add($"build:{val}");
        });

        selected.Value = "b";
        selected.Value = "c";

        Assert.Equal(new[] { "build:a", "build:b", "build:c" }, log);
    }

    [Fact]
    public void SubscribeNested_InnerSubscriptions_DisposedOnChange()
    {
        var selected = new Live<string>("a");
        var inner = new Live<int>(0);
        int innerCount = 0;

        using var sub = selected.SubscribeNested((val, bag) =>
        {
            bag.Add(inner.Subscribe(_ => innerCount++));
        });

        inner.Value = 1;
        Assert.Equal(1, innerCount); // subscribed

        selected.Value = "b"; // inner bag disposed, re-subscribed

        inner.Value = 2;
        Assert.Equal(2, innerCount); // new subscription active

        selected.Value = "c"; // inner bag disposed again

        inner.Value = 3;
        Assert.Equal(3, innerCount); // new subscription active
    }

    [Fact]
    public void SubscribeNested_OuterDispose_CleansEverything()
    {
        var selected = new Live<string>("a");
        var inner = new Live<int>(0);
        int innerCount = 0;

        var sub = selected.SubscribeNested((val, bag) =>
        {
            bag.Add(inner.Subscribe(_ => innerCount++));
        });

        inner.Value = 1;
        Assert.Equal(1, innerCount);

        sub.Dispose(); // outer + current inner disposed

        inner.Value = 2;
        Assert.Equal(1, innerCount); // no more events

        selected.Value = "b"; // no rebuild — outer disposed
        inner.Value = 3;
        Assert.Equal(1, innerCount);
    }

    [Fact]
    public void CollectionSubscribe_Works()
    {
        var col = new LiveCollection<string>();
        CollectionChange<string>? received = null;
        using var sub = col.Subscribe(c => received = c);

        col.Add("hello");

        Assert.NotNull(received);
        Assert.Single(received!.Value.Added);
    }

    [Fact]
    public void CollectionSubscribe_Dispose_Stops()
    {
        var col = new LiveCollection<string>();
        int count = 0;
        var sub = col.Subscribe(_ => count++);

        col.Add("a");
        Assert.Equal(1, count);

        sub.Dispose();
        col.Add("b");
        Assert.Equal(1, count);
    }

    [Fact]
    public void SubscribeWithCurrent_ImmediatelyCallsHandler()
    {
        var live = new Live<string>("hello");
        string? received = null;
        using var sub = live.SubscribeWithCurrent(u => received = (string?)u.Value);

        // Handler was called immediately with current value
        Assert.Equal("hello", received);
    }

    [Fact]
    public void SubscribeWithCurrent_AlsoReceivesFutureChanges()
    {
        var live = new Live<int>(1);
        var values = new System.Collections.Generic.List<int>();
        using var sub = live.SubscribeWithCurrent(u => values.Add((int)u.Value!));

        live.Value = 2;
        live.Value = 3;

        Assert.Equal(new[] { 1, 2, 3 }, values);
    }

    [Fact]
    public void AddTo_AddsSubscriptionToBag()
    {
        var live = new Live<int>(0);
        var bag = new SubscriptionBag();
        int count = 0;

        live.Subscribe(_ => count++).AddTo(bag);

        live.Value = 1;
        Assert.Equal(1, count);

        bag.Dispose();
        live.Value = 2;
        Assert.Equal(1, count); // unsubscribed via bag
    }

    [Fact]
    public void AddTo_ChainingMultipleSubscriptions()
    {
        var a = new Live<int>(0);
        var b = new Live<string>("x");
        var bag = new SubscriptionBag();
        int countA = 0, countB = 0;

        a.Subscribe(_ => countA++).AddTo(bag);
        b.Subscribe(_ => countB++).AddTo(bag);

        a.Value = 1;
        b.Value = "y";
        Assert.Equal(1, countA);
        Assert.Equal(1, countB);

        bag.Dispose();
        a.Value = 2;
        b.Value = "z";
        Assert.Equal(1, countA);
        Assert.Equal(1, countB);
    }

    [Fact]
    public void GroupSubscribe_Works()
    {
        var group = new LiveGroup<string>();
        LiveGroupChange<string, ILive>? received = null;
        using var sub = group.Subscribe(c => received = c);

        group.Add("a", new Live<int>(1));

        Assert.NotNull(received);
        Assert.Single(received!.Value.Added);
    }
}
public class TypedSubscribeTests
{
    [Fact]
    public void TypedSubscribe_ReceivesTypedValue()
    {
        var live = new Live<int>(0);
        int received = -1;
        using var sub = ((ILive<int>)live).Subscribe(val => received = val);

        live.Value = 42;
        Assert.Equal(42, received);
    }

    [Fact]
    public void TypedSubscribe_NoBoxingInHandler()
    {
        var live = new Live<string>("a");
        string? received = null;
        using var sub = ((ILive<string>)live).Subscribe(val => received = val);

        live.Value = "b";
        Assert.Equal("b", received);
    }

    [Fact]
    public void TypedSubscribe_Dispose_StopsEvents()
    {
        var live = new Live<int>(0);
        int count = 0;
        var sub = ((ILive<int>)live).Subscribe(_ => count++);

        live.Value = 1;
        Assert.Equal(1, count);

        sub.Dispose();
        live.Value = 2;
        Assert.Equal(1, count);
    }

    [Fact]
    public void TypedSubscribeWithCurrent_ImmediatelyCallsHandler()
    {
        var live = new Live<string>("hello");
        string? received = null;
        using var sub = ((ILive<string>)live).SubscribeWithCurrent(val => received = val);

        Assert.Equal("hello", received);
    }

    [Fact]
    public void TypedSubscribeWithCurrent_AlsoReceivesFuture()
    {
        var live = new Live<int>(1);
        var values = new List<int>();
        using var sub = ((ILive<int>)live).SubscribeWithCurrent(val => values.Add(val));

        live.Value = 2;
        live.Value = 3;

        Assert.Equal(new[] { 1, 2, 3 }, values);
    }

    [Fact]
    public void TypedSubscribe_AddTo_Works()
    {
        var live = new Live<int>(0);
        var bag = new SubscriptionBag();
        int count = 0;

        ((ILive<int>)live).Subscribe(val => count++).AddTo(bag);

        live.Value = 1;
        Assert.Equal(1, count);

        bag.Dispose();
        live.Value = 2;
        Assert.Equal(1, count);
    }
}
