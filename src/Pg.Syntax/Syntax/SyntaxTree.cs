using System.Collections.Concurrent;
using System.Collections.Immutable;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Parsing;
using Pg.Syntax.Text;

namespace Pg.Syntax;

/// <summary>
/// The syntax tree of a text, with every character of it. If PostgreSQL's raw parser rejects the text,
/// <see cref="FirstError"/> is the error it reports. The tree then holds what the parser made of the text by going on, or
/// with <see cref="ErrorRecovery.StopAtFirstError"/> what comes before the error. A tree never changes, and threads can
/// share it.
/// </summary>
/// <remarks>
/// The tree owns the lexer's token table; nodes refer to tokens by handles, so there is no object per token
/// (syntax-tree.md §1). What is not needed for parsing is computed when asked for. M2 draft: the API is not frozen
/// before the M2 review.
/// </remarks>
public sealed class SyntaxTree : LanguageSyntaxTree
{
    private LexedText _lexed;
    private List<MissingToken>? _missing;       // null where nothing is missing
    private RootSyntax? _root;
    private ImmutableArray<Diagnostic> _diagnostics = [];
    private PositionTables? _positions;
    private SyntaxNode?[]? _parents;
    private string?[]? _values;
    private (int Start, int Index)[]? _placedDiagnostics;       // those with a place, by it
    private ConcurrentDictionary<int, StructuredTriviaSyntax>? _structures;     // by the first raw token in it
    private ConcurrentDictionary<int, SyntaxTrivia[]>? _triviaItems;            // of the longer lists, by their start

    internal SyntaxTree(LexedText lexed, SqlParseMode mode, ParseOptions options)
        : base(SyntaxLanguageFacts.Instance, lexed.Source)
    {
        _lexed = lexed;
        Mode = mode;
        Options = options;
    }

    /// <summary>The root node.</summary>
    public override RootSyntax Root => _root!;

    /// <summary>
    /// The part of <see cref="LanguageSyntaxTree.Text"/> that was parsed. The tree is that of this part alone: nothing outside
    /// of it was read. But all spans and positions are those of the whole text.
    /// </summary>
    public override TextSpan Span => TextSpan.FromBounds(_lexed.Start, _lexed.End);

    /// <summary>What the text was parsed as.</summary>
    public SqlParseMode Mode { get; }

    /// <summary>The settings it was parsed with.</summary>
    public ParseOptions Options { get; }

    /// <summary>
    /// What PostgreSQL reports for the text, in its order: notices and warnings, and the error at which it stops. With
    /// <see cref="ErrorRecovery.Full"/> the errors that the parser found by going on come next. They are in PostgreSQL's
    /// words too, but PostgreSQL itself does not get that far. The warnings of this library come last.
    /// </summary>
    /// <remarks>
    /// <see cref="Diagnostic.IsPostgresCompatible"/> is false for what only this library says: its warnings, and two errors that
    /// have their place among the others, <c>StatementTooDeep</c> and <c>InternalError</c> (<see cref="FirstError"/>).
    /// </remarks>
    public override ImmutableArray<Diagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// The error PostgreSQL reports; null if it accepts the text. If this library could not parse all of the text, nobody knows
    /// what PostgreSQL says behind that place, and then that is the first error: <c>StatementTooDeep</c>, if a statement is nested
    /// too deeply for the stack that there is (<see cref="ParseOptions.LargeStackSize"/>), or <c>InternalError</c> after a mistake of
    /// the library or without memory. <see cref="Diagnostic.IsPostgresCompatible"/> is false for these two.
    /// </summary>
    public Diagnostic? FirstError { get; private set; }

    /// <summary>Whether PostgreSQL rejects the text, or this library could not parse all of it (<see cref="FirstError"/>).</summary>
    public bool HasErrors => FirstError is not null;

    /// <summary>Parses SQL statements.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The parse was cancelled.</exception>
    /// <exception cref="OutOfMemoryException">There is not even memory for a tree that says so.</exception>
    public static SyntaxTree Parse(string text, ParseOptions? options = null, CancellationToken cancellationToken = default) =>
        Parse(text, SqlParseMode.Default, options, cancellationToken);

