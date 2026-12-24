using System.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Going on after an error (syntax-tree.md §4). Every statement is first parsed as PostgreSQL does, up to its first error.
/// So no error can come from this file before the first one. For a statement that has an error, Parser.Repair.cs tries
/// corrections. Then the statement is parsed for the last time, with these and with <see cref="_recovering"/> set. Behind
/// the first error that nothing corrects, the known error, the procedures here decide what is missing and what is too much.
/// </content>
/// <remarks>
/// <para>
/// What the text itself says counts most: a pair of parentheses holds together, so nothing inside it ends what is
/// around it; a clause keyword begins its clause; a semicolon outside of parentheses ends the statement.
/// </para>
/// <para>
/// Only procedures of statements that have nodes run in this way. In any other statement the tokens behind an error are
/// skipped up to the end of the statement.
/// </para>
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>
    /// After an error, the number of tokens the parser has to get along with before it reports another one, as bison has
    /// it (YYERRFLAG). What comes sooner is most likely a consequence of the first.
    /// </summary>
    private const int TokensBetweenErrors = 3;

    /// <summary>How far to look for a token that is expected before it counts as missing.</summary>
    private const int NearTokens = 5;

    private readonly bool _full;                // ErrorRecovery.Full
    private readonly int _maxErrors;
    private Stack<int> _groups = null!;         // while recovering: the open parentheses and brackets; −1 for a missing one
    private bool _hasMoreErrors;                // more errors than _maxErrors were found
    private bool _tolerant;                     // the procedures running now go on after an action's error
    private bool _recovering;                   // this is the last parse of a faulty statement
    private int _firstError = -1;               // in the last parse: the token of the error that the strict one has found
    private int _knownError = -1;               // while recovering: the token of the first error that no correction repairs
    private int _lastError = -1;                // the token of the last error, also of one that is not reported
    private int _lastSyntaxError = -1;          // the token of the last syntax error that was reported
    private int _lastMissingComma = -1;
    private long _searchedForEnds;              // the tokens read in search of the END of function bodies
    private (int From, int To, int Rank, int Group) _noClause = (0, 0, 0, 0);   // where SkipToClause has found nothing
    private Dictionary<int, bool>? _firstOfLine;
    private List<(string What, int Position)>? _undecided;
    private HashSet<int>? _lexErrorPositions;
    private Dictionary<ParseErrorCode, int>? _reported;     // in the last parse: how many errors of actions the strict one has reported

    // ---- Errors ----

    private void AddError(ParseDiagnostic error)
    {
        _errors ??= [];
        if (_errors.Count < _maxErrors)
        {
            _errors.Add(error);
        }
        else
        {
            _hasMoreErrors = true;
        }
    }

    /// <summary>
    /// A syntax error at the current token, found while going on after another one. It is only reported if it is no
    /// consequence of that one.
    /// </summary>
    private void RecoveryError()
    {
        if (_stopped)
        {
            return;
        }

        Debug.Assert(!_recovering || NextToken(_pos) >= _knownError, "Up to the known error the last parse goes the way of the last attempt.");
        if (IsNewSyntaxError(_pos))
        {
            ReportFoundErrors(int.MaxValue);
            AddError(new ParseDiagnostic(ParseErrorCode.SyntaxError, Horizon(_pos), _errors?.Count ?? 0, _tokens[_pos].Start, _pos));
        }
    }

    /// <summary>
    /// Whether a syntax error that is found while going on says something new: it is not too close to the last one, and the
    /// lexer has not complained about its token. Notes its place.
    /// </summary>
    private bool IsNewSyntaxError(int token)
    {
        bool isNew = token > _knownError && token != _lastSyntaxError && (_lastError < 0 || token - _lastError >= TokensBetweenErrors);
        _lastError = Math.Max(_lastError, token);
        if (!isNew || IsHidden(token))
        {
            return false;
        }

        _lastSyntaxError = token;
        return true;
    }

    /// <summary>Whether an error that a procedure reports is not known yet.</summary>
    private bool IsNewError(ParseErrorCode code, int raiseToken)
    {
        if (code == ParseErrorCode.SyntaxError)
        {
            if (_firstError >= 0)
            {
                if (!IsNewSyntaxError(raiseToken))
                {
                    return false;
                }

                ReportFoundErrors(int.MaxValue);
                return true;
            }

            // The first error of a statement. The one before it can have failed at the same token, SELECT a FROM t and on the
            // next line DELETE t, or behind it.
            bool isKnown = raiseToken <= _lastSyntaxError;
            _lastSyntaxError = Math.Max(_lastSyntaxError, raiseToken);
            return !isKnown && !(_full && IsHidden(raiseToken));
        }

        // The last parse meets the errors of actions again that the strict one has reported, some of them a little later.
        if (_reported is not null && _reported.TryGetValue(code, out int count) && count > 0)
        {
            _reported[code] = count - 1;
            return false;
        }

        if (raiseToken <= _firstError)
        {
            return false;
        }

        ReportFoundErrors(Horizon(raiseToken));
        return true;
    }

    /// <summary>
    /// Reports the syntax errors that were found by trying corrections, those up to a place in the text: so the errors
    /// come in its order.
    /// </summary>
    private void ReportFoundErrors(int lastIndex)
    {
        while (_firstError >= 0 && _foundErrors is not null && _nextFoundError < _foundErrors.Count && Horizon(_foundErrors[_nextFoundError]) <= lastIndex)
        {
            int token = _foundErrors[_nextFoundError++];
            if (!IsHidden(token))
            {
                _lastSyntaxError = Math.Max(_lastSyntaxError, token);
                AddError(new ParseDiagnostic(ParseErrorCode.SyntaxError, Horizon(token), _errors?.Count ?? 0, _tokens[token].Start, token));
            }
        }
    }

    private bool IsBehindBrokenLiteral(int token) => token > 0 && (_tokens[token - 1].Flags & TokenFlags.Unterminated) != 0;

    /// <summary>
    /// Whether the literal before a token ends without its quote (Parser.Quotes.cs), and nothing that stands before it goes on
    /// here: the literal has swallowed the semicolon, or it was ended before a statement, or an empty line follows.
    /// </summary>
    private bool HasLostSemicolon(int token)
    {
        if (!IsBehindBrokenLiteral(token) || token == _end)
        {
            return false;
        }

        if (_lexed.TextOf(token - 1).TrimEnd() is [.., ';']
            || (_quoteRepairs is not null && QuoteRepair.Find(_quoteRepairs, _tokens[token - 1].Start).Place > _tokens[token - 1].Start))
        {
            return true;
        }

        int end = _tokens[token - 1].End;
        int lines = 0;
        bool isEmpty = false;
        foreach (ReadOnlySpan<char> line in _lexed.Text.AsSpan(end, _tokens[token].Start - end).EnumerateLines())
        {
            if (isEmpty)
            {
                return true;
            }

            isEmpty = ++lines > 1 && line.IsWhiteSpace();
        }

        return false;
    }

    /// <summary>
    /// Whether a syntax error is not reported because the lexer has reported something there. When two readings of a text are
    /// compared it counts all the same (Parser.Quotes.cs), unless a literal can have swallowed what is missing: if that is the
    /// semicolon, the next word is a surprise, or the one behind it if the grammar takes the first one for a name.
    /// </summary>
    private bool IsHidden(int token)
    {
        if (!HasLexError(token))
        {
            return false;
        }

        bool isSwallowed = token == _end || (IsBehindBrokenLiteral(token) ? BeginsStatement(token) : IsBehindBrokenLiteral(token - 1) && !IsStrongStart(token - 1));
        _hiddenErrors += isSwallowed ? 0 : 1;
        return true;
    }

    /// <summary>Whether the lexer has already reported something at a token, so that a syntax error there says nothing new.</summary>
    private bool HasLexError(int token)
    {
        const TokenFlags Broken = TokenFlags.HasLexError | TokenFlags.Unterminated;
        if ((_tokens[token].Flags & Broken) != 0)
        {
            return true;
        }

        // What stands behind a literal without its end: the end of the text, or the next line. There something can be missing
        // that the literal has swallowed. If that is a semicolon, the first word of the next statement can be taken for a name.
        if (IsBehindBrokenLiteral(token) || (token > 0 && IsBehindBrokenLiteral(token - 1) && IsFirstOfLine(token - 1) && BeginsStatement(token - 1)))
        {
            return true;
        }

        if (_lexed.Diagnostics.Length == 0)
        {
            return false;
        }

        if (_lexErrorPositions is null)
        {
            _lexErrorPositions = [];
            foreach (LexDiagnostic diagnostic in _lexed.Diagnostics)
            {
                if (diagnostic.IsError)
                {
                    _lexErrorPositions.Add(diagnostic.Code == LexDiagnosticCode.UnterminatedComment ? _tokens[_end].Start : diagnostic.Position);
                }
            }
        }

        return _lexErrorPositions.Contains(_tokens[token].Start);
    }

    // ---- Statements ----

    /// <summary>Where a statement begins, and what to go back to before it is parsed again.</summary>
    private readonly record struct StatementMark(int Token, int Missing, int Height, int Nodes, int Separators, int Last, int Errors, int LastSyntaxError, bool HasMoreErrors);

    private StatementMark MarkStatement() => new(_pos, _tree.MissingCount, _lr, _nodeCount, _separatorCount, _last, _errors?.Count ?? 0, _lastSyntaxError, _hasMoreErrors);

    /// <summary>Takes back what the first parse of a statement has done to the tokens and the tree.</summary>
    private void Rewind(StatementMark mark)
    {
        for (int i = mark.Token; i < _pos; i++)
        {
            Unmark(ref _tokens[i], TokenFlags.AsName | TokenFlags.Skipped | TokenFlags.ReadAsName);
        }

        while (_unmodeled is { Count: > 0 } && _unmodeled[^1].First >= mark.Token)
        {
            _unmodeled.RemoveAt(_unmodeled.Count - 1);
        }

        _tree.TruncateMissing(mark.Missing);
        _nodeCount = mark.Nodes;
        _separatorCount = mark.Separators;
        _lr = mark.Height;
        _last = mark.Last;
        MoveTo(mark.Token);
    }

    /// <summary>Whether a token is a quote that begins no literal (Parser.Quotes.cs). The grammar never sees it.</summary>
    private static bool IsPassedOverQuote(in TokenData token) => token.Kind == SyntaxKind.OtherCharacterToken && (token.Flags & TokenFlags.HasLexError) != 0;

    /// <summary>Takes back what recovery has noted on a token. What the lexer has said about it stays.</summary>
    private static void Unmark(ref TokenData token, TokenFlags flags) =>
        token.Flags &= ~(IsPassedOverQuote(token) ? flags & ~TokenFlags.Skipped : flags);

    /// <summary>The parser sees the tokens again after a stop.</summary>
    private void Resume()
    {
        _stopped = false;
        _visibleEnd = _end;
        _limit = Math.Min(_end, _insertAt);
        MoveTo(FirstFrom(_pos));
    }

    private void MoveTo(int token)
    {
        _pos = token;
        _cur = KindAt(token);
    }

    /// <summary>
    /// Parses something that stands alone, a statement or the content of a text in another mode, once more after an
    /// error: with corrections where they help, and going on behind the first error that they do not repair.
    /// </summary>
    /// <param name="mark">Where it begins.</param>
    /// <param name="error">The token of the error.</param>
    /// <param name="endsHere">Whether another statement begins at the current token, only without a semicolon before it.</param>
    private T? ParseAgain<T>(StatementMark mark, int error, Func<Parser, T> parse, out bool endsHere)
        where T : SyntaxNode?
    {
        endsHere = false;
        _statementEnd = FindEndBehindLiteral(mark.Token);
        int unrepaired = FindRepairs(mark, error);
        if (_stackLow)
        {
            return null;        // the whole parse is done again
        }

        TakeBackEdits(mark);
        int end = _edits is [.., { Kind: EditKind.End } last] ? last.At : _statementEnd;
        ApplyEdits(mark.Token, end);
        if (_edits.Count > 0 && unrepaired < end)
        {
            MatchGroupsAgain(mark.Token, unrepaired, end);
        }

        _firstError = error;
        _knownError = unrepaired;
        _lastError = unrepaired == int.MaxValue ? error : unrepaired;
        _lastMissingComma = -1;
        _noClause = (0, 0, 0, 0);
        _groups.Clear();
        _reported?.Clear();
        for (int i = mark.Errors; i < (_errors?.Count ?? 0); i++)
        {
            if (_errors![i].Code != ParseErrorCode.SyntaxError)
            {
                _reported ??= [];
                _reported[_errors[i].Code] = _reported.GetValueOrDefault(_errors[i].Code) + 1;
            }
        }

        _recovering = true;
        T result = parse(this);
        _recovering = false;
        ReportFoundErrors(int.MaxValue);
        _reported?.Clear();
        _firstError = -1;
        _knownError = -1;
        if (_stackLow)
        {
            ForgetEdits();          // the next parser sees the same tokens
            return result;
        }

        Debug.Assert(_stopReason == ParseErrorCode.MemoryExhausted || _groups.Count == 0, "A parenthesis was opened and never closed.");
        endsHere = _edits is [.., { Kind: EditKind.End }] || (_pos == _statementEnd && _pos < _end);
        _statementEnd = _end;
        ForgetEdits();
        _lastError = _stopped ? _pos : _lastError;
        Resume();
        return result;
    }

    /// <summary>
    /// After the first parse of a statement: it has an error, or something stands behind it that does not belong there.
    /// Parses it again if its procedures can go on, and then finds its end: the semicolon, the end of the text, or the
    /// beginning of a statement if only the semicolon is missing.
    /// </summary>
    private StatementSyntax? RecoverStatement(StatementMark mark, StatementSyntax? statement)
    {
        if (!_stopped)
        {
            // The statement is complete, and the next token cannot stand behind it.
            Report(ParseErrorCode.SyntaxError, _pos, _tokens[_pos].Start, _pos);
        }

        if (_stackLow)
        {
            return statement;       // the whole parse is done again
        }

        ParseErrorCode reason = _stopReason;
        int error = _pos;
        _lastError = error;
        bool endsHere = false;
        if (reason != ParseErrorCode.MemoryExhausted && (statement is SelectStatementSyntax || (statement is null && reason == ParseErrorCode.SyntaxError)))
        {
            StatementSyntax? again = ParseAgain(mark, error, static parser => parser.ParseToplevelStmt(), out endsHere);
            if (_stackLow)
            {
                return statement;
            }

            statement = again;
        }
        else if (reason == ParseErrorCode.SyntaxError && FindStatementBehind(mark, error) is >= 0 and int next)
        {
            // A statement without nodes: it keeps the tokens before the next one.
            Resume();
            Rewind(mark with { Token = next });
            _last = LastBefore(next);
            return Unmodeled(mark.Token, mark.Missing);
        }
        else
        {
            Resume();
        }

        Debug.Assert(statement is not MissingStatementSyntax, "A statement without tokens is none.");
        if (endsHere)
        {
            return statement;
        }

        bool hasSyntaxError = reason == ParseErrorCode.SyntaxError;
        int end = FindEndOfStatement(
            mark.Token,
            endHere: statement is SelectStatementSyntax && hasSyntaxError && _pos > mark.Token && IsStatementAt(mark, _pos),
            strongStarts: hasSyntaxError);
        if (_pos == end && _cur is not (SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken))
        {
            RecoveryError();        // only the semicolon is missing
            return statement;
        }

        if (_pos == end)
        {
            return statement;
        }

        if (statement is null)
        {
            // Nothing that begins like a statement: all of it is junk.
            Rewind(mark);
            int last = LastBefore(end);
            MoveTo(end);
            _last = last;
            return new BadStatementSyntax(_tree, new TokenRange(TokenHandle.FromRaw(mark.Token), TokenHandle.FromRaw(last)));
        }

        if (statement is UnmodeledStatementSyntax && reason != ParseErrorCode.SyntaxError)
        {
            // Only a check has failed: the rest of the statement belongs to it.
            _last = LastBefore(end);
            MoveTo(end);
            return Unmodeled(mark.Token, mark.Missing);
        }

        RecoveryError();
        SkipTo(end);
        return statement;
    }

    /// <summary>
    /// For a statement that is not parsed again: where the next one begins if the semicolon between them is missing, or −1.
    /// </summary>
    private int FindStatementBehind(StatementMark mark, int error)
    {
        int start = FindStatementStart(mark, error, mark.Token);
        if (start >= 0)
        {
            return start;
        }

        return IsStatementAt(mark, error) ? error : -1;
    }

    /// <summary>
    /// Whether a statement begins at the current token, behind a faulty one: at a word that only begins statements, or if
    /// what follows can be parsed as one.
    /// </summary>
    private bool IsStatementAt(StatementMark mark, int token)
    {
        if (IsEndOfStatement(token) || !BeginsStatement(token) || IsInGroup(mark.Token, token))
        {
            return false;
        }

        if (IsStrongStart(token) || _hasMoreErrors)
        {
            return true;
        }

        StatementMark here = MarkStatement();
        Debug.Assert(here.Token == token, "The parser is at the token.");
        bool stopped = _stopped;
        Attempt attempt = Try(here, token, Math.Min(_end, token + AttemptWindow));
        Rewind(here);
        _visibleEnd = _end;
        _limit = Math.Min(_end, _insertAt);
        _stopped = false;
        MoveTo(token);
        if (stopped)
        {
            Stop();
        }

        return attempt.Fits || attempt.Error - token >= 2 * LeastProgress;
    }

    /// <summary>
    /// Runs procedures that do not go on after a syntax error where others that do have called them: a data modification in
    /// a WITH clause. After an error the caller goes on behind it. Every check in there is one of an expression, a type or a
    /// query, whose procedures go on after it.
    /// </summary>
    private void ParseDataModificationOnly(int m)
    {
        bool recovering = _recovering;
        int end = _visibleEnd;
        _recovering = false;
        ParseDataModification(m);
        _recovering = recovering;
        if (recovering && _stopped && !_stackLow && _stopReason != ParseErrorCode.MemoryExhausted)
        {
            _lastError = _pos;
            _stopped = false;
            _visibleEnd = end;      // a correction can have ended the statement
            _limit = Math.Min(end, _insertAt);
            MoveTo(FirstFrom(_pos));
        }
    }

    /// <summary>
    /// The token that ends a statement: the first semicolon from the current token on that psql would take for its end,
    /// or the end of the text. A semicolon inside a pair of parentheses is none, and neither is one between the BEGIN and
    /// the END of a function's body. Unlike psql, a parenthesis that is never closed does not count: it would swallow the
    /// rest of the script.
    /// </summary>
    /// <param name="first">The statement's first token.</param>
    /// <param name="endHere">Whether the current token ends it too, if it is outside of all that.</param>
    /// <param name="strongStarts">
    /// Whether a word behind the current token that only begins statements ends it too (<see cref="IsStrongStart"/>).
    /// </param>
    private int FindEndOfStatement(int first, bool endHere, bool strongStarts)
    {
        // psqlscan.l, psqlscan_track_identifier: BEGIN, CASE and END count after CREATE [OR REPLACE] FUNCTION | PROCEDURE.
        int i = first;
        bool isRoutine = false;
        if (_tokens[i].Kind == SyntaxKind.CreateKeyword)
        {
            int next = i + 1;
            if (_tokens[next].Kind == SyntaxKind.OrKeyword && _tokens[next + 1].Kind == SyntaxKind.ReplaceKeyword)
            {
                next += 2;
            }

            isRoutine = _tokens[next].Kind is SyntaxKind.FunctionKeyword or SyntaxKind.ProcedureKeyword;
        }

        strongStarts &= !HoldsStatements(_tokens[first].Kind);
        bool canHoldQuery = _tokens[first].Kind == SyntaxKind.InsertKeyword;
        int begins = 0;
        int firstSemicolon = -1;
        while (i < _end)
        {
            if (i == _pos && endHere && begins == 0)
            {
                return i;
            }

            if (i > _pos && HasLostSemicolon(i) && IsStrongStart(i))
            {
                return i;
            }

            if (strongStarts && i > _pos && IsStrongStart(i) && !(canHoldQuery && KindOf(i) is SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword))
            {
                return i;
            }

            SyntaxKind kind = _tokens[i].Kind;
            if (firstSemicolon >= 0 && ++_searchedForEnds > 4L * _end)
            {
                return firstSemicolon;      // a script of bodies without END: do not read all of it for each of them
            }

            if (kind == SyntaxKind.SemicolonToken && i >= _pos)
            {
                if (begins == 0)
                {
                    return i;
                }

                firstSemicolon = firstSemicolon < 0 ? i : firstSemicolon;
            }

            if (isRoutine)
            {
                begins += kind switch
                {
                    SyntaxKind.BeginKeyword => 1,
                    SyntaxKind.CaseKeyword when begins > 0 => 1,
                    SyntaxKind.EndKeyword when begins > 0 => -1,
                    _ => 0,
                };
            }

            i = Behind(i);
        }

        // A body without its END, likewise, does not swallow the rest.
        return begins > 0 && firstSemicolon >= 0 ? firstSemicolon : _end;
    }

    /// <summary>
    /// Whether a statement can have another one as its part, so that the first word of one at the start of a line says
    /// nothing: the body of a function or a rule, the statement that is explained, the actions of MERGE.
    /// </summary>
    private static bool HoldsStatements(SyntaxKind first) => first is SyntaxKind.CreateKeyword or SyntaxKind.ExplainKeyword or SyntaxKind.PrepareKeyword
        or SyntaxKind.CopyKeyword or SyntaxKind.DeclareKeyword or SyntaxKind.MergeKeyword;

    /// <summary>
    /// Whether a statement begins at a token at which nothing else fits: a word that begins one, at the start of a line or
    /// with another word behind it.
    /// </summary>
    private bool BeginsStatement(int token)
    {
        SyntaxKind kind = KindOf(token);
        if (kind is not (SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword)
            && !OtherStatementStarts.Contains(kind))
        {
            return false;
        }

        // Inside of a pair of parentheses there are no statements.
        if (_recovering && _groups.TryPeek(out int open) && open >= 0 && _tokens[open].Aux >= 0)
        {
            return false;
        }

        int next = NextToken(token);
        return CanGoOn(kind, next) && (IsFirstOfLine(token) || ParserKinds.IsColLabel(KindOf(next)));
    }

    /// <summary>
    /// Whether a statement can go on with a token behind its first word. Many of these words are names of columns as well,
    /// and what follows a name in a list or in an expression follows no such word.
    /// </summary>
    private bool CanGoOn(SyntaxKind first, int token)
    {
        SyntaxKind next = KindOf(token);
        switch (next)
        {
            case SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken:
                return true;
            case SyntaxKind.OnKeyword when first == SyntaxKind.CommentKeyword:
                // COMMENT ON TABLE t, ON CAST (a AS b) and ON OPERATOR + (a, b), and not JOIN comment ON comment.a = 1.
                int type = NextToken(token);
                int name = NextToken(type);
                return IsWord(KindOf(type)) && (IsWord(KindOf(name)) || KindOf(type) == SyntaxKind.CastKeyword
                    || (KindOf(type) == SyntaxKind.OperatorKeyword && KindOf(NextToken(name)) == SyntaxKind.OpenParenToken));
            case SyntaxKind.IsKeyword or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword when first == SyntaxKind.SelectKeyword:
                return KindOf(NextToken(token)) == SyntaxKind.OpenParenToken;       // a function of that name
            case SyntaxKind.OrKeyword when first == SyntaxKind.CreateKeyword:
                return KindOf(NextToken(token)) == SyntaxKind.ReplaceKeyword;
            case SyntaxKind.GroupKeyword when first is SyntaxKind.CreateKeyword or SyntaxKind.AlterKeyword or SyntaxKind.DropKeyword:
                return KindOf(NextToken(token)) != SyntaxKind.ByKeyword;
            case SyntaxKind.AsteriskToken when first == SyntaxKind.UnlistenKeyword:
                return true;
            case SyntaxKind.AsKeyword or SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.IsKeyword or SyntaxKind.InKeyword
                or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.BetweenKeyword or SyntaxKind.AscKeyword or SyntaxKind.DescKeyword
                or SyntaxKind.ThenKeyword or SyntaxKind.ElseKeyword or SyntaxKind.WhenKeyword or SyntaxKind.OnKeyword or SyntaxKind.UsingKeyword
                or SyntaxKind.JoinKeyword or ParserKinds.NotLa or ParserKinds.NullsLa:
                return next == SyntaxKind.AndKeyword
                    && first is SyntaxKind.EndKeyword or SyntaxKind.CommitKeyword or SyntaxKind.RollbackKeyword or SyntaxKind.AbortKeyword;
            case SyntaxKind.FromKeyword:
                return first is SyntaxKind.SelectKeyword or SyntaxKind.DeleteKeyword or SyntaxKind.FetchKeyword or SyntaxKind.MoveKeyword;
            case SyntaxKind.IntoKeyword:
                return first is SyntaxKind.SelectKeyword or SyntaxKind.InsertKeyword or SyntaxKind.MergeKeyword;
            case SyntaxKind.OpenParenToken:
                return first is SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.ExplainKeyword or SyntaxKind.AnalyzeKeyword
                    or SyntaxKind.AnalyseKeyword or SyntaxKind.VacuumKeyword or SyntaxKind.CopyKeyword or SyntaxKind.ReindexKeyword
                    or SyntaxKind.ClusterKeyword or SyntaxKind.RepackKeyword or SyntaxKind.CheckpointKeyword;
            case SyntaxKind.StringLiteralToken:
                return first is SyntaxKind.SelectKeyword or SyntaxKind.DoKeyword or SyntaxKind.LoadKeyword;
        }

        if (RankOf(next) >= 0)
        {
            return first == SyntaxKind.SelectKeyword;
        }

        if (!IsWord(next))
        {
            // SELECT 1, SELECT * and SELECT -a; FETCH 5 and FETCH -5.
            return first == SyntaxKind.SelectKeyword
                    ? next is not (SyntaxKind.CommaToken or SyntaxKind.DotToken or SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken
                        or SyntaxKind.EqualsToken or SyntaxKind.ColonColonToken)
                : first is SyntaxKind.FetchKeyword or SyntaxKind.MoveKeyword && next is SyntaxKind.IntegerLiteralToken or SyntaxKind.MinusToken or SyntaxKind.PlusToken;
        }

        return first switch
        {
            SyntaxKind.EndKeyword => next is SyntaxKind.WorkKeyword or SyntaxKind.TransactionKeyword || IsFirstOfLine(token),
            SyntaxKind.WithKeyword => next == SyntaxKind.RecursiveKeyword || KindOf(NextToken(token)) is SyntaxKind.AsKeyword or SyntaxKind.OpenParenToken,
            _ => true,
        };
    }

    /// <summary>
    /// Whether the current token, which could be a name here, is rather the first word of the next statement, and the
    /// semicolon before it is missing. For what stands before an error <see cref="FindStatementStart"/> has decided that.
    /// </summary>
    private bool IsNextStatement() => _recovering && _pos >= _knownError && IsStrongStart(_pos);

    private bool IsFirstOfLine(int token)
    {
        if (token == 0)
        {
            return true;
        }

        // What is between two tokens can be long, and it can be asked for again and again.
        _firstOfLine ??= [];
        if (!_firstOfLine.TryGetValue(token, out bool isFirst))
        {
            int end = _tokens[token - 1].End;
            isFirst = _lexed.Text.AsSpan(end, _tokens[token].Start - end).ContainsAny('\r', '\n');
            _firstOfLine.Add(token, isFirst);
        }

        return isFirst;
    }

    // ---- Skipping ----

    /// <summary>The token behind another one and its UESCAPE clause.</summary>
    private int NextToken(int token) => token >= _end ? _end : FirstFrom(token + 1);

    /// <summary>The token behind another one, or behind the whole group that it opens.</summary>
    private int Behind(int token)
    {
        CountToken();       // the searches of recovery go through long texts without shifting anything
        return _tokens[token].Kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken && _tokens[token].Aux >= 0
            ? _tokens[token].Aux + 1
            : NextToken(token);
    }

    private int LastBefore(int token)
    {
        do
        {
            token--;
        }
        while (token > 0 && ((_tokens[token].Flags & TokenFlags.UescapeClause) != 0 || IsPassedOverQuote(_tokens[token])));
        return token;
    }

    /// <summary>Whether a token closes a group that is open here.</summary>
    private bool IsCloser(int token) =>
        _tokens[token].Kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken && _tokens[token].Aux >= 0;

    /// <summary>Skips the tokens up to another one. An error at that one would be a consequence of the one that led here.</summary>
    private void SkipTo(int token)
    {
        Debug.Assert(token >= _pos, "The parser only goes forward.");
        if (token == _pos)
        {
            return;
        }

        for (int i = _pos; i < token; i++)
        {
            if ((_tokens[i].Flags & TokenFlags.UescapeClause) == 0)
            {
                _tokens[i].Flags |= TokenFlags.Skipped;
            }
        }

        MoveTo(token);
        _lastError = token;
    }

    // ---- Tokens that are expected ----

    /// <summary>Shifts a token of the kind while recovering: the current one, one a little further on, or a missing one.</summary>
    private int ExpectOrRecover(SyntaxKind kind)
    {
        if (_cur == kind && _pos < _knownError)
        {
            // Everything fits up to the known error. An inserted parenthesis closes its group whatever the text says.
            if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
            {
                _groups.TryPop(out _);
            }

            return Eat();
        }

        switch (kind)
        {
            case SyntaxKind.CloseParenToken:
            case SyntaxKind.CloseBracketToken:
                return CloseGroup(kind);
            case SyntaxKind.OpenParenToken:
            case SyntaxKind.OpenBracketToken:
                if (_cur == kind)
                {
                    return Eat();
                }

                RecoveryError();
                _groups.Push(-1);
                return Missing(kind);
        }

        if (_cur == kind)
        {
            return Eat();
        }

        RecoveryError();
        return SkipToNear([kind]) ? Eat() : Missing(kind);
    }

    /// <summary>
    /// The end of a group. If the text closes it, everything up to there belongs to the group, so what is left in it is
    /// skipped. If the text does not close it, the closing token is missing here.
    /// </summary>
    private int CloseGroup(SyntaxKind kind)
    {
        int open = _groups.TryPop(out int top) ? top : -1;
        int close = open >= 0 ? _tokens[open].Aux : -1;
        if (close >= _pos && !_stopped)
        {
            if (close > _pos)
            {
                RecoveryError();
                SkipTo(close);
            }

            return Eat();
        }

        if (_cur == kind && !IsCloser(_pos))
        {
            return Eat();           // it closes nothing else
        }

        if (top >= 0)
        {
            RecoveryError();        // that the opening one is missing was an error already
        }

        return Missing(kind);
    }

    /// <summary>
    /// Whether one of the kinds stands a few tokens further on, with nothing in between that begins something else. Then
    /// what is before it is skipped.
    /// </summary>
    private bool SkipToNear(ReadOnlySpan<SyntaxKind> kinds)
    {
        if (_stopped)
        {
            return false;
        }

        int token = _pos;
        for (int i = 0; i <= NearTokens; i++)
        {
            SyntaxKind kind = KindAt(token);
            if (kinds.Contains(kind))
            {
                SkipTo(token);
                return true;
            }

            if (kind is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken or SyntaxKind.CommaToken || IsCloser(token) || RankOf(kind) >= 0
                || BeginsStatement(token))
            {
                return false;
            }

            token = Behind(token);
        }

        return false;
    }

    // ---- Lists ----

    /// <summary>What a list consists of: it says which tokens can begin another element.</summary>
    private enum Element : byte
    {
        Expression,

        /// <summary>An expression, or VARIADIC before one.</summary>
        Argument,

        /// <summary>An expression or <c>*</c>.</summary>
        Target,

        /// <summary>A ColId, alone or as the beginning of something longer.</summary>
        Name,
        Table,

        /// <summary><c>(</c></summary>
        Group,

        /// <summary><c>[</c></summary>
        Array,
    }

    private static bool CanBegin(Element element, SyntaxKind kind) => element switch
    {
        Element.Expression => IsAExprStart(kind),
        Element.Argument => IsAExprStart(kind) || kind == SyntaxKind.VariadicKeyword,
        Element.Target => IsAExprStart(kind) || kind == SyntaxKind.AsteriskToken,
        Element.Name => ParserKinds.IsColId(kind),
        Element.Table => ParserKinds.IsColId(kind) || ParserKinds.IsTypeFunctionName(kind) || s_functionStarts.Contains(kind)
            || kind is SyntaxKind.OpenParenToken or SyntaxKind.LateralKeyword or SyntaxKind.OnlyKeyword,
        Element.Group => kind == SyntaxKind.OpenParenToken,
        _ => kind == SyntaxKind.OpenBracketToken,
    };

    /// <summary>The reserved words that are functions, which can stand in FROM.</summary>
    private static readonly KindSet s_functionStarts = new(
        SyntaxKind.CastKeyword, SyntaxKind.CurrentCatalogKeyword, SyntaxKind.CurrentDateKeyword, SyntaxKind.CurrentRoleKeyword,
        SyntaxKind.CurrentTimeKeyword, SyntaxKind.CurrentTimestampKeyword, SyntaxKind.CurrentUserKeyword, SyntaxKind.LocaltimeKeyword,
        SyntaxKind.LocaltimestampKeyword, SyntaxKind.SessionUserKeyword, SyntaxKind.SystemUserKeyword, SyntaxKind.UserKeyword);

    /// <summary>
    /// After an element of a list: whether another one follows. Shifts the comma and adds it to the list begun last. While
    /// recovering it can be a missing one.
    /// </summary>
    private bool EatComma(Element element)
    {
        if (_cur == SyntaxKind.CommaToken)
        {
            AddSeparator(Eat());
            return true;
        }

        return _recovering && RecoverComma(element);
    }

    /// <summary>
    /// Where a list cannot go on and an error is certain: at the known one, or at an identifier or a constant, which
    /// nothing in SQL has behind a complete element. Skips what fits nothing, and takes the next element for one whose
    /// comma is missing.
    /// </summary>
    private bool RecoverComma(Element element)
    {
        if (_stopped || _pos == _lastMissingComma || _pos < _knownError || !(_pos == _knownError || IsIdentifierOrConstant(_cur)))
        {
            return false;
        }

        if (!CanBegin(element, _cur))
        {
            int next = FindElement(element);
            if (next == _pos)
            {
                return false;
            }

            RecoveryError();
            SkipTo(next);
            if (_cur == SyntaxKind.CommaToken)
            {
                AddSeparator(Eat());
                return true;
            }

            if (!CanBegin(element, _cur))
            {
                return false;
            }
        }

        if (RankOf(_cur) >= 0 || BeginsStatement(_pos))
        {
            return false;
        }

        RecoveryError();
        _lastMissingComma = _pos;
        AddSeparator(Missing(SyntaxKind.CommaToken));
        return true;
    }

    private static bool IsIdentifierOrConstant(SyntaxKind kind) => kind is SyntaxKind.IdentifierToken or SyntaxKind.IntegerLiteralToken
        or SyntaxKind.NumericLiteralToken or SyntaxKind.StringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken
        or SyntaxKind.ParameterToken;

    /// <summary>
    /// From the current token on: the first comma, the first token that can begin another element, or the one that ends
    /// the list whatever it is.
    /// </summary>
    private int FindElement(Element element)
    {
        for (int token = _pos; ; token = Behind(token))
        {
            SyntaxKind kind = KindAt(token);
            if (kind is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken or SyntaxKind.CommaToken || IsCloser(token) || RankOf(kind) >= 0
                || (token > _pos && CanBegin(element, kind)) || BeginsStatement(token))
            {
                return token;
            }
        }
    }

    /// <summary>
    /// Behind the first expression in parentheses that can be a row: skips what fits nothing, up to the comma or the
    /// parenthesis that closes the group. A group that is never closed keeps its rest for the clauses behind it.
    /// </summary>
    private void SkipToComma()
    {
        if (_stopped || _pos < _knownError || _cur is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken
            || !_groups.TryPeek(out int open) || open < 0 || _tokens[open].Aux < _pos)
        {
            return;
        }

        int token = _pos;
        while (KindAt(token) != SyntaxKind.CommaToken && token != _tokens[open].Aux)
        {
            token = Behind(token);
        }

        RecoveryError();
        SkipTo(token);
    }

    // ---- Clauses ----

    /// <summary>The clauses of a query in their order. Those that can stand in several orders have one rank.</summary>
    private enum Clause : byte
    {
        Into,
        From,
        Where,
        GroupBy,
        Having,
        Window,
        SetOperation,
        OrderBy,
        Tail,
    }

    /// <summary>The rank of the clause that a keyword begins, or −1.</summary>
    private static int RankOf(SyntaxKind kind) => kind switch
    {
        SyntaxKind.IntoKeyword => (int)Clause.Into,
        SyntaxKind.FromKeyword => (int)Clause.From,
        SyntaxKind.WhereKeyword => (int)Clause.Where,
        SyntaxKind.GroupKeyword => (int)Clause.GroupBy,
        SyntaxKind.HavingKeyword => (int)Clause.Having,
        SyntaxKind.WindowKeyword => (int)Clause.Window,
        SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword => (int)Clause.SetOperation,
        SyntaxKind.OrderKeyword => (int)Clause.OrderBy,
        SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword => (int)Clause.Tail,
        _ => -1,
    };

    /// <summary>
    /// Where a clause of a query can begin: if the current token fits nothing there, skips it and what follows up to the
    /// next clause that can still come. If there is none, the current token is left to what is around the query.
    /// </summary>
    /// <param name="next">The first clause that can come here.</param>
    private void SkipToClause(Clause next)
    {
        if (!_recovering || _stopped || _pos < _knownError || RankOf(_cur) >= (int)next || EndsQuery(_pos))
        {
            return;
        }

        // A search inside a pair of parentheses ends with it; the others see the same.
        int group = _groups.TryPeek(out int open) && open >= 0 && _tokens[open].Aux >= 0 ? open : -1;
        if (_noClause.From <= _pos && _pos < _noClause.To && _noClause.Rank <= (int)next && _noClause.Group == group)
        {
            return;
        }

        int token = _pos;
        do
        {
            token = Behind(token);
            if (RankOf(KindAt(token)) >= (int)next)
            {
                RecoveryError();
                SkipTo(token);
                return;
            }
        }
        while (!EndsQuery(token));

        _noClause = (_pos, token, (int)next, group);
    }

    /// <summary>Whether a token can stand behind a query: it ends the text, the statement or the group, or begins something else.</summary>
    private bool EndsQuery(int token) =>
        KindAt(token) is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken or ParserKinds.FormatLa or SyntaxKind.ReturningKeyword
        || IsCloser(token) || BeginsStatement(token);
}
