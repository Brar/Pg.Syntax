using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using Pg.Syntax.Smoke;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

// The generator does nothing without this attribute. It generates SmokeSyntaxKind from SmokeSyntaxKinds.manifest.
[assembly: SyntaxLanguage("smoke", KindEnum = "SmokeSyntaxKind", NodeBase = typeof(SmokeNode), NodeOrToken = typeof(SmokeNodeOrToken))]

namespace Pg.Syntax.Smoke;

// A miniature language on the kernel of Pg.Syntax.Abstractions (docs/design/pl-plugins.md §5, syntax-tree.md §1–§2):
// a typed tree with a closed node hierarchy, deriving from the kernel's open base types in another assembly.

/// <summary>A token. <c>default</c> is "no token".</summary>
public readonly record struct SmokeToken(SmokeSyntaxKind Kind, string Text, int Position, bool IsMissing = false)
{
    /// <summary>The token's place in its tree's token table: the handle of its kernel token.</summary>
    internal int Index { get; init; }
}

/// <summary>The typed tree. It owns the token table; the kernel sees tokens only through opaque handles.</summary>
public sealed class SmokeTree : LanguageSyntaxTree
{
    private readonly List<SmokeToken> _tokens = [];
    private readonly List<SmokeNode?> _tokenParents = [];
    private SmokeRootSyntax? _root;

    internal SmokeTree(string text)
        : base(SmokeSyntaxLanguageFacts.Instance, SourceText.From(text))
    {
    }

    public int ErrorCount { get; internal set; }

    /// <summary>A covariant override: the kernel declares <c>LanguageSyntaxNode Root</c>.</summary>
    public override SmokeRootSyntax Root => _root ?? throw new InvalidOperationException("The tree is still being built.");

    /// <summary>A typed <c>new</c>: a struct return type cannot be a covariant override.</summary>
    public new SmokeToken FindToken(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, Text.Length);
        SmokeToken found = default;
        foreach (SmokeToken token in _tokens)
        {
            // Lexed tokens are in source order; missing tokens were appended later and have no text.
            if (!token.IsMissing)
            {
                found = token;
                if (position < token.Position + token.Text.Length)
                {
                    break;
                }
            }
        }

        return found;
    }

    internal SmokeToken AddToken(SmokeSyntaxKind kind, string text, int position, bool isMissing = false)
    {
        var token = new SmokeToken(kind, text, position, isMissing) { Index = _tokens.Count };
        _tokens.Add(token);
        _tokenParents.Add(null);
        return token;
    }

    internal void SetRoot(SmokeRootSyntax root) => _root = root;

    internal void SetTokenParent(SmokeToken token, SmokeNode parent) => _tokenParents[token.Index] = parent;

    /// <summary>The kernel's view of a token: its parent and its handle. Skipped tokens have no parent and no kernel token.</summary>
    internal LanguageSyntaxToken ToKernelToken(SmokeToken token) =>
        token.Kind != SmokeSyntaxKind.None && _tokenParents[token.Index] is { } parent ? CreateToken(parent, token.Index) : default;

    protected override LanguageSyntaxToken FindTokenCore(int position) => ToKernelToken(FindToken(position));

    protected override ushort GetTokenRawKind(int handle) => (ushort)_tokens[handle].Kind;

    protected override TextSpan GetTokenSpan(int handle) => new(_tokens[handle].Position, _tokens[handle].Text.Length);

    protected override TextSpan GetTokenFullSpan(int handle) => GetTokenSpan(handle);

    protected override bool IsTokenMissing(int handle) => _tokens[handle].IsMissing;
}

