using System.Collections;

namespace LiveKit;

/// <summary>
/// Allocation-free read-only list for empty and single-item notifications.
/// Batched notifications use an underlying read-only list.
/// </summary>
public readonly struct ChangeList<T> : IReadOnlyList<T>
{
    private readonly IReadOnlyList<T>? _items;
    private readonly T? _single;
    private readonly bool _hasSingle;

    internal ChangeList(IReadOnlyList<T> items)
    {
        _items = items;
        _single = default;
        _hasSingle = false;
    }

    private ChangeList(T single)
    {
        _items = null;
        _single = single;
        _hasSingle = true;
    }

    internal static ChangeList<T> Single(T item) => new(item);

    public int Count => _hasSingle ? 1 : _items?.Count ?? 0;

    public T this[int index]
    {
        get
        {
            if (_hasSingle)
                return index == 0 ? _single! : throw new ArgumentOutOfRangeException(nameof(index));
            if (_items == null)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _items[index];
        }
    }

    public Enumerator GetEnumerator() => new(this);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public struct Enumerator : IEnumerator<T>
    {
        private readonly ChangeList<T> _items;
        private int _index;

        internal Enumerator(ChangeList<T> items)
        {
            _items = items;
            _index = -1;
        }

        public T Current => _items[_index];
        object? IEnumerator.Current => Current;

        public bool MoveNext() => ++_index < _items.Count;
        public void Reset() => _index = -1;
        public void Dispose() { }
    }
}
