namespace LiveKit.Tests;

public class RegressionTests
{
    [Fact]
    public void AddExistingGroupKey_ReportsReplacement()
    {
        var oldItem = new Live<int>(1);
        var newItem = new Live<int>(2);
        var group = new LiveGroup<string>();
        group.Add("value", oldItem);
        LiveGroupChange<string, ILive>? change = null;
        group.Changed += update => change = update;

        group.Add("value", newItem);

        Assert.NotNull(change);
        var replacement = Assert.Single(change.Value.Replaced);
        Assert.Same(oldItem, replacement.OldItem);
        Assert.Same(newItem, replacement.NewItem);
        Assert.Empty(change.Value.Added);
    }

    [Fact]
    public void Batch_ReportsNetGroupDelta()
    {
        var initial = new Live<int>(1);
        var transient = new Live<int>(2);
        var final = new Live<int>(3);
        var group = new LiveGroup<string>();
        group.Add("value", initial);
        LiveGroupChange<string, ILive>? change = null;
        group.Changed += update => change = update;

        using (group.Batch())
        {
            group.Replace("value", transient);
            group.Replace("value", final);
            group.Add("temporary", transient);
            group.Remove("temporary");
        }

        Assert.NotNull(change);
        var replacement = Assert.Single(change.Value.Replaced);
        Assert.Same(initial, replacement.OldItem);
        Assert.Same(final, replacement.NewItem);
        Assert.Empty(change.Value.Added);
        Assert.Empty(change.Value.Removed);
    }

    [Fact]
    public void CollectionBulkOperations_CanUseCollectionAsSource()
    {
        var collection = new LiveCollection<int>();
        collection.AddRange(new[] { 1, 2 });

        collection.AddRange(collection);
        Assert.Equal(new[] { 1, 2, 1, 2 }, collection.Snapshot());

        collection.ReplaceAll(collection);
        Assert.Equal(new[] { 1, 2, 1, 2 }, collection.Snapshot());

        collection.RemoveRange(collection);
        Assert.Empty(collection);
    }

    [Fact]
    public void SubscribeWithCurrent_DoesNotMissMutationFromInitialHandler()
    {
        var source = new Live<int>(1);
        var received = new List<int>();

        using var subscription = source.SubscribeWithCurrent(value =>
        {
            received.Add(value);
            if (value == 1)
                source.Value = 2;
        });

        Assert.Equal(new[] { 1, 2 }, received);
    }

