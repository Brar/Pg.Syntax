using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Infrastructure;
using Pg.Syntax.Lexing;
using Pg.Syntax.Text;

namespace Pg.Syntax.Parsing;

/// <content>
/// What the procedures build the tree with (syntax-tree.md §1, §3.6): handles of tokens, missing tokens, and the lists
/// that grow while their elements are parsed.
/// </content>
internal sealed partial class Parser
{
    private SyntaxNode[] _nodes = new SyntaxNode[16];       // the elements of the lists that are being parsed
    private int _nodeCount;
    private int[] _separators = new int[16];                // and their separators
    private int _separatorCount;

    /// <summary>Parses a text into its tree.</summary>
    public static SyntaxTree ParseTree(LexedText lexed, SqlParseMode mode, ParseOptions options, CancellationToken cancellationToken = default)
    {
        Parser parser = Run(lexed, mode, options, null, out RootSyntax root, cancellationToken: cancellationToken);
        parser._tree.Publish(root, parser.CreateDiagnostics());
        return parser._tree;
    }

    /// <summary>The tree of a text that this library failed to parse, because of a mistake in it or without memory: all of the text is skipped.</summary>
    public static SyntaxTree MakeUnparsedTree(LexedText lexed, SqlParseMode mode, ParseOptions options, Exception failure)
    {
        var parser = new Parser(lexed, mode, options);
        RootSyntax root = parser.SkipEverything();
        DiagnosticDescriptor descriptor = DiagnosticCatalog.InternalError;
        var location = new SourceLocation(parser._tree, parser._tree.Span);
        parser._tree.Publish(root, [Create(descriptor, descriptor.Format(null), location, default, $"{failure.GetType().FullName}: {failure.Message}")]);
        return parser._tree;
    }

    /// <param name="comparison">If this only compares two readings of a part of a text (Parser.Quotes.cs).</param>
    private static Parser Run(
        LexedText lexed, SqlParseMode mode, ParseOptions options, List<LrStep>? trace, out RootSyntax root, Comparison? comparison = null,
        CancellationToken cancellationToken = default)
    {
        bool hasStack = RuntimeHelpers.TryEnsureSufficientExecutionStack();
        bool canStart = options.LargeStackSize > 0;
        if (hasStack && !(canStart && NeedsLargeStack(lexed)))
        {
            var parser = new Parser(lexed, mode, options, isLastRun: !canStart, trace, comparison, cancellationToken);
            root = parser.ParseToplevel();
            if (!parser._stackLow)
            {
                return parser;
            }

            // The caller's stack is too small for this nesting: once more from the start, with the tokens as the lexer made them.
            trace?.Clear();
            foreach (ref TokenData token in lexed.Tokens.AsSpan())
            {
                Unmark(ref token, TokenFlags.AsName | TokenFlags.Skipped | TokenFlags.ReadAsName);
            }
        }

        return RunLast(new Parser(lexed, mode, options, isLastRun: true, trace, comparison, cancellationToken), hasStack, out root);
    }

    /// <summary>
    /// Whether a text is so long that it would be a pity to parse it twice, and nested so deeply that this could happen. A
    /// normal stack holds some hundred to some thousand levels, depending on what is nested. For a short text the thread costs
    /// more than what the caller's stack does for nothing.
    /// </summary>
    private static bool NeedsLargeStack(LexedText lexed) => lexed.MaxBracketDepth > 200 && lexed.Tokens.Length > 1 << 14;

    /// <summary>Runs a parser on a large stack, or on the caller's if there is no thread to be had.</summary>
    /// <param name="hasStack">Whether the caller has enough stack to begin at all.</param>
    private static Parser RunLast(Parser parser, bool hasStack, out RootSyntax root)
    {
        RootSyntax? result = null;
        bool hasRun = LargeStack.TryRunParse(
            () => result = RuntimeHelpers.TryEnsureSufficientExecutionStack() ? parser.ParseToplevel() : parser.SkipEverything(),
            parser._tree.Options.LargeStackSize,
            parser._cancellationToken);
        root = hasRun ? result! : hasStack ? parser.ParseToplevel() : parser.SkipEverything();
        return parser;
    }

    // ---- Tokens ----

