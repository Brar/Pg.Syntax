using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using Pg.Syntax.Diagnostics;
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

/// <summary>Tokens that follow each other: the handles of the first and the last.</summary>
internal readonly record struct TokenRange(int First, int Last);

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

    /// <summary>The miniature only counts its errors.</summary>
    public override ImmutableArray<Diagnostic> Diagnostics => [];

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

    /// <summary>The number of tokens from one handle to another. This language has no lists of tokens.</summary>
    internal int CountTokens(int first, int last) => first == 0 ? 0 : last - first + 1;

    internal int GetTokenOf(int first, int index) => first + index;

    /// <summary>Adds a token and returns its handle: 0 stands for no token.</summary>
    internal int AddToken(SmokeSyntaxKind kind, string text, int position, bool isMissing = false)
    {
        var token = new SmokeToken(kind, text, position, isMissing) { Index = _tokens.Count };
        _tokens.Add(token);
        _tokenParents.Add(null);
        return _tokens.Count;
    }

    internal SmokeToken GetToken(int handle) => handle == 0 ? default : _tokens[handle - 1];

    internal void SetRoot(SmokeRootSyntax root) => _root = root;

    internal void SetTokenParent(int handle, SmokeNode parent) => _tokenParents[handle - 1] = parent;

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
    private readonly int _first;
    private readonly int _last;
    private SmokeNode? _parent;

    /// <summary>The generated constructors pass the handles of the node's first and last token.</summary>
    private protected SmokeNode(SmokeTree tree, SmokeSyntaxKind kind, int first, int last)
    {
        _tree = tree;
        _kind = kind;
        _first = first;
        _last = last;
    }

    public SmokeSyntaxKind Kind => _kind;

    public sealed override ushort RawKind => (ushort)_kind;

    // Sealed covariant overrides: typed access to the tree and the parent is not virtual below this class.
    public sealed override SmokeTree SyntaxTree => _tree;

    public sealed override SmokeNode? Parent => _parent;

    public sealed override TextSpan Span
    {
        get
        {
            SmokeToken start = _tree.GetToken(_first);
            SmokeToken end = _tree.GetToken(_last);
            return TextSpan.FromBounds(start.Position, end.Position + end.Text.Length);
        }
    }

    /// <summary>The miniature has no trivia model, so the full span is the span.</summary>
    public sealed override TextSpan FullSpan => Span;

    internal int FirstHandle => _first;

    internal int LastHandle => _last;

    /// <summary>The number of slots the node declares, and what they hold; emitted by the generator.</summary>
    internal abstract int DeclaredSlotCount { get; }

    internal abstract Slot GetDeclaredSlot(int index);

    public abstract void Accept(SmokeSyntaxVisitor visitor);

    public abstract TResult? Accept<TResult>(SmokeSyntaxVisitor<TResult> visitor);

    // The miniature has no lists, so a declared slot has at most one child, and the kernel's slots are the declared ones.
    protected sealed override int SlotCount => DeclaredSlotCount;

    /// <summary>The kernel's slot access, implemented once on top of the typed one.</summary>
    protected sealed override LanguageNodeOrToken GetSlot(int index) => GetTypedSlot(index) switch
    {
        null => default(LanguageNodeOrToken),
        SmokeToken token => _tree.ToKernelToken(token),
        SmokeNode node => node,
    };

    /// <summary>The child in a slot, typed; no value when the slot is absent or out of range.</summary>
    internal SmokeNodeOrToken GetTypedSlot(int index)
    {
        Slot slot = (uint)index < (uint)DeclaredSlotCount ? GetDeclaredSlot(index) : default;
        return slot.Count == 0 ? default(SmokeNodeOrToken)
            : slot.GetChild(0, out int handle) is { } node ? node
            : _tree.GetToken(handle);
    }

    /// <summary>Called by the generated constructors: makes this node the parent of a child node.</summary>
    [return: NotNullIfNotNull(nameof(child))]
    private protected T Adopt<T>(T child)
        where T : SmokeNode?
    {
        child?._parent = this;
        return child;
    }

    /// <summary>Called by the generated constructors: makes this node the parent of a token.</summary>
    private protected int AdoptToken(int handle)
    {
        if (handle != 0)
        {
            _tree.SetTokenParent(handle, this);
        }

        return handle;
    }

    private protected SmokeToken Token(int handle) => _tree.GetToken(handle);

    private protected SmokeToken? OptionalToken(int handle) => handle == 0 ? null : _tree.GetToken(handle);

    /// <summary>Called by the generated constructors: the token is of one of the kinds its slot declares.</summary>
    [Conditional("DEBUG")]
    private protected void CheckToken(int handle, bool optional, params ReadOnlySpan<SmokeSyntaxKind> kinds) =>
        Debug.Assert(handle == 0 ? optional : kinds.Contains(_tree.GetToken(handle).Kind), $"{Kind} has a token of the wrong kind.");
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
    [TokenKinds("PlusToken", "MinusToken", "StarToken", "SlashToken")]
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

/// <summary>An extension indexer next to the one of <see cref="SmokeNodeFacts"/>: slots counted from the end.</summary>
public static class SmokeNodeExtensions
{
    extension(SmokeNode node)
    {
        public SmokeNodeOrToken this[Index slot] => node.GetTypedSlot(slot.GetOffset(node.DeclaredSlotCount));
    }
}