    [Fact]
    public void SubscribeWithCurrent_HandlerFailureDoesNotLeakSubscription()
    {
        var source = new Live<int>(1);
        var calls = 0;

        Assert.Throws<InvalidOperationException>(() =>
            source.SubscribeWithCurrent((int _) =>
            {
                calls++;
                throw new InvalidOperationException("broken handler");
            }));

        Assert.Equal(1, calls);
        source.Value = 2;
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ExternalHandlerFailure_DoesNotPreventDerivedTreeUpdate()
    {
        var source = new Live<int>(1);
        source.ValueChanged += _ => throw new InvalidOperationException("broken observer");
        using var computed = source.Computed(value => value * 2);

        Assert.Throws<InvalidOperationException>(() => source.Value = 2);
        Assert.Equal(4, computed.Value);
    }

    [Fact]
    public void DroppingExternalLiveSubscriptions_DoesNotBreakGroupTracking()
    {
        var source = new Live<int>(1);
        var group = new LiveGroup<string>();
        group.Add("value", source);
        source.DropAllSubscriptions();
        LiveGroupChange<string, ILive>? change = null;
        group.Changed += update => change = update;

        source.Value = 2;

        Assert.NotNull(change);
        Assert.Equal("value", Assert.Single(change.Value.Updated).Key);
    }

    [Fact]
    public void Live_UsesCustomDeduplicationComparer()
    {
        var source = new Live<string>(
            "value",
            comparer: StringComparer.OrdinalIgnoreCase);
        var notifications = 0;
        source.ValueChanged += _ => notifications++;

        source.Value = "VALUE";

        Assert.Equal(0, notifications);
        Assert.Equal("value", source.Value);
    }

    [Fact]
    public void Group_TracksCustomUntypedLiveImplementation()
    {
        var source = new ManualLive(1);
        var group = new LiveGroup<string>();
        group.Add("value", source);
        LiveGroupChange<string, ILive>? change = null;
        group.Changed += update => change = update;

        source.SetValue(2);

        Assert.NotNull(change);
        Assert.Equal("value", Assert.Single(change.Value.Updated).Key);
    }

    [Fact]
    public void SubscriptionBag_DisposesRemainingItemsAfterFailure()
    {
        var secondDisposed = false;
        var bag = new SubscriptionBag();
        bag.Add(new CallbackDisposable(
            () => throw new InvalidOperationException("first failed")));
        bag.Add(new CallbackDisposable(() => secondDisposed = true));

        var error = Assert.Throws<AggregateException>(() => bag.Dispose());

        Assert.Single(error.InnerExceptions);
        Assert.True(secondDisposed);
    }

    [Fact]
    public void SameLiveUnderTwoKeys_TracksBothKeysIndependently()
    {
        var shared = new Live<int>(0);
        var group = new LiveGroup<string>();
        group.Add("first", shared);
        group.Add("second", shared);

        var updatedKeys = new List<string>();
        group.Changed += change =>
            updatedKeys.AddRange(change.Updated.Select(update => update.Key));

        shared.Value = 1;
        Assert.Equal(new[] { "first", "second" }, updatedKeys);

        updatedKeys.Clear();
        group.Remove("second");
        shared.Value = 2;

        Assert.NotNull(group["first"]);
        Assert.Equal(new[] { "first" }, updatedKeys);
    }

    [Fact]
    public void CollectionComputed_WithDuplicateItem_ReleasesEverySubscription()
    {
        var item = new Live<int>(1);
        var collection = new LiveCollection<Live<int>>();
        collection.Add(item);
        collection.Add(item);

        var computationCount = 0;
        using var computed = collection.Computed(
            value => (ILive)value,
            values =>
            {
                computationCount++;
                return values.Sum(value => value.Value);
            });

        collection.Remove(item);
        collection.Remove(item);
        var countAfterAllItemsRemoved = computationCount;

        item.Value = 2;

        Assert.Equal(countAfterAllItemsRemoved, computationCount);
    }

    [Fact]
    public void AcyclicComputedChainLongerThanTen_IsSupported()
    {
        var source = new Live<int>(0);
        ILive<int> tail = source;
        var computed = new List<IDisposable>();

        for (var i = 0; i < 11; i++)
        {
            var next = tail.Computed(value => value + 1);
            computed.Add(next);
            tail = next;
        }

        try
        {
            source.Value = 1;
            Assert.Equal(12, tail.Value);
        }
        finally
        {
            foreach (var item in computed)
                item.Dispose();
        }
    }

    [Fact]
    public void BatchScope_DoubleDispose_IsSafe()
    {
        var collection = new LiveCollection<int>();
        var scope = collection.Batch();
        collection.Add(1);

        scope.Dispose();
        scope.Dispose();
        Assert.Equal(new[] { 1 }, collection.Snapshot());
    }

    [Fact]
    public void FailedCollectionComputedConstruction_CleansSubscriptions()
    {
        var item = new Live<int>(1);
        var collection = new LiveCollection<Live<int>>();
        collection.Add(item);
        var computationCount = 0;

        Assert.Throws<InvalidOperationException>(() =>
            collection.Computed<Live<int>, int>(
                value => (ILive)value,
                _ =>
                {
                    computationCount++;
                    throw new InvalidOperationException("broken aggregator");
                }));

        item.Value = 2;
        Assert.Equal(1, computationCount);
    }

    [Fact]
    public void AddToDisposedBag_DisposesRejectedSubscription()
    {
        var source = new Live<int>(0);
        var bag = new SubscriptionBag();
        bag.Dispose();
        var notifications = 0;

        Assert.Throws<ObjectDisposedException>(() =>
            source.Subscribe(_ => notifications++).AddTo(bag));

        source.Value = 1;
        Assert.Equal(0, notifications);
    }

    [Fact]
    public void FailedInitialNestedBuilder_CleansInnerSubscription()
    {
        var outer = new Live<int>(0);
        var inner = new Live<int>(0);
        var notifications = 0;

        Assert.Throws<InvalidOperationException>(() =>
            outer.SubscribeNested((_, bag) =>
            {
                inner.Subscribe(_ => notifications++).AddTo(bag);
                throw new InvalidOperationException("broken builder");
            }));

        inner.Value = 1;
        Assert.Equal(0, notifications);
    }

    private sealed class ManualLive : ILive
    {
        public ManualLive(object? value) => Value = value;

        public object? Value { get; private set; }
        public Type ValueType => typeof(object);
        public event Action<LiveUpdate>? Changed;

        public void SetValue(object? value)
        {
            Value = value;
            Changed?.Invoke(new LiveUpdate(this, value));
        }
    }

    private sealed class CallbackDisposable : IDisposable
    {
        private readonly Action _callback;

        public CallbackDisposable(Action callback) => _callback = callback;

        public void Dispose() => _callback();
    }
}
