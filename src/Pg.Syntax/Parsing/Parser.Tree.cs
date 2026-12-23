using System.Collections.Immutable;
using System.Diagnostics;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Infrastructure;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Parsing;

/// <content>
/// What the procedures build the tree with (syntax-tree.md §1, §4.4): handles of tokens, missing tokens, and the lists
/// that grow while their elements are parsed.
/// </content>
internal sealed partial class Parser
{
    private SyntaxNode[] _nodes = new SyntaxNode[16];       // the elements of the lists that are being parsed
    private int _nodeCount;
    private int[] _separators = new int[16];                // and their separators
    private int _separatorCount;

    /// <summary>Parses a text into its tree.</summary>
    public static SyntaxTree ParseTree(LexedText lexed, SqlParseMode mode, ParseOptions options)
    {
        Parser parser = Run(lexed, mode, options, null, out RootSyntax root);
        parser._tree.Publish(root, parser.CreateDiagnostics());
        return parser._tree;
    }

    private static Parser Run(LexedText lexed, SqlParseMode mode, ParseOptions options, List<LrStep>? trace, out RootSyntax root)
    {
        var parser = new Parser(lexed, mode, options, trace);
        RootSyntax result = parser.ParseToplevel();
        if (parser._stackLow)
        {
            // The caller's stack is too small for this nesting: once more from the start, on a thread with a large one.
            trace?.Clear();
            foreach (ref TokenData token in lexed.Tokens.AsSpan())
            {
                token.Flags &= ~(TokenFlags.AsName | TokenFlags.Skipped);
            }

            parser = new Parser(lexed, mode, options, trace);
            LargeStack.Run(() => result = parser.ParseToplevel());
        }

        root = result;
        return parser;
    }

    // ---- Tokens ----

    /// <summary>Shifts the current token. Returns its handle.</summary>
    private int Eat()
    {
        Debug.Assert(_cur != SyntaxKind.EndOfFileToken, "The end of the input is no token to shift.");
        return TokenHandle.FromRaw(EatToken());
    }

    /// <summary>The handle of a token that the grammar requires here and that is not there.</summary>
    private int Missing(SyntaxKind kind) => _tree.AddMissing(kind, _pos);

    /// <summary>After the parse: what the grammar did not get to see is trivia of the end of the text.</summary>
    private void SkipRest()
    {
        for (int i = _pos; i < _end; i++)
        {
            if ((_tokens[i].Flags & TokenFlags.UescapeClause) == 0)
            {
                _tokens[i].Flags |= TokenFlags.Skipped;
            }
        }
    }

    // ---- Lists ----

    /// <summary>Where a list begins among the elements and separators collected so far.</summary>
    private readonly record struct NodeListMark(int Nodes, int Separators);

    private NodeListMark BeginNodes() => new(_nodeCount, _separatorCount);

    /// <summary>Adds an element to the list begun last.</summary>
    private void Add(SyntaxNode node)
    {
        if (_nodeCount == _nodes.Length)
        {
            Array.Resize(ref _nodes, _nodeCount * 2);
        }

        _nodes[_nodeCount++] = node;
    }

    /// <summary>Adds a separator to the list begun last.</summary>
    private void AddSeparator(int handle)
    {
        if (_separatorCount == _separators.Length)
        {
            Array.Resize(ref _separators, _separatorCount * 2);
        }

        _separators[_separatorCount++] = handle;
    }

    /// <summary>Ends the list: returns its elements. Its separators have to be taken first or be none.</summary>
    private T[] TakeNodes<T>(NodeListMark list)
        where T : SyntaxNode
    {
        Debug.Assert(_separatorCount == list.Separators, "A list with separators was not taken with them.");
        int count = _nodeCount - list.Nodes;
        if (count == 0)
        {
            return [];
        }

        var nodes = new T[count];
        for (int i = 0; i < count; i++)
        {
            nodes[i] = (T)_nodes[list.Nodes + i];
        }

        _nodeCount = list.Nodes;
        return nodes;
    }

