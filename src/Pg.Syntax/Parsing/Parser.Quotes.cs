using System.Diagnostics;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Parsing;

/// <content>
/// A quote that is missing (syntax-tree.md §4.9). Its literal ends at the opening quote of the next one, so from there on
/// text and literals have changed places, and the last quote of the text is left over: it takes the rest with it. When a
/// statement has an error and a quote is left over somewhere, the parser looks for the literal that should have ended on
/// its line, and reads the text again with that one ended there.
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

    /// <summary>A reading with more problems than this is not worth anything.</summary>
    private const int MostProblems = 60;

    private bool _isComparing;                          // this parser only compares two readings of a part of the text
    private List<int>? _endedLiterals;                  // the literals that end at their line: where they begin
    private int _hiddenErrors;                          // the errors that are not reported because the lexer has reported something there
    private List<(RenderedDiagnostic Diagnostic, TextSpan Span)>? _postgresDiagnostics;    // what PostgreSQL reports, if the text was read again since
    private long _compared;                             // the characters that were parsed to compare readings

    /// <summary>
    /// After a statement was parsed strictly: if it has an error and a quote is left over in the text, or if it has the
    /// quote that is left over, finds the literal that should end at its line. Returns whether there is one. Then the text
    /// has been read again, and the parser is back at the beginning of the statement.
    /// </summary>
    private bool EndLiteralAtItsLine(StatementMark mark)
    {
        if (_lexed.Diagnostics.Length == 0 || _isComparing || _stackLow || !_full || _stopReason == ParseErrorCode.MemoryExhausted)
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

        int literal = FindBrokenLiteral(mark, isFaulty ? _pos : last, quote);
        if (literal < 0)
        {
            return false;
        }

        if (isFaulty && !_stopped)
        {
            // The statement is complete, and the next token cannot stand behind it. That can be PostgreSQL's error.
            Report(ParseErrorCode.SyntaxError, _pos, _tokens[_pos].Start, _pos);
        }

        ReadAgain(mark, literal);
        return true;
    }

    private bool WasReadAgainFor(char quote)
    {
        foreach (int start in _endedLiterals ?? [])
        {
            if (QuoteAt(_lexed.Text, start) == quote)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Before a statement is parsed strictly: if it has a literal that ends at its line, and the next line begins like a
    /// statement, that is one, and the literal has swallowed the semicolon. The grammar would often take the word for a name:
    /// <c>SELECT 'a;</c> and on the next line <c>DELETE FROM t;</c> would be a query with a column called DELETE.
    /// </summary>
    private void EndStatementBehindLiteral()
    {
        if (_endedLiterals is null || _mode != SqlParseMode.Default)
        {
            return;
        }

        foreach (int start in _endedLiterals)
        {
            if (start < _tokens[_pos].Start || FindEndedLiteral(start) is not (>= 0 and int literal))
            {
                continue;
            }

            int next = NextToken(literal);
            if (next < _visibleEnd && IsStrongStart(next) && !IsInGroup(_pos, next))
            {
                _visibleEnd = next;
                _limit = Math.Min(_limit, next);
            }
        }
    }

    /// <summary>
    /// The token of a literal that ends at its line, or −1. When the text was read again for the other kind of quote, what
    /// was a literal can be a part of another one.
    /// </summary>
    private int FindEndedLiteral(int start)
    {
        int token = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
        return token >= 0 && (_tokens[token].Flags & TokenFlags.Unterminated) != 0 ? token : -1;
    }

    private static readonly Comparer<TokenData> s_byStart = Comparer<TokenData>.Create(static (x, y) => x.Start.CompareTo(y.Start));

    /// <summary>The quote of a literal or a quoted identifier, or U+0000 for any other token.</summary>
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

    // ---- Which literal ----

    /// <summary>
    /// The literal that should have ended on its line, or −1. PostgreSQL finds an error where the literal ends that has
    /// swallowed the beginning of the next one, or a little later. So the candidates are the last literal of several lines
    /// before the error, the first one behind it, and the first one of the statement. Each of them, and the text as it is,
    /// is parsed up to a little behind the error, and the reading with the fewest problems wins.
    /// </summary>
    private int FindBrokenLiteral(StatementMark mark, int error, char quote)
    {
        int first = -1;
        int before = -1;
        int behind = -1;
        int semicolon = -1;
        int limit = _tokens[error].Start + QuoteWindow;
        for (int i = mark.Token; i < _end && _tokens[i].Start <= limit && semicolon < 0; i++)
        {
            if (i >= error && _tokens[i].Kind == SyntaxKind.SemicolonToken)
            {
                semicolon = i;
            }
            else if (QuoteOf(_lexed, i) == quote && HasSeveralLines(_lexed, i))
            {
                first = first < 0 ? i : first;
                before = i < error ? i : before;
                behind = i >= error && behind < 0 ? i : behind;
            }
        }

        if (first < 0)
        {
            return -1;
        }

        int start = _tokens[mark.Token].Start;
        if (_tokens[error].Start - start > LongestComparison)
        {
            return behind >= 0 ? behind : before;       // a long list of values: the literal at the error, without looking further
        }

        // All readings of the same part of the text: up to a semicolon, or to the end of a line a little behind the error. Where
        // text and literals have changed places, the semicolons are inside of literals. So one that is a token says that
        // PostgreSQL reads this statement as it was meant, and what stands behind it belongs to other statements.
        int end;
        if (semicolon >= 0)
        {
            end = _tokens[semicolon].End;
        }
        else
        {
            end = Math.Max(_tokens[error].Start, Math.Max(EndOfFinished(before), EndOfFinished(behind)));
            end = Math.Min(end + QuoteWindow, _lexed.VisibleLength);
            int rest = _lexed.Text.AsSpan(end, _lexed.VisibleLength - end).IndexOfAny('\r', '\n');
            end = rest < 0 ? _lexed.VisibleLength : end + rest;
        }

        int best = -1;
        int fewest = MostProblems;
        ReadOnlySpan<int> candidates = [before, behind, first];
        for (int i = 0; i < candidates.Length; i++)
        {
            int candidate = candidates[i];
            if (candidate < 0 || candidates[..i].Contains(candidate) || !CanCompare(end - start))
            {
                continue;
            }

            int problems = CountProblems(start, end, _tokens[candidate].Start, fewest);
            if (problems <= PerError)
            {
                return candidate;       // nothing is wrong but the quote, and PostgreSQL's reading has an error at least
            }

            if (problems < fewest)
            {
                fewest = problems;
                best = candidate;
            }
        }

        // PostgreSQL's reading last, and in doubt it is the better one.
        return best >= 0 && CanCompare(end - start) && CountProblems(start, end, -1, fewest) > fewest ? best : -1;

        bool CanCompare(int length)
        {
            _compared += length;
            return _compared <= (_lexed.Text.Length / 4) + (5 * LongestComparison);
        }

        // Where a literal ends that has its closing quote.
        int EndOfFinished(int token) => token < 0 || token == _end - 1 ? 0 : _tokens[token].End;
    }

    /// <summary>
    /// How bad a reading of a part of the text is: its errors, also those that nobody would see, the statements that begin
    /// inside of a literal, and a little for every literal of several lines.
    /// </summary>
    /// <param name="ended">Where the literal begins that ends at its line, or −1.</param>
    /// <param name="limit">What the best reading so far has: more need not be counted.</param>
    private int CountProblems(int start, int end, int ended, int limit)
    {
        int[] endedLiterals = ended < 0 ? [] : [ended - start];
        LexedText part = LexedText.Lex(_lexed.Text[start..end], _tree.Options.BackslashQuote, endedLiterals);
        Parser parser = Run(part, _mode, new ParseOptions { MaxDiagnostics = (limit / PerError) + 1 }, null, out _, endedLiterals);
        int problems = (parser._errors?.Count ?? 0) + parser._hiddenErrors + endedLiterals.Length;
        foreach (LexDiagnostic diagnostic in part.Diagnostics)
        {
            problems += diagnostic.IsError ? 1 : 0;
        }

        problems *= PerError;
        for (int i = 0; i < part.Tokens.Length; i++)
        {
            if (QuoteOf(part, i) != '\0' && HasSeveralLines(part, i))
            {
                problems += 1 + (PerError * CountStatements(part.TextOf(i)));
            }
        }

        return problems;
    }

    /// <summary>How many lines begin with a word that only begins statements, as far as the word alone can tell.</summary>
    private static int CountStatements(ReadOnlySpan<char> lines)
    {
        int count = 0;
        foreach (ReadOnlySpan<char> line in lines.EnumerateLines())
        {
            ReadOnlySpan<char> text = line.TrimStart();
            int length = 0;
            while (length < text.Length && char.IsAsciiLetter(text[length]))
            {
                length++;
            }

            count += IsStrongWord(default(SqlKeywords).Lookup(text[..length])) ? 1 : 0;
        }

        return count;
    }

    // ---- Reading the text again ----

    /// <summary>Reads the text again with a literal that ends at its line, and goes back to the beginning of the statement.</summary>
    private void ReadAgain(StatementMark mark, int literal)
    {
        int start = _tokens[literal].Start;
        KeepPostgresDiagnostics(mark);
        Rewind(mark);
        TokenData[] before = _tokens;
        (_endedLiterals ??= []).Add(start);
        _lexed = LexedText.Lex(_lexed.Text, _tree.Options.BackslashQuote, [.. _endedLiterals]);
        _tree.ReplaceText(_lexed);
        _tokens = _lexed.Tokens;
        _end = _tokens.Length - 1;

        // Up to the literal the tokens are the same, and the statements before this one keep what was noted on theirs.
        for (int i = 0; i < mark.Token; i++)
        {
            _tokens[i].Flags |= before[i].Flags & (TokenFlags.AsName | TokenFlags.Skipped);
        }

        _firstOfLine = null;
        _lexErrorPositions = null;
        _lastSyntaxError = mark.LastSyntaxError;
        _undecided?.RemoveAll(undecided => undecided.Position >= _tokens[mark.Token].Start);
        _stopReason = ParseErrorCode.None;
        Resume();
    }

    /// <summary>
    /// Renders PostgreSQL's notices and its error while the text is still read as PostgreSQL reads it. Then drops the errors
    /// of the current statement, which is parsed again.
    /// </summary>
    private void KeepPostgresDiagnostics(StatementMark mark)
    {
        if (_postgresDiagnostics is null)
        {
            ParseOutcome outcome = Outcome();
            Debug.Assert(outcome.FirstError is not null, "The quote that is left over is an error.");
            _postgresDiagnostics = [.. (outcome.Notices ?? []).Append(outcome.FirstError!.Value).Select(diagnostic => (diagnostic, SpanOf(diagnostic)))];
        }

        _errors?.RemoveRange(mark.Errors, _errors.Count - mark.Errors);
    }

    /// <summary>PostgreSQL's notices and its error, rendered before the text was read again.</summary>
    private void AddPostgresDiagnostics(ICollection<Diagnostic> diagnostics)
    {
        foreach ((RenderedDiagnostic diagnostic, TextSpan span) in _postgresDiagnostics!)
        {
            // A token that begins at the same place now is the better location: the literal that ends at its line.
            TextSpan now = diagnostic.Position < 0 ? default : SpanAt(diagnostic.Position);
            diagnostics.Add(CreateDiagnosticAt(diagnostic, isPostgres: true, now.Length > 0 ? now : span));
        }
    }

    /// <summary>Whether an error is the one that was rendered before the text was read again.</summary>
    private bool IsPostgresError(RenderedDiagnostic error)
    {
        if (_postgresDiagnostics is not [.., (RenderedDiagnostic first, _)])
        {
            return false;
        }

        return error.Id == first.Id && error.Position == first.Position && (error.Position >= 0 || error.Token == first.Token);
    }

    /// <summary>
    /// The warnings of this library about the literals that end at their line: that is where the quote is missing, while
    /// PostgreSQL finds the error where the shifted quotes make no sense any more. If PostgreSQL's error says of the same
    /// literal that it does not end, there is nothing to add.
    /// </summary>
    private void AddMissingQuotes(ICollection<Diagnostic> diagnostics)
    {
        foreach (int start in _endedLiterals ?? [])
        {
            RenderedDiagnostic error = _postgresDiagnostics![^1].Diagnostic;
            if (FindEndedLiteral(start) >= 0 && (error.Position != start || !error.Id.StartsWith("Unterminated", StringComparison.Ordinal)))
            {
                diagnostics.Add(CreateWarning(
                    "MissingQuote",
                    QuoteAt(_lexed.Text, start) == '"'
                        ? "a double quote is probably missing: the quoted identifier that begins here is read up to the end of its line"
                        : "a quote is probably missing: the string that begins here is read up to the end of its line",
                    start));
            }
        }
    }
}
