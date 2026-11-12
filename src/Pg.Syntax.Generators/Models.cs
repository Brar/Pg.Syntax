using System.Collections;

namespace Pg.Syntax.Generators;

// The generator's models are equatable values of strings and EquatableArray<T> (syntax-tree.md §2.4): no ISymbol,
// SyntaxNode or Location is stored, so the incremental pipeline can cache them.

/// <summary>The types of the language a node belongs to, found through the node's base chain.</summary>
/// <param name="Namespace">Namespace of the root node type.</param>
/// <param name="RootName">Simple name of the root node type.</param>
/// <param name="Root">Fully qualified root node type.</param>
/// <param name="Token">Fully qualified token type (the union's value-type case).</param>
/// <param name="Union">Fully qualified node-or-token union type (the return type of the root's GetSlot).</param>
internal sealed record LanguageModel(string Namespace, string RootName, string Root, string Token, string Union);

internal enum SlotShape
{
    Token,
    Node,
}

/// <summary>One child slot: a partial property of a node class, in declaration order.</summary>
internal sealed record SlotModel(string Name, string Accessibility, SlotShape Shape, string Type, bool Optional);

/// <summary>A <c>[SyntaxNode]</c> class.</summary>
internal sealed record NodeModel(string Namespace, string Name, LanguageModel Language, EquatableArray<SlotModel> Slots)
{
    /// <summary>The projection the aggregate output sees, so that editing a slot leaves the aggregate cached.</summary>
    public NodeHead Head => new(Namespace, Name, Language);
}

internal sealed record NodeHead(string Namespace, string Name, LanguageModel Language);

/// <summary>A <c>[SyntaxCategory]</c> class.</summary>
internal sealed record CategoryModel(string Namespace, string Name, string Accessibility, bool IsClosed, LanguageModel Language)
{
    /// <summary><c>Missing{Category}Syntax</c> (syntax-tree.md §1.9).</summary>
    public string MissingNodeName => "Missing" + Naming.WithoutSyntaxSuffix(Name) + "Syntax";
}

/// <summary>An immutable array with value equality.</summary>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IReadOnlyList<T>
    where T : IEquatable<T>
{
    private readonly T[]? _items;

    public EquatableArray(T[] items) => _items = items;

    public int Count => _items?.Length ?? 0;

    public T this[int index] => _items![index];

    public bool Equals(EquatableArray<T> other)
    {
        if (Count != other.Count)
        {
            return false;
        }

        for (int i = 0; i < Count; i++)
        {
            if (!_items![i].Equals(other._items![i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        int hash = 17;
        for (int i = 0; i < Count; i++)
        {
            hash = unchecked((hash * 31) + _items![i].GetHashCode());
        }

        return hash;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal static class Naming
{
    public static string WithoutSyntaxSuffix(string name) =>
        name.EndsWith("Syntax", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Syntax".Length) : name;

    public static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);
}
