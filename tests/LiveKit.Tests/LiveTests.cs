namespace LiveKit.Tests;

public class LiveTests
{
    [Fact]
    public void InitialValue_IsAccessible()
    {
        var live = new Live<int>(42);
        Assert.Equal(42, live.Value);
    }

    [Fact]
    public void InitialValue_DefaultsToTypeDefault()
    {
        var live = new Live<string>();
        Assert.Null(live.Value);
    }

    [Fact]
    public void SetValue_FiresChanged()
    {
        var live = new Live<int>(0);
        LiveUpdate? received = null;
        live.Changed += u => received = u;

        live.Value = 10;

        Assert.NotNull(received);
        Assert.Equal(10, (int)received!.Value.Value!);
        Assert.Same(live, received.Value.Source);
    }

    [Fact]
    public void SetSameValue_DoesNotFire_ByDefault()
    {
        var live = new Live<int>(5);
        int notified = 0;
        live.Changed += _ => notified++;

        live.Value = 5;
        Assert.Equal(0, notified);
    }

    [Fact]
    public void AlwaysNotify_FiresEvenForSameValue()
    {
        var live = new Live<int>(5, alwaysNotify: true);
        int notified = 0;
        live.Changed += _ => notified++;

        live.Value = 5;
        Assert.Equal(1, notified);
    }

    [Fact]
    public void UntypedValue_ReturnsBoxed()
    {
        var live = new Live<int>(42);
        ILive untyped = live;
        Assert.Equal(42, untyped.Value);
    }

    [Fact]
    public void ValueType_ReturnsCorrectType()
    {
        var live = new Live<double>(3.14);
        Assert.Equal(typeof(double), ((ILive)live).ValueType);
    }

    [Fact]
    public void MultipleSubscribers_AllNotified()
    {
        var live = new Live<string>("a");
        int count1 = 0, count2 = 0;
        live.Changed += _ => count1++;
        live.Changed += _ => count2++;

        live.Value = "b";
        Assert.Equal(1, count1);
        Assert.Equal(1, count2);
    }

    [Fact]
    public void SubscribeViaUntypedInterface_Works()
    {
        var live = new Live<int>(0);
        ILive untyped = live;
        LiveUpdate? received = null;
        untyped.Changed += u => received = u;

        live.Value = 99;

        Assert.NotNull(received);
        Assert.Equal(99, received!.Value.Value);
    }

    [Fact]
    public void SequentialUpdates_EachFires()
    {
        var live = new Live<int>(0);
        var values = new List<int>();
        live.Changed += u => values.Add((int)u.Value!);

        live.Value = 1;
        live.Value = 2;
        live.Value = 3;

        Assert.Equal(new[] { 1, 2, 3 }, values);
    }

    [Fact]
    public void ReentrantChange_Throws()
    {
        var live = new Live<int>(0);
        live.Changed += _ => live.Value = 999; // reentrant!

        Assert.Throws<InvalidOperationException>(() => live.Value = 1);
    }

    [Fact]
    public void ValueType_ReturnsCorrectType_String()
    {
        var live = new Live<string>("hello");
        Assert.Equal(typeof(string), ((ILive)live).ValueType);
    }

    [Fact]
    public void Dispose_DoubleDispose_Safe()
    {
        var live = new Live<int>(0);
        var sub = live.Subscribe(_ => { });
        sub.Dispose();
        sub.Dispose(); // should not throw
    }
}