    /// <summary>Ends the list: returns its elements and its separators.</summary>
    private T[] TakeNodes<T>(NodeListMark list, out int[] separators)
        where T : SyntaxNode
    {
        separators = _separatorCount == list.Separators ? [] : _separators[list.Separators.._separatorCount];
        _separatorCount = list.Separators;
        return TakeNodes<T>(list);
    }

    // ---- Statements without nodes of their own ----

    /// <summary>The unmodeled statements of the tree: their first token and the token behind them.</summary>
    private List<(int First, int End)>? _unmodeled;

    /// <summary>
    /// A statement that has only its tokens: those from <paramref name="first"/> to the current one. The nodes built
    /// for its parts are dropped, with the missing tokens noted since <paramref name="missing"/>.
    /// </summary>
    private UnmodeledStatementSyntax Unmodeled(int first, int missing)
    {
        Debug.Assert(_last >= first, "A statement without tokens is no statement.");
        _tree.TruncateMissing(missing);
        _unmodeled ??= [];
        while (_unmodeled.Count > 0 && _unmodeled[^1].First >= first)
        {
            _unmodeled.RemoveAt(_unmodeled.Count - 1);
        }

        _unmodeled.Add((first, _pos));
        return new UnmodeledStatementSyntax(_tree, new TokenRange(TokenHandle.FromRaw(first), TokenHandle.FromRaw(_last)));
    }

    /// <summary>After the parse: the words in the unmodeled statements are what the lexer calls them.</summary>
    private void ForgetNames()
    {
        foreach ((int first, int end) in _unmodeled ?? [])
        {
            for (int i = first; i < end; i++)
            {
                _tokens[i].Flags &= ~TokenFlags.AsName;
            }
        }
    }

    // ---- Diagnostics ----

    /// <summary>
    /// What PostgreSQL reports, in its order: the notices and warnings and then the error at which it stops. Behind them
    /// the warnings of this library.
    /// </summary>
    private ImmutableArray<Diagnostic> CreateDiagnostics()
    {
        ParseOutcome outcome = Outcome();
        if (outcome.Unsupported is not null)
        {
            throw new InvalidOperationException("The parser does not implement " + outcome.Unsupported + ".");
        }

        if (outcome.FirstError is null && outcome.Notices is null or [] && _lexed.Diagnostics.Length == 0)
        {
            return [];
        }

        ImmutableArray<Diagnostic>.Builder diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (RenderedDiagnostic notice in outcome.Notices ?? [])
        {
            diagnostics.Add(CreateDiagnostic(notice, isPostgres: true));
        }

        if (outcome.FirstError is RenderedDiagnostic error)
        {
            diagnostics.Add(CreateDiagnostic(error, isPostgres: true));
        }

        foreach (LexDiagnostic diagnostic in _lexed.Diagnostics)
        {
            if (diagnostic.IsLibraryWarning)
            {
                diagnostics.Add(CreateDiagnostic(LexMessages.Render(_lexed, diagnostic), isPostgres: false));
            }
        }

        return diagnostics.DrainToImmutable();
    }

    private Diagnostic CreateDiagnostic(RenderedDiagnostic rendered, bool isPostgres) => new()
    {
        Id = rendered.Id,
        Severity = rendered.Severity switch
        {
            "ERROR" => DiagnosticSeverity.Error,
            "WARNING" => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Notice,
        },
        Layer = DiagnosticLayer.RawParser,
        Component = "raw_parser",
        SqlState = isPostgres ? rendered.SqlState : null,
        Message = rendered.Message,
        Detail = rendered.Detail,
        Hint = rendered.Hint,
        Location = rendered.Position < 0 ? Location.None : new SourceLocation(_tree, SpanAt(rendered.Position)),
        PostgresPosition = isPostgres && rendered.CursorPosition > 0
            ? new PostgresPosition(PostgresPositionKind.Cursor, rendered.CursorPosition, PostgresPositionBase.Statement)
            : default,
        IsPostgresCompatible = isPostgres,
    };

    /// <summary>The token that starts at a position; an empty span if none does.</summary>
    private TextSpan SpanAt(int position)
    {
        int low = 0;
        int high = _end;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            if (_tokens[middle].Start < position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return new TextSpan(position, _tokens[low].Start == position ? _tokens[low].Length : 0);
    }
}
