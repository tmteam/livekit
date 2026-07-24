using System.Diagnostics;
using LiveKit;

const int iterations = 1_000_000;
var sink = 0;

Measure("Live<int>, no subscriber", iterations, () =>
{
    var live = new Live<int>();
    return i => live.Value = i;
});

Measure("Live<int>, typed subscriber", iterations, () =>
{
    var live = new Live<int>();
    live.Subscribe(value => sink ^= value);
    return i => live.Value = i;
});

Measure("Live<int>, untyped subscriber", iterations, () =>
{
    var live = new Live<int>();
    live.Subscribe(update => sink ^= (int)update.Value!);
    return i => live.Value = i;
});

Measure("LiveGroup update, one subscriber", iterations, () =>
{
    var live = new Live<int>();
    var group = new LiveGroup<string>();
    group.Add("value", live);
    group.Subscribe(change => sink ^= change.Updated.Count);
    return i => live.Value = i;
});

Measure("Computed chain, depth 8", iterations, () =>
{
    var source = new Live<int>();
    ILive<int> tail = source;
    for (var i = 0; i < 8; i++)
        tail = tail.Computed(value => value + 1);
    tail.Subscribe(value => sink ^= value);
    return i => source.Value = i;
});

Measure("Collection add + remove", iterations, () =>
{
    var collection = new LiveCollection<int>();
    collection.Subscribe(change => sink ^= change.Added.Count + change.Removed.Count);
    return i =>
    {
        collection.Add(i);
        collection.Remove(i);
    };
});

Measure("Group batch, 100 updates", 10_000, () =>
{
    var values = Enumerable.Range(0, 100).Select(_ => new Live<int>()).ToArray();
    var group = new LiveGroup<int>();
    for (var i = 0; i < values.Length; i++)
        group.Add(i, values[i]);
    group.Subscribe(change => sink ^= change.Updated.Count);
    return iteration =>
    {
        using var batch = group.Batch();
        for (var i = 0; i < values.Length; i++)
            values[i].Value = iteration;
    };
});

MeasureComputedCollectionClear(100_000);

Console.WriteLine($"sink={sink}");

static void Measure(string name, int count, Func<Action<int>> setup)
{
    var action = setup();
    for (var i = 1; i <= 10_000; i++)
        action(i);

    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();

    var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    var stopwatch = Stopwatch.StartNew();
    for (var i = 10_001; i <= count + 10_000; i++)
        action(i);
    stopwatch.Stop();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

    Console.WriteLine(
        $"{name,-38} {stopwatch.Elapsed.TotalMilliseconds,9:F2} ms  " +
        $"{allocated / (double)count,8:F2} B/op  " +
        $"{count / stopwatch.Elapsed.TotalSeconds / 1_000_000,7:F2} M ops/s");
}

static void MeasureComputedCollectionClear(int count)
{
    var collection = new LiveCollection<Live<int>>();
    collection.AddRange(Enumerable.Range(0, count).Select(value => new Live<int>(value)));
    using var computed = collection.Computed(
        item => (ILive)item,
        items => items.Count());

    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();

    var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    var stopwatch = Stopwatch.StartNew();
    collection.Clear();
    stopwatch.Stop();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

    Console.WriteLine(
        $"Computed collection clear {count,7:N0} items  {stopwatch.Elapsed.TotalMilliseconds,9:F2} ms  " +
        $"{allocated / 1024.0,8:F2} KiB");
}
