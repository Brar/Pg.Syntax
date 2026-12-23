using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>A list of nodes without separators.</summary>
/// <typeparam name="T">The type of the nodes.</typeparam>
public readonly struct SyntaxList<T> : IReadOnlyList<T>
    where T : SyntaxNode
{
    private readonly T[]? _items;

    internal SyntaxList(T[] items) => _items = items;

    /// <inheritdoc/>
    public int Count => _items?.Length ?? 0;

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">There is no such node.</exception>
    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _items![index];
        }
    }

    /// <summary>The nodes as a span, for loops and list patterns.</summary>
    public ReadOnlySpan<T> AsSpan() => _items;

    /// <summary>Enumerates the nodes.</summary>
    public Enumerator GetEnumerator() => new(_items);

    /// <inheritdoc/>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the nodes of a list.</summary>
    public struct Enumerator : IEnumerator<T>
    {
        private readonly T[]? _items;
        private int _index;

        internal Enumerator(T[]? items)
        {
            _items = items;
            _index = -1;
        }

        /// <summary>The node the enumerator stands at; null before the first and behind the last one.</summary>
        public readonly T Current => _items is not null && (uint)_index < (uint)_items.Length ? _items[_index] : null!;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_items is null || _index >= _items.Length)
            {
                return false;
            }

            return ++_index < _items.Length;
        }

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
