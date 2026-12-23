using System.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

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

    private readonly List<Edit> _edits = [];                    // the corrections of the current statement, in the order of the text
    private readonly List<Candidate> _candidates = [];          // those being collected
    private List<int>? _foundErrors;                            // the errors behind the first one that were found by trying
    private int _nextFoundError;
    private int _nextEdit;
    private int _insertAt = int.MaxValue;                       // the token before which the next inserted ones stand
    private SyntaxKind[] _insert = [];                          // these
    private int _inserted;                                      // how many of them have been shifted
    private bool _trial;                                        // an attempt is running: it reports nothing
    private long _attemptsRead;                                 // the tokens read by the attempts at the current statement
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

        _stopped = false;
        _visibleEnd = end;
        _nextEdit = 0;
        NextInsertion();
        MoveTo(FirstFrom(start));
    }

    /// <summary>Takes the notes back, and with them what the last parse has done.</summary>
    private void TakeBackEdits(StatementMark mark)
    {
        Rewind(mark);
        foreach (Edit edit in _edits)
        {
            int token = edit.At;
            _tokens[token].Flags &= ~(TokenFlags.ReadAsName | TokenFlags.AsName | TokenFlags.Skipped);
            for (int i = 1; i < edit.Skip; i++)
            {
                do
                {
                    token++;
                }
                while ((_tokens[token].Flags & TokenFlags.UescapeClause) != 0);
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
        }

        _visibleEnd = _end;
        _edits.Clear();
        _nextEdit = 0;
        NextInsertion();
        foreach ((int token, int partner) in _changedPartners ?? [])
        {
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
    private void MatchGroupsAgain(int first, int error)
    {
        _changedPartners ??= [];
        var open = new Stack<int>();
        int edit = 0;

        // Up to the end of the statement, but where it has none, not to the end of a long text.
        int end = (int)Math.Min(_end, error + (4L * (error - first)) + AttemptWindow);
        for (int i = first; i < end && !(_tokens[i].Kind == SyntaxKind.SemicolonToken && i > error && open.Count == 0); i++)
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
                SetPartner(i, -1);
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
    /// <param name="Fits">Whether it found none.</param>
    private readonly record struct Attempt(int Error, bool Fits);

    /// <summary>Parses the statement from <paramref name="start"/> on as PostgreSQL would, with the corrections made so far.</summary>
    private Attempt Try(StatementMark mark, int start, int end)
    {
        TakeBackEdits(mark);
        ApplyEdits(start, end);
        int first = _pos;
        bool tolerant = _tolerant;
        _trial = true;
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
        if ((isStatement && !_stopped && _pos == first) || (_pos == _insertAt && _inserted < _insert.Length))
        {
            return new Attempt(start, false);       // nothing is left of the statement, or an inserted token does not fit
        }

        bool fits = !_stopped
            && (_cur == SyntaxKind.EndOfFileToken || (isStatement && _cur == SyntaxKind.SemicolonToken));
        return new Attempt(_pos, fits);
    }

    /// <summary>
    /// What the attempts at one statement may read, given how far its current error is from its beginning: enough for all
    /// candidates at several errors, but for a very long statement only for the most likely ones at one or two.
    /// </summary>
    private static long AttemptBudget(int length) => (100L * (Math.Min(length, 2_000) + AttemptWindow)) + (6L * length);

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
        _attemptsRead = 0;
        (_foundErrors ??= []).Clear();
        _nextFoundError = 0;
        int floor = mark.Token;         // corrections are made in the order of the text
        int openGroups = 0;             // how many more parentheses were inserted that open a group than ones that close one
        Edit last = default;
        while (true)
        {
            bool isFirst = _edits.Count == 0;
            LookAround(mark.Token, error);
            bool isInInsertedGroup = _surroundings.Count > 1 && _surroundings[^1].Token < 0;

            // At the end of the statement what is missing is missing, and nothing comes behind it.
            Edit best = default;
            bool isFound = false;
            if (!_hasMoreErrors && error >= floor && !IsEndOfStatement(error))
            {
                int start = FindStatementStart(mark, error, floor);
                best = new Edit(EditKind.End, start, 0, []);
                isFound = start >= 0 || FindBestEdit(mark, error, floor, out best);
                if (_stackLow)
                {
                    return error;
                }
            }

            // An error behind the first one says nothing new if it is too close to the last correction, or if it only says
            // that a parenthesis is not closed that was missing from the beginning.
            bool isConsequence = !isFirst && error - FirstFrom(last.At) < TokensBetweenErrors;
            bool closes = best.Insert is [SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken, ..];
            if (!isFirst && !isConsequence && !(isFound ? closes && openGroups > 0 : isInInsertedGroup))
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
            Attempt next = Try(mark, mark.Token, _end);
            if (next.Fits || _stackLow)
            {
                return int.MaxValue;
            }

            floor = FloorBehind(best);
            error = next.Error;
            last = best;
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
    private bool FindBestEdit(StatementMark mark, int error, int floor, out Edit best)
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
            if (FitsScore - candidate.Cost <= bestScore || _attemptsRead > AttemptBudget(error - mark.Token))
            {
                break;
            }

            int score = Judge(mark, error, candidate.Edit, out Attempt attempt);
            if (_stackLow)
            {
                return false;
            }

            if (score > 0 && score - candidate.Cost > bestScore)
            {
                bestScore = score - candidate.Cost;
                best = candidate.Edit;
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
            if (_attemptsRead > AttemptBudget(error - mark.Token))
            {
                break;
            }

            _edits.Add(first);
            Attempt attempt = Try(mark, mark.Token, _end);      // notes the names again
            if (!_stackLow && !IsEndOfStatement(attempt.Error))
            {
                Debug.Assert(attempt.Error == reached || reached >= error + AttemptWindow, "The same corrections lead to the same error.");
                foreach (Candidate second in CollectCandidates(mark, attempt.Error, FloorBehind(first)))
                {
                    int both = cost + second.Cost + PairCost;
                    if (FitsScore - both <= bestScore || _attemptsRead > AttemptBudget(error - mark.Token))
                    {
                        break;
                    }

                    int score = Judge(mark, attempt.Error, second.Edit, out Attempt next);
                    if (_stackLow)
                    {
                        break;
                    }

                    if (score > 0 && score < FitsScore)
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

    /// <summary>How far a correction leads: <see cref="FitsScore"/> if the statement fits then, 0 if it does not help.</summary>
    private int Judge(StatementMark mark, int error, Edit edit, out Attempt attempt)
    {
        if (edit.Kind == EditKind.End)
        {
            int next = edit.At;
            attempt = Try(mark, next, Math.Min(_end, next + AttemptWindow));
            return attempt.Fits || (attempt.Error > next && IsStrongStart(attempt.Error)) ? FitsScore
                : attempt.Error - next >= 2 * LeastProgress ? 10 * Math.Min(attempt.Error - next, MostProgress)
                : 0;
        }

        _edits.Add(edit);
        attempt = Try(mark, mark.Token, Math.Min(_end, error + AttemptWindow));
        TakeBackEdits(mark);
        _edits.RemoveAt(_edits.Count - 1);
        int progress = attempt.Error - error - edit.Skip;
        return attempt.Fits ? FitsScore
            : edit.Skip == 0 && attempt.Error > error && IsEndOfStatement(attempt.Error) ? FitsScore - UnfinishedCost
            : progress >= LeastProgress ? 10 * Math.Min(progress, MostProgress)
            : 0;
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
    private readonly record struct ErrorPlace(
        int Token, SyntaxKind Kind, int Before, SyntaxKind BeforeKind, int Second, SyntaxKind SecondKind, Surroundings Around, int Unclosed, SyntaxKind Opener);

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
        var place = new ErrorPlace(error, KindOf(error), before, KindOrNone(before), second, KindOrNone(second), around, unclosed, KindOrNone(opener));
        bool isFirst = error == FirstFrom(mark.Token);
        if (!isFirst)
        {
            AddMissingParts(place);
            AddMissingKeywords(place);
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
        SyntaxKind clause = ClauseAround();
        Insert(clause is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword ? 40 : 10, error, s_comma);

        // In a condition a missing AND is likely, anywhere else it is not.
        bool isCondition = clause is SyntaxKind.OnKeyword or SyntaxKind.WhereKeyword or SyntaxKind.HavingKeyword
            && (place.Around.Token < 0 || place.Opener == clause
                || place.Opener is SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.NotKeyword or SyntaxKind.OpenParenToken);
        Insert(isCondition ? 8 : 26, error, s_and);
        Insert(26, error, s_equals);

        Insert(place.BeforeKind == SyntaxKind.OverKeyword ? 8 : 24, error, s_open);
        if (place.BeforeKind == SyntaxKind.ValuesKeyword
            || (place.Kind == SyntaxKind.CloseParenToken && place.BeforeKind == SyntaxKind.AsteriskToken && ParserKinds.IsColId(place.SecondKind)))
        {
            Insert(3, place.Before, s_open);        // FROM VALUES (1), (2)) AS t; count *)
        }

        if (_surroundings.Count > 1)
        {
            SyntaxKind closer = place.Around.Closer;
            Insert(place.Unclosed > 0 ? 8 : 12, error, closer);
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
            bool goesOn = place.Kind is SyntaxKind.DotToken or SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.ColonColonToken
                or SyntaxKind.StringLiteralToken;
            Insert(goesOn ? 13 : 23, place.Before, s_comma);
            if (place.BeforeKind != SyntaxKind.IdentifierToken)
            {
                Insert(IsTakenForName(place.Before) ? 4 : 12, place.Before, s_name);
            }
        }

        if (place.SecondKind != SyntaxKind.IdentifierToken && IsWord(place.SecondKind))
        {
            Insert(IsTakenForName(place.Second) ? 4 : 16, place.Second, s_name);
        }

        if (place.BeforeKind == SyntaxKind.PathKeyword)
        {
            Insert(12, error, s_string);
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
            cost += isDouble ? 5 : SkipCost(token) + (count > 1 ? 2 : 0);
            Skip(cost, place.Token, count);
            if (count == 1 && place.Before >= 0)
            {
                Skip(cost + SkipCost(place.Before) + 8, place.Before, 2);
            }

            token = FirstFrom(token + 1);
        }

        if (place.Before >= 0)
        {
            Skip(SkipCost(place.Before) + 5, place.Before, 1);
            if (SkipCost(place.Token) < 40)
            {
                Replace(SkipCost(place.Token) + 6, place.Token, SyntaxKind.IdentifierToken);       // SELECT a AS 5
            }
        }

        if (place.SecondKind == SyntaxKind.CommaToken)
        {
            Skip(20, place.Second, 1);
        }
    }

    /// <summary>A word is misspelled, or it is reserved and meant as a name, or it begins another statement.</summary>
    private void AddMisread(StatementMark mark, in ErrorPlace place, bool isFirst)
    {
        AddMisspelled(place.Token, isFirst);
        AddMisspelled(place.Before, false);
        AddMisspelled(place.Second, false);
        if (!isFirst && CanBeMeantAsName(place.Kind))
        {
            bool isClause = RankOf(place.Kind) >= 0 && KindOf(FirstFrom(place.Token + 1)) == SyntaxKind.ByKeyword;
            Add(isClause ? 27 : 9, new Edit(EditKind.AsName, place.Token, 0, []));
        }

        if (place.Before > FirstFrom(mark.Token) && CanBeMeantAsName(place.BeforeKind))
        {
            bool goesOn = place.Kind is SyntaxKind.DotToken or SyntaxKind.OpenParenToken;
            Add(RankOf(place.BeforeKind) >= 0 ? 27 : goesOn ? 8 : 17, new Edit(EditKind.AsName, place.Before, 0, []));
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

    private bool IsEndOfStatement(int token) => KindOf(token) is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken;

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
            or SyntaxKind.WhenKeyword or SyntaxKind.ThenKeyword or SyntaxKind.ElseKeyword);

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

    private readonly List<Surroundings> _surroundings = [];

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
    /// Whether a word is a keyword with one mistake: two neighbours exchanged, or in a keyword of at least four letters one
    /// letter too many, missing or wrong.
    /// </summary>
    internal static bool IsMisspelled(ReadOnlySpan<char> word, ReadOnlySpan<char> keyword)
    {
        int same = 0;
        while (same < word.Length && same < keyword.Length && char.ToLowerInvariant(word[same]) == keyword[same])
        {
            same++;
        }

        ReadOnlySpan<char> wordRest = word[same..];
        ReadOnlySpan<char> keywordRest = keyword[same..];
        if (wordRest.Length >= 2 && wordRest.Length == keywordRest.Length && char.ToLowerInvariant(wordRest[0]) == keywordRest[1]
            && char.ToLowerInvariant(wordRest[1]) == keywordRest[0] && wordRest[2..].Equals(keywordRest[2..], StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return keyword.Length > 3 && (word.Length - keyword.Length) switch
        {
            0 => wordRest.Length > 0 && wordRest[1..].Equals(keywordRest[1..], StringComparison.OrdinalIgnoreCase),
            1 => wordRest[1..].Equals(keywordRest, StringComparison.OrdinalIgnoreCase),
            -1 => wordRest.Equals(keywordRest[1..], StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    // ---- Where another statement begins ----

    /// <summary>
    /// Whether a word begins a statement at the start of a line, and is one that hardly anybody uses as a name. Nothing
    /// that stands before it can make it a part of the statement before.
    /// </summary>
    private bool IsStrongStart(int token) =>
        KindOf(token) is SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword or SyntaxKind.InsertKeyword or SyntaxKind.UpdateKeyword or SyntaxKind.DeleteKeyword or SyntaxKind.MergeKeyword or SyntaxKind.CreateKeyword
            or SyntaxKind.AlterKeyword or SyntaxKind.DropKeyword or SyntaxKind.GrantKeyword or SyntaxKind.RevokeKeyword or SyntaxKind.TruncateKeyword
            or SyntaxKind.ExplainKeyword or SyntaxKind.BeginKeyword or SyntaxKind.CommitKeyword or SyntaxKind.RollbackKeyword or SyntaxKind.DeclareKeyword
        && IsFirstOfLine(token) && BeginsStatement(token);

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
        for (int i = 0; i < 3 && token > mark.Token; i++)
        {
            if ((i == 0 || (_tokens[token].Flags & TokenFlags.AsName) != 0) && IsStrongStart(token) && !(i == 0 && NeedsQuery(token)) && !IsInGroup(mark.Token, token))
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