    /// <summary>Parses a text as PostgreSQL's <c>raw_parser</c> does in the given mode.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is no mode.</exception>
    /// <exception cref="OperationCanceledException">The parse was cancelled.</exception>
    /// <exception cref="OutOfMemoryException">There is not even memory for a tree that says so.</exception>
    public static SyntaxTree Parse(string text, SqlParseMode mode, ParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(SourceText.From(text), mode, options, cancellationToken);
    }

    /// <summary>Parses SQL statements. Trees of the same <see cref="SourceText"/> share its lines.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The parse was cancelled.</exception>
    /// <exception cref="OutOfMemoryException">There is not even memory for a tree that says so.</exception>
    public static SyntaxTree Parse(SourceText text, ParseOptions? options = null, CancellationToken cancellationToken = default) =>
        Parse(text, SqlParseMode.Default, options, cancellationToken);

    /// <summary>Parses a text as PostgreSQL's <c>raw_parser</c> does in the given mode.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is no mode.</exception>
    /// <exception cref="OperationCanceledException">The parse was cancelled.</exception>
    /// <exception cref="OutOfMemoryException">There is not even memory for a tree that says so.</exception>
    public static SyntaxTree Parse(SourceText text, SqlParseMode mode, ParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(text, new TextSpan(0, text.Length), mode, options, cancellationToken);
    }

    /// <summary>
    /// Parses a part of a text, for example one statement of a script, as if PostgreSQL got this part alone. The spans in the
    /// tree are those of the whole text. PostgreSQL's positions count from the beginning of the part.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="span"/> is not inside of the text, or <paramref name="mode"/> is no mode.
    /// </exception>
    /// <exception cref="OperationCanceledException">The parse was cancelled.</exception>
    /// <exception cref="OutOfMemoryException">There is not even memory for a tree that says so.</exception>
    public static SyntaxTree Parse(
        SourceText text, TextSpan span, SqlParseMode mode = SqlParseMode.Default, ParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((byte)mode, (byte)SqlParseMode.PlpgsqlAssignment3, nameof(mode));
        options ??= ParseOptions.Default;
        _ = text.AsSpan(span);      // throws if the text does not have it
        bool isInterrupted = false;
        try
        {
            while (true)
            {
                try
                {
                    return Parser.ParseTree(LexedText.Lex(text, span, options.BackslashQuote, cancellationToken: cancellationToken), mode, options, cancellationToken);
                }
                catch (ThreadInterruptedException)
                {
                    // Somebody interrupted this thread, and .NET happened to wait for a lock of its own. That says nothing about the text.
                    isInterrupted = true;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException && (!ThrowsOnInternalError || s_catchesInternalErrors))
        {
            // Whatever the text is, no other exception escapes (syntax-tree.md §5.3): this is a mistake of the library, or there is no
            // memory left. The caller gets a tree with the whole text and an error that says so. Only if there is no memory for that
            // either, the exception escapes.
            return Parser.MakeUnparsedTree(LexedText.LexOrTakeWhole(text, span, options.BackslashQuote, cancellationToken), mode, options, e);
        }
        finally
        {
            if (isInterrupted)
            {
                Thread.CurrentThread.Interrupt();       // it takes effect when the caller waits for something
            }
        }
    }

    /// <summary>For the tests: there a mistake of the parser is an exception, not a diagnostic.</summary>
    internal static bool ThrowsOnInternalError { get; set; }

    /// <summary>For the tests of that: on this thread it is a diagnostic all the same.</summary>
    [ThreadStatic]
    internal static bool s_catchesInternalErrors;

    /// <summary>
    /// The token whose full span contains the position; the end-of-file token at the end of <see cref="Span"/>. A position in
    /// text that recovery skipped gives the token behind it: the skipped text is a part of its leading trivia.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside of <see cref="Span"/>.</exception>
    public new SyntaxToken FindToken(int position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, _lexed.Start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, _lexed.End);
        return GetToken(TokenHandle.FromRaw(Positions.FindRaw(position)));
    }

    /// <summary>
    /// A place in the text as PostgreSQL reports it for this tree: 1 for the first character of <see cref="Span"/>, and a
    /// surrogate pair is one character. PostgreSQL does not see what comes behind a U+0000, so a place there counts as the end.
    /// </summary>
    /// <remarks>
    /// <see cref="SourceText.ToPostgresPosition"/> counts from the beginning of the whole text, which is not the same for a tree
    /// of a part of it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is outside of <see cref="Span"/>.</exception>
    public int ToPostgresPosition(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(offset, _lexed.Start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, _lexed.End);
        return _lexed.CursorPosition(offset);
    }

    /// <summary>The place in the text of a position that PostgreSQL reports for it: the reverse of <see cref="ToPostgresPosition"/>.</summary>
    /// <param name="position">
    /// 1 for the first character. In PostgreSQL's protocol 0 stands for "no position", and that is refused here.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such position.</exception>
    public int FromPostgresPosition(int position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, _lexed.CursorPosition(_lexed.End));

        // If the tree begins or ends between the halves of a pair, the half in it is a character here, and to the text it is not.
        return Math.Clamp(Text.FromPostgresPosition(Text.ToPostgresPosition(_lexed.Start) + position - 1), _lexed.Start, _lexed.VisibleEnd);
    }

