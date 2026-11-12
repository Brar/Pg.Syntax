namespace Pg.Syntax.Syntax;

/// <summary>Facts about one language's syntax kinds. The generator emits one implementation per language.</summary>
/// <remarks>M0 skeleton (pl-plugins.md §5). Categories and classification arrive with the tree API (M2).</remarks>
public abstract class LanguageSyntaxFacts
{
    /// <summary>The language's name, for example <c>sql</c> or <c>plpgsql</c>.</summary>
    public abstract string LanguageName { get; }

    /// <summary>The name of a kind. Persist names, never raw kind numbers: numbers belong to one language.</summary>
    public abstract string GetKindName(ushort rawKind);
}
