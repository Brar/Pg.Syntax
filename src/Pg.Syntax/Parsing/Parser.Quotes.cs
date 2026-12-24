using System.Diagnostics;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Parsing;

/// <content>
/// A quote that is missing (syntax-tree.md §4.9). Its literal ends at the opening quote of the next one, so from there on
/// text and literals have changed places, and the last quote of the text is left over: it takes the rest with it. When a
/// statement has an error and a quote is left over somewhere, the parser looks for the literal that should have ended before,
/// and reads the text again with that one ended at its line, or before the next statement if it has several.
/// </content>
/// <remarks>
/// <para>
/// The first error and the notices before it stay those that PostgreSQL reports for the text as it reads it. They are
/// rendered before the text is read again.
/// </para>
/// <para>
/// Nothing happens as long as every quote has its partner, so a literal of several lines stays what it is. For each kind of
/// quote the text is read again at most once.
/// </para>
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>How many characters behind the error show which reading of the text is the better one.</summary>
    private const int QuoteWindow = 2000;

    /// <summary>A statement that begins further than this before its error is not parsed again to compare readings.</summary>
    private const int LongestComparison = 20_000;

    /// <summary>What an error counts when readings are compared.</summary>
    private const int PerError = 3;

    /// <summary>A reading with more errors than this is not worth anything.</summary>
    private const int MostErrors = 20;

    /// <summary>How many literals before the error can be the one without its quote.</summary>
    private const int LiteralsBefore = 3;

    /// <summary>What a parser is told that only compares two readings of a part of a text.</summary>
    /// <param name="EndedLiterals">The literals whose quote is missing in this reading.</param>
    /// <param name="AttemptsLimit">How many tokens it may read to try corrections.</param>
    private sealed record Comparison(EndedLiteral[]? EndedLiterals, long AttemptsLimit);

    private readonly bool _isComparing;                 // this parser only compares two readings of a part of the text
    private EndedLiteral[]? _endedLiterals;             // the literals whose closing quote is missing
    private int _hiddenErrors;                          // the errors that are not reported because the lexer has reported something there
    private List<(RenderedDiagnostic Diagnostic, TextSpan Span)>? _postgresDiagnostics;    // what PostgreSQL reports, if the text was read again since
    private long _compared;                             // the characters that were parsed to compare readings
    private long _comparedAttempts;                     // the tokens that the attempts have read there
    private List<EndedLiteral> _readings = [];          // where the literal can end that was looked at last
    private (int Start, bool CanEnd) _lastContinued = (-1, false);      // CanEndAtItsLine of the last literal continued over lines

    /// <summary>
    /// After a statement was parsed strictly: if it has an error and a quote is left over in the text, or if it has the
    /// quote that is left over, finds the literal whose quote is missing. Returns whether there is one. Then the text
    /// has been read again, and the parser is back at the beginning of the statement.
    /// </summary>
    private bool EndLiteralWithoutQuote(ref StatementMark mark)
    {
        // Where so many errors were found that no more are listed, nothing is tried any more either.
        if (_lexed.Diagnostics.Length == 0 || _isComparing || _stackLow || !_full || mark.HasMoreErrors
            || (_stopped && _stopReason == ParseErrorCode.MemoryExhausted))
        {
            return false;
        }

        // The quote that is left over makes the last token of the text.
        int last = _end - 1;
        char quote = last >= 0 && (_tokens[last].Flags & TokenFlags.Unterminated) != 0 ? QuoteOf(_lexed, last) : '\0';
        if (quote == '\0' || WasReadAgainFor(quote))
        {
            return false;
        }

        bool isFaulty = _stopped || !(_cur == SyntaxKind.EndOfFileToken || (_cur == SyntaxKind.SemicolonToken && _mode == SqlParseMode.Default));
        if (!isFaulty && _pos <= last)
        {
            return false;
        }

        if (FindBrokenLiteral(mark.Token, isFaulty ? _pos : last, quote) is not { } literal)
        {
            return false;
        }

        if (isFaulty && !_stopped)
        {
            // The statement is complete, and the next token cannot stand behind it. That can be PostgreSQL's error.
            Report(ParseErrorCode.SyntaxError, _pos, _tokens[_pos].Start, _pos);
        }

        ReadAgain(ref mark, literal);
        return true;
    }

    private bool WasReadAgainFor(char quote) =>
        _endedLiterals is not null && Array.Exists(_endedLiterals, literal => QuoteAt(_lexed.Text, literal.Start) == quote);

    /// <summary>
    /// The token at which a statement ends in any case, or the end of the text: the statement has a literal without its closing
    /// quote, and the next line begins like a statement. The grammar would often take the word for a name: <c>SELECT 'a;</c>
    /// and on the next line <c>DELETE FROM t;</c> would be a query with a column called DELETE.
    /// </summary>
    /// <param name="first">The statement's first token.</param>
    private int FindEndBehindLiteral(int first)
    {
        int end = _end;
        if (_endedLiterals is null || _mode != SqlParseMode.Default)
        {
            return end;
        }

        // If the literal has not swallowed the semicolon, the word can go on with a statement that has others as its parts.
        SyntaxKind word = _tokens[first].Kind;
        foreach ((int start, _) in _endedLiterals)
        {
            if (start >= _tokens[first].Start && FindEndedLiteral(start) is >= 0 and int literal)
            {
                int next = NextToken(literal);
                bool canGoOn = HoldsStatements(word) || (word == SyntaxKind.InsertKeyword && KindOf(next) is SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword);
                if (next < end && IsStrongStart(next) && (!canGoOn || HasLostSemicolon(next)) && !IsInGroup(first, next))
                {
                    end = next;
                }
            }
        }

        return end;
    }

    /// <summary>
    /// The token of a literal without its closing quote, or −1. When the text was read again for the other kind of quote, what
    /// was a literal can be a part of another one.
    /// </summary>
    private int FindEndedLiteral(int start)
    {
        int token = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
        return token >= 0 && (_tokens[token].Flags & TokenFlags.Unterminated) != 0 ? token : -1;
    }

    private static readonly Comparer<TokenData> s_byStart = Comparer<TokenData>.Create(static (x, y) => x.Start.CompareTo(y.Start));

    /// <summary>
    /// The quote of a literal or a quoted identifier, or U+0000 for a token of another kind and for a word. A word directly
    /// before a quote can be taken for a prefix; it has no line end in it, and this is only asked for tokens that have one or
    /// that do not end.
    /// </summary>
    private static char QuoteOf(LexedText lexed, int token) => lexed.Tokens[token].Kind switch
    {
        SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken
            or SyntaxKind.IdentifierToken or SyntaxKind.UnicodeIdentifierToken => QuoteAt(lexed.Text, lexed.Tokens[token].Start),
        _ => '\0',
    };

    /// <summary>The quote of what begins at a place in the text: <c>'</c>, also behind E, B, X or U&amp;; <c>"</c>, or U+0000 for neither.</summary>
    private static char QuoteAt(string text, int start)
    {
        int quote = text[start] is '\'' or '"' ? start : start + 2 < text.Length && text[start + 1] == '&' ? start + 2 : start + 1;
        return quote < text.Length && text[quote] is '\'' or '"' ? text[quote] : '\0';
    }

    /// <summary>Whether a token with quotes goes on behind the end of its first line.</summary>
    private static bool HasSeveralLines(LexedText lexed, int token) => lexed.TextOf(token).ContainsAny('\r', '\n');

    /// <summary>
    /// Whether a literal would end somewhere else if it had to end on its line. One that is continued over lines,
    /// <c>'a'</c> and on the next line <c>'b'</c>, can have its quotes on each of them.
    /// </summary>
    private bool CanEndAtItsLine(int token)
    {
        if (!HasSeveralLines(_lexed, token))
        {
            return false;
        }

        if ((_tokens[token].Flags & TokenFlags.Continued) == 0)
        {
            return true;
        }

        // It can be long, and many faulty statements before it ask the same.
        if (_lastContinued.Start != _tokens[token].Start)
        {
            LexedText literal = LexedText.Lex(_lexed.TextOf(token).ToString(), _tree.Options.BackslashQuote, [new EndedLiteral(0, 0)]);
            _lastContinued = (_tokens[token].Start, (literal.Tokens[0].Flags & TokenFlags.Unterminated) != 0);
        }

        return _lastContinued.CanEnd;
    }

    // ---- Which literal ----

    /// <summary>
    /// The literal whose closing quote is missing, and where it ends, or null. PostgreSQL finds an error where the literal ends
    /// that has swallowed the beginning of the next one, or a little later. So the candidates are the last literals of several
    /// lines before the error, the first one behind it, and the first one of the statement. The part of the text up to a little
    /// behind the error is parsed with each of them ended, in each place where it can end, and as it is. The reading with the
    /// fewest problems wins.
    /// </summary>
    /// <param name="first">The first token of the statement.</param>
    /// <param name="error">The token of its error.</param>
    private EndedLiteral? FindBrokenLiteral(int first, int error, char quote)
    {
        Span<int> candidates = stackalloc int[LiteralsBefore + 2];
        candidates.Fill(-1);
        Span<int> before = candidates[..LiteralsBefore];        // the nearest one first
        ref int behind = ref candidates[LiteralsBefore];
        ref int firstOfStatement = ref candidates[LiteralsBefore + 1];
        int semicolon = -1;
        int limit = _tokens[error].Start + QuoteWindow;
        for (int i = first; i < _end && _tokens[i].Start <= limit && semicolon < 0; i++)
        {
            if (i >= error && _tokens[i].Kind == SyntaxKind.SemicolonToken && EndsStatement(i))
            {
                semicolon = i;
            }
            else if (QuoteOf(_lexed, i) == quote && CanEndAtItsLine(i))
            {
                firstOfStatement = firstOfStatement < 0 ? i : firstOfStatement;
                if (i < error)
                {
                    before[..^1].CopyTo(before[1..]);
                    before[0] = i;
                }
                else if (behind < 0)
                {
                    behind = i;
                    limit = Math.Max(limit, EndOfFinished(i) + QuoteWindow);
                }
            }
        }

        if (firstOfStatement < 0)
        {
            return null;
        }

        int start = _tokens[first].Start;
        if (_tokens[error].Start - start > LongestComparison)
        {
            // A long list of values: without looking further the literal that ends where the error is, or the next one.
            int nearest = before[0] >= error - 3 && before[0] >= 0 ? before[0] : behind >= 0 ? behind : before[0];
            return new EndedLiteral(_tokens[nearest].Start, _tokens[nearest].Start);
        }

        List<EndedLiteral> readings = [];
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i] >= 0 && !candidates[..i].Contains(candidates[i]))
            {
                readings.AddRange(FindReadings(_tokens[candidates[i]], quote));
            }
        }

        // All readings of the same part of the text: up to a semicolon behind which another statement begins, or to the end of a
        // line a little behind the error. Where text and literals have changed places, such a semicolon is inside of a literal.
        // So one that is a token says that PostgreSQL reads this statement as it was meant, and what stands behind it belongs to
        // others.
        int end;
        if (semicolon >= 0)
        {
            end = _tokens[semicolon].End;
        }
        else
        {
            end = Math.Max(_tokens[error].Start, Math.Max(EndOfFinished(before[0]), EndOfFinished(behind)));
            foreach (EndedLiteral reading in readings)
            {
                end = Math.Max(end, reading.Line);
            }

            end = Math.Min(end + QuoteWindow, _lexed.VisibleLength);
            int rest = _lexed.Text.AsSpan(end, _lexed.VisibleLength - end).IndexOfAny('\r', '\n');
            end = rest < 0 ? _lexed.VisibleLength : end + rest;
        }

        EndedLiteral? best = null;
        int fewest = int.MaxValue;
        foreach (EndedLiteral reading in readings)
        {
            if (!CanCompare(end - start))
            {
                break;
            }

            int problems = CountProblems(start, end, reading, fewest);
            if (problems <= PerError)
            {
                return reading;         // nothing is wrong but the quote, and PostgreSQL's reading has an error at least
            }

            if (problems < fewest)
            {
                fewest = problems;
                best = reading;
            }
        }

        // PostgreSQL's reading last, and in doubt it is the better one.
        return best is not null && CanCompare(end - start) && CountProblems(start, end, null, fewest) > fewest ? best : null;

        // Where a literal ends that has its closing quote.
        int EndOfFinished(int token) => token < 0 || token == _end - 1 ? 0 : _tokens[token].End;
    }

    /// <summary>
    /// Where a literal can end if its quote is missing: at its line; and a string also behind that, because somebody may be
    /// typing a text of several lines. Then it ends before a line that begins like a statement: before the first one behind an
    /// empty line, or before the first one at all. If the literal is a body, it can have several statements that are not
    /// indented, so there it is the last one of all.
    /// </summary>
    private List<EndedLiteral> FindReadings(TokenData literal, char quote)
    {
        if (_readings is [var known, ..] && known.Start == literal.Start)
        {
            return _readings;       // many faulty statements can stand before the same literal
        }

        _readings = [new EndedLiteral(literal.Start, literal.Start)];
        if (quote != '\'')
        {
            return _readings;
        }

        ReadOnlySpan<char> text = _lexed.Text.AsSpan(literal.Start, Math.Min(literal.Length, LongestComparison));
        bool isBody = LiteralLines.IsBody(text);
        int behindEmptyLine = -1;       // where it ends then: the beginning of the last line that belongs to it
        int statement = -1;
        int last = 0;
        var lines = new LiteralLines(text);
        while (lines.MoveNext())
        {
            if (lines.Start > 0 && (isBody ? lines.CanFollowBody : lines.BeginsStatement))
            {
                behindEmptyLine = lines.IsBehindEmptyLine && behindEmptyLine < 0 ? last : behindEmptyLine;
                statement = isBody || statement < 0 ? last : statement;
            }

            last = lines.Start;
        }

        // Of two readings that are equally good the first one is taken.
        if (behindEmptyLine > 0)
        {
            _readings.Add(new EndedLiteral(literal.Start, literal.Start + behindEmptyLine));
        }

        if (statement > 0 && statement != behindEmptyLine)
        {
            _readings.Add(new EndedLiteral(literal.Start, literal.Start + statement));
        }

        return _readings;
    }

    /// <summary>Whether a semicolon is the last token of the text, or another statement begins behind it, at the very beginning of a line.</summary>
    private bool EndsStatement(int semicolon)
    {
        int next = semicolon + 1;
        if (next >= _end)
        {
            return true;
        }

        // The END of a body begins a statement as well.
        SyntaxKind kind = _tokens[next].Kind;
        return _lexed.Text[_tokens[next].Start - 1] is '\r' or '\n' && kind != SyntaxKind.EndKeyword
            && (IsStrongWord(kind) || OtherStatementStarts.Contains(kind) || kind is SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword or SyntaxKind.OpenParenToken);
    }

    /// <summary>
    /// Whether a part of the text may be parsed once more to compare readings: there is a budget for the characters, and one
    /// for what the attempts at corrections read there.
    /// </summary>
    private bool CanCompare(int length)
    {
        if (_compared + length > (_lexed.Text.Length / 4) + (15 * LongestComparison) || ComparedAttemptsLeft <= 0)
        {
            return false;
        }

        _compared += length;
        return true;
    }

    private long ComparedAttemptsLeft => 200_000 + (2L * _end) - _comparedAttempts;

    /// <summary>
    /// How bad a reading of a part of the text is: its errors, also those that nobody would see, the words that are no SQL, and
    /// the literals of several lines with the statements in them.
    /// </summary>
    /// <param name="ended">The literal whose quote is missing in this reading, or null for PostgreSQL's.</param>
    /// <param name="limit">What the best reading so far has: more need not be counted.</param>
    private int CountProblems(int start, int end, EndedLiteral? ended, int limit)
    {
        EndedLiteral[]? endedLiterals = ended is { } literal ? [new EndedLiteral(literal.Start - start, literal.Line - start)] : null;
        LexedText part = LexedText.Lex(_lexed.Text[start..end], _tree.Options.BackslashQuote, endedLiterals);
        var options = new ParseOptions { MaxDiagnostics = Math.Min(limit / PerError, MostErrors) + 1, BackslashQuote = _tree.Options.BackslashQuote };
        Parser parser = Run(part, _mode, options, null, out _, new Comparison(endedLiterals, ComparedAttemptsLeft));
        _comparedAttempts += parser._allAttemptsRead;
        int problems = (parser._errors?.Count ?? 0) + parser._hiddenErrors + (ended is null ? 0 : 1);
        foreach (LexDiagnostic diagnostic in part.Diagnostics)
        {
            problems += diagnostic.IsError ? 1 : 0;
        }

        // Where the part ends inside of a literal, the literal goes on in the text.
        int last = part.Tokens.Length - 2;
        if (end < _lexed.VisibleLength && last >= 0 && (part.Tokens[last].Flags & TokenFlags.Unterminated) != 0 && part.Tokens[last].Start + start != ended?.Start)
        {
            problems--;
        }

        if (problems > MostErrors)
        {
            return int.MaxValue;
        }

        problems = (problems + CountSentences(part)) * PerError;
        int literals = 0;
        for (int i = 0; i <= last; i++)
        {
            if (QuoteOf(part, i) != '\0' && HasSeveralLines(part, i))
            {
                literals++;
                problems += WeighLiteral(part.TextOf(i));
            }
        }

        // Of two readings with the same errors the one with fewer such literals is better, but a statement can have many.
        return problems + Math.Min(literals, 2);
    }

    /// <summary>
    /// The passages of skipped tokens that are no SQL: three names in a row. An error is one, however much is skipped behind it,
    /// so what a text would be as SQL has to count in another way. But not every skipped token says something: in a statement
    /// without nodes everything behind the first error is skipped. More than three such passages say nothing new.
    /// </summary>
    private static int CountSentences(LexedText part)
    {
        int count = 0;
        int names = 0;
        foreach (TokenData token in part.Tokens)
        {
            names = token.Kind == SyntaxKind.IdentifierToken && (token.Flags & TokenFlags.Skipped) != 0 && part.Text[token.Start] != '"' ? names + 1 : 0;
            count += names == 3 ? 1 : 0;
        }

        return Math.Min(count, 3);
    }

    /// <summary>
    /// What the statements count that a literal has swallowed: an error for each line that begins like one, and a little more
    /// behind an empty line. If the literal is a body, only one behind an empty line counts that can follow the body, and not
    /// much: it can also belong to a body with empty lines.
    /// </summary>
    private static int WeighLiteral(ReadOnlySpan<char> literal)
    {
        bool isBody = LiteralLines.IsBody(literal);
        int weight = 0;
        var lines = new LiteralLines(literal);
        while (lines.MoveNext())
        {
            if (lines.Start > 0 && isBody)
            {
                weight = lines.IsBehindEmptyLine && lines.CanFollowBody ? 1 : weight;
            }
            else if (lines.Start > 0 && lines.BeginsStatement)
            {
                weight += PerError + (lines.IsBehindEmptyLine ? 1 : 0);
            }
        }

        return weight;
    }

    // ---- Reading the text again ----

    /// <summary>Reads the text again with a literal that ends without its quote, and goes back to the beginning of the statement.</summary>
    private void ReadAgain(ref StatementMark mark, EndedLiteral ended)
    {
        int start = ended.Start;
        int literal = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
        KeepPostgresDiagnostics();
        Rewind(mark);

        // The errors of the current statement, which is parsed again. An earlier statement can have one behind the literal as
        // well, if this statement began before its error: that was found in text that is something else now.
        _errors?.RemoveRange(mark.Errors, _errors.Count - mark.Errors);
        _errors?.RemoveAll(error => error.RaiseIndex > literal || error.NearToken > literal || error.Token > literal || error.Position > start);
        mark = mark with { Errors = _errors?.Count ?? 0, LastSyntaxError = Math.Min(mark.LastSyntaxError, literal) };
        _hasMoreErrors = mark.HasMoreErrors;
        _lastSyntaxError = mark.LastSyntaxError;

        TokenData[] before = _tokens;
        _endedLiterals = [.. _endedLiterals ?? [], ended];
        _lexed = LexedText.Lex(_lexed.Text, _tree.Options.BackslashQuote, _endedLiterals);
        _tree.ReplaceText(_lexed);
        _tokens = _lexed.Tokens;
        _end = _tokens.Length - 1;

        // Up to the literal the tokens are the same, and the statements before this one keep what was noted on theirs.
        int first = mark.Token;
        for (int i = 0; i < first; i++)
        {
            _tokens[i].Flags |= before[i].Flags & (TokenFlags.AsName | TokenFlags.Skipped);
        }

        _firstOfLine = null;
        _lexErrorPositions = null;
        _readings = [];
        _lastContinued = (-1, false);
        _undecided?.RemoveAll(undecided => undecided.Position >= _tokens[first].Start);
        _stopReason = ParseErrorCode.None;
        _statementEnd = _end;
        Resume();
    }

    /// <summary>
    /// Renders PostgreSQL's notices and its error while the text is still read as PostgreSQL reads it.
    /// </summary>
    private void KeepPostgresDiagnostics()
    {
        if (_postgresDiagnostics is null)
        {
            ParseOutcome outcome = Outcome();
            Debug.Assert(outcome.FirstError is not null, "The quote that is left over is an error.");
            _postgresDiagnostics = [.. (outcome.Notices ?? []).Append(outcome.FirstError!.Value).Select(diagnostic => (diagnostic, SpanOf(diagnostic)))];
        }
    }

    /// <summary>PostgreSQL's notices and its error, rendered before the text was read again.</summary>
    private void AddPostgresDiagnostics(ICollection<Diagnostic> diagnostics)
    {
        foreach ((RenderedDiagnostic diagnostic, TextSpan span) in _postgresDiagnostics!)
        {
            // A token that begins at the same place now is the better location: the literal that ends without its quote.
            TextSpan now = diagnostic.Position < 0 ? default : SpanAt(diagnostic.Position);
            diagnostics.Add(CreateDiagnosticAt(diagnostic, isPostgres: true, now.Length > 0 ? now : span));
        }
    }

    /// <summary>Whether an error is the one that was rendered before the text was read again.</summary>
    private bool IsPostgresError(RenderedDiagnostic error) =>
        _postgresDiagnostics is [.., (RenderedDiagnostic first, TextSpan span)] && error.Id == first.Id && SpanOf(error).Start == span.Start;

    /// <summary>
    /// The warnings of this library about the literals that end without their quote: that is where it is missing, while
    /// PostgreSQL finds the error where the shifted quotes make no sense any more. If PostgreSQL's error says of the same
    /// literal that it does not end, there is nothing to add.
    /// </summary>
    private void AddMissingQuotes(ICollection<Diagnostic> diagnostics)
    {
        foreach ((int start, int line) in _endedLiterals ?? [])
        {
            RenderedDiagnostic error = _postgresDiagnostics![^1].Diagnostic;
            if (FindEndedLiteral(start) >= 0 && (error.Position != start || !error.Id.StartsWith("Unterminated", StringComparison.Ordinal)))
            {
                diagnostics.Add(CreateWarning(
                    "MissingQuote",
                    QuoteAt(_lexed.Text, start) == '"' ? "a double quote is probably missing: the quoted identifier that begins here is read up to the end of its line"
                        : line > start ? "a quote is probably missing: the string that begins here is read up to the next statement"
                        : "a quote is probably missing: the string that begins here is read up to the end of its line",
                    start));
            }
        }
    }
}