    /// <summary>
    /// The place in the text of a diagnostic's <see cref="Diagnostic.PostgresPosition"/>; null if PostgreSQL reports none, or
    /// one that does not count in the statement.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such position.</exception>
    public int? FromPostgresPosition(PostgresPosition position) =>
        position is { Kind: not PostgresPositionKind.None, Base: PostgresPositionBase.Statement } ? FromPostgresPosition(position.Position) : null;

    /// <summary>
    /// All tokens of the tree, in the order of the text. The end-of-file token is the last. What recovery skipped and the tokens
    /// of a UESCAPE clause are trivia of these.
    /// </summary>
    /// <param name="includeMissing">
    /// Whether to list also the tokens that are missing. They stand where the token before them ends with its trivia.
    /// </param>
    public SyntaxTokenEnumerable GetTokens(bool includeMissing = false) => new(this, includeMissing);

    // ---- For the parser and the nodes ----

    internal LexedText Lexed => _lexed;

    internal ReadOnlySpan<TokenData> RawTokens => _lexed.Tokens;

    internal int VisibleEnd => _lexed.VisibleEnd;

    internal int MissingCount => _missing?.Count ?? 0;

    private PositionTables Positions
    {
        get
        {
            if (_positions is null)
            {
                Interlocked.CompareExchange(ref _positions, new PositionTables(_lexed), null);
            }

            return _positions;
        }
    }

    /// <summary>Notes a token that the grammar requires and the text does not have. Returns its handle.</summary>
    internal int AddMissing(SyntaxKind kind, int before)
    {
        (_missing ??= []).Add(new MissingToken { Kind = kind, Before = before });
        return TokenHandle.FromMissing(_missing.Count - 1);
    }

    /// <summary>Forgets missing tokens whose nodes are not part of the tree.</summary>
    internal void TruncateMissing(int count) => _missing?.RemoveRange(count, _missing.Count - count);

