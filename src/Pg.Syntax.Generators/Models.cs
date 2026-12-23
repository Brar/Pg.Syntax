using System.Collections;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Pg.Syntax.Generators;

// The generator's models are equatable values of strings and EquatableArray<T> (syntax-tree.md §2.4): no ISymbol,
// SyntaxNode or Location is stored, so the incremental pipeline can cache them.

/// <summary>The language an assembly implements, from <c>[assembly: SyntaxLanguage]</c>.</summary>
/// <param name="Name">The language name, for example <c>sql</c>.</param>
/// <param name="Namespace">The namespace of the generated types.</param>
/// <param name="KindEnum">The name of the generated kind enum.</param>
/// <param name="Nodes">The node types; null when the language declares no node base yet.</param>
internal sealed record LanguageModel(string Name, string Namespace, string KindEnum, NodeTypes? Nodes)
{
    /// <summary><c>SyntaxKind</c> gives <c>Syntax</c>: the prefix of the generated facts classes.</summary>
    public string Prefix => KindEnum.EndsWith("Kind", StringComparison.Ordinal)
        ? KindEnum.Substring(0, KindEnum.Length - "Kind".Length)
        : KindEnum;

    public string ManifestFileName => KindEnum + "s.manifest";

    public string ShippedFileName => KindEnum + "s.Shipped.txt";

    public string QualifiedKindEnum => Naming.Qualify(Namespace, KindEnum);

    /// <summary><c>sql</c> gives <c>SqlSyntaxVisitor</c>.</summary>
    public string VisitorName => Naming.PascalCase(Name) + "SyntaxVisitor";

    public string QualifiedVisitor => Naming.Qualify(Namespace, VisitorName);

    public string QualifiedSlot => Naming.Qualify(Namespace, "Slot");
}

/// <summary>The hand-written types the generated nodes build on, all fully qualified.</summary>
/// <param name="Namespace">The namespace of the root node type, which also has the list types.</param>
/// <param name="RootName">Simple name of the root node type.</param>
/// <param name="Root">The root node type.</param>
/// <param name="Tree">The tree type: the first constructor parameter of the root node type.</param>
/// <param name="Token">The token type: the value-type case of the union.</param>
/// <param name="Union">The typed node-or-token union.</param>
internal sealed record NodeTypes(string Namespace, string RootName, string Root, string Tree, string Token, string Union);

internal enum SlotShape
{
    /// <summary>A token, stored as its handle.</summary>
    Token,

    /// <summary>A child node.</summary>
    Node,

    /// <summary><c>SyntaxList&lt;T&gt;</c>.</summary>
    NodeList,

    /// <summary><c>SeparatedSyntaxList&lt;T&gt;</c>, stored as two arrays.</summary>
    SeparatedList,

    /// <summary><c>SyntaxTokenList</c>.</summary>
    TokenList,
}

/// <summary>One child slot: a partial property of a node class, in declaration order.</summary>
/// <param name="Type">The declared type without the annotation of an optional slot.</param>
/// <param name="ElementType">For a list of nodes: the type of its elements.</param>
/// <param name="TokenKinds">For a token slot: the kinds it can hold; empty if it says nothing about them.</param>
/// <param name="NameCategory">For a token slot that holds a name: the member of NameCategory; otherwise empty.</param>
internal sealed record SlotModel(
    string Name, string Accessibility, SlotShape Shape, string Type, bool Optional, string ElementType, EquatableArray<string> TokenKinds, string NameCategory);

/// <summary>A <c>[SyntaxNode]</c> class.</summary>
internal sealed record NodeModel(
    string Namespace, string Name, EquatableArray<SlotModel> Slots, EquatableArray<DiagnosticInfo> Diagnostics)
{
    /// <summary>The projection the aggregate output sees, so that editing a slot leaves the aggregate cached.</summary>
    public NodeHead Head => new(Namespace, Name);

    /// <summary>The node's kind: its class name without the Syntax suffix.</summary>
    public string KindName => Naming.WithoutSyntaxSuffix(Name);
}

internal sealed record NodeHead(string Namespace, string Name);

/// <summary>A <c>[SyntaxCategory]</c> class.</summary>
internal sealed record CategoryModel(
    string Namespace, string Name, string Accessibility, bool HasMissingNode, EquatableArray<DiagnosticInfo> Diagnostics)
{
    /// <summary><c>Missing{Category}Syntax</c> (syntax-tree.md §1.9).</summary>
    public string MissingNodeName => "Missing" + Naming.WithoutSyntaxSuffix(Name) + "Syntax";
}

/// <summary>One entry of a kind manifest: an explicit, permanent number for a kind.</summary>
internal sealed record KindEntry(string Name, int Value, string Description);

/// <summary>A parsed kind manifest or shipped-kinds file.</summary>
internal sealed record KindFile(string Path, string FileName, EquatableArray<KindEntry> Entries, EquatableArray<DiagnosticInfo> Diagnostics);

/// <summary>One keyword of kwlist.h.</summary>
internal sealed record KeywordModel(string Text, string Category, bool IsBareLabel)
{
    /// <summary><c>current_date</c> gives <c>CurrentDateKeyword</c>.</summary>
    public string KindName => Naming.PascalCase(Text) + "Keyword";
}

/// <summary>A source position that survives caching (a Location would pin the compilation).</summary>
internal sealed record LocationInfo(string Path, TextSpan Span, LinePositionSpan Lines)
{
    public static LocationInfo? From(Location? location) =>
        location?.SourceTree is { } tree ? new LocationInfo(tree.FilePath, location.SourceSpan, location.GetLineSpan().Span) : null;

    public static LocationInfo File(string path, int line = 0) =>
        new(path, default, new LinePositionSpan(new LinePosition(line, 0), new LinePosition(line, 0)));

    public Location ToLocation() => Location.Create(Path, Span, Lines);
}

/// <summary>A diagnostic to report at output time.</summary>
internal sealed record DiagnosticInfo(string Id, LocationInfo? Location, EquatableArray<string> Arguments)
{
    public DiagnosticInfo(DiagnosticDescriptor descriptor, LocationInfo? location, params string[] arguments)
        : this(descriptor.Id, location, new EquatableArray<string>(arguments))
    {
    }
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

    /// <summary><c>current_date</c> gives <c>CurrentDate</c>.</summary>
    public static string PascalCase(string lowerSnakeCase)
    {
        var result = new System.Text.StringBuilder(lowerSnakeCase.Length);
        bool upper = true;
        foreach (char c in lowerSnakeCase)
        {
            if (c == '_')
            {
                upper = true;
                continue;
            }

            result.Append(upper ? char.ToUpperInvariant(c) : c);
            upper = false;
        }

        return result.ToString();
    }

    public static string Qualify(string @namespace, string name) =>
        @namespace.Length > 0 ? "global::" + @namespace + "." + name : "global::" + name;
}
