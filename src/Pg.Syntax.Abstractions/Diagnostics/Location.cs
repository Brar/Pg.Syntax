using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Diagnostics;

/// <summary>The kinds of locations. More can be added: handle unknown ones.</summary>
public enum LocationKind : byte
{
    /// <summary>No place in a text.</summary>
    None,

    /// <summary>A span of a syntax tree's text.</summary>
    Source,

    /// <summary>A span of embedded code.</summary>
    Embedded,
}

/// <summary>Where a diagnostic is.</summary>
public abstract class Location
{
    private protected Location()
    {
    }

    /// <summary>The location of something without a place.</summary>
    public static Location None { get; } = new NoLocation();

    /// <summary>The kind of the location.</summary>
    public abstract LocationKind Kind { get; }

    /// <summary>The place in the outermost text; null if there is none.</summary>
    public abstract SourceLocation? HostLocation { get; }

    private sealed class NoLocation : Location
    {
        public override LocationKind Kind => LocationKind.None;

        public override SourceLocation? HostLocation => null;
    }
}

/// <summary>A span of a syntax tree's text.</summary>
public sealed class SourceLocation : Location
{
    /// <summary>Creates a location.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> is null.</exception>
    public SourceLocation(LanguageSyntaxTree tree, TextSpan span)
    {
        ArgumentNullException.ThrowIfNull(tree);
        Tree = tree;
        Span = span;
    }

    /// <summary>The tree.</summary>
    public LanguageSyntaxTree Tree { get; }

    /// <summary>The span in the tree's text, in UTF-16 units.</summary>
    public TextSpan Span { get; }

    /// <inheritdoc/>
    public override LocationKind Kind => LocationKind.Source;

    /// <inheritdoc/>
    public override SourceLocation HostLocation => this;
}
