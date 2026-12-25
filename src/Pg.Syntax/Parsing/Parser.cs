using System.Runtime.CompilerServices;
using Pg.Syntax.Lexing;

namespace Pg.Syntax.Parsing;

/// <summary>What the parser says about a text: PostgreSQL's first error, or none.</summary>
/// <param name="FirstError">The error at which PostgreSQL stops, or null if it accepts the text.</param>
/// <param name="Unsupported">
/// The grammar the parser met that it does not implement yet, or null. Then <paramref name="FirstError"/> says
/// nothing.
/// </param>
/// <param name="Notices">
/// The notices and warnings PostgreSQL emits before it stops or accepts, in its order; null stands for none.
/// </param>
internal readonly record struct ParseOutcome(RenderedDiagnostic? FirstError, string? Unsupported, RenderedDiagnostic[]? Notices = null)
{
    public bool IsAccepted => FirstError is null && Unsupported is null;
}

/// <summary>What a step of <see cref="LrStep"/> is.</summary>
internal enum LrStepKind : byte
{
    /// <summary>Bison shifts a token.</summary>
    Shift,

    /// <summary>Bison reduces a rule without symbols, which pushes its nonterminal.</summary>
    EmptyRule,

    /// <summary>The action of a rule raises an error.</summary>
    Raise,
}

/// <summary>
/// One step of bison's that decides an outcome, as the parser accounts for it: the steps that can exhaust bison's
/// stack, and the error of an action. The tests compare them with bison's own.
/// </summary>
/// <param name="Trigger">For the other steps than a shift: whether bison has read the next token by then.</param>
/// <param name="Token">The index of the token shifted, −1 for a mode token; for an error the token bison read last.</param>
/// <param name="Height">Bison's stack height after the step.</param>
internal readonly record struct LrStep(LrStepKind Kind, Trigger Trigger, int Token, int Height);

