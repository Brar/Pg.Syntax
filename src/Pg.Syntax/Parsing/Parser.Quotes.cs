using System.Diagnostics;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Parsing;

/// <content>
/// A quote that is missing (syntax-tree.md §4.9). Its literal ends at the opening quote of the next one, so from there on
/// text and literals have changed places, and the last quote of the text is left over: it takes the rest with it. When a
/// statement has an error and a quote is left over somewhere, the parser looks for the place where the quote is missing, and
/// reads the text again: with the literal ended at its line, before the next statement, or before another literal on its line;
/// or without the quote that ends a literal whose opening one is missing.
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
    private const int LiteralsBefore = 2;

    /// <summary>What a parser is told that only compares two readings of a part of a text.</summary>
    /// <param name="QuoteRepairs">What is done about the quote in this reading.</param>
    /// <param name="AttemptsLimit">How many tokens it may read to try corrections.</param>
    private sealed record Comparison(QuoteRepair[]? QuoteRepairs, long AttemptsLimit);

    private readonly bool _isComparing;                 // this parser only compares two readings of a part of the text
    private QuoteRepair[]? _quoteRepairs;               // what is done about the quotes whose partner is missing
    private int _hiddenErrors;                          // the errors that are not reported because the lexer has reported something there
    private List<(RenderedDiagnostic Diagnostic, TextSpan Span)>? _postgresDiagnostics;    // what PostgreSQL reports, if the text was read again since
    private long _compared;                             // the characters that were parsed to compare readings
    private long _comparedAttempts;                     // the tokens that the attempts have read there
    private long _triedLines;                           // the characters that were parsed to see whether a line begins a statement
    private Dictionary<int, List<QuoteRepair>>? _readings;          // FindReadings by the start of the literal
    private Dictionary<int, List<QuoteRepair>>? _repairsInLine;     // the same for FindRepairsInLine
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
        _quoteRepairs is not null && Array.Exists(_quoteRepairs, literal => QuoteAt(_lexed, literal.Start) == quote);

    /// <summary>
    /// The token at which a statement ends in any case, or the end of the text: the statement has a literal without its closing
    /// quote, and the next line begins like a statement. The grammar would often take the word for a name: <c>SELECT 'a;</c>
    /// and on the next line <c>DELETE FROM t;</c> would be a query with a column called DELETE.
    /// </summary>
    /// <param name="first">The statement's first token.</param>
    private int FindEndBehindLiteral(int first)
    {
        int end = _end;
        if (_quoteRepairs is null || _mode != SqlParseMode.Default)
        {
            return end;
        }

        // If the literal has not swallowed the semicolon, the word can go on with a statement that has others as its parts.
        SyntaxKind word = _tokens[first].Kind;
        foreach ((int start, _, _) in _quoteRepairs)
        {
            if (start >= _tokens[first].Start && FindRepairedLiteral(start) is >= 0 and int literal)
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
    private int FindRepairedLiteral(int start)
    {
        int token = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
        return token >= 0 && (_tokens[token].Flags & TokenFlags.Unterminated) != 0 ? token : -1;
    }

    private static readonly Comparer<TokenData> s_byStart = Comparer<TokenData>.Create(static (x, y) => x.Start.CompareTo(y.Start));

    /// <summary>
    /// The quote of a literal or a quoted identifier, or U+0000 for a token of another kind and for a word. A word of one letter
    /// directly before a quote is taken for a prefix, so the answer says something only of a token that has a line end in it,
    /// that does not end, or that has a quote as its last character (<see cref="ClosingTouchesWord"/>).
    /// </summary>
    private static char QuoteOf(LexedText lexed, int token) => lexed.Tokens[token].Kind switch
    {
        SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken
            or SyntaxKind.IdentifierToken or SyntaxKind.UnicodeIdentifierToken => QuoteAt(lexed, lexed.Tokens[token].Start),
        _ => '\0',
    };

    /// <summary>The quote of what begins at a place in the text: <c>'</c>, also behind E, B, X or U&amp;; <c>"</c>, or U+0000 for neither.</summary>
    private static char QuoteAt(LexedText lexed, int start)
    {
        ReadOnlySpan<char> text = lexed.Text.AsSpan(0, lexed.End);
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
            LexedText literal = LexedText.Lex(_lexed.TextOf(token).ToString(), _tree.Options.BackslashQuote, [new QuoteRepair(0, 0)]);
            _lastContinued = (_tokens[token].Start, (literal.Tokens[0].Flags & TokenFlags.Unterminated) != 0);
        }

        return _lastContinued.CanEnd;
    }

    // ---- Which literal ----

    /// <summary>
    /// What to do about the quote that is missing, or null. PostgreSQL finds an error where the literal ends that has swallowed
    /// the beginning of the next one, or a little later. So the candidates are the last literals of several lines before the
    /// error and the first one behind it. And where text and literals have changed places, their quotes touch words: the first
    /// such literal of the statement is a candidate as well, and the first one behind the error. The part of the text up to a
    /// little behind the error is parsed with each repair, and as it is. The reading with the fewest problems wins.
    /// </summary>
    /// <param name="first">The first token of the statement.</param>
    /// <param name="error">The token of its error.</param>
    private QuoteRepair? FindBrokenLiteral(int first, int error, char quote)
    {
        Span<int> candidates = stackalloc int[LiteralsBefore + 3];
        candidates.Fill(-1);
        Span<int> before = candidates[..LiteralsBefore];        // the nearest one first
        ref int behind = ref candidates[LiteralsBefore];
        ref int touchingBehind = ref candidates[LiteralsBefore + 1];
        ref int touching = ref candidates[LiteralsBefore + 2];
        int semicolon = -1;
        int limit = _tokens[error].Start + QuoteWindow;
        for (int i = first; i < _end && _tokens[i].Start <= limit && semicolon < 0; i++)
        {
            if (i >= error && _tokens[i].Kind == SyntaxKind.SemicolonToken && EndsStatement(i))
            {
                semicolon = i;
            }
            else if (QuoteOf(_lexed, i) == quote)
            {
                if (TouchesWord(_tokens[i], quote))
                {
                    touching = touching < 0 ? i : touching;
                    touchingBehind = i > error && touchingBehind < 0 ? i : touchingBehind;
                }

                if (CanEndAtItsLine(i) && i < error)
                {
                    before[..^1].CopyTo(before[1..]);
                    before[0] = i;
                }
                else if (behind < 0 && CanEndAtItsLine(i))
                {
                    behind = i;
                    limit = Math.Max(limit, EndOfFinished(i) + QuoteWindow);
                }
            }
        }

        int start = _tokens[first].Start;
        if (_tokens[error].Start - start > LongestComparison)
        {
            // A long list of values: without looking further the literal that ends where the error is, or the next one.
            int nearest = before[0] >= 0 && before[0] >= error - 3 ? before[0] : behind >= 0 ? behind : before[0];
            return nearest < 0 ? null : new QuoteRepair(_tokens[nearest].Start, _tokens[nearest].Start);
        }

        // Of readings that are equally good the first one is taken.
        List<QuoteRepair> readings = [];
        for (int i = 0; i < candidates.Length; i++)
        {
            int candidate = candidates[i];
            if (candidate >= 0 && !candidates[..i].Contains(candidate) && CanEndAtItsLine(candidate))
            {
                readings.AddRange(FindReadings(_tokens[candidate], quote));
            }

            if (candidate >= 0 && i > LiteralsBefore && !(i > LiteralsBefore + 1 && candidate == touchingBehind))
            {
                readings.AddRange(FindRepairsInLine(_tokens[candidate], quote));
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
            foreach (QuoteRepair reading in readings)
            {
                end = Math.Max(end, reading.Place);
            }

            end = Math.Min(end + QuoteWindow, _lexed.VisibleEnd);
            int rest = _lexed.Text.AsSpan(end, _lexed.VisibleEnd - end).IndexOfAny('\r', '\n');
            end = rest < 0 ? _lexed.VisibleEnd : end + rest;
        }

        QuoteRepair? best = null;
        int fewest = int.MaxValue;
        foreach (QuoteRepair reading in readings)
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
    private List<QuoteRepair> FindReadings(TokenData literal, char quote)
    {
        _readings ??= [];
        if (_readings.TryGetValue(literal.Start, out List<QuoteRepair>? readings))
        {
            return readings;        // many faulty statements can stand before the same literal
        }

        _readings[literal.Start] = readings = [new QuoteRepair(literal.Start, literal.Start)];
        if (quote != '\'')
        {
            return readings;
        }

        ReadOnlySpan<char> text = _lexed.Text.AsSpan(literal.Start, Math.Min(literal.Length, LongestComparison));
        bool isBody = LiteralLines.IsBody(text);
        int behindEmptyLine = -1;       // where it ends then: the beginning of the last line that belongs to it
        int statement = -1;
        int last = 0;
        var lines = new LiteralLines(text);
        while (lines.MoveNext())
        {
            if (lines.Start > 0 && (isBody ? lines.CanFollowBody
                : lines.BeginsStatement || (statement < 0 && lines.MayBeginStatement && ParsesAsStatement(literal.Start + lines.Start))))
            {
                behindEmptyLine = lines.IsBehindEmptyLine && behindEmptyLine < 0 ? last : behindEmptyLine;
                statement = isBody || statement < 0 ? last : statement;
            }

            last = lines.Start;
        }

        // Of two readings that are equally good the first one is taken.
        if (behindEmptyLine > 0)
        {
            readings.Add(new QuoteRepair(literal.Start, literal.Start + behindEmptyLine));
        }

        if (statement > 0 && statement != behindEmptyLine)
        {
            readings.Add(new QuoteRepair(literal.Start, literal.Start + statement));
        }

        return readings;
    }

    /// <summary>
    /// What can be done about a literal if there is another one on the line of the missing quote:
    /// <list type="bullet">
    /// <item><c>('a, 'b')</c>: the closing quote of <c>'a, '</c> touches a word. So it is the opening one of the next literal,
    /// and this one ends before a comma, a parenthesis or an operator between them, the first or the last one;</item>
    /// <item><c>(a', 'b')</c>: the opening quote of <c>', '</c> touches a word. So it is the closing one of a literal whose own
    /// opening quote is missing, and it is passed over. What should be a literal is read as names then.</item>
    /// </list>
    /// The second one is tried first, because a word and an empty literal can be valid as well: <c>SELECT a'', 'b'</c>. Only if
    /// text stands behind a quote with a prefix, <c>E'a, 'b'</c>, the prefix is rather one than a name.
    /// </summary>
    private List<QuoteRepair> FindRepairsInLine(TokenData literal, char quote)
    {
        _repairsInLine ??= [];
        if (_repairsInLine.TryGetValue(literal.Start, out List<QuoteRepair>? readings))
        {
            return readings;        // the literal can be long
        }

        _repairsInLine[literal.Start] = readings = [];
        int opening = FindQuote(literal, quote);
        bool closingTouches = ClosingTouchesWord(literal, opening, quote);
        bool hasPrefix = closingTouches && opening > literal.Start && !(char.IsWhiteSpace(_lexed.Text[opening + 1]) || ",)|=".Contains(_lexed.Text[opening + 1], StringComparison.Ordinal));
        var passOver = new QuoteRepair(opening, opening, QuoteRepairKind.PassOver);
        if (OpeningTouchesWord(literal, opening) && !hasPrefix)
        {
            readings.Add(passOver);
        }

        if (!closingTouches)
        {
            return readings;
        }

        // The last line of the literal, without its quotes.
        ReadOnlySpan<char> content = _lexed.Text.AsSpan(opening + 1, literal.End - opening - 2);
        int line = content.LastIndexOfAny('\r', '\n') + 1;
        content = content[line..];
        int first = content.IndexOfAny(",)|=");
        int last = content.LastIndexOfAny(",)|=");
        int word = content.IndexOf(" and ", StringComparison.OrdinalIgnoreCase) is >= 0 and int and ? and : content.IndexOf(" or ", StringComparison.OrdinalIgnoreCase);
        foreach (int place in (ReadOnlySpan<int>)[first, last, word])
        {
            if (place >= 0)
            {
                // The operator can have two characters.
                var reading = new QuoteRepair(literal.Start, opening + 1 + line + content[..place].TrimEnd(" \t|=<>").Length, QuoteRepairKind.EndAtPlace);
                if (readings is not [.., var previous] || previous != reading)
                {
                    readings.Add(reading);
                }
            }
        }

        if (hasPrefix)
        {
            readings.Add(passOver);
        }

        return readings;
    }

    /// <summary>
    /// Whether text and literals have changed places at a literal: its closing quote, or its opening one if it has no other,
    /// stands directly beside a word. An opening one alone says little, because <c>date'2020-01-01'</c> is right.
    /// </summary>
    private bool TouchesWord(TokenData literal, char quote)
    {
        int opening = FindQuote(literal, quote);
        return ClosingTouchesWord(literal, opening, quote) || ((literal.Flags & TokenFlags.Unterminated) != 0 && OpeningTouchesWord(literal, opening));
    }

    /// <summary>The place of the opening quote, behind the prefix of the literal.</summary>
    private int FindQuote(TokenData literal, char quote) => literal.Start + _lexed.Text.AsSpan(literal.Start).IndexOf(quote);

    /// <summary>Also the prefix of a literal can be the end of a word: <c>b', '</c>.</summary>
    private bool OpeningTouchesWord(TokenData literal, int opening) => opening > literal.Start || IsBehindWord(_lexed, opening);

    /// <summary>Whether the character before a place is neither blank nor one behind which a literal usually begins.</summary>
    private static bool IsBehindWord(LexedText lexed, int place) =>
        place > lexed.Start && !char.IsWhiteSpace(lexed.Text[place - 1]) && !"(,=<>|+-*/[;:~&{".Contains(lexed.Text[place - 1], StringComparison.Ordinal);

    /// <summary>A line end behind the quote counts as a word: a literal can begin with an empty line, but hardly anything ends so.</summary>
    private bool ClosingTouchesWord(TokenData literal, int opening, char quote)
    {
        if (literal.End - 1 <= opening || _lexed.Text[literal.End - 1] != quote || literal.End >= _lexed.VisibleEnd)
        {
            return false;
        }

        char behind = _lexed.Text[literal.End];
        return behind is '\r' or '\n' || !(char.IsWhiteSpace(behind) || behind is ',' or ')' or ';' or ']' or ':');
    }

    /// <summary>
    /// Whether a statement stands at a place in the text that would be inside of a literal otherwise: up to its semicolon the
    /// text can be parsed. That semicolon has to be close, and there is a budget for all such lines, because a text can have
    /// many that begin with such a word: the configuration of a router, or a list of steps.
    /// </summary>
    private bool ParsesAsStatement(int place)
    {
        int end = Math.Min(place + QuoteWindow, _lexed.VisibleEnd);
        if (_triedLines + end - place > (TextLength / 4) + (5 * LongestComparison))
        {
            return false;
        }

        _cancellationToken.ThrowIfCancellationRequested();
        _triedLines += end - place;
        LexedText part = LexedText.Lex(_lexed.Text[place..end], _tree.Options.BackslashQuote);
        var options = new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError, BackslashQuote = _tree.Options.BackslashQuote };
        Parser parser = Run(part, _mode, options, null, out _, new Comparison(null, 0));
        int semicolon = Array.FindIndex(part.Tokens, static token => token.Kind == SyntaxKind.SemicolonToken);
        return semicolon > 0 && parser._pos > semicolon;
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
        if (_compared + length > (TextLength / 4) + (15 * LongestComparison) || ComparedAttemptsLeft <= 0)
        {
            return false;
        }

        _cancellationToken.ThrowIfCancellationRequested();
        _compared += length;
        return true;
    }

    /// <summary>The length of what is parsed, which can be a part of the text.</summary>
    private int TextLength => _lexed.End - _lexed.Start;

    private long ComparedAttemptsLeft => 200_000 + (2L * _end) - _comparedAttempts;

    /// <summary>
    /// How bad a reading of a part of the text is: its errors, also those that nobody would see, the words that are no SQL, and
    /// the literals of several lines with the statements in them.
    /// </summary>
    /// <param name="ended">The literal whose quote is missing in this reading, or null for PostgreSQL's.</param>
    /// <param name="limit">What the best reading so far has: more need not be counted.</param>
    private int CountProblems(int start, int end, QuoteRepair? ended, int limit)
    {
        QuoteRepair[]? repairs = ended is { } literal ? [new QuoteRepair(literal.Start - start, literal.Place - start, literal.Kind)] : null;
        LexedText part = LexedText.Lex(_lexed.Text[start..end], _tree.Options.BackslashQuote, repairs);
        var options = new ParseOptions { MaxDiagnostics = Math.Min(limit / PerError, MostErrors) + 1, BackslashQuote = _tree.Options.BackslashQuote };
        Parser parser = Run(part, _mode, options, null, out _, new Comparison(repairs, ComparedAttemptsLeft));
        _comparedAttempts += parser._allAttemptsRead;
        int problems = (parser._errors?.Count ?? 0) + parser._hiddenErrors + (ended is null ? 0 : 1);
        foreach (LexDiagnostic diagnostic in part.Diagnostics)
        {
            problems += diagnostic.IsError ? 1 : 0;
        }

        // Where the part ends inside of a literal, the literal goes on in the text.
        int last = part.Tokens.Length - 2;
        if (end < _lexed.VisibleEnd && last >= 0 && (part.Tokens[last].Flags & TokenFlags.Unterminated) != 0 && part.Tokens[last].Start + start != ended?.Start)
        {
            problems--;
        }

        if (problems > MostErrors)
        {
            return int.MaxValue;
        }

        // A repair in a line can tear a literal that was right. Then the text between two literals has become one, with a
        // statement in it: SET b = 'c, d' without a semicolon, and then INSERT INTO e VALUES ('it's'). It begins directly
        // behind a word, and is no body.
        int torn = repairs is [{ Kind: not QuoteRepairKind.EndAtLine } inLine] ? inLine.Start : int.MaxValue;
        problems = (problems + CountSentences(part)) * PerError;
        int literals = 0;
        for (int i = 0; i <= last; i++)
        {
            if (QuoteOf(part, i) != '\0' && HasSeveralLines(part, i))
            {
                literals++;
                int begin = part.Tokens[i].Start;
                problems += WeighLiteral(part.TextOf(i), canBeBody: begin <= torn || !IsBehindWord(part, begin));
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
    private static int WeighLiteral(ReadOnlySpan<char> literal, bool canBeBody)
    {
        bool isBody = canBeBody && LiteralLines.IsBody(literal);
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

    /// <summary>
    /// Reads the text again with a literal that ends without its quote, or without the quote that is passed over, and goes back
    /// to the beginning of the statement.
    /// </summary>
    private void ReadAgain(ref StatementMark mark, QuoteRepair repair)
    {
        int start = repair.Start;
        int literal = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
        literal = literal >= 0 ? literal : ~literal - 1;        // a quote behind the prefix of its literal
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
        _quoteRepairs = [.. _quoteRepairs ?? [], repair];
        _lexed = LexedText.Lex(_lexed.Source, TextSpan.FromBounds(_lexed.Start, _lexed.End), _tree.Options.BackslashQuote, _quoteRepairs, _cancellationToken);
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
        _readings = null;
        _repairsInLine = null;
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
    /// The warnings of this library about the literals that end without their quote, and about the quotes that are passed over:
    /// that is where one is missing, while PostgreSQL finds the error where the shifted quotes make no sense any more. If
    /// PostgreSQL's error says of the same literal that it does not end, there is nothing to add. When the text was read again
    /// for the other kind of quote, what was repaired can be a part of another literal, and then there is no warning either.
    /// </summary>
    private void AddMissingQuotes(ICollection<Diagnostic> diagnostics)
    {
        foreach ((int start, int place, QuoteRepairKind kind) in _quoteRepairs ?? [])
        {
            RenderedDiagnostic error = _postgresDiagnostics![^1].Diagnostic;
            bool isDouble = QuoteAt(_lexed, start) == '"';
            if (kind == QuoteRepairKind.PassOver)
            {
                int token = Array.BinarySearch(_tokens, 0, _end, new TokenData { Start = start }, s_byStart);
                if (token >= 0 && IsPassedOverQuote(_tokens[token]))
                {
                    diagnostics.Add(CreateWarning(
                        "MissingQuote",
                        isDouble ? "a double quote is probably missing before this one: there is no quoted identifier that it ends"
                            : "a quote is probably missing before this one: there is no string that it ends",
                        start));
                }
            }
            else if (FindRepairedLiteral(start) >= 0 && (error.Position != start || !error.Id.StartsWith("Unterminated", StringComparison.Ordinal)))
            {
                string end = kind == QuoteRepairKind.EndAtPlace ? "up to what separates it from the next one" : place > start ? "up to the next statement" : "up to the end of its line";
                diagnostics.Add(CreateWarning(
                    "MissingQuote",
                    isDouble ? "a double quote is probably missing: the quoted identifier that begins here is read " + end
                        : "a quote is probably missing: the string that begins here is read " + end,
                    start));
            }
        }
    }
}