/// <summary>
/// The root of the node hierarchy: a <c>closed</c> class deriving from the kernel's open base in another assembly.
/// No type outside this assembly can derive from it.
/// </summary>
public closed class SmokeNode : LanguageSyntaxNode
{
    private readonly SmokeTree _tree;
    private readonly SmokeSyntaxKind _kind;
    private SmokeNode? _parent;

    private protected SmokeNode(SmokeTree tree, SmokeSyntaxKind kind)
    {
        _tree = tree;
        _kind = kind;
    }

    public SmokeSyntaxKind Kind => _kind;

    public sealed override ushort RawKind => (ushort)_kind;

    // Sealed covariant overrides: typed access to the tree and the parent is not virtual below this class.
    public sealed override SmokeTree SyntaxTree => _tree;

    public sealed override SmokeNode? Parent => _parent;

    public sealed override TextSpan Span =>
        TryGetEdgeToken(first: true, out SmokeToken start) && TryGetEdgeToken(first: false, out SmokeToken end)
            ? TextSpan.FromBounds(start.Position, end.Position + end.Text.Length)
            : default;

    /// <summary>The miniature has no trivia model, so the full span is the span.</summary>
    public sealed override TextSpan FullSpan => Span;

    /// <summary>The generator's view of the slot count (the kernel's member is protected).</summary>
    internal int TypedSlotCount => SlotCount;

    /// <summary>The child in a slot, typed; emitted by the generator.</summary>
    internal abstract SmokeNodeOrToken GetTypedSlot(int index);

    /// <summary>The kernel's slot access, implemented once on top of the typed one.</summary>
    protected sealed override LanguageNodeOrToken GetSlot(int index) => GetTypedSlot(index) switch
    {
        null => default(LanguageNodeOrToken),
        SmokeToken token => _tree.ToKernelToken(token),
        SmokeNode node => node,
    };

    /// <summary>Called by the generated constructors: makes this node the parent of a child node.</summary>
    [return: NotNullIfNotNull(nameof(child))]
    private protected T Adopt<T>(T child)
        where T : SmokeNode?
    {
        child?._parent = this;
        return child;
    }

    /// <summary>Called by the generated constructors: makes this node the parent of a token.</summary>
    private protected SmokeToken AdoptToken(SmokeToken token)
    {
        _tree.SetTokenParent(token, this);
        return token;
    }

    private protected SmokeToken? AdoptToken(SmokeToken? token) => token is { } present ? AdoptToken(present) : null;

    /// <summary>The first or last token below this node. Iterative: it never recurses over the tree.</summary>
    private bool TryGetEdgeToken(bool first, out SmokeToken token)
    {
        SmokeNode node = this;
        descend:
        while (true)
        {
            int count = node.TypedSlotCount;
            for (int i = 0; i < count; i++)
            {
                switch (node.GetTypedSlot(first ? i : count - 1 - i))
                {
                    case SmokeToken found:
                        token = found;
                        return true;
                    case SmokeNode child:
                        node = child;
                        continue descend;
                    case null:
                        break;
                }
            }

            token = default;
            return false;
        }
    }
}

/// <summary>A node or a token: a C# 15 custom union with a non-boxing access path (syntax-tree.md §1.8).</summary>
[Union]
public readonly struct SmokeNodeOrToken : IUnion, IEquatable<SmokeNodeOrToken>
{
    private readonly SmokeNode? _node;
    private readonly SmokeToken _token;

    // The two public one-parameter constructors are the union's case types. There must be no others.
    public SmokeNodeOrToken(SmokeNode node)
    {
        _node = node;
        _token = default;
    }

    public SmokeNodeOrToken(SmokeToken token)
    {
        _node = null;
        _token = token;
    }

    public bool HasValue => _node is not null || _token.Kind != SmokeSyntaxKind.None;

    /// <summary>The union contract. It boxes tokens; patterns use <c>TryGetValue</c> instead.</summary>
    public object? Value => _node is not null ? _node : _token.Kind != SmokeSyntaxKind.None ? _token : null;

    public bool IsNode => _node is not null;

    public bool IsToken => _node is null && _token.Kind != SmokeSyntaxKind.None;

    public static bool operator ==(SmokeNodeOrToken left, SmokeNodeOrToken right) => left.Equals(right);

    public static bool operator !=(SmokeNodeOrToken left, SmokeNodeOrToken right) => !left.Equals(right);

    public bool TryGetValue([MaybeNullWhen(false)] out SmokeNode node)
    {
        node = _node;
        return node is not null;
    }

    public bool TryGetValue(out SmokeToken token)
    {
        token = _token;
        return IsToken;
    }

    public bool Equals(SmokeNodeOrToken other) => ReferenceEquals(_node, other._node) && _token == other._token;

    public override bool Equals(object? obj) => obj is SmokeNodeOrToken other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_node, _token);
}

/// <summary>The root: an optional expression, an optional semicolon and the end of input.</summary>
[SyntaxNode]
public sealed partial class SmokeRootSyntax : SmokeNode
{
    public partial SmokeExpressionSyntax? Expression { get; }

    public partial SmokeToken? SemicolonToken { get; }

    public partial SmokeToken EndOfFileToken { get; }
}

/// <summary>The expression category. The generator adds its constructor and <c>MissingSmokeExpressionSyntax</c>.</summary>
[SyntaxCategory]
public closed partial class SmokeExpressionSyntax : SmokeNode;

[SyntaxNode]
public sealed partial class NumberExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeToken NumberToken { get; }

    public long Value => long.Parse(NumberToken.Text, CultureInfo.InvariantCulture);
}

[SyntaxNode]
public sealed partial class BinaryExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeExpressionSyntax Left { get; }

    // "operator" is a C# keyword: the generated constructor parameter must be escaped.
    public partial SmokeToken Operator { get; }

    public partial SmokeExpressionSyntax Right { get; }
}

[SyntaxNode]
public sealed partial class ParenthesizedExpressionSyntax : SmokeExpressionSyntax
{
    public partial SmokeToken OpenParenToken { get; }

    public partial SmokeExpressionSyntax Expression { get; }

    public partial SmokeToken CloseParenToken { get; }
}

/// <summary>A hand-written extension indexer next to the generated one: slots counted from the end.</summary>
public static class SmokeNodeExtensions
{
    extension(SmokeNode node)
    {
        public SmokeNodeOrToken this[Index slot] => node.GetTypedSlot(slot.GetOffset(node.TypedSlotCount));
    }
}