    /// <summary>Shifts the current token. Returns its handle.</summary>
    private int Eat()
    {
        Debug.Assert(_cur != SyntaxKind.EndOfFileToken, "The end of the input is no token to shift.");
        return _pos >= _limit && IsInserted ? EatInserted() : TokenHandle.FromRaw(EatToken());
    }

    /// <summary>Shifts the current token as a name: also a keyword is an identifier there. Returns its handle.</summary>
    private int EatName()
    {
        if (_pos >= _limit && IsInserted)
        {
            return EatInsertedName();
        }

        _tokens[_pos].Flags |= TokenFlags.AsName;
        return Eat();
    }

    /// <summary>Shifts the current token if it is of the kind. Returns its handle, or that of no token.</summary>
    private int EatOptional(SyntaxKind kind) => _cur == kind ? Eat() : TokenHandle.None;

    /// <summary>Shifts the current token if it is of one of the kinds; otherwise reports a syntax error at it.</summary>
    private int ExpectOneOf(params ReadOnlySpan<SyntaxKind> kinds)
    {
        if (kinds.Contains(_cur))
        {
            return Eat();
        }

        SyntaxError();
        return _recovering && SkipToNear(kinds) ? Eat() : Missing(kinds[0]);
    }

    /// <summary>
    /// After an error that an action raised: a token that was shifted and that no node can have. It becomes trivia of the
    /// next one.
    /// </summary>
    private void SkipToken(int handle)
    {
        if (handle > 0)
        {
            _tokens[TokenHandle.RawIndex(handle)].Flags |= TokenFlags.Skipped;
        }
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

    // ---- Missing nodes ----

    private int MissingPlaceholder() => Missing(SyntaxKind.IdentifierToken);

    private MissingExpressionSyntax MissingExpression() => new(_tree, MissingPlaceholder());

    /// <summary>A column, or a missing expression if all there is of it is a name that a correction has inserted.</summary>
    private ExpressionSyntax ColumnOrMissing(int name, IndirectionSyntax[] indirection) =>
        name < 0 && indirection.Length == 0 ? new MissingExpressionSyntax(_tree, name) : new ColumnReferenceSyntax(_tree, name, indirection);

    private MissingQuerySyntax MissingQuery() => new(_tree, MissingPlaceholder());

    private ParenthesizedQuerySyntax MissingSubquery()
    {
        int open = Missing(SyntaxKind.OpenParenToken);
        return new ParenthesizedQuerySyntax(_tree, open, MissingQuery(), Missing(SyntaxKind.CloseParenToken));
    }

    private RowExpressionSyntax MissingRow() =>
        new(_tree, TokenHandle.None, Missing(SyntaxKind.OpenParenToken), [], [], Missing(SyntaxKind.CloseParenToken));

    // ---- Lists ----

    /// <summary>The nodes of a list and the tokens between them.</summary>
    private readonly record struct Separated<T>(T[] Nodes, int[] Separators)
        where T : SyntaxNode;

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
    private Separated<T> TakeSeparated<T>(NodeListMark list)
        where T : SyntaxNode
    {
        int[] separators = _separatorCount == list.Separators ? [] : _separators[list.Separators.._separatorCount];
        _separatorCount = list.Separators;
        T[] nodes = TakeNodes<T>(list);
        Debug.Assert(separators.Length == Math.Max(0, nodes.Length - 1), "SQL has no trailing separators.");
        return new Separated<T>(nodes, separators);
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

        _unmodeled.Add((first, _last + 1));
        return new UnmodeledStatementSyntax(_tree, new TokenRange(TokenHandle.FromRaw(first), TokenHandle.FromRaw(_last)));
    }

    /// <summary>The same where a statement is required: an error can come before its first token.</summary>
    private StatementSyntax UnmodeledOrMissing(int first, int missing) =>
        _pos > first ? Unmodeled(first, missing) : new MissingStatementSyntax(_tree, MissingPlaceholder());

    /// <summary>
    /// After the parse: the words in the unmodeled statements are what the lexer calls them, and every token in them is
    /// one of the statement's, also one that a dropped node had skipped.
    /// </summary>
    private void ForgetNames()
    {
        foreach ((int first, int end) in _unmodeled ?? [])
        {
            for (int i = first; i < end; i++)
            {
                Unmark(ref _tokens[i], TokenFlags.AsName | TokenFlags.Skipped);
            }
        }
    }

    // ---- Diagnostics ----

    /// <summary>
    /// What PostgreSQL reports, in its order: the notices and warnings and then the error at which it stops. Then the
    /// errors that the parser found by going on, and behind them the warnings of this library.
    /// </summary>
    /// <remarks>
    /// If a statement is too deep for the parser, and PostgreSQL has not stopped before, that takes the place of PostgreSQL's
    /// error: nobody knows whether PostgreSQL gets behind that statement.
    /// </remarks>
    private ImmutableArray<Diagnostic> CreateDiagnostics()
    {
        ImmutableArray<Diagnostic>.Builder diagnostics;
        int nextDeep = 0;
        if (_postgresDiagnostics is not null)
        {
            diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
            AddPostgresDiagnostics(diagnostics);
            if (_isDeepBeforePostgresError && _tooDeep is { Count: > 0 })
            {
                diagnostics.Insert(diagnostics.Count - 1, CreateOwn(DiagnosticCatalog.StatementTooDeep, _tooDeep[nextDeep++].Position));
            }

            AddLaterErrors(diagnostics, isFirstThere: false, nextDeep);
        }
        else
        {
            ParseOutcome outcome = Outcome();
            if (outcome.FirstError is null && outcome.Unsupported is null && _undecided is null && outcome.Notices is null or []
                && _lexed.Diagnostics.Length == 0)
            {
                return [];
            }

            diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
            foreach (RenderedDiagnostic notice in outcome.Notices ?? [])
            {
                _cancellationToken.ThrowIfCancellationRequested();
                diagnostics.Add(CreateDiagnostic(notice));
            }

            if (outcome.FirstError is RenderedDiagnostic error)
            {
                diagnostics.Add(CreateDiagnostic(error));
            }
            else if (_tooDeep is { Count: > 0 })
            {
                diagnostics.Add(CreateOwn(DiagnosticCatalog.StatementTooDeep, _tooDeep[nextDeep++].Position));
            }
            else if (outcome.Unsupported is not null)
            {
                // The one question the parser cannot answer yet (CompareTypes). It stops there and says so.
                diagnostics.Add(CreateOwn(DiagnosticCatalog.NotImplemented, _tokens[_visibleEnd].Start, outcome.Unsupported));
            }

            if (_full && (outcome.FirstError is not null || nextDeep > 0))
            {
                AddLaterErrors(diagnostics, isFirstThere: outcome.FirstError is not null, nextDeep);
            }
        }

        AddMissingQuotes(diagnostics);

        foreach ((string what, int position) in _undecided ?? [])
        {
            diagnostics.Add(CreateOwn(DiagnosticCatalog.NotDecided, position, what));
        }

        foreach (LexDiagnostic diagnostic in _lexed.Diagnostics)
        {
            if (diagnostic.IsLibraryWarning)
            {
                diagnostics.Add(CreateDiagnostic(LexMessages.Render(_lexed, diagnostic)));
            }
        }

        return diagnostics.DrainToImmutable();
    }

    /// <summary>
    /// The errors behind the first one, by the token at which they were raised; the lexer's come before the parser's at
    /// the same token (syntax-tree.md §4.2). <see cref="_errors"/> is in the order of detection, and taking it in that order
    /// has the effect of the clamped keys of §4.2. The statements that are too deep have their places among them.
    /// </summary>
    /// <param name="isFirstThere">Whether the first error of the lexer or the parser is in the list already.</param>
    /// <param name="nextDeep">The first of the statements that are too deep that is not in the list.</param>
    private void AddLaterErrors(ImmutableArray<Diagnostic>.Builder diagnostics, bool isFirstThere, int nextDeep)
    {
        LexDiagnostic[] lexical = _lexed.Diagnostics;
        int nextParser = 0;
        int parser = _errors?.Count ?? 0;
        for (int i = 0; ; i++)
        {
            while (i < lexical.Length && !lexical[i].IsError)
            {
                i++;
            }

            int raise = i < lexical.Length ? lexical[i].RaiseIndex : int.MaxValue;
            for (; nextParser < parser && _errors![nextParser].RaiseIndex < raise; nextParser++)
            {
                if (!AddDeepBefore(_errors[nextParser].RaiseIndex) || !Add(ParseMessages.Render, _errors[nextParser]))
                {
                    return;
                }
            }

            if (!AddDeepBefore(raise))
            {
                return;
            }

            if (i >= lexical.Length)
            {
                if (_hasMoreErrors)
                {
                    AddTooMany();
                }

                return;
            }

            if (!Add(LexMessages.Render, lexical[i]))
            {
                return;
            }
        }

        bool AddDeepBefore(int raiseIndex)
        {
            for (; nextDeep < (_tooDeep?.Count ?? 0) && _tooDeep![nextDeep].RaiseIndex < raiseIndex; nextDeep++)
            {
                if (IsFull())
                {
                    return false;
                }

                diagnostics.Add(CreateOwn(DiagnosticCatalog.StatementTooDeep, _tooDeep[nextDeep].Position));
            }

            return true;
        }

        bool IsFull()
        {
            if (diagnostics.Count < _maxErrors)
            {
                return false;
            }

            AddTooMany();
            return true;
        }

        bool Add<T>(Func<LexedText, T, RenderedDiagnostic> render, T diagnostic)
        {
            if (isFirstThere)
            {
                isFirstThere = false;
                return true;
            }

            _cancellationToken.ThrowIfCancellationRequested();
            RenderedDiagnostic rendered = render(_lexed, diagnostic);
            if (IsPostgresError(rendered))
            {
                return true;
            }

            if (IsFull())
            {
                return false;
            }

            diagnostics.Add(CreateDiagnostic(rendered));
            return true;
        }

        void AddTooMany() => diagnostics.Add(CreateOwn(DiagnosticCatalog.TooManyErrors, -1));
    }

    /// <summary>A message that only this library has.</summary>
    private Diagnostic CreateOwn(DiagnosticDescriptor descriptor, int position, string? argument = null) =>
        Create(descriptor, descriptor.Format(argument), position < 0 ? Location.None : new SourceLocation(_tree, SpanAt(position)), default);

    private Diagnostic CreateDiagnostic(RenderedDiagnostic rendered) => CreateDiagnosticAt(rendered, SpanOf(rendered));

    /// <summary>What a diagnostic is about: the token at its position, or the one it was raised at. An empty span at 0 for neither.</summary>
    private TextSpan SpanOf(RenderedDiagnostic rendered) => rendered.Id == nameof(LexDiagnosticCode.UnterminatedComment)
            ? TextSpan.FromBounds(rendered.Position, _lexed.VisibleEnd)
        : rendered.Position >= 0 ? SpanAt(rendered.Position)
        : rendered.Token >= 0 ? new TextSpan(_tokens[rendered.Token].Start, _tokens[rendered.Token].Length)
        : default;

    private Diagnostic CreateDiagnosticAt(RenderedDiagnostic rendered, TextSpan span) => Create(
        rendered.Descriptor,
        rendered.Message,
        rendered.Position >= 0 || rendered.Token >= 0 ? new SourceLocation(_tree, span) : Location.None,
        rendered.Descriptor.IsPostgresCompatible && rendered.CursorPosition > 0
            ? new PostgresPosition(PostgresPositionKind.Cursor, rendered.CursorPosition, PostgresPositionBase.Statement)
            : default);

    private static Diagnostic Create(DiagnosticDescriptor descriptor, string message, Location location, PostgresPosition position, string? detail = null) => new()
    {
        Id = descriptor.Id,
        Severity = descriptor.Severity,
        Layer = DiagnosticLayer.RawParser,
        Component = "raw_parser",
        SqlState = descriptor.SqlState,
        Message = message,
        Detail = detail ?? descriptor.Detail,
        Hint = descriptor.Hint,
        Location = location,
        PostgresPosition = position,
        IsPostgresCompatible = descriptor.IsPostgresCompatible,
    };

    /// <summary>The token that starts at a position, or the character there if none does: an escape in a string. Empty at the end.</summary>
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

        return new TextSpan(position, _tokens[low].Start == position ? _tokens[low].Length
            : position >= _lexed.VisibleEnd ? 0
            : position + 1 < _lexed.VisibleEnd && char.IsSurrogatePair(_lexed.Text[position], _lexed.Text[position + 1]) ? 2 : 1);
    }
}