    internal void SetMissingParent(int handle, SyntaxNode parent) =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_missing!)[TokenHandle.MissingIndex(handle)].Parent = parent;

    /// <summary>
    /// During the parse: the same text with other tokens from some place on. The nodes built so far stand before it.
    /// </summary>
    internal void ReplaceText(LexedText lexed) => _lexed = lexed;

    /// <summary>Ends the parse. From here on the tree does not change.</summary>
    internal void Publish(RootSyntax root, ImmutableArray<Diagnostic> diagnostics)
    {
        _root = root;
        _diagnostics = diagnostics;
        FirstError = diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);     // behind any number of notices
    }

    internal SyntaxKind GetLexicalKind(int handle) =>
        handle < 0 ? _missing![TokenHandle.MissingIndex(handle)].Kind : _lexed.Tokens[TokenHandle.RawIndex(handle)].Kind;

    /// <summary>The kind as the grammar sees the token: a word in the place of a name is an identifier.</summary>
    internal SyntaxKind GetKind(int handle)
    {
        SyntaxKind kind = GetLexicalKind(handle);
        return kind switch
        {
            SyntaxKind.UnicodeIdentifierToken => SyntaxKind.IdentifierToken,
            SyntaxKind.UnicodeStringLiteralToken => SyntaxKind.StringLiteralToken,
            _ when handle > 0 && (_lexed.Tokens[TokenHandle.RawIndex(handle)].Flags & TokenFlags.AsName) != 0 => SyntaxKind.IdentifierToken,
            _ => kind,
        };
    }

    internal TextSpan GetSpan(int handle)
    {
        if (handle < 0)
        {
            return new TextSpan(Positions.GapStart(_missing![TokenHandle.MissingIndex(handle)].Before), 0);
        }

        ref readonly TokenData token = ref _lexed.Tokens[TokenHandle.RawIndex(handle)];
        return new TextSpan(token.Start, token.Length);
    }

    internal TextSpan GetFullSpan(int handle)
    {
        if (handle < 0)
        {
            return GetSpan(handle);
        }

        int raw = TokenHandle.RawIndex(handle);
        if (Positions.IsInTrivia(raw))
        {
            return TextSpan.FromBounds(_lexed.Tokens[raw].Start, EndInTrivia(raw));
        }

        int ordinal = Positions.Ordinal(raw);
        return TextSpan.FromBounds(Positions.FullStart(ordinal), Positions.FullEnd(ordinal));
    }

    internal SyntaxToken GetToken(int handle)
    {
        SyntaxNode? parent = handle < 0 ? _missing![TokenHandle.MissingIndex(handle)].Parent : Parents[TokenHandle.RawIndex(handle)];
        return parent is null ? default : new SyntaxToken(parent, handle);
    }

    /// <summary>
    /// Between two tokens of the tree the order is: the trailing trivia of the first with its UESCAPE clause, the missing tokens,
    /// and the tokens that were skipped, with their clauses.
    /// </summary>
    internal SyntaxToken GetNeighbour(int handle, bool forward, bool includeMissing)
    {
        PositionTables positions = Positions;
        int raw = TokenHandle.RawIndex(handle);
        bool isMissing = handle < 0;
        bool isInTrivia = !isMissing && positions.IsInTrivia(raw);
        bool isClause = isInTrivia && IsClauseOfTree(raw);

        // The gap to look at is the one before the token of the tree with this ordinal.
        int ordinal = positions.Ordinal(isMissing ? _missing![TokenHandle.MissingIndex(handle)].Before : raw);
        ordinal += forward && !isMissing && !isInTrivia ? 1 : 0;
        if (includeMissing)
        {
            // Behind skipped tokens no missing one comes any more, and before a clause none has come yet.
            int missing = isMissing ? TokenHandle.MissingIndex(handle) + (forward ? 1 : -1)
                : forward ? (isInTrivia && !isClause ? -1 : FindMissing(ordinal))
                : isClause ? -1 : FindMissing(ordinal + 1) - 1;
            if ((uint)missing < (uint)MissingCount && positions.Ordinal(_missing![missing].Before) == ordinal)
            {
                return GetToken(TokenHandle.FromMissing(missing));
            }
        }

        ordinal -= forward ? 0 : 1;
        return (uint)ordinal < (uint)positions.Count ? GetToken(TokenHandle.FromRaw(positions.Raw(ordinal))) : default;
    }

    /// <summary>For the enumeration of all tokens: the next one, or the default token at the end.</summary>
    internal SyntaxToken GetNextOf(bool includeMissing, ref int nextPresent, ref int nextMissing)
    {
        PositionTables positions = Positions;
        if (includeMissing && nextMissing < MissingCount && positions.Ordinal(_missing![nextMissing].Before) <= nextPresent)
        {
            return GetToken(TokenHandle.FromMissing(nextMissing++));
        }

        return nextPresent < positions.Count ? GetToken(TokenHandle.FromRaw(positions.Raw(nextPresent++))) : default;
    }

    /// <summary>The first missing token that stands before the token of the tree with this ordinal, or before a later one.</summary>
    private int FindMissing(int ordinal)
    {
        PositionTables positions = Positions;
        int low = 0;
        int high = MissingCount;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (positions.Ordinal(_missing![middle].Before) < ordinal)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Whether a raw token is in the UESCAPE clause of a token of the tree, not of one that was skipped.</summary>
    private bool IsClauseOfTree(int raw)
    {
        bool isClause = (_lexed.Tokens[raw].Flags & TokenFlags.UescapeClause) != 0;
        while ((_lexed.Tokens[raw].Flags & TokenFlags.UescapeClause) != 0)
        {
            raw--;
        }

        return isClause && !Positions.IsInTrivia(raw);
    }

    /// <summary>
    /// The raw tokens that belong to the full span of a node or a token: from behind the token of the tree before it, with that
    /// one's UESCAPE clause, up to its own last token and clause. So what was skipped before it is a part of it.
    /// </summary>
    internal (int First, int End) GetRawRange(int first, int last)
    {
        PositionTables positions = Positions;
        if (first > 0 && positions.IsInTrivia(TokenHandle.RawIndex(first)))
        {
            return (TokenHandle.RawIndex(first), TokenHandle.RawIndex(last) + 1);
        }

        int from = positions.Ordinal(first < 0 ? _missing![TokenHandle.MissingIndex(first)].Before : TokenHandle.RawIndex(first));
        int to = last < 0 ? positions.Ordinal(_missing![TokenHandle.MissingIndex(last)].Before) - 1 : positions.Ordinal(TokenHandle.RawIndex(last));
        return (Behind(from - 1), Behind(to));      // to is from - 1 if there is nothing in the text

        int Behind(int ordinal) => ordinal < 0 ? 0 : ordinal == positions.Count - 1 ? _lexed.Tokens.Length : positions.FirstRawBehind(ordinal);
    }

    internal bool HasSkippedTokens(int first, int last)
    {
        if (Positions.Skipped is not { } skipped)
        {
            return false;
        }

        (int from, int end) = GetRawRange(first, last);
        int index = Array.BinarySearch(skipped, from);
        index = index < 0 ? ~index : index;
        return index < skipped.Length && skipped[index] < end;
    }

    /// <summary>Whether there is a diagnostic at a place in a full span.</summary>
    /// <param name="hasEnd">Whether one at the end of the span counts as well: that is so for the end-of-file token.</param>
    internal bool HasDiagnostics(TextSpan span, bool hasEnd)
    {
        if (_diagnostics.IsEmpty)
        {
            return false;
        }

        (int from, int end) = FindDiagnostics(span, hasEnd);
        return end > from;
    }

    internal ImmutableArray<Diagnostic> GetDiagnostics(TextSpan span, bool hasEnd)
    {
        if (_diagnostics.IsEmpty)
        {
            return [];
        }

        (int from, int end) = FindDiagnostics(span, hasEnd);
        if (end == from)
        {
            return [];
        }

        int[] indices = new int[end - from];
        for (int i = from; i < end; i++)
        {
            indices[i - from] = PlacedDiagnostics[i].Index;
        }

        Array.Sort(indices);
        ImmutableArray<Diagnostic>.Builder found = ImmutableArray.CreateBuilder<Diagnostic>(indices.Length);
        foreach (int index in indices)
        {
            found.Add(_diagnostics[index]);
        }

        return found.MoveToImmutable();
    }

    private (int From, int End) FindDiagnostics(TextSpan span, bool hasEnd)
    {
        (int Start, int Index)[] placed = PlacedDiagnostics;
        return (First(span.Start), First(hasEnd ? span.End + 1 : span.End));

        // The first one that starts at the position or behind it.
        int First(int position)
        {
            int low = 0;
            int high = placed.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (placed[middle].Start < position)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }
    }

    private (int Start, int Index)[] PlacedDiagnostics
    {
        get
        {
            if (_placedDiagnostics is null)
            {
                var placed = new List<(int Start, int Index)>(_diagnostics.Length);
                for (int i = 0; i < _diagnostics.Length; i++)
                {
                    if (_diagnostics[i].Location is SourceLocation location)
                    {
                        placed.Add((location.Span.Start, i));
                    }
                }

                placed.Sort();
                Interlocked.CompareExchange(ref _placedDiagnostics, [.. placed], null);
            }

            return _placedDiagnostics;
        }
    }

    /// <summary>The number of tokens in a <see cref="TokenRange"/>.</summary>
    internal int CountTokens(int first, int last) =>
        first == TokenHandle.None ? 0 : Positions.Ordinal(TokenHandle.RawIndex(last)) - Positions.Ordinal(TokenHandle.RawIndex(first)) + 1;

    /// <summary>The handle of a token in a <see cref="TokenRange"/> that begins with the given one.</summary>
    internal int GetTokenOf(int first, int index) => index == 0 ? first : TokenHandle.FromRaw(Positions.Raw(Positions.Ordinal(TokenHandle.RawIndex(first)) + index));

    internal SyntaxTriviaList GetTrivia(SyntaxToken token, bool trailing)
    {
        if (token.Handle < 0)
        {
            int position = GetSpan(token.Handle).Start;
            return new SyntaxTriviaList(token, position, position, 0);
        }

        int raw = TokenHandle.RawIndex(token.Handle);
        if (Positions.IsInTrivia(raw))
        {
            // Only the gap in a UESCAPE clause.
            int start = trailing ? _lexed.Tokens[raw].End : _lexed.Tokens[raw].Start;
            return new SyntaxTriviaList(token, start, trailing ? EndInTrivia(raw) : start, raw + 1);
        }

        int ordinal = Positions.Ordinal(raw);
        return trailing
            ? new SyntaxTriviaList(token, _lexed.Tokens[raw].End, Positions.FullEnd(ordinal), raw + 1)
            : new SyntaxTriviaList(token, Positions.FullStart(ordinal), _lexed.Tokens[raw].Start, ordinal == 0 ? 0 : Positions.FirstRawBehind(ordinal - 1));
    }

    /// <summary>Where a token in trivia ends: a UESCAPE has the gap up to the string of its clause.</summary>
    private int EndInTrivia(int raw)
    {
        ReadOnlySpan<TokenData> tokens = _lexed.Tokens;
        return (tokens[raw].Flags & tokens[raw + 1].Flags & TokenFlags.UescapeClause) != 0 ? tokens[raw + 1].Start : tokens[raw].End;
    }

    /// <summary>The node for the tokens in a piece of trivia. Every caller gets the same one, so its tokens are equal too.</summary>
    internal StructuredTriviaSyntax GetStructure(SyntaxTrivia trivia, int firstInside)
    {
        ConcurrentDictionary<int, StructuredTriviaSyntax> structures =
            _structures ?? Interlocked.CompareExchange(ref _structures, new ConcurrentDictionary<int, StructuredTriviaSyntax>(), null) ?? _structures;
        return structures.GetOrAdd(firstInside, static (raw, item) => item.Tree.CreateStructure(raw, item.Trivia), (Tree: this, Trivia: trivia));
    }

    private StructuredTriviaSyntax CreateStructure(int raw, SyntaxTrivia trivia)
    {
        int handle = TokenHandle.FromRaw(raw);
        StructuredTriviaSyntax structure = trivia.Kind == SyntaxKind.SkippedTokensTrivia
            ? new SkippedTokensTriviaSyntax(this, new TokenRange(handle, handle))
            : new UescapeClauseTriviaSyntax(this, handle, (_lexed.Tokens[raw + 1].Flags & TokenFlags.UescapeClause) != 0 ? handle + 1 : TokenHandle.None);
        structure.ParentTrivia = trivia;
        return structure;
    }

    /// <summary>The items of a long trivia list, for its count and its index. They are read once.</summary>
    internal SyntaxTrivia[] GetTriviaItems(SyntaxTriviaList list)
    {
        ConcurrentDictionary<int, SyntaxTrivia[]> lists =
            _triviaItems ?? Interlocked.CompareExchange(ref _triviaItems, new ConcurrentDictionary<int, SyntaxTrivia[]>(), null) ?? _triviaItems;
        return lists.GetOrAdd(list.FullSpan.Start, static (_, list) => Read(list), list);

        static SyntaxTrivia[] Read(SyntaxTriviaList list)
        {
            var items = new List<SyntaxTrivia>();       // not from the list as a whole: that would ask for its count
            foreach (SyntaxTrivia item in list)
            {
                items.Add(item);
            }

            return [.. items];
        }
    }

    internal TokenValue? GetValue(int handle)
    {
        if (handle < 0)
        {
            return null;
        }

        ref readonly TokenData token = ref _lexed.Tokens[TokenHandle.RawIndex(handle)];
        bool hasError = (token.Flags & TokenFlags.HasLexError) != 0;
        return token.Kind switch
        {
            SyntaxKind.IntegerLiteralToken or SyntaxKind.ParameterToken when !hasError => new TokenValue(token.Aux),
            SyntaxKind.NumericLiteralToken when !hasError => new TokenValue(new NumericText(GetValueText(handle))),
            SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken => new TokenValue(GetValueText(handle)),
            SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken => new TokenValue(new BitString(GetValueText(handle))),
            _ => default(TokenValue?),      // null alone would be a union without a value
        };
    }

    internal bool ValueTextEquals(int handle, ReadOnlySpan<char> text)
    {
        if (handle < 0)
        {
            return text.IsEmpty;
        }

        int raw = TokenHandle.RawIndex(handle);
        ref readonly TokenData token = ref _lexed.Tokens[raw];
        const TokenFlags NotAsWritten = TokenFlags.DoubledQuote | TokenFlags.Continued | TokenFlags.Unterminated | TokenFlags.Truncated;
        if (token.Kind is SyntaxKind.IdentifierToken or SyntaxKind.StringLiteralToken && (token.Flags & NotAsWritten) == 0 && !_lexed.HasLoneSurrogate)
        {
            ReadOnlySpan<char> source = _lexed.TextOf(raw);
            if (source[0] is '"' or '\'')
            {
                return source[1..^1].SequenceEqual(text);
            }

            if (token.Kind == SyntaxKind.IdentifierToken)
            {
                if (source.Length != text.Length)
                {
                    return false;
                }

                for (int i = 0; i < source.Length; i++)
                {
                    char c = source[i];
                    if ((c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c) != text[i])
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        return SyntaxFacts.GetKeywordText(token.Kind) is { } keyword ? text.SequenceEqual(keyword)
            : token.Kind is not (SyntaxKind.IdentifierToken or SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeIdentifierToken
                or SyntaxKind.UnicodeStringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken) && !_lexed.HasLoneSurrogate
                ? _lexed.TextOf(raw).SequenceEqual(text)
            : text.SequenceEqual(GetValueText(handle));
    }

    internal string GetValueText(int handle)
    {
        if (handle < 0)
        {
            return "";
        }

        int raw = TokenHandle.RawIndex(handle);
        ref readonly TokenData token = ref _lexed.Tokens[raw];
        if (SyntaxFacts.GetKeywordText(token.Kind) is { } keyword)
        {
            return keyword;
        }

        if (_values is null)
        {
            Interlocked.CompareExchange(ref _values, new string?[_lexed.Tokens.Length], null);
        }

        return _values[raw] ?? Interlocked.CompareExchange(ref _values[raw], _lexed.FilteredValueOf(raw) ?? _lexed.TextOf(raw).ToString(), null) ?? _values[raw]!;
    }

    /// <summary>The node of every token of the text. Built once, by a walk over the tree.</summary>
    private SyntaxNode?[] Parents
    {
        get
        {
            if (_parents is null)
            {
                var parents = new SyntaxNode?[_lexed.Tokens.Length];
                var cursor = new TreeCursor(Root);
                do
                {
                    while (cursor.MoveNext(out SyntaxNode? child, out int handle))
                    {
                        if (child is not null)
                        {
                            cursor.Enter(child);
                        }
                        else if (handle > 0)
                        {
                            parents[TokenHandle.RawIndex(handle)] = cursor.Node;
                        }
                    }
                }
                while (cursor.Leave());

                Interlocked.CompareExchange(ref _parents, parents, null);
            }

            return _parents;
        }
    }

    // ---- What the kernel asks about a token ----

    internal LanguageSyntaxToken ToKernelToken(SyntaxNode parent, int handle)
    {
#pragma warning disable PGPL001 // The implementer tier of the kernel: this is the SQL implementation.
        return handle == TokenHandle.None ? default : CreateToken(parent, handle);
#pragma warning restore PGPL001
    }

    /// <inheritdoc/>
    protected override LanguageSyntaxToken FindTokenCore(int position) => FindToken(position);

#pragma warning disable PGPL001

    /// <inheritdoc/>
    protected override ushort GetTokenRawKind(int handle) => (ushort)GetKind(handle);

    /// <inheritdoc/>
    protected override TextSpan GetTokenSpan(int handle) => GetSpan(handle);

    /// <inheritdoc/>
    protected override TextSpan GetTokenFullSpan(int handle) => GetFullSpan(handle);

    /// <inheritdoc/>
    protected override bool IsTokenMissing(int handle) => handle < 0;

#pragma warning restore PGPL001

    /// <summary>
    /// Where the trivia of each token of the tree ends (syntax-tree.md §1.5): behind its line or before the next
    /// token of the text. The next token's leading trivia begins there. The tokens of the tree are counted by their
    /// ordinal; the tokens of a UESCAPE clause and those that recovery skipped are trivia and have none.
    /// </summary>
    private sealed class PositionTables
    {
        private readonly int _start;            // where the first token's leading trivia begins
        private readonly int[] _ends;
        private readonly int[]? _raws;          // by ordinal: the index in the token table; null if they are the same
        private readonly TokenData[] _tokens;
        private readonly int[]? _ordinals;      // by index in the token table: the ordinal, or that of the next token of the tree

        public PositionTables(LexedText lexed)
        {
            TokenData[] tokens = lexed.Tokens;
            _start = lexed.Start;
            _tokens = tokens;
            const TokenFlags Trivia = TokenFlags.UescapeClause | TokenFlags.Skipped;
            int count = 0;
            int skipped = 0;
            foreach (ref readonly TokenData token in tokens.AsSpan())
            {
                count += (token.Flags & Trivia) == 0 ? 1 : 0;
                skipped += (token.Flags & TokenFlags.Skipped) == 0 ? 0 : 1;
            }

            Skipped = skipped == 0 ? null : new int[skipped];
            skipped = 0;

            Count = count;
            _ends = new int[count];
            if (count != tokens.Length)
            {
                _raws = new int[count];
                _ordinals = new int[tokens.Length];
            }

            ReadOnlySpan<char> text = lexed.Text;
            int ordinal = 0;
            for (int raw = 0; raw < tokens.Length; raw++)
            {
                _ordinals?[raw] = ordinal;
                if ((tokens[raw].Flags & TokenFlags.Skipped) != 0)
                {
                    Skipped![skipped++] = raw;
                }

                if ((tokens[raw].Flags & Trivia) != 0)
                {
                    continue;
                }

                _raws?[ordinal] = raw;
                int next = raw + 1;
                int position = tokens[raw].End;
                while (next < tokens.Length && (tokens[next].Flags & TokenFlags.UescapeClause) != 0)
                {
                    position = tokens[next++].End;
                }

                _ends[ordinal++] = next == tokens.Length ? lexed.End : TrailingEnd(text, position, tokens[next].Start);
            }
        }

        /// <summary>The raw tokens that recovery skipped, in their order; null if there are none.</summary>
        public int[]? Skipped { get; }

        /// <summary>Whether a raw token is no token of the tree: recovery skipped it, or it is in a UESCAPE clause.</summary>
        public bool IsInTrivia(int raw) => _ordinals is not null && (_tokens[raw].Flags & (TokenFlags.UescapeClause | TokenFlags.Skipped)) != 0;

        /// <summary>The number of tokens of the tree that are in the text.</summary>
        public int Count { get; }

        public int Raw(int ordinal) => _raws is null ? ordinal : _raws[ordinal];

        /// <summary>The ordinal of a token of the tree; for any other token that of the next one.</summary>
        public int Ordinal(int raw) => _ordinals is null ? raw : _ordinals[raw];

        public int FullStart(int ordinal) => ordinal == 0 ? _start : _ends[ordinal - 1];

        public int FullEnd(int ordinal) => _ends[ordinal];

        /// <summary>Where a missing token is that stands before the raw token: behind the token of the tree before it.</summary>
        public int GapStart(int raw) => FullStart(Ordinal(raw));

        /// <summary>The first raw token behind a token of the tree and its UESCAPE clause.</summary>
        public int FirstRawBehind(int ordinal) => _raws is null ? ordinal + 1 : FirstRawNotInClause(_raws[ordinal] + 1);

        public int FindRaw(int position)
        {
            int index = Array.BinarySearch(_ends, position);
            if (index >= 0)
            {
                // The position is where a token's trivia ends, so it belongs to the next token that is not empty.
                do
                {
                    index++;
                }
                while (index < Count && _ends[index] == position);
            }
            else
            {
                index = ~index;
            }

            return Raw(Math.Min(index, Count - 1));
        }

        private int FirstRawNotInClause(int raw)
        {
            // Between two tokens of the tree the clause comes first; the skipped tokens follow it.
            while ((_tokens[raw].Flags & TokenFlags.UescapeClause) != 0)
            {
                raw++;
            }

            return raw;
        }

        private static int TrailingEnd(ReadOnlySpan<char> text, int position, int next)
        {
            while (position < next)
            {
                if (SyntaxTriviaList.Scan(text[..next], position, out position) == SyntaxKind.EndOfLineTrivia)
                {
                    break;
                }
            }

            return position;
        }
    }
}
