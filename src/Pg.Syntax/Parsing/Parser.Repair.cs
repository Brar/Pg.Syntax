using System.Diagnostics;
using Pg.Syntax.Lexing;

namespace Pg.Syntax.Parsing;

/// <content>
/// Corrections of a faulty statement (syntax-tree.md §4.4). Most mistakes are small: a token too many, one that is
/// missing, a reserved word used as a name, a forgotten semicolon. The parser itself can tell which of these it was: at
/// the error a few corrections are tried, the cheapest first, and the statement is parsed strictly with each of them, as
/// if the text were like that. The one with which the parser gets furthest is the one that the tree is built with. Then
/// the same happens at the next error.
/// </content>
/// <remarks>
/// <para>
/// A correction changes what the grammar sees and never the text: a token too many becomes trivia, one that is inserted
/// is a missing token of the tree.
/// </para>
/// <para>
/// Every attempt begins at the statement's first token, because the state of a recursive-descent parser is its call
/// stack. <see cref="AttemptBudget"/> bounds what all attempts of a statement read, so recovery stays linear. Where no
/// correction helps, the rules of Parser.Recovery.cs decide.
/// </para>
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>How far behind an error an attempt looks. A correction that gets this far counts as one that fits.</summary>
    private const int AttemptWindow = 200;

    /// <summary>A correction has to get at least this many tokens further than the error, or to the end of the statement.</summary>
    private const int LeastProgress = 2;

    /// <summary>More progress than this does not make a correction better.</summary>
    private const int MostProgress = 20;

    private const int FitsScore = 260;

    /// <summary>A correction that costs no more than this and fits needs no comparison with pairs.</summary>
    private const int CheapEdit = 30;

    /// <summary>What a second correction costs in addition: one mistake is more likely than two.</summary>
    private const int PairCost = 16;

    /// <summary>What it costs if everything fits but something is missing at the end of the statement.</summary>
    private const int UnfinishedCost = 14;

    /// <summary>What it costs if a likely correction leads to another error that looks like the same mistake once more.</summary>
    private const int RepetitionCost = 44;

    /// <summary>What it costs if a check of an action fails that did not fail before.</summary>
    private const int FailedCheckCost = 40;

    /// <summary>With how many first corrections a second one is tried.</summary>
    private const int MostPairs = 3;

    private enum EditKind : byte
    {
        /// <summary>Skips tokens, or inserts some, or both.</summary>
        Tokens,

        /// <summary>Reads a reserved word as a name.</summary>
        AsName,

        /// <summary>Ends the statement: another one begins here.</summary>
        End,

        /// <summary>
        /// Lets something stand that the grammar refuses although it is clear what it means: a set operation behind the
        /// ORDER BY or LIMIT of a query without parentheses, or <c>a = b = c</c>.
        /// </summary>
        Allow,
    }

    /// <summary>One correction.</summary>
    /// <param name="At">The token it concerns.</param>
    /// <param name="Skip">The number of tokens skipped from there on.</param>
    /// <param name="Insert">The tokens that are missing behind these.</param>
    private readonly record struct Edit(EditKind Kind, int At, int Skip, SyntaxKind[] Insert);

    /// <summary>A correction to try, and what it costs: the less likely the mistake, the more.</summary>
    private readonly record struct Candidate(int Cost, Edit Edit);

    private static readonly List<Edit> s_noEdits = [];          // stays empty

    // A parse without an error needs none of these lists, and most texts are short: they are made at the first error.
    private List<Edit> _edits = s_noEdits;                      // the corrections of the current statement, in the order of the text
    private List<Candidate> _candidates = null!;                // those being collected
    private List<int>? _foundErrors;                            // the errors behind the first one that were found by trying
    private int _nextFoundError;
    private int _nextEdit;
    private int _insertAt = int.MaxValue;                       // the token before which the next inserted ones stand
    private SyntaxKind[] _insert = [];                          // these
    private int _inserted;                                      // how many of them have been shifted
    private bool _trial;                                        // an attempt is running: it reports nothing
    private bool _hasDeepAttempt;                               // one ended for want of stack: where, is not the same each time
    private int _failedChecks;                                  // how many errors of actions it has met
    private long _attemptsRead;                                 // the tokens read by the attempts at the current statement
    private long _allAttemptsRead;                              // and at all statements
    private readonly long _attemptsLimit;                       // what those may read at most
    private int _statementEnd;                                  // the token at which the statement ends in any case, or the end of the text
    private List<(int Token, int Partner)>? _changedPartners;

    // ---- The cursor with corrections ----

    /// <summary>Whether the current token is an inserted one.</summary>
    private bool IsInserted => _pos == _insertAt && _inserted < _insert.Length && !_stopped;

    private SyntaxKind KindBehindLimit(int index)
    {
        if (!_stopped)
        {
            if (index == _insertAt && _inserted < _insert.Length)
            {
                return _insert[_inserted];
            }

            if (index > _insertAt && InsertionAt(index) is { Length: > 0 } later)
            {
                return later[0];
            }
        }

        return index >= _visibleEnd ? SyntaxKind.EndOfFileToken : KindOf(index);
    }

    /// <summary>What a correction inserts before a token.</summary>
    private SyntaxKind[] InsertionAt(int index)
    {
        if (index == _insertAt)
        {
            return _insert;
        }

        for (int i = _nextEdit; i < _edits.Count; i++)
        {
            if (_edits[i].Insert.Length > 0 && FirstFrom(_edits[i].At) == index)
            {
                return _edits[i].Insert;
            }
        }

        return [];
    }

    /// <summary>The kind of a token behind the current one, where the end of the input or an inserted token may be in between.</summary>
    private SyntaxKind PeekBehindLimit(int count)
    {
        if (_stopped)
        {
            return SyntaxKind.EndOfFileToken;
        }

        int index = _pos;
        int inserted = index == _insertAt ? _inserted : 0;
        SyntaxKind[] insertion = InsertionAt(index);
        while (count-- > 0)
        {
            if (inserted < insertion.Length)
            {
                inserted++;
                continue;
            }

            if (index >= _visibleEnd)
            {
                return SyntaxKind.EndOfFileToken;
            }

            index = FirstFrom(index + 1);
            inserted = 0;
            insertion = InsertionAt(index);
        }

        return inserted < insertion.Length ? insertion[inserted] : index >= _visibleEnd ? SyntaxKind.EndOfFileToken : KindOf(index);
    }

    /// <summary>
    /// Before a token at the limit is shifted: shifts an inserted one if it is its turn. Returns whether the token of the
    /// text is still to be shifted.
    /// </summary>
    private bool EndInsertion()
    {
        if (IsInserted)
        {
            if (_recovering && _cur is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)
            {
                _groups.Push(-1);
            }

            _inserted++;
            _cur = KindAt(_pos);
            LrShift(_pos);
            return false;
        }

        if (_pos >= _visibleEnd)
        {
            return false;
        }

        NextInsertion();
        return true;
    }

    /// <summary>Shifts the inserted token at the cursor. Returns the handle of a missing one.</summary>
    private int EatInserted()
    {
        SyntaxKind kind = _cur;
        EatToken();
        return Missing(kind);
    }

    /// <summary>The same where a name stands. An inserted keyword was not meant as one: the correction is none.</summary>
    private int EatInsertedName()
    {
        if (_cur != SyntaxKind.IdentifierToken && _trial)
        {
            _stopReason = ParseErrorCode.SyntaxError;
            Stop();
        }
        else
        {
            EatToken();
        }

        return Missing(SyntaxKind.IdentifierToken);
    }

    private void NextInsertion()
    {
        _insertAt = int.MaxValue;
        _insert = [];
        _inserted = 0;
        while (_nextEdit < _edits.Count)
        {
            Edit edit = _edits[_nextEdit++];
            if (edit.Insert.Length > 0)
            {
                _insertAt = FirstFrom(edit.At);
                _insert = edit.Insert;
                break;
            }
        }

        _limit = Math.Min(_visibleEnd, _insertAt);
    }

    // ---- Applying corrections ----

    /// <summary>Notes the corrections on their tokens and goes to the beginning.</summary>
    private void ApplyEdits(int start, int end)
    {
        foreach (Edit edit in _edits)
        {
            if (edit.Kind == EditKind.AsName)
            {
                _tokens[edit.At].Flags |= TokenFlags.ReadAsName | TokenFlags.AsName;
            }

            int token = edit.At;
            for (int i = 0; i < edit.Skip; i++)
            {
                _tokens[token].Flags |= TokenFlags.Skipped;
                token = FirstFrom(token + 1);
            }
        }

        // Behind the notes on all tokens: what follows a NOT now decides which kind of NOT it is for the grammar.
        foreach (Edit edit in _edits)
        {
            NoteLookahead(edit, edit.Insert.Length > 0 ? edit.Insert[0] : _tokens[FirstFrom(edit.At)].Kind);
        }

        _stopped = false;
        _visibleEnd = end;
        _nextEdit = 0;
        NextInsertion();
        MoveTo(FirstFrom(start));
    }

    /// <summary>
    /// parser.c hands NOT to the grammar as NOT_LA before BETWEEN, IN, LIKE, ILIKE and SIMILAR. Works that out again for a NOT
    /// before a correction.
    /// </summary>
    private void NoteLookahead(Edit edit, SyntaxKind next)
    {
        if (edit.Kind == EditKind.Tokens && edit.At > 0 && _tokens[edit.At - 1].Kind == SyntaxKind.NotKeyword)
        {
            bool isLookahead = next is SyntaxKind.BetweenKeyword or SyntaxKind.InKeyword or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword;
            ref TokenFlags flags = ref _tokens[edit.At - 1].Flags;
            flags = isLookahead ? flags | TokenFlags.Lookahead : flags & ~TokenFlags.Lookahead;
        }
    }

    /// <summary>Takes the notes back, and with them what the last parse has done.</summary>
    private void TakeBackEdits(StatementMark mark)
    {
        Rewind(mark);
        foreach (Edit edit in _edits)
        {
            NoteLookahead(edit, _tokens[edit.At].Kind);
            int token = edit.At;
            Unmark(ref _tokens[token], TokenFlags.ReadAsName | TokenFlags.AsName | TokenFlags.Skipped);
            for (int i = 1; i < edit.Skip; i++)
            {
                do
                {
                    token++;
                }
                while ((_tokens[token].Flags & TokenFlags.UescapeClause) != 0 || IsPassedOverQuote(_tokens[token]));
                _tokens[token].Flags &= ~TokenFlags.Skipped;
            }
        }
    }

    /// <summary>After the last parse of a statement: the next one has no corrections.</summary>
    private void ForgetEdits()
    {
        foreach (Edit edit in _edits)
        {
            _tokens[edit.At].Flags &= ~TokenFlags.ReadAsName;
            NoteLookahead(edit, _tokens[edit.At].Kind);
        }

        _visibleEnd = _end;
        _edits.Clear();
        _nextEdit = 0;
        NextInsertion();

        // Backwards: a token can be noted twice, and the first note has what the lexer said.
        for (int i = (_changedPartners?.Count ?? 0) - 1; i >= 0; i--)
        {
            (int token, int partner) = _changedPartners![i];
            _tokens[token].Aux = partner;
        }

        _changedPartners?.Clear();
    }

    /// <summary>
    /// Finds out again which parentheses and brackets belong together, now with the corrections. A parenthesis that is
    /// closed by an inserted one has no partner in the text.
    /// </summary>
    /// <param name="first">The first token of the statement.</param>
    /// <param name="error">The error behind which the parentheses count.</param>
    /// <param name="statementEnd">
    /// The first token that the statement cannot have. A parenthesis behind that closes nothing in it.
    /// </param>
    private void MatchGroupsAgain(int first, int error, int statementEnd)
    {
        _changedPartners ??= [];
        var open = new Stack<int>();
        int edit = 0;

        // Up to the end of the statement as the text has it, but where it has none, not to the end of a long text. What
        // stands behind that keeps its partners, and so does a parenthesis whose partner is there.
        int limit = (int)Math.Min(statementEnd, error + (4L * (error - first)) + AttemptWindow);
        int end = first;
        while (end < limit && !(_tokens[end].Kind == SyntaxKind.SemicolonToken && end >= error))
        {
            end = Behind(end);
        }

        end = Math.Min(end, limit);
        for (int i = first; i < end; i++)
        {
            if ((_tokens[i].Flags & PassedOver) != 0)
            {
                continue;
            }

            for (; edit < _edits.Count && FirstFrom(_edits[edit].At) <= i; edit++)
            {
                foreach (SyntaxKind kind in _edits[edit].Insert)
                {
                    if (kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)
                    {
                        open.Push(-1);
                    }
                    else if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
                    {
                        open.TryPop(out _);
                    }
                }
            }

            SyntaxKind bracket = _tokens[i].Kind;
            if (bracket is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken)
            {
                if (_tokens[i].Aux < end)
                {
                    SetPartner(i, -1);
                }

                open.Push(i);
            }
            else if (bracket is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
            {
                SetPartner(i, -1);
                if (open.TryPeek(out int partner)
                    && (partner < 0 || _tokens[partner].Kind == (bracket == SyntaxKind.CloseParenToken ? SyntaxKind.OpenParenToken : SyntaxKind.OpenBracketToken)))
                {
                    open.Pop();
                    if (partner >= 0)
                    {
                        if (_tokens[partner].Aux >= end)
                        {
                            SetPartner(_tokens[partner].Aux, -1);
                        }

                        SetPartner(i, partner);
                        SetPartner(partner, i);
                    }
                }
            }
        }

        void SetPartner(int token, int partner)
        {
            if (_tokens[token].Aux != partner)
            {
                _changedPartners.Add((token, _tokens[token].Aux));
                _tokens[token].Aux = partner;
            }
        }
    }

    // ---- Attempts ----

    /// <summary>How far an attempt got.</summary>
    /// <param name="Error">The token at which it found the next error, or behind the last one it has seen.</param>
    /// <param name="Fits">Whether it found none, up to the end of the statement or of what it could see.</param>
    /// <param name="FailedChecks">How many errors of actions there were on the way.</param>
    /// <param name="IsTooDeep">Whether it ended for want of stack, bison's or the thread's. Then there is no mistake where it ended.</param>
    private readonly record struct Attempt(int Error, bool Fits, int FailedChecks, bool IsTooDeep = false);

    /// <summary>Parses the statement from <paramref name="start"/> on as PostgreSQL would, with the corrections made so far.</summary>
    /// <param name="error">
    /// The error that a correction is tried for. An attempt that gets behind it and then finds the statement too deep has seen
    /// nothing against the correction.
    /// </param>
    private Attempt Try(StatementMark mark, int start, int end, int error = int.MaxValue)
    {
        TakeBackEdits(mark);
        ApplyEdits(start, end);
        int first = _pos;
        bool tolerant = _tolerant;
        _trial = true;
        _failedChecks = 0;
        bool isStatement = _mode == SqlParseMode.Default;
        if (isStatement)
        {
            ParseToplevelStmt();
        }
        else
        {
            ParseContent();
        }

        _trial = false;
        _tolerant = tolerant;
        _attemptsRead += _pos - first + 8;
        _allAttemptsRead += _pos - first + 8;
        if ((isStatement && !_stopped && _pos == first) || (_pos == _insertAt && _inserted < _insert.Length))
        {
            return new Attempt(start, false, 0);        // nothing is left of the statement, or an inserted token does not fit
        }

        // Where the text is cut off, an open parenthesis or a comma is no error.
        bool isTooDeep = _stopped && _stopReason == ParseErrorCode.MemoryExhausted;
        bool fits = isTooDeep ? _pos > error
            : _stopped ? end < _end && end != _statementEnd && _pos >= end && _stopReason == ParseErrorCode.SyntaxError
            : _cur == SyntaxKind.EndOfFileToken || (isStatement && _cur == SyntaxKind.SemicolonToken);
        return new Attempt(_pos, fits, _failedChecks, isTooDeep);
    }

    /// <summary>
    /// What the attempts at one statement may read, given how far its current error is from its beginning: enough for all
    /// candidates at several errors, but for a very long statement only for the most likely ones at one or two.
    /// </summary>
    private static long AttemptBudget(int length) => (100L * (Math.Min(length, 2_000) + AttemptWindow)) + (4L * length);

    /// <summary>
    /// Whether another attempt may be made at an error: by the budget of its statement, and by one for the whole text, for
    /// texts of many short statements that all have errors.
    /// </summary>
    private bool CanAttempt(StatementMark mark, int error) =>
        _attemptsRead <= AttemptBudget(error - mark.Token) && _allAttemptsRead <= _attemptsLimit;

    /// <summary>
    /// Finds corrections for a statement: for its first error, then for the next one, and so on. They are in
    /// <see cref="_edits"/> then.
    /// </summary>
    /// <param name="mark">Where the statement begins.</param>
    /// <param name="error">Its first error, where the parser is.</param>
    /// <returns>The token of the first error that nothing repairs; <see cref="int.MaxValue"/> if there is none.</returns>
    private int FindRepairs(StatementMark mark, int error)
    {
        Debug.Assert(_edits.Count == 0, "Every statement begins without corrections.");
        if (_foundErrors is null)
        {
            _foundErrors = [];
            _edits = [];
            _candidates = [];
            _surroundings = [];
            _groups = new Stack<int>();
        }

        _attemptsRead = 0;
        _foundErrors.Clear();
        _nextFoundError = 0;
        int floor = mark.Token;         // corrections are made in the order of the text
        int openGroups = 0;             // how many more parentheses were inserted that open a group than ones that close one
        int corrected = 0;              // the token behind the last correction
        int failedChecks = 0;
        for (int i = mark.Errors; i < (_errors?.Count ?? 0); i++)
        {
            failedChecks += _errors![i].Code == ParseErrorCode.SyntaxError ? 0 : 1;
        }

        while (true)
        {
            bool isFirst = _edits.Count == 0;
            LookAround(mark.Token, error);
            bool isInInsertedGroup = _surroundings.Count > 1 && _surroundings[^1].Token < 0;

            // At the end of the statement what is missing is missing, and nothing comes behind it.
            Edit best = default;
            bool isFound = false;
            if (!_hasMoreErrors && (_errors?.Count ?? 0) + _foundErrors.Count <= _maxErrors && error >= floor && !IsEndOfStatement(error))
            {
                int start = FindStatementStart(mark, error, floor);
                best = new Edit(EditKind.End, start, 0, []);
                isFound = start >= 0 || (CanAttempt(mark, error) && FindBestEdit(mark, error, floor, failedChecks, out best));
                if (_stackLow)
                {
                    return error;
                }
            }

            // An error behind the first one says nothing new if it is too close to the last correction, or if it only says
            // that a parenthesis is not closed that was missing from the beginning. The inserted one can have taken the
            // text's closing one from a group around it, so any group counts, also at the end of the statement.
            bool closes = best.Insert is [SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken, ..]
                || (!isFound && IsEndOfStatement(error) && _surroundings.Count > 1);
            if (!isFirst && error - corrected >= TokensBetweenErrors && !(closes && openGroups > 0) && !(!isFound && isInInsertedGroup))
            {
                _foundErrors.Add(error);
            }

            if (!isFound)
            {
                return error;
            }

            foreach (SyntaxKind inserted in best.Insert)
            {
                openGroups += inserted is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken ? 1
                    : inserted is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken ? -1 : 0;
            }

            _edits.Add(best);
            if (best.Kind == EditKind.End)
            {
                return best.At;
            }

            // Once more up to the next error. This also notes which words were taken for names there.
            Attempt next = Try(mark, mark.Token, _statementEnd);
            if (next.Fits || _stackLow)
            {
                return int.MaxValue;
            }

            if (next.IsTooDeep)
            {
                return next.Error;      // the last parse ends there too, and says why
            }

            floor = FloorBehind(best);
            corrected = FirstFrom(best.At);
            error = next.Error;
            failedChecks = next.FailedChecks;
        }
    }

    /// <summary>The first token that can be corrected behind a correction.</summary>
    private int FloorBehind(Edit edit) => FirstFrom(edit.At) + (edit.Insert.Length > 0 || edit.Kind == EditKind.AsName ? 1 : 0);

    /// <summary>
    /// Finds the correction of one error with which the parser gets furthest. Where no cheap one lets the statement fit, the
    /// best ones are also tried together with a second one behind them: in <c>SELECT 1 2 3</c> two commas are missing, and
    /// one alone helps no more than passing over the rest.
    /// </summary>
    /// <returns>Whether there is one that helps.</returns>
    private bool FindBestEdit(StatementMark mark, int error, int floor, int failedChecks, out Edit best)
    {
        if (Previous(error, floor) is >= 0 and int by && KindOf(by) == SyntaxKind.ByKeyword
            && Previous(by, floor) is >= 0 and int partition && KindOf(partition) == SyntaxKind.PartitionKeyword
            && Previous(partition, floor) is >= 0 and int over && KindOf(over) == SyntaxKind.OverKeyword)
        {
            // OVER PARTITION BY a: PARTITION was taken for the name of a window, and there is no other way to mean this.
            best = new Edit(EditKind.Tokens, partition, 0, s_open);
            return true;
        }

        best = default;
        int bestScore = 0;
        Candidate[] candidates = CollectCandidates(mark, error, floor);
        var partial = new List<(Edit Edit, int Cost, int Error)>();
        foreach (Candidate candidate in candidates)
        {
            if (FitsScore - candidate.Cost <= bestScore || !CanAttempt(mark, error))
            {
                break;
            }

            int score = Judge(mark, error, candidate.Edit, failedChecks, out Attempt attempt);
            if (_stackLow)
            {
                return false;
            }

            if (score > 0 && score - candidate.Cost > bestScore)
            {
                bestScore = score - candidate.Cost;
                best = candidate.Edit;
            }

            // In a list without commas every one of them is missing. To pass over the rest of it would fit at once.
            if (IsLikelyRepeated(error, candidate, attempt, out int progress))
            {
                int expected = FitsScore - RepetitionCost + Math.Min(progress, MostProgress) - candidate.Cost;
                if (expected > bestScore)
                {
                    bestScore = expected;
                    best = candidate.Edit;
                }
            }

            if (candidate.Edit.Kind != EditKind.End && !attempt.Fits && attempt.Error > error + candidate.Edit.Skip)
            {
                partial.Add((candidate.Edit, candidate.Cost, attempt.Error));
            }
        }

        if (bestScore >= FitsScore - CheapEdit)
        {
            return true;
        }

        // The furthest first; of those that get equally far the cheapest, and they are in this order already.
        foreach ((Edit first, int cost, int reached) in partial.OrderByDescending(static partial => partial.Error).DistinctBy(static partial => partial.Error).Take(MostPairs))
        {
            if (!CanAttempt(mark, error))
            {
                break;
            }

            _edits.Add(first);
            Attempt attempt = Try(mark, mark.Token, _statementEnd);      // notes the names again
            if (!_stackLow && !IsEndOfStatement(attempt.Error))
            {
                Debug.Assert(attempt.Error == reached || reached >= error + AttemptWindow || _hasDeepAttempt, "The same corrections lead to the same error.");
                foreach (Candidate second in CollectCandidates(mark, attempt.Error, FloorBehind(first)))
                {
                    int both = cost + second.Cost + PairCost;
                    if (FitsScore - both <= bestScore || !CanAttempt(mark, error))
                    {
                        break;
                    }

                    int score = Judge(mark, attempt.Error, second.Edit, failedChecks, out Attempt next);
                    if (_stackLow)
                    {
                        break;
                    }

                    if (score > 0 && !next.Fits && !IsEndOfStatement(next.Error))
                    {
                        score = 10 * Math.Min(next.Error - error, MostProgress);
                    }

                    if (score > 0 && score - both > bestScore)
                    {
                        bestScore = score - both;
                        best = first;
                    }
                }
            }

            TakeBackEdits(mark);
            _edits.RemoveAt(_edits.Count - 1);
            if (_stackLow)
            {
                return false;
            }
        }

        return bestScore > 0;
    }

    /// <summary>
    /// Whether the next error behind a correction looks like the same mistake once more. The correction must be a likely one,
    /// and it must not only skip something; then either it gets on, or the next error is at a token of the same kind.
    /// </summary>
    private bool IsLikelyRepeated(int error, Candidate candidate, Attempt attempt, out int progress)
    {
        Edit edit = candidate.Edit;
        progress = attempt.Error - error - edit.Skip;
        return candidate.Cost <= 14 && !attempt.Fits && attempt.Error > error && !IsEndOfStatement(attempt.Error)
            && (edit.Insert.Length > 0 || (edit.Kind == EditKind.AsName && attempt.Error > error + 1))
            && (progress > LeastProgress || edit.Kind == EditKind.AsName || IsSameKind(KindOf(error), KindOf(attempt.Error)));

        static bool IsSameKind(SyntaxKind first, SyntaxKind second) => first == second || (IsConstant(first) && IsConstant(second));
    }

    /// <summary>How far a correction leads: <see cref="FitsScore"/> if the statement fits then, 0 if it does not help.</summary>
    /// <param name="failedChecks">How many checks of actions fail before the error without it.</param>
    private int Judge(StatementMark mark, int error, Edit edit, int failedChecks, out Attempt attempt)
    {
        if (edit.Kind == EditKind.End)
        {
            int next = edit.At;
            attempt = Try(mark, next, Math.Min(_end, next + AttemptWindow), next);
            return attempt.Fits || (attempt.Error > next && IsStrongStart(attempt.Error)) ? FitsScore
                : attempt.Error - next >= 2 * LeastProgress ? 10 * Math.Min(attempt.Error - next, MostProgress)
                : 0;
        }

        _edits.Add(edit);
        attempt = Try(mark, mark.Token, Math.Min(_statementEnd, error + AttemptWindow), error);
        TakeBackEdits(mark);
        _edits.RemoveAt(_edits.Count - 1);
        int progress = attempt.Error - error - edit.Skip;

        // Whoever is still typing has not finished the statement. But if one of several tokens skipped was the last one,
        // what is missing there is missing because of that.
        bool isUnfinished = IsEndOfStatement(attempt.Error) && (edit.Skip == 0 ? attempt.Error > error : edit.Skip == 1 && attempt.Error > Math.Max(error, edit.At + 1));
        int score = attempt.Fits ? FitsScore
            : isUnfinished ? FitsScore - UnfinishedCost
            : progress >= LeastProgress ? 10 * Math.Min(progress, MostProgress)
            : 0;

        // A correction with which an action finds something to complain about is rarely what was meant.
        return attempt.FailedChecks > failedChecks ? Math.Max(score - FailedCheckCost, 0) : score;
    }

    // ---- What to try ----

    private static readonly SyntaxKind[] s_name = [SyntaxKind.IdentifierToken];
    private static readonly SyntaxKind[] s_comma = [SyntaxKind.CommaToken];
    private static readonly SyntaxKind[] s_and = [SyntaxKind.AndKeyword];
    private static readonly SyntaxKind[] s_equals = [SyntaxKind.EqualsToken];
    private static readonly SyntaxKind[] s_on = [SyntaxKind.OnKeyword];
    private static readonly SyntaxKind[] s_as = [SyntaxKind.AsKeyword];
    private static readonly SyntaxKind[] s_open = [SyntaxKind.OpenParenToken];
    private static readonly SyntaxKind[] s_by = [SyntaxKind.ByKeyword];
    private static readonly SyntaxKind[] s_join = [SyntaxKind.JoinKeyword];
    private static readonly SyntaxKind[] s_from = [SyntaxKind.FromKeyword];
    private static readonly SyntaxKind[] s_onCondition = [SyntaxKind.OnKeyword, SyntaxKind.IdentifierToken];
    private static readonly SyntaxKind[] s_colon = [SyntaxKind.ColonToken];
    private static readonly SyntaxKind[] s_string = [SyntaxKind.StringLiteralToken];
    private static readonly SyntaxKind[] s_where = [SyntaxKind.WhereKeyword];
    private static readonly SyntaxKind[] s_order = [SyntaxKind.OrderKeyword];
    private static readonly SyntaxKind[] s_group = [SyntaxKind.GroupKeyword];
    private static readonly SyntaxKind[] s_select = [SyntaxKind.SelectKeyword];
    private static readonly SyntaxKind[] s_case = [SyntaxKind.CaseKeyword];
    private static readonly SyntaxKind[] s_between = [SyntaxKind.BetweenKeyword];
    private static readonly SyntaxKind[] s_over = [SyntaxKind.OverKeyword];
    private static readonly SyntaxKind[] s_union = [SyntaxKind.UnionKeyword];
    private static readonly SyntaxKind[] s_when = [SyntaxKind.WhenKeyword];
    private static readonly SyntaxKind[] s_then = [SyntaxKind.ThenKeyword];
    private static readonly SyntaxKind[] s_endOfCase = [SyntaxKind.EndKeyword];

    /// <summary>An error and what stands around it.</summary>
    /// <param name="Token">The token of the error.</param>
    /// <param name="Before">The token before it, or −1 if that may not be corrected any more.</param>
    /// <param name="Second">The one before that, likewise.</param>
    /// <param name="Around">The innermost open group.</param>
    /// <param name="Unclosed">How many of the innermost open groups the text never closes.</param>
    /// <param name="Opener">What stands before the parenthesis of that group: the name of a function, IN, AND.</param>
    /// <param name="Clause">The keyword of the clause or condition that the error is in, also from inside of parentheses.</param>
    private readonly record struct ErrorPlace(
        int Token, SyntaxKind Kind, int Before, SyntaxKind BeforeKind, int Second, SyntaxKind SecondKind, Surroundings Around, int Unclosed, SyntaxKind Opener,
        SyntaxKind Clause)
    {
        /// <summary>Whether conditions stand here, and not a list of values inside of one.</summary>
        public bool IsCondition => Clause is SyntaxKind.OnKeyword or SyntaxKind.WhereKeyword or SyntaxKind.HavingKeyword
            && (Around.Token < 0 || Opener == Clause || Opener is SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.NotKeyword or SyntaxKind.OpenParenToken);
    }

    /// <summary>
    /// The corrections worth trying at an error, the cheapest first. The costs are set by hand;
    /// <c>RecoveryQualityTests</c> measures what they are good for.
    /// </summary>
    /// <param name="mark">Where the statement begins.</param>
    /// <param name="error">The error.</param>
    /// <param name="floor">The first token that may still be corrected.</param>
    private Candidate[] CollectCandidates(StatementMark mark, int error, int floor)
    {
        _candidates.Clear();
        int before = Previous(error, floor);
        int second = before < 0 ? -1 : Previous(before, floor);
        int unclosed = LookAround(mark.Token, error);
        Surroundings around = _surroundings[^1];
        int opener = around.Token > 0 ? Previous(around.Token, mark.Token) : -1;
        var place = new ErrorPlace(error, KindOf(error), before, KindOrNone(before), second, KindOrNone(second), around, unclosed, KindOrNone(opener), ClauseAround());

        // No statement begins with a name, but what the other modes parse does.
        bool isFirst = _mode == SqlParseMode.Default && error == FirstFrom(mark.Token);
        if (!isFirst)
        {
            AddMissingParts(place);
            AddMissingKeywords(place);
            AddUnfinished(place);
            AddMistaken(place);
        }
        else if (RankOfNextClause(error) == (int)Clause.From)
        {
            Insert(26, error, s_select);
        }

        AddTooMuch(place);
        AddMisread(mark, place, isFirst);

        // Those of one cost stay in the order in which they were added.
        return [.. _candidates.OrderBy(static candidate => candidate.Cost)];

        SyntaxKind KindOrNone(int token) => token < 0 ? SyntaxKind.None : KindOf(token);
    }

    /// <summary>A name or an operand is missing, a comma, an operator, or a parenthesis.</summary>
    private void AddMissingParts(in ErrorPlace place)
    {
        int error = place.Token;
        Insert(10, error, s_name);
        Insert(
            place.Clause is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword ? 40 : 10, error, s_comma);

        // In a condition a missing AND is likely, anywhere else it is not.
        Insert(place.IsCondition ? 8 : 26, error, s_and);
        Insert(26, error, s_equals);

        Insert(place.BeforeKind == SyntaxKind.OverKeyword ? 8 : 24, error, s_open);
        if (place.BeforeKind == SyntaxKind.ValuesKeyword
            || (place.Kind == SyntaxKind.CloseParenToken && place.BeforeKind == SyntaxKind.AsteriskToken && ParserKinds.IsColId(place.SecondKind)))
        {
            Insert(3, place.Before, s_open);        // FROM VALUES (1), (2)) AS t; count *)
        }

        if (_surroundings.Count > 1)
        {
            // If the text closes every group, its own parenthesis is too many then.
            SyntaxKind closer = place.Around.Closer;
            bool isClosed = !_surroundings.Exists(group => group.Token >= 0 && _tokens[group.Token].Aux < 0);
            Insert(place.Unclosed > 0 ? 8 : isClosed && place.Kind != SyntaxKind.AsKeyword ? 20 : 12, error, closer);
            Insert(18, error, SyntaxKind.IdentifierToken, closer);
            if (place.Unclosed > 1)
            {
                var all = new SyntaxKind[place.Unclosed];
                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = _surroundings[^(i + 1)].Closer;
                }

                Insert(10, error, all);
                Insert(20, error, [SyntaxKind.IdentifierToken, .. all]);
            }

            if (IsWord(place.BeforeKind))
            {
                Insert(15, place.Before, closer);
            }
        }

        // A word before the error was taken for something else: a name without AS, or the name behind a dot or AS.
        if (IsWord(place.BeforeKind))
        {
            // SELECT a max(b), SELECT a b + 1: the word begins the next element if what follows can only go on with it.
            bool goesOn = place.Kind is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken || InfixLevel(place.Kind, restricted: true) > 0
                || (place.Kind == SyntaxKind.OpenParenToken && _tokens[place.Before].End == _tokens[error].Start);
            Insert(
                place.BeforeKind == SyntaxKind.ByKeyword ? 23 : goesOn ? 8
                    : place.Kind == SyntaxKind.OpenParenToken ? 12
                    : place.Kind == SyntaxKind.StringLiteralToken ? 13 : 23,
                place.Before, s_comma);
            if (place.BeforeKind is not (SyntaxKind.IdentifierToken or SyntaxKind.CaseKeyword or SyntaxKind.NotKeyword or SyntaxKind.CastKeyword or SyntaxKind.ArrayKeyword))
            {
                Insert(IsTakenForName(place.Before) ? 4 : 12, place.Before, s_name);
            }
        }

        if (place.SecondKind != SyntaxKind.IdentifierToken && IsWord(place.SecondKind))
        {
            Insert(IsTakenForName(place.Second) ? 4 : 16, place.Second, s_name);
        }

        if (place.BeforeKind == SyntaxKind.AsKeyword)
        {
            Insert(4, error, s_name);
        }
        else if (place.BeforeKind == SyntaxKind.PathKeyword)
        {
            Insert(12, error, s_string);
        }
        else if (place.BeforeKind == SyntaxKind.OpenParenToken && place.Kind == SyntaxKind.CloseParenToken)
        {
            Insert(11, error, s_select);        // WITH a AS (), EXISTS ()
        }
    }

    /// <summary>A keyword is missing. Most of them only make sense at a certain place.</summary>
    private void AddMissingKeywords(in ErrorPlace place)
    {
        int error = place.Token;
        Surroundings around = place.Around;
        Insert(14, error, s_on);
        Insert(16, error, s_onCondition);
        Insert(14, error, s_as);
        if (place.BeforeKind == SyntaxKind.OpenParenToken)
        {
            Insert(14, place.Before, s_as);         // WITH a (SELECT 1)
        }
        else if (place.SecondKind == SyntaxKind.OpenParenToken)
        {
            Insert(16, place.Second, s_as);         // WITH a (INSERT INTO t ...)
        }

        switch (place.Opener)
        {
            case SyntaxKind.ExtractKeyword or SyntaxKind.TrimKeyword:
                Insert(6, error, s_from);
                break;
            case SyntaxKind.JsonObjectKeyword or SyntaxKind.JsonObjectaggKeyword:
                Insert(6, error, s_colon);
                break;
            case SyntaxKind.FilterKeyword:
                Insert(6, error, s_where);
                break;
        }

        // A query where it needs parentheses, a = SELECT 1. Behind a complete operand it is the next one.
        if (BeginsSelect(place.Kind) && place.Kind != SyntaxKind.OpenParenToken && !IsOperandEnd(place.BeforeKind)
            && place.BeforeKind is not (SyntaxKind.None or SyntaxKind.OpenParenToken or SyntaxKind.CommaToken or SyntaxKind.AllKeyword))
        {
            Insert(6, error, s_open);
        }

        if (place.Kind == SyntaxKind.SelectKeyword && around.Token > 0 && around.HasQuery && IsFirstOfLine(error))
        {
            Insert(9, error, s_union);              // the two parts of a recursive query
        }

        if (place.Kind == SyntaxKind.OpenParenToken && place.BeforeKind == SyntaxKind.CloseParenToken
            && KindOf(FirstFrom(error + 1)) is SyntaxKind.PartitionKeyword or SyntaxKind.OrderKeyword)
        {
            Insert(6, error, s_over);               // rank() (ORDER BY a)
        }

        if (place.Kind == SyntaxKind.WhereKeyword && place.BeforeKind == SyntaxKind.FilterKeyword)
        {
            Insert(3, error, s_open);
        }

        if (place.Kind == SyntaxKind.AndKeyword && place.Second > 0
            && KindOf(LastBefore(place.Second)) is SyntaxKind.RowsKeyword or SyntaxKind.RangeKeyword or SyntaxKind.GroupsKeyword)
        {
            Insert(4, place.Second, s_between);     // OVER (ROWS 1 PRECEDING AND 1 FOLLOWING)
        }

        if (around.HasQuery && !around.HasFrom)
        {
            // SELECT a t WHERE x: what comes next says whether the FROM is missing.
            bool isMissing = !around.HasWhere && RankOfNextClause(error) > (int)Clause.From;
            Insert(isMissing ? 8 : 20, error, s_from);
            if (IsWord(place.BeforeKind))
            {
                Insert(isMissing ? 9 : 24, place.Before, s_from);
            }
        }

        if (around.HasFrom && !around.HasWhere)
        {
            Insert(17, error, s_where);
            Insert(19, error, s_join);
        }

        switch (place.BeforeKind)
        {
            case SyntaxKind.GroupKeyword or SyntaxKind.OrderKeyword or SyntaxKind.PartitionKeyword:
                Insert(6, error, s_by);
                break;
            case SyntaxKind.ByKeyword:
                Insert(8, place.Before, s_order);
                Insert(9, place.Before, s_group);
                break;
            case SyntaxKind.LeftKeyword or SyntaxKind.RightKeyword or SyntaxKind.FullKeyword or SyntaxKind.InnerKeyword or SyntaxKind.OuterKeyword
                or SyntaxKind.CrossKeyword or SyntaxKind.NaturalKeyword:
                Insert(6, error, s_join);
                break;
            case SyntaxKind.CloseParenToken or SyntaxKind.OpenParenToken or SyntaxKind.UnionKeyword or SyntaxKind.AllKeyword or SyntaxKind.ExceptKeyword
                or SyntaxKind.IntersectKeyword when RankOfNextClause(error) >= 0:
                Insert(16, error, s_select);
                break;
        }

        switch (place.Kind)
        {
            case SyntaxKind.ByKeyword:
                Insert(8, error, s_order);
                Insert(9, error, s_group);
                break;
            case SyntaxKind.WhenKeyword:
                Insert(12, error, s_case);
                break;
        }

        if (around.Cases > 0)
        {
            Insert(16, error, s_endOfCase);
            Insert(16, error, s_when);
            Insert(16, error, s_then);
        }
    }

    /// <summary>One or a few tokens are too many, or one stands in the place of a name.</summary>
    /// <remarks>
    /// A clause in the wrong place is a clause all the same: only its keyword or its first tokens are never skipped, or what
    /// is left of it would become a part of the clause before it. The rules of Parser.Recovery.cs pass over all of it.
    /// </remarks>
    private void AddTooMuch(in ErrorPlace place)
    {
        int cost = 0;
        int token = place.Token;
        for (int count = 1; count <= 4 && !IsEndOfStatement(token) && !IsStrongStart(token); count++)
        {
            // The same token twice, SELECT a FROM FROM t, is one mistake. Behind two commas or parentheses something is missing.
            bool isDouble = count == 1 && place.Kind == place.BeforeKind
                && place.Kind is not (SyntaxKind.CommaToken or SyntaxKind.OpenParenToken or SyntaxKind.CloseParenToken)
                && TextOf(token).Equals(TextOf(place.Before), StringComparison.OrdinalIgnoreCase);
            if (!isDouble && BeginsClause(place, token, count == 1))
            {
                break;
            }

            cost += isDouble ? 5 : SkipCost(token) + (count > 1 ? 2 : 0);
            int next = FirstFrom(token + 1);
            Skip(cost + JoinCost(place.BeforeKind, KindOf(next)), place.Token, count);
            if (count == 1 && place.Before >= 0)
            {
                Skip(cost + SkipCost(place.Before) + 8 + JoinCost(place.SecondKind, KindOf(next)), place.Before, 2);
            }

            token = next;
        }

        if (place.Before >= 0)
        {
            Skip(SkipCost(place.Before) + 5, place.Before, 1);
            if (SkipCost(place.Token) < 40 && !(RankOf(place.Kind) >= 0 && place.Around.HasQuery))
            {
                Replace(SkipCost(place.Token) + 6, place.Token, SyntaxKind.IdentifierToken);       // SELECT a AS 5
            }
        }

        if (place.SecondKind == SyntaxKind.CommaToken)
        {
            Skip(20, place.Second, 1);
        }
        else if (place.SecondKind == SyntaxKind.OpenParenToken && place.Unclosed > 0)
        {
            Skip(12, place.Second, 1);              // FROM (t WHERE a
        }
    }

    /// <summary>
    /// Whether a token begins a clause of the query around the error, so that it may not be skipped alone. The keyword is
    /// only too many if nothing was complete before it and its clause is there already, WHERE a = 1 AND WHERE.
    /// </summary>
    private bool BeginsClause(in ErrorPlace place, int token, bool isError)
    {
        SyntaxKind kind = KindOf(token);
        if (RankOf(kind) < 0 || !(place.Around.HasQuery || place.Around.Token < 0))
        {
            return false;
        }

        SyntaxKind next = KindOf(FirstFrom(token + 1));
        bool isThere = kind switch
        {
            SyntaxKind.FromKeyword => place.Around.HasFrom,
            SyntaxKind.WhereKeyword => place.Around.HasWhere,
            _ => next != SyntaxKind.ByKeyword,
        };
        return !(isError && isThere && !IsOperandEnd(place.BeforeKind)) && next is not (SyntaxKind.CommaToken or SyntaxKind.CloseParenToken);
    }

    /// <summary>
    /// What it costs in addition if the tokens on both sides of skipped ones become one name, call or literal: nobody wrote
    /// that. Without the WHERE between them, <c>ORDER BY a WHERE (b)</c> is a call.
    /// </summary>
    private static int JoinCost(SyntaxKind before, SyntaxKind next)
    {
        bool isJoined = next switch
        {
            SyntaxKind.DotToken or SyntaxKind.OpenBracketToken => IsWord(before) || before is SyntaxKind.CloseBracketToken or SyntaxKind.CloseParenToken,
            SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken => ParserKinds.IsColId(before) && before != SyntaxKind.ValuesKeyword,
            _ => false,
        };
        return isJoined ? 20 : 0;
    }

    /// <summary>Whether an operand can end with a token.</summary>
    private static bool IsOperandEnd(SyntaxKind kind) => ParserKinds.IsColId(kind) || IsConstant(kind)
        || kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken or SyntaxKind.AsteriskToken or SyntaxKind.EndKeyword or SyntaxKind.NullKeyword
            or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.AscKeyword or SyntaxKind.DescKeyword;

    /// <summary>
    /// A construct has only begun, and a clause, a comma or a parenthesis follows: what it needs is missing as a whole. That
    /// is the usual state while somebody types into a query.
    /// </summary>
    private void AddUnfinished(in ErrorPlace place)
    {
        int error = place.Token;
        if (RankOf(place.Kind) < 0 && place.Kind is not (SyntaxKind.CloseParenToken or SyntaxKind.CommaToken))
        {
            return;
        }

        const SyntaxKind Name = SyntaxKind.IdentifierToken;
        switch (place.BeforeKind)
        {
            case SyntaxKind.JoinKeyword:
                Insert(8, error, Name, SyntaxKind.OnKeyword, Name);
                break;
            case SyntaxKind.LeftKeyword or SyntaxKind.RightKeyword or SyntaxKind.FullKeyword or SyntaxKind.InnerKeyword or SyntaxKind.OuterKeyword:
                Insert(8, error, SyntaxKind.JoinKeyword, Name, SyntaxKind.OnKeyword, Name);
                break;
            case SyntaxKind.CrossKeyword or SyntaxKind.NaturalKeyword:
                Insert(8, error, SyntaxKind.JoinKeyword, Name);
                break;
            case SyntaxKind.GroupKeyword or SyntaxKind.OrderKeyword or SyntaxKind.PartitionKeyword when place.Kind != SyntaxKind.CommaToken:
                Insert(8, error, SyntaxKind.ByKeyword, Name);
                if (place.Unclosed > 0)
                {
                    Insert(9, error, SyntaxKind.ByKeyword, Name, place.Around.Closer);
                }

                break;
            case SyntaxKind.FilterKeyword:
                Insert(8, error, SyntaxKind.OpenParenToken, SyntaxKind.WhereKeyword, Name, SyntaxKind.CloseParenToken);
                break;
            case SyntaxKind.CaseKeyword:
                Insert(6, error, SyntaxKind.WhenKeyword, Name, SyntaxKind.ThenKeyword, Name, SyntaxKind.EndKeyword);
                break;
            case SyntaxKind.ThenKeyword or SyntaxKind.ElseKeyword when place.Around.Cases > 0:
                Insert(8, error, Name, SyntaxKind.EndKeyword);
                break;
            case SyntaxKind.WhenKeyword when place.Around.Cases > 0:
                Insert(8, error, Name, SyntaxKind.ThenKeyword, Name, SyntaxKind.EndKeyword);
                break;
            case SyntaxKind.BetweenKeyword:
                Insert(8, error, Name, SyntaxKind.AndKeyword, Name);
                break;
            case SyntaxKind.IsKeyword or SyntaxKind.NotKeyword:
                Insert(8, error, SyntaxKind.NullKeyword);
                break;
            case SyntaxKind.OpenParenToken when place.Unclosed > 0:
                Insert(9, error, Name, place.Around.Closer);
                break;
        }
    }

    /// <summary>One token stands where another one belongs.</summary>
    private void AddMistaken(in ErrorPlace place)
    {
        int error = place.Token;
        SyntaxKind next = KindOf(FirstFrom(error + 1));
        bool isBehindOperand = IsOperandEnd(place.BeforeKind);
        switch (place.Kind)
        {
            case SyntaxKind.CommaToken when place.Opener == SyntaxKind.CastKeyword:
                Replace(5, error, SyntaxKind.AsKeyword);            // CAST(a, int)
                break;
            case SyntaxKind.CommaToken when place.Opener == SyntaxKind.ExtractKeyword:
                Replace(5, error, SyntaxKind.FromKeyword);          // EXTRACT(year, a)
                break;
            case SyntaxKind.CommaToken when place.IsCondition:
                Replace(9, error, SyntaxKind.AndKeyword);           // WHERE a = 1, b = 2
                break;
            case SyntaxKind.WhereKeyword when place.Clause == SyntaxKind.WhereKeyword && place.Around.HasWhere && isBehindOperand:
                Replace(6, error, SyntaxKind.AndKeyword);           // WHERE a = 1 WHERE b = 2
                break;
            case SyntaxKind.AndKeyword or SyntaxKind.OnKeyword when place.Clause == SyntaxKind.FromKeyword && place.Around is { HasFrom: true, HasWhere: false }:
                Replace(8, error, SyntaxKind.WhereKeyword);         // FROM t AND a = 1
                break;
            case SyntaxKind.ColonToken when place.BeforeKind == SyntaxKind.StringLiteralToken && place.Around.Closer == SyntaxKind.CloseParenToken:
                Replace(7, error, SyntaxKind.CommaToken);           // json_build_object('a': a)
                break;
            case SyntaxKind.ColonToken when isBehindOperand && IsWord(next) && place.Around.Closer != SyntaxKind.CloseBracketToken:
                Replace(6, error, SyntaxKind.ColonColonToken);      // a:int
                break;
            case SyntaxKind.EqualsGreaterToken or SyntaxKind.ColonEqualsToken when place.IsCondition:
                Replace(6, error, SyntaxKind.EqualsToken);
                break;
            case SyntaxKind.DotDotToken:
                Replace(4, error, SyntaxKind.DotToken);
                break;
            case SyntaxKind.IdentifierToken when place.IsCondition && isBehindOperand && next is SyntaxKind.StringLiteralToken or SyntaxKind.NullKeyword:
                Replace(7, error, SyntaxKind.EqualsToken);          // a REGEXP 'x': some operator, and not a type
                break;
        }

        if (place.BeforeKind == SyntaxKind.IsKeyword && IsConstant(place.Kind))
        {
            Replace(5, place.Before, SyntaxKind.EqualsToken);       // a IS 'x'
        }
    }

    /// <summary>A word is misspelled, or it is reserved and meant as a name, or it begins another statement.</summary>
    private void AddMisread(StatementMark mark, in ErrorPlace place, bool isFirst)
    {
        AddMisspelled(place.Token, isFirst);
        AddMisspelled(place.Before, false);
        AddMisspelled(place.Second, false);
        AddMisspelledShort(place);
        if (place.Kind == SyntaxKind.NotKeyword)
        {
            AddMisspelled(FirstFrom(place.Token + 1), false);       // a NOT LKE b: PostgreSQL finds nothing for NOT to do
        }
        if (!isFirst && CanBeMeantAsName(place.Kind))
        {
            // LIMIT 5 is the clause, and in ORDER BY DESC the column is missing. In SELECT order, limit both are names.
            SyntaxKind next = KindOf(FirstFrom(place.Token + 1));
            bool isName = next is SyntaxKind.CommaToken or SyntaxKind.DotToken or SyntaxKind.CloseParenToken or SyntaxKind.AsKeyword or SyntaxKind.AscKeyword
                    or SyntaxKind.DescKeyword or SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken
                || RankOf(next) >= 0 || (next != SyntaxKind.OperatorToken && InfixLevel(next, restricted: false) > 0);
            bool isKeyword = (RankOf(place.Kind) >= 0 && !isName)
                || (place.Kind is SyntaxKind.AscKeyword or SyntaxKind.DescKeyword && place.Clause == SyntaxKind.OrderKeyword);
            Add(isKeyword ? 27 : 9, new Edit(EditKind.AsName, place.Token, 0, []));
        }

        if (place.Before > FirstFrom(mark.Token) && CanBeMeantAsName(place.BeforeKind))
        {
            bool isName = place.Kind is SyntaxKind.CommaToken or SyntaxKind.DotToken or SyntaxKind.EqualsToken;
            bool goesOn = place.Kind is SyntaxKind.DotToken or SyntaxKind.OpenParenToken;
            Add(RankOf(place.BeforeKind) >= 0 && !isName ? 27 : goesOn || RankOf(place.BeforeKind) >= 0 ? 8 : 17, new Edit(EditKind.AsName, place.Before, 0, []));
        }

        if (place.Kind is SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword || InfixLevel(place.Kind, restricted: false) > 0)
        {
            Add(5, new Edit(EditKind.Allow, place.Token, 0, []));
        }

        if (_mode != SqlParseMode.Default)
        {
            return;
        }

        // FindStatementStart has decided about the words that only begin statements. These can be names as well, or they
        // stand in the middle of a line.
        foreach (int start in (ReadOnlySpan<int>)[place.Second, place.Before, place.Token])
        {
            if (start > mark.Token && BeginsStatement(start) && !IsInGroup(mark.Token, start))
            {
                // Behind an operator or a comma the statement before it would not be complete.
                SyntaxKind last = Previous(start, mark.Token) is >= 0 and int previous ? KindOf(previous) : SyntaxKind.None;
                bool isComplete = IsWord(last) || IsConstant(last) || last is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken or SyntaxKind.AsteriskToken;
                Add((IsFirstOfLine(start) ? 14 : 24) + (isComplete ? 0 : 12), new Edit(EditKind.End, start, 0, []));
            }
        }
    }

    private void Add(int cost, Edit edit) => _candidates.Add(new Candidate(cost, edit));

    private void Insert(int cost, int at, params SyntaxKind[] kinds) => Add(cost, new Edit(EditKind.Tokens, at, 0, kinds));

    private void Skip(int cost, int at, int count) => Add(cost, new Edit(EditKind.Tokens, at, count, []));

    private void Replace(int cost, int at, SyntaxKind kind) => Add(cost, new Edit(EditKind.Tokens, at, 1, [kind]));

    /// <summary>
    /// Whether a reserved word stands where a name is missing, with a blank before it: <c>SELECT c. FROM t</c>, and the same
    /// behind AS.
    /// </summary>
    private bool IsTakenForName(int token) =>
        !ParserKinds.IsColId(KindOf(token)) && token > 0 && _tokens[token - 1].End < _tokens[token].Start
        && _tokens[token - 1].Kind is SyntaxKind.DotToken or SyntaxKind.AsKeyword;

    private bool IsEndOfStatement(int token) => token == _statementEnd || KindOf(token) is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken;

    private ReadOnlySpan<char> TextOf(int token) => _lexed.Text.AsSpan(_tokens[token].Start, _tokens[token].Length);

    private static bool IsWord(SyntaxKind kind) => kind == SyntaxKind.IdentifierToken || SyntaxFacts.IsKeyword(kind);

    /// <summary>What it costs to pass over a token: the more it says, the more.</summary>
    private int SkipCost(int token)
    {
        SyntaxKind kind = KindOf(token);
        return kind switch
        {
            SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken => _tokens[token].Aux < 0 ? 4 : 60,
            SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken => _tokens[token].Aux < 0 ? 9 : 30,
            SyntaxKind.CommaToken => 11,
            SyntaxKind.IdentifierToken => 22,
            _ when IsConstant(kind) => 22,
            _ when RankOf(kind) >= 0 => 34,
            _ when SyntaxFacts.IsKeyword(kind) => 26,
            _ => 13,
        };
    }

    /// <summary>
    /// Whether a word is reserved, so that it cannot be a name without quotes, and somebody could have meant it as one:
    /// <c>FROM order</c>, <c>SELECT user, desc</c>. The words that hold every query together are not meant as names.
    /// </summary>
    private static bool CanBeMeantAsName(SyntaxKind kind) =>
        SyntaxFacts.IsKeyword(kind) && !ParserKinds.IsColId(kind)
        && kind is not (SyntaxKind.SelectKeyword or SyntaxKind.FromKeyword or SyntaxKind.WhereKeyword or SyntaxKind.HavingKeyword or SyntaxKind.IntoKeyword
            or SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword or SyntaxKind.OnKeyword or SyntaxKind.AndKeyword
            or SyntaxKind.OrKeyword or SyntaxKind.NotKeyword or SyntaxKind.InKeyword or SyntaxKind.AsKeyword or SyntaxKind.CaseKeyword
            or SyntaxKind.WhenKeyword or SyntaxKind.ThenKeyword or SyntaxKind.ElseKeyword or SyntaxKind.WithKeyword or SyntaxKind.JoinKeyword
            or SyntaxKind.LeftKeyword or SyntaxKind.RightKeyword or SyntaxKind.FullKeyword or SyntaxKind.InnerKeyword or SyntaxKind.CrossKeyword
            or SyntaxKind.NaturalKeyword or SyntaxKind.UsingKeyword or SyntaxKind.LateralKeyword or SyntaxKind.DistinctKeyword or SyntaxKind.AnyKeyword
            or SyntaxKind.SomeKeyword or SyntaxKind.ArrayKeyword or SyntaxKind.CastKeyword);

    /// <summary>The keyword of the clause or condition that the error is in, also from inside of parentheses.</summary>
    private SyntaxKind ClauseAround()
    {
        for (int i = _surroundings.Count - 1; i >= 0; i--)
        {
            if (_surroundings[i].Clause != SyntaxKind.None)
            {
                return _surroundings[i].Clause;
            }
        }

        return SyntaxKind.None;
    }

    private static bool IsConstant(SyntaxKind kind) => kind != SyntaxKind.IdentifierToken && IsIdentifierOrConstant(kind);

    /// <summary>The token before another one, or −1 if it is before the first one that may be corrected.</summary>
    private int Previous(int token, int floor)
    {
        do
        {
            token--;
        }
        while (token >= floor && (_tokens[token].Flags & PassedOver) != 0);
        return token >= floor ? token : -1;
    }

    /// <summary>What the innermost open group holds before the error, or the statement outside of all groups.</summary>
    /// <param name="Token">The parenthesis or bracket that opens it; −1 for an inserted one and for the statement.</param>
    /// <param name="Closer">The kind of the token that closes it.</param>
    /// <param name="Clause">The keyword that the current clause or condition began with.</param>
    /// <param name="HasQuery">Whether a SELECT stands in it.</param>
    /// <param name="HasFrom">Whether its query has a FROM clause already.</param>
    /// <param name="HasWhere">Whether it has a WHERE clause or a later one.</param>
    /// <param name="Cases">The number of CASE without an END.</param>
    private record struct Surroundings(int Token, SyntaxKind Closer, SyntaxKind Clause, bool HasQuery, bool HasFrom, bool HasWhere, int Cases);

    private List<Surroundings> _surroundings = null!;

    /// <summary>Fills <see cref="_surroundings"/> with the groups that are open at a token, the innermost last.</summary>
    /// <returns>How many of the innermost ones the text never closes.</returns>
    private int LookAround(int first, int token)
    {
        _surroundings.Clear();
        _surroundings.Add(new Surroundings(-1, SyntaxKind.None, SyntaxKind.None, false, false, false, 0));
        int edit = 0;
        for (int i = first; i <= token; i++)
        {
            for (; edit < _edits.Count && FirstFrom(_edits[edit].At) <= i; edit++)
            {
                foreach (SyntaxKind kind in _edits[edit].Insert)
                {
                    Count(-1, kind);
                }
            }

            if (i < token && (_tokens[i].Flags & PassedOver) == 0)
            {
                Count(i, (_tokens[i].Flags & TokenFlags.AsName) != 0 ? SyntaxKind.IdentifierToken : KindOf(i));
            }
        }

        int unclosed = 0;
        while (unclosed < _surroundings.Count - 1 && _surroundings[^(unclosed + 1)].Token is int open && (open < 0 || _tokens[open].Aux < 0))
        {
            unclosed++;
        }

        return unclosed;

        void Count(int index, SyntaxKind kind)
        {
            Surroundings group = _surroundings[^1];
            switch (kind)
            {
                case SyntaxKind.OpenParenToken:
                    _surroundings.Add(new Surroundings(index, SyntaxKind.CloseParenToken, SyntaxKind.None, false, false, false, 0));
                    return;
                case SyntaxKind.OpenBracketToken:
                    _surroundings.Add(new Surroundings(index, SyntaxKind.CloseBracketToken, SyntaxKind.None, false, false, false, 0));
                    return;
                case SyntaxKind.CloseParenToken:
                case SyntaxKind.CloseBracketToken:
                    if (group.Closer == kind)
                    {
                        _surroundings.RemoveAt(_surroundings.Count - 1);
                    }

                    return;
                case SyntaxKind.CaseKeyword:
                    group.Cases++;
                    break;
                case SyntaxKind.EndKeyword when group.Cases > 0:
                    group.Cases--;
                    break;
                case SyntaxKind.SelectKeyword:
                    group = group with { Clause = kind, HasQuery = true, HasFrom = false, HasWhere = false };
                    break;
                case SyntaxKind.FromKeyword when group.HasQuery:
                    group = group with { Clause = kind, HasFrom = true };
                    break;
                case SyntaxKind.JoinKeyword:
                    group.Clause = SyntaxKind.FromKeyword;
                    break;
                case SyntaxKind.OnKeyword:
                    group.Clause = kind;
                    break;
                default:
                    if (RankOf(kind) > (int)Clause.From)
                    {
                        group = group with { Clause = kind, HasWhere = true };
                    }

                    break;
            }

            _surroundings[^1] = group;
        }
    }

    /// <summary>
    /// The first clause keyword behind an error, in the same group, up to the end of the statement and not farther than an
    /// attempt looks.
    /// </summary>
    private int RankOfNextClause(int error)
    {
        int end = Math.Min(_end, error + AttemptWindow);
        for (int token = error; token < end; token = Behind(token))
        {
            SyntaxKind kind = KindOf(token);
            if (kind is SyntaxKind.SemicolonToken or SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
            {
                break;
            }

            if (RankOf(kind) >= 0)
            {
                return RankOf(kind);
            }
        }

        return -1;
    }

    /// <summary>Whether a correction lets the current token stand where the grammar refuses it.</summary>
    private bool IsAllowed()
    {
        foreach (Edit edit in _edits)
        {
            if (edit.Kind == EditKind.Allow && edit.At == _pos)
            {
                return true;
            }
        }

        return false;
    }

    // ---- Misspelled words ----

    /// <summary>The words that hold a query together.</summary>
    private static readonly (string Text, SyntaxKind Kind)[] s_spelling =
    [
        ("select", SyntaxKind.SelectKeyword), ("from", SyntaxKind.FromKeyword), ("where", SyntaxKind.WhereKeyword), ("group", SyntaxKind.GroupKeyword),
        ("not", SyntaxKind.NotKeyword),
        ("order", SyntaxKind.OrderKeyword), ("having", SyntaxKind.HavingKeyword), ("limit", SyntaxKind.LimitKeyword), ("offset", SyntaxKind.OffsetKeyword),
        ("join", SyntaxKind.JoinKeyword), ("left", SyntaxKind.LeftKeyword), ("right", SyntaxKind.RightKeyword), ("inner", SyntaxKind.InnerKeyword),
        ("outer", SyntaxKind.OuterKeyword), ("cross", SyntaxKind.CrossKeyword), ("natural", SyntaxKind.NaturalKeyword), ("on", SyntaxKind.OnKeyword),
        ("using", SyntaxKind.UsingKeyword), ("union", SyntaxKind.UnionKeyword), ("intersect", SyntaxKind.IntersectKeyword),
        ("except", SyntaxKind.ExceptKeyword), ("all", SyntaxKind.AllKeyword), ("distinct", SyntaxKind.DistinctKeyword), ("as", SyntaxKind.AsKeyword),
        ("by", SyntaxKind.ByKeyword), ("and", SyntaxKind.AndKeyword), ("or", SyntaxKind.OrKeyword), ("in", SyntaxKind.InKeyword),
        ("is", SyntaxKind.IsKeyword), ("null", SyntaxKind.NullKeyword), ("like", SyntaxKind.LikeKeyword), ("between", SyntaxKind.BetweenKeyword),
        ("case", SyntaxKind.CaseKeyword), ("when", SyntaxKind.WhenKeyword), ("then", SyntaxKind.ThenKeyword), ("else", SyntaxKind.ElseKeyword),
        ("end", SyntaxKind.EndKeyword), ("values", SyntaxKind.ValuesKeyword), ("with", SyntaxKind.WithKeyword), ("into", SyntaxKind.IntoKeyword),
        ("over", SyntaxKind.OverKeyword), ("partition", SyntaxKind.PartitionKeyword), ("window", SyntaxKind.WindowKeyword),
        ("exists", SyntaxKind.ExistsKeyword), ("cast", SyntaxKind.CastKeyword), ("desc", SyntaxKind.DescKeyword), ("asc", SyntaxKind.AscKeyword),
        ("lateral", SyntaxKind.LateralKeyword), ("filter", SyntaxKind.FilterKeyword), ("for", SyntaxKind.ForKeyword), ("locked", SyntaxKind.LockedKeyword),
    ];

    private static readonly (string Text, SyntaxKind Kind)[] s_statementSpelling =
    [
        ("select", SyntaxKind.SelectKeyword), ("with", SyntaxKind.WithKeyword), ("values", SyntaxKind.ValuesKeyword), ("insert", SyntaxKind.InsertKeyword),
        ("update", SyntaxKind.UpdateKeyword), ("delete", SyntaxKind.DeleteKeyword), ("create", SyntaxKind.CreateKeyword), ("alter", SyntaxKind.AlterKeyword),
        ("drop", SyntaxKind.DropKeyword), ("grant", SyntaxKind.GrantKeyword), ("revoke", SyntaxKind.RevokeKeyword), ("merge", SyntaxKind.MergeKeyword),
        ("truncate", SyntaxKind.TruncateKeyword), ("explain", SyntaxKind.ExplainKeyword), ("begin", SyntaxKind.BeginKeyword),
        ("commit", SyntaxKind.CommitKeyword), ("rollback", SyntaxKind.RollbackKeyword),
    ];

    /// <summary>Adds the keywords that a word can be meant for.</summary>
    private void AddMisspelled(int token, bool isFirst)
    {
        if (token < 0 || _tokens[token].Kind != SyntaxKind.IdentifierToken || _tokens[token].Length is < 2 or > 10)
        {
            return;
        }

        ReadOnlySpan<char> word = TextOf(token);
        foreach ((string text, SyntaxKind kind) in isFirst ? s_statementSpelling : s_spelling)
        {
            if (IsMisspelled(word, text))
            {
                Replace(text.Length > 3 ? 5 : 9, token, kind);
            }
        }
    }

    /// <summary>
    /// Words that are a mistake only where they stand: GROUPBY as one word, the two letters behind ORDER, and what stands for
    /// AND between two conditions, where no name can be.
    /// </summary>
    private void AddMisspelledShort(in ErrorPlace place)
    {
        foreach (int token in (ReadOnlySpan<int>)[place.Before, place.Token])
        {
            if (token < 0 || KindOf(token) != SyntaxKind.IdentifierToken)
            {
                continue;
            }

            ReadOnlySpan<char> word = TextOf(token);
            bool isGroup = word.Equals("groupby", StringComparison.OrdinalIgnoreCase);
            if (isGroup || word.Equals("orderby", StringComparison.OrdinalIgnoreCase))
            {
                Add(4, new Edit(EditKind.Tokens, token, 1, [isGroup ? SyntaxKind.GroupKeyword : SyntaxKind.OrderKeyword, SyntaxKind.ByKeyword]));
            }
        }

        if (place.Kind != SyntaxKind.IdentifierToken)
        {
            return;
        }

        ReadOnlySpan<char> text = TextOf(place.Token);
        if (text.Length <= 3 && place.BeforeKind is SyntaxKind.OrderKeyword or SyntaxKind.GroupKeyword or SyntaxKind.PartitionKeyword)
        {
            Replace(5, place.Token, SyntaxKind.ByKeyword);
        }

        if (text.Length is >= 2 and <= 4 && place.IsCondition && IsOneLetterOff(text, "and"))
        {
            Replace(6, place.Token, SyntaxKind.AndKeyword);
        }
    }

    /// <summary>
    /// Whether a word is a keyword with one mistake: two neighbours exchanged, or in a keyword of at least four letters one
    /// letter too many, missing or wrong.
    /// </summary>
    internal static bool IsMisspelled(ReadOnlySpan<char> word, ReadOnlySpan<char> keyword)
    {
        int same = CommonLength(word, keyword);
        ReadOnlySpan<char> wordRest = word[same..];
        ReadOnlySpan<char> keywordRest = keyword[same..];
        bool isSwapped = wordRest.Length >= 2 && wordRest.Length == keywordRest.Length && char.ToLowerInvariant(wordRest[0]) == keywordRest[1]
            && char.ToLowerInvariant(wordRest[1]) == keywordRest[0] && wordRest[2..].Equals(keywordRest[2..], StringComparison.OrdinalIgnoreCase);
        return isSwapped || (keyword.Length > 3 && IsOneLetterOff(word, keyword));
    }

    /// <summary>Whether a word has one letter too many, one is missing, or one is wrong.</summary>
    private static bool IsOneLetterOff(ReadOnlySpan<char> word, ReadOnlySpan<char> keyword)
    {
        int same = CommonLength(word, keyword);
        ReadOnlySpan<char> wordRest = word[same..];
        ReadOnlySpan<char> keywordRest = keyword[same..];
        return (word.Length - keyword.Length) switch
        {
            0 => wordRest.Length > 0 && wordRest[1..].Equals(keywordRest[1..], StringComparison.OrdinalIgnoreCase),
            1 => wordRest[1..].Equals(keywordRest, StringComparison.OrdinalIgnoreCase),
            -1 => wordRest.Equals(keywordRest[1..], StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static int CommonLength(ReadOnlySpan<char> word, ReadOnlySpan<char> keyword)
    {
        int same = 0;
        while (same < word.Length && same < keyword.Length && char.ToLowerInvariant(word[same]) == keyword[same])
        {
            same++;
        }

        return same;
    }

    // ---- Where another statement begins ----

    /// <summary>What stands behind ALTER and DROP where they begin a statement. In ALTER TABLE it is COLUMN, CONSTRAINT or a name.</summary>
    private static readonly KindSet s_objectTypes = new(
        SyntaxKind.AccessKeyword, SyntaxKind.AggregateKeyword, SyntaxKind.CastKeyword, SyntaxKind.CollationKeyword, SyntaxKind.ConversionKeyword,
        SyntaxKind.DatabaseKeyword, SyntaxKind.DomainKeyword, SyntaxKind.EventKeyword, SyntaxKind.ExtensionKeyword, SyntaxKind.ForeignKeyword,
        SyntaxKind.FunctionKeyword, SyntaxKind.GroupKeyword, SyntaxKind.IndexKeyword, SyntaxKind.LanguageKeyword, SyntaxKind.LargeKeyword,
        SyntaxKind.MaterializedKeyword, SyntaxKind.OperatorKeyword, SyntaxKind.OwnedKeyword, SyntaxKind.PolicyKeyword, SyntaxKind.ProceduralKeyword,
        SyntaxKind.ProcedureKeyword, SyntaxKind.PublicationKeyword, SyntaxKind.RoleKeyword, SyntaxKind.RoutineKeyword,
        SyntaxKind.RuleKeyword, SyntaxKind.SchemaKeyword, SyntaxKind.SequenceKeyword, SyntaxKind.ServerKeyword, SyntaxKind.StatisticsKeyword,
        SyntaxKind.SubscriptionKeyword, SyntaxKind.SystemKeyword, SyntaxKind.TableKeyword, SyntaxKind.TablespaceKeyword, SyntaxKind.TextKeyword,
        SyntaxKind.TransformKeyword, SyntaxKind.TriggerKeyword, SyntaxKind.TypeKeyword, SyntaxKind.UserKeyword, SyntaxKind.ViewKeyword);

    /// <summary>
    /// Whether a word begins a statement at the start of a line, and is one that hardly anybody uses as a name. Nothing
    /// that stands before it can make it a part of the statement before.
    /// </summary>
    private bool IsStrongStart(int token)
    {
        SyntaxKind kind = KindOf(token);
        // Behind a literal that has swallowed the semicolon it is any word that begins statements.
        if (!(IsStrongWord(kind) || HasLostSemicolon(token)) || !IsFirstOfLine(token) || !BeginsStatement(token))
        {
            return false;
        }

        // Some lines inside of a statement begin with such a word as well: the actions of ALTER TABLE, and those of
        // ON CONFLICT and MERGE.
        SyntaxKind next = KindOf(NextToken(token));
        return kind switch
        {
            SyntaxKind.AlterKeyword or SyntaxKind.DropKeyword => s_objectTypes.Contains(next),
            SyntaxKind.UpdateKeyword => next != SyntaxKind.SetKeyword,
            _ => true,
        };
    }

    /// <summary>Whether a word begins statements and is hardly used as a name.</summary>
    internal static bool IsStrongWord(SyntaxKind kind) => kind is SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword or SyntaxKind.InsertKeyword
        or SyntaxKind.UpdateKeyword or SyntaxKind.DeleteKeyword or SyntaxKind.MergeKeyword or SyntaxKind.CreateKeyword or SyntaxKind.AlterKeyword
        or SyntaxKind.DropKeyword or SyntaxKind.GrantKeyword or SyntaxKind.RevokeKeyword or SyntaxKind.TruncateKeyword or SyntaxKind.ExplainKeyword
        or SyntaxKind.BeginKeyword or SyntaxKind.CommitKeyword or SyntaxKind.RollbackKeyword or SyntaxKind.DeclareKeyword;

    /// <summary>
    /// The beginning of the next statement if the semicolon before it is missing: at the error, or a little before it if
    /// the word was taken for a name. PostgreSQL takes the UPDATE below for the alias of t and finds the error at u.
    /// <code>
    /// SELECT * FROM t
    /// UPDATE u SET a = 1;
    /// </code>
    /// </summary>
    private int FindStatementStart(StatementMark mark, int error, int floor)
    {
        if (_mode != SqlParseMode.Default)
        {
            return -1;
        }

        int token = error;
        int start = -1;
        for (int i = 0; i < 6 && token > mark.Token; i++)
        {
            if ((i == 0 || (_tokens[token].Flags & TokenFlags.AsName) != 0) && IsStrongStart(token)
                && !(i == 0 && (NeedsQuery(token) || IsMainQuery(mark.Token, token) || IsBehindSetOperator(mark.Token, token))) && !IsInGroup(mark.Token, token))
            {
                start = token;
            }

            token = Previous(token, floor);
            if (token < 0)
            {
                break;
            }
        }

        return start;

        // Behind such a word a query is more likely to be its part, with the parenthesis forgotten.
        bool NeedsQuery(int query) => BeginsSelect(KindOf(query)) && Previous(query, mark.Token) is >= 0 and int word
            && KindOf(word) is SyntaxKind.InKeyword or SyntaxKind.ExistsKeyword or SyntaxKind.AnyKeyword or SyntaxKind.AllKeyword or SyntaxKind.SomeKeyword
                or SyntaxKind.LateralKeyword or SyntaxKind.ArrayKeyword or SyntaxKind.AsKeyword or SyntaxKind.FromKeyword or SyntaxKind.JoinKeyword;
    }

    /// <summary>
    /// Whether the statement begins with a WITH clause and its query has not come yet: then the word begins that one, although
    /// a comma too many or a missing parenthesis stands before it. Only where the clause itself is not finished and an empty
    /// line follows, another statement begins.
    /// </summary>
    private bool IsMainQuery(int first, int token)
    {
        first = FirstFrom(first);
        if (KindOf(first) != SyntaxKind.WithKeyword || !(KindOf(token) == SyntaxKind.SelectKeyword || IsDataModification(KindOf(token))))
        {
            return false;
        }

        bool isBody = false;        // a query of the clause itself comes: behind AS, a parenthesis or a set operator
        bool isOpen = false;
        for (int i = first; i < token; i = Behind(i))
        {
            SyntaxKind kind = KindOf(i);
            if (kind is SyntaxKind.AsKeyword or SyntaxKind.OpenParenToken or SyntaxKind.UnionKeyword or SyntaxKind.ExceptKeyword or SyntaxKind.IntersectKeyword)
            {
                isBody = true;
                isOpen |= kind == SyntaxKind.OpenParenToken && _tokens[i].Aux < 0;
            }
            else if (kind is SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword || IsDataModification(kind))
            {
                if (!isBody)
                {
                    return false;
                }

                isBody = false;
            }
        }

        int end = _tokens[token - 1].End;
        return !isOpen || _lexed.Text.AsSpan(end, _tokens[token].Start - end).Count('\n') < 2;
    }

    /// <summary>Whether a set operator stands before a query, only misspelled: UNOIN on a line of its own.</summary>
    private bool IsBehindSetOperator(int first, int token)
    {
        int before = Previous(token, first);
        if (KindOf(token) != SyntaxKind.SelectKeyword || before < 0 || KindOf(before) != SyntaxKind.IdentifierToken || !IsFirstOfLine(before))
        {
            return false;
        }

        ReadOnlySpan<char> word = TextOf(before);
        return IsMisspelled(word, "union") || IsMisspelled(word, "intersect") || IsMisspelled(word, "except");
    }

    /// <summary>Whether a token stands inside a pair of parentheses that begins behind <paramref name="first"/>.</summary>
    private bool IsInGroup(int first, int token)
    {
        int i = first;
        while (i < token)
        {
            i = Behind(i);
        }

        return i > token;
    }
}