/// <summary>
/// The recursive-descent parser for gram.y (plan: "Parser"; syntax-tree.md §3). It decides what PostgreSQL accepts and
/// where it reports its first error, keeps bison's stack height, and builds the tree. Nothing here is frozen.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bison's stack height</b> (syntax-tree.md §3.7). PostgreSQL's only depth limit is bison's stack of 10,000
/// entries, so the parser counts what bison would have on its stack: <see cref="EatToken()"/> pushes a token, and
/// every nonterminal of gram.y that a procedure completes is closed with <see cref="LrReduce"/> on the height it
/// started at. A rule without symbols still pushes its nonterminal.
/// </para>
/// <para>
/// <b>The first error</b> (syntax-tree.md §4.2, §4.8). A diagnostic is ordered by the token PostgreSQL was reading
/// when it raised it. The lexer's errors are known before parsing; the parser never sees the token whose reading
/// raises the first of them. At its own first error the parser stops: every procedure then sees the end of the
/// input and returns.
/// </para>
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>Bison's YYMAXDEPTH: the push that makes the stack this high fails with "memory exhausted".</summary>
    public const int MaxLrDepth = 10_000;

    /// <summary>The tokens after which a cancellation is noticed: about two milliseconds.</summary>
    private const int CheckInterval = 1 << 14;

    private LexedText _lexed;
    private readonly SqlParseMode _mode;
    private readonly SyntaxTree _tree;
    private TokenData[] _tokens;
    private int _end;                           // the index of the end-of-file token
    private readonly bool _hasLexErrors;        // of the text as it was read first
    private readonly List<LrStep>? _trace;      // for the tests: what bison would have done
    private int _visibleEnd;                    // the first token the grammar does not get to see
    private int _limit;                         // that, or the token before which a missing one is inserted (Parser.Repair.cs)
    private int _pos;                           // the current token: the lookahead
    private int _last = -1;                     // the last token shifted
    private SyntaxKind _cur;                    // the parser's kind of the current token
    private int _lr = 1;                        // bison's stack height: state 0 is on it
    private int _depth;                         // the nesting of the recursive procedures
    private readonly int _maxDepth;
    private readonly int _uncheckedDepth;       // up to this one nobody asks whether the stack suffices
    private readonly CancellationToken _cancellationToken;
    private int _untilCheck = CheckInterval;    // the tokens to shift until the next look at it
    private bool _stopped;                      // after an error: every token is the end of the input
    private ParseErrorCode _stopReason;         // the error that stopped the parse
    private bool _hasError;                     // an error was found since the statement began, listed or not
    private readonly bool _isLastRun;           // there is no thread with a larger stack to go to
    private bool _stackLow;                     // the stack is nearly used up: the whole parse is done again on such a thread
    private List<ParseDiagnostic>? _errors;     // in the order of raising; the first is PostgreSQL's unless the lexer's is earlier
    private List<ParseDiagnostic>? _warnings;
    private string? _unsupported;
    private int _unsupportedIndex;
    private List<(int Position, int RaiseIndex)>? _tooDeep;     // where statements are nested too deeply for the last run

    private Parser(
        LexedText lexed, SqlParseMode mode, ParseOptions options, bool isLastRun = true, List<LrStep>? trace = null, Comparison? comparison = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _cancellationToken = cancellationToken;
        _lexed = lexed;
        _mode = mode;
        _full = options.Recovery == ErrorRecovery.Full;
        _maxErrors = Math.Max(options.MaxDiagnostics, 1);
        _tree = new SyntaxTree(lexed, mode, options);
        _tokens = lexed.Tokens;
        _end = _tokens.Length - 1;
        _hasLexErrors = lexed.FirstError is not null;
        _isLastRun = isLastRun;
        _maxDepth = options.MaxDepth;
        _uncheckedDepth = Math.Min(4, _maxDepth);
        _trace = trace;
        _visibleEnd = _end;
        _statementEnd = _end;
        _attemptsLimit = 2_000_000 + (10L * _end);
        if (comparison is not null)
        {
            _isComparing = true;
            _quoteRepairs = comparison.QuoteRepairs;
            _attemptsLimit = Math.Min(_attemptsLimit, comparison.AttemptsLimit);
        }

        // PostgreSQL raises a lexer error while it reads the token, and the filter reads ahead: the grammar never
        // gets the first token whose reading reaches the error (syntax-tree.md §4.8). With recovery the parser goes on
        // there; what it finds then sorts behind the lexer's error.
        if (!_full && lexed.FirstError is LexDiagnostic first)
        {
            int k = 0;
            while (k < _end && k + TokenFilter.ExtraRead(_tokens, k) < first.RaiseIndex)
            {
                k++;
            }

            _visibleEnd = k;
        }

        _limit = _visibleEnd;
        _pos = FirstFrom(0);
        _cur = KindAt(_pos);

        // In the other modes bison shifts a mode token before the text (plan: "+1 in MODE parses"). It has no index.
        if (mode != SqlParseMode.Default)
        {
            _lr = 2;
            trace?.Add(new LrStep(LrStepKind.Shift, Trigger.LastShifted, -1, 2));
        }
    }

    /// <summary>Parses a text as PostgreSQL's raw_parser does in the given mode.</summary>
    /// <param name="trace">
    /// If given, receives the steps of bison's that the parser accounts for (<see cref="LrStep"/>). The tests
    /// compare them with bison's own.
    /// </param>
    public static ParseOutcome Parse(LexedText lexed, SqlParseMode mode = SqlParseMode.Default, List<LrStep>? trace = null) =>
        Run(lexed, mode, s_stopAtFirstError, trace, out _).Outcome();

    private static readonly ParseOptions s_stopAtFirstError = new() { Recovery = ErrorRecovery.StopAtFirstError };

    /// <summary>The same, with the tree.</summary>
    public static ParseOutcome Parse(LexedText lexed, SqlParseMode mode, List<LrStep>? trace, out SyntaxTree tree)
    {
        Parser parser = Run(lexed, mode, s_stopAtFirstError, trace, out RootSyntax root);
        parser._tree.Publish(root, parser.CreateDiagnostics());
        tree = parser._tree;
        return parser.Outcome();
    }

    private ParseOutcome Outcome()
    {
        // Behind something that the parser could not decide, nobody knows what PostgreSQL says. An error before it is certain.
        int unknown = _unsupported is not null ? _unsupportedIndex : _tooDeep is [(_, int deep), ..] ? deep : int.MaxValue;
        ParseOutcome outcome = FindFirstError(out int raiseIndex);
        return raiseIndex <= unknown ? outcome : new ParseOutcome(null, _unsupported ?? TooDeep, Notices(unknown, 0));
    }

    private const string TooDeep = "a nesting this deep";

    /// <summary>What PostgreSQL says if it accepts what the parser could not decide.</summary>
    /// <param name="raiseIndex">Where it stops; −1 if it accepts the text.</param>
    private ParseOutcome FindFirstError(out int raiseIndex)
    {
        // The lexer's error wins unless the parser raised first: the stage of the lexer and the filter sorts before
        // the parser's at the same token.
        LexDiagnostic? lexError = _lexed.FirstError;
        if (_errors is [ParseDiagnostic error, ..] && !(lexError is LexDiagnostic earlier && earlier.RaiseIndex <= error.RaiseIndex))
        {
            // Everything the lexer said about the tokens PostgreSQL had read by then came before.
            raiseIndex = error.RaiseIndex;
            return new ParseOutcome(ParseMessages.Render(_lexed, error), null, Notices(error.RaiseIndex, 0));
        }

        if (lexError is LexDiagnostic lexical)
        {
            raiseIndex = lexical.RaiseIndex;
            return new ParseOutcome(LexMessages.Render(_lexed, lexical), null, Notices(lexical.RaiseIndex - 1, Array.IndexOf(_lexed.Diagnostics, lexical)));
        }

        raiseIndex = _unsupported is null && _tooDeep is not { Count: > 0 } ? -1 : int.MaxValue;
        return new ParseOutcome(null, null, Notices(int.MaxValue, 0));
    }

    /// <summary>
    /// The notices and warnings PostgreSQL emits before it stops, in its order (syntax-tree.md §4.2): the lexer's
    /// and the filter's by the token PostgreSQL was reading, the parser's after those of the same token.
    /// </summary>
    /// <param name="lastIndex">The parser's warnings and the lexer's notices count up to this raise index.</param>
    /// <param name="lexerEnd">
    /// The lexer's notices before this place in its list count as well: where the lexer's own error is the
    /// outcome, those it raised before it at the same token.
    /// </param>
    private RenderedDiagnostic[] Notices(int lastIndex, int lexerEnd)
    {
        LexDiagnostic[] lexical = _lexed.Diagnostics;
        if (lexical.Length == 0 && _warnings is null)
        {
            return [];
        }

        var notices = new List<RenderedDiagnostic>();
        int nextWarning = 0;
        int warnings = _warnings?.Count ?? 0;
        for (int i = 0; i < lexical.Length; i++)
        {
            LexDiagnostic diagnostic = lexical[i];
            if (!diagnostic.IsNotice || (diagnostic.RaiseIndex > lastIndex && i >= lexerEnd))
            {
                continue;
            }

            for (; nextWarning < warnings && _warnings![nextWarning].RaiseIndex < diagnostic.RaiseIndex; nextWarning++)
            {
                notices.Add(ParseMessages.Render(_lexed, _warnings[nextWarning]));
            }

            _cancellationToken.ThrowIfCancellationRequested();       // there can be as many as names
            notices.Add(LexMessages.Render(_lexed, diagnostic));
        }

        for (; nextWarning < warnings && _warnings![nextWarning].RaiseIndex <= lastIndex; nextWarning++)
        {
            notices.Add(ParseMessages.Render(_lexed, _warnings[nextWarning]));
        }

        return [.. notices];
    }

    // ---- The cursor (syntax-tree.md §3.2) ----

    /// <summary>The flags of the tokens that the parser passes over: they are no tokens of the grammar.</summary>
    private const TokenFlags PassedOver = TokenFlags.UescapeClause | TokenFlags.Skipped;

    /// <summary>The first token from <paramref name="index"/> on that the grammar sees.</summary>
    private int FirstFrom(int index)
    {
        while ((_tokens[index].Flags & PassedOver) != 0)
        {
            index++;
        }

        return index;
    }

    private SyntaxKind KindAt(int index) => index >= _limit ? KindBehindLimit(index) : KindOf(index);

    /// <summary>The parser's kind of a token, whatever the grammar gets to see.</summary>
    private SyntaxKind KindOf(int index)
    {
        ref readonly TokenData token = ref _tokens[index];
        SyntaxKind kind = token.Kind;
        if ((token.Flags & (TokenFlags.Lookahead | TokenFlags.ReadAsName)) != 0)
        {
            if ((token.Flags & TokenFlags.ReadAsName) != 0)
            {
                return SyntaxKind.IdentifierToken;
            }

            return kind switch
            {
                SyntaxKind.NotKeyword => ParserKinds.NotLa,
                SyntaxKind.NullsKeyword => ParserKinds.NullsLa,
                SyntaxKind.WithKeyword => ParserKinds.WithLa,
                SyntaxKind.WithoutKeyword => ParserKinds.WithoutLa,
                _ => ParserKinds.FormatLa,
            };
        }

        return kind switch
        {
            SyntaxKind.UnicodeIdentifierToken => SyntaxKind.IdentifierToken,
            SyntaxKind.UnicodeStringLiteralToken => SyntaxKind.StringLiteralToken,
            _ => kind,
        };
    }

    /// <summary>The kind of the token after the current one. A U&amp; token and its UESCAPE clause are one token.</summary>
    private SyntaxKind Peek()
    {
        int index = _pos;
        return index >= _limit ? PeekBehindLimit(1) : KindAt(FirstFrom(index + 1));
    }

    /// <summary>The kind of the second token after the current one.</summary>
    private SyntaxKind PeekSecond()
    {
        int index = _pos;
        if (index < _limit)
        {
            index = FirstFrom(index + 1);
            if (index < _limit)
            {
                return KindAt(FirstFrom(index + 1));
            }
        }

        return PeekBehindLimit(2);
    }

    /// <summary>Shifts the current token. Returns its index.</summary>
    private int EatToken()
    {
        int index = _pos;
        if (index >= _limit && !EndInsertion())
        {
            return index;       // the end of the input is never shifted here, and an inserted token has been
        }

        CountToken();
        int next = FirstFrom(index + 1);
        if (_recovering && _cur is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)
        {
            _groups.Push(index);
        }

        _last = index;
        _pos = next;
        _cur = KindAt(next);
        LrShift(index);
        return index;
    }

    /// <summary>Looks at the cancellation after so many tokens.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CountToken()
    {
        if (--_untilCheck == 0)
        {
            _untilCheck = CheckInterval;
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private bool TryEat(SyntaxKind kind)
    {
        if (_cur != kind)
        {
            return false;
        }

        EatToken();
        return true;
    }

    /// <summary>
    /// Shifts the current token if it is of the kind; otherwise reports a syntax error at it. Returns the handle of the
    /// token, or of a missing one.
    /// </summary>
    private int Expect(SyntaxKind kind)
    {
        if (_recovering)
        {
            return ExpectOrRecover(kind);
        }

        if (_cur == kind)
        {
            return Eat();
        }

        SyntaxError();
        return Missing(kind);
    }

    // ---- Bison's stack height (syntax-tree.md §3.7) ----

    private int LrMark() => _lr;

    private void LrShift(int token)
    {
        int height = ++_lr;
        _trace?.Add(new LrStep(LrStepKind.Shift, Trigger.LastShifted, token, height));
        if (height >= MaxLrDepth)
        {
            Report(ParseErrorCode.MemoryExhausted, token, _tokens[token].Start, token);
        }
    }

    /// <summary>
    /// Closes a nonterminal that began at the height <paramref name="mark"/>: bison pops the rule's symbols and
    /// pushes the nonterminal. If nothing was shifted since the mark, the rule was empty and the stack grows.
    /// </summary>
    /// <param name="trigger">
    /// For an empty rule: whether bison has read the next token when it pushes. This decides which token "memory
    /// exhausted" names.
    /// </param>
    private void LrReduce(int mark, Trigger trigger = Trigger.Lookahead)
    {
        if (_stopped)
        {
            return;
        }

        int height = mark + 1;
        if (height > _lr)
        {
            _trace?.Add(new LrStep(LrStepKind.EmptyRule, trigger, -1, height));
            if (height >= MaxLrDepth)
            {
                _lr = height;
                int token = trigger == Trigger.Lookahead ? _pos : _last;
                Report(ParseErrorCode.MemoryExhausted, token, _tokens[token].Start, token);
                return;
            }
        }

        _lr = height;
    }

    /// <summary>The end of the input is shifted too: bison accepts after it.</summary>
    private void ShiftEnd()
    {
        _last = _pos;
        LrShift(_pos);
    }

    // ---- Errors ----

    /// <summary>
    /// The core token that PostgreSQL has read when bison holds a parser token: the filter reads ahead behind some. For a
    /// U&amp; token it reads the UESCAPE and what follows; if that is no escape string, both stay tokens, and it has read
    /// further by then than the UESCAPE itself.
    /// </summary>
    private int Horizon(int token) => token < 0 ? -1
        : Math.Max(token + TokenFilter.ExtraRead(_tokens, token), token == 0 ? 0 : token - 1 + TokenFilter.ExtraRead(_tokens, token - 1));

    private void Report(ParseErrorCode code, int raiseToken, int position, int nearToken, string? argument = null, string? second = null)
    {
        if (_stopped)
        {
            return;
        }

        _hasError = true;
        if (_trial)
        {
            _failedChecks += code is ParseErrorCode.SyntaxError or ParseErrorCode.MemoryExhausted ? 0 : 1;
        }
        else if (IsNewError(code, raiseToken))
        {
            AddError(new ParseDiagnostic(code, Horizon(raiseToken), _errors?.Count ?? 0, position, nearToken, argument, Math.Max(_last, 0), second));
        }

        // An action's error does not disturb the grammar: where the procedures are written for it, they go on.
        if (!_tolerant || code is ParseErrorCode.SyntaxError or ParseErrorCode.MemoryExhausted)
        {
            _stopReason = code;
            Stop();
        }
    }

    /// <summary>base_yyerror: a syntax error at the current token.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SyntaxError()
    {
        if (_recovering)
        {
            RecoveryError();
        }
        else
        {
            Report(ParseErrorCode.SyntaxError, _pos, _tokens[_pos].Start, _pos);
        }
    }

    /// <summary>
    /// A syntax error at the current token, where bison finds it only after a default reduction: in a state that
    /// reduces a rule without symbols on every token it has no other use for. The push of that rule can exhaust
    /// the stack before the error is found.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SyntaxErrorAfterEmptyRule()
    {
        LrReduce(LrMark());
        SyntaxError();
    }

    /// <summary>An <c>ereport(ERROR)</c> of a gram.y action, with the position of a token.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Check(ParseErrorCode code, Trigger trigger, int positionToken, string? argument = null, string? second = null) =>
        Raise(code, trigger, positionToken < 0 ? -1 : _tokens[positionToken].Start, near: false, argument, second);

    /// <summary>An <c>ereport(ERROR)</c> of a gram.y action, with a position in the text, or -1 for none.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckAt(ParseErrorCode code, Trigger trigger, int position) => Raise(code, trigger, position, near: false);

    /// <summary>An <c>ereport(WARNING)</c> of a gram.y action: PostgreSQL goes on.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Warn(ParseErrorCode code, Trigger trigger, int positionToken)
    {
        // Behind an error PostgreSQL says nothing more.
        if (!_stopped && !_recovering && !_trial && _errors is null)
        {
            (_warnings ??= []).Add(new ParseDiagnostic(code, Horizon(trigger == Trigger.Lookahead ? _pos : _last), _warnings.Count, _tokens[positionToken].Start, -1));
        }
    }

    /// <summary>A <c>parser_yyerror</c> of a gram.y action: it names the token bison read last.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckNear(ParseErrorCode code, Trigger trigger) =>
        Raise(code, trigger, _tokens[trigger == Trigger.Lookahead ? _pos : _last].Start, near: true);

    private void Raise(ParseErrorCode code, Trigger trigger, int position, bool near, string? argument = null, string? second = null)
    {
        if (_stopped)
        {
            return;
        }

        if (code == ParseErrorCode.SyntaxError && _recovering)
        {
            RecoveryError();
            return;
        }

        int token = trigger == Trigger.Lookahead ? _pos : _last;
        _trace?.Add(new LrStep(LrStepKind.Raise, trigger, token, _lr));
        Report(code, token, position, near ? token : -1, argument, second);
    }

    /// <summary>Something the parser cannot decide yet. The outcome then says so instead of guessing.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Unsupported(string what, Trigger trigger = Trigger.Lookahead)
    {
        if (_stopped || _trial)
        {
            return;
        }

        _unsupported = what;
        _unsupportedIndex = Horizon(trigger == Trigger.Lookahead ? _pos : _last);
        if (_full)
        {
            // It stays undecided, and a warning says so; the parse goes on as if PostgreSQL had no objection.
            (_undecided ??= []).Add((what, _tokens[_last].Start));
            _unsupported = null;
            return;
        }

        _stopReason = ParseErrorCode.None;
        Stop();
    }

    /// <summary>The virtual end of the input (syntax-tree.md §5.2): from here on every procedure just returns.</summary>
    private void Stop()
    {
        _stopped = true;
        _visibleEnd = _pos;
        _limit = _pos;
        _cur = SyntaxKind.EndOfFileToken;
    }

    // ---- The recursion guard (syntax-tree.md §5.1) ----

    /// <summary>
    /// Enters a procedure that can nest. Returns false if the stack is nearly used up: the parse then stops and
    /// runs again on a thread with a large stack. The first four levels fit into what <see cref="Run"/> has found to be there.
    /// </summary>
    private bool EnterRecursion()
    {
        if (++_depth > _uncheckedDepth && (_depth > _maxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack()))
        {
            _depth--;
            if (_isLastRun)
            {
                EndTooDeep();
            }
            else if (!_stopped)
            {
                _stackLow = true;
                Stop();
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// The statement is nested too deeply for the last run. It ends here as one does that exhausts bison's stack: nothing in it
    /// can be corrected, and the parse goes on behind it. PostgreSQL may accept it.
    /// </summary>
    private void EndTooDeep()
    {
        if (_stopped)
        {
            return;
        }

        _hasError = true;
        if (_trial)
        {
            _hasDeepAttempt = true;
        }
        else
        {
            (_tooDeep ??= []).Add((_tokens[_pos].Start, Horizon(_pos)));
            if (!_full)
            {
                _unsupported = TooDeep;
                _unsupportedIndex = Horizon(_pos);
            }
        }

        _stopReason = ParseErrorCode.MemoryExhausted;
        Stop();
    }

    private void LeaveRecursion() => _depth--;
}
