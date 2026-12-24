using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <summary>
/// The lines of a literal whose closing quote may be missing, as far as they tell where the literal should have ended: at
/// which of them another statement begins (syntax-tree.md §4.9). Empty lines are passed over, and so are comments behind them,
/// because they belong to what follows. This only looks at the text; a line is what the lexer takes for one.
/// </summary>
/// <param name="literal">The text of the literal with its opening quote.</param>
internal ref struct LiteralLines(ReadOnlySpan<char> literal)
{
    private readonly ReadOnlySpan<char> _literal = literal;
    private int _next;
    private bool _endsWithSemicolon;

    /// <summary>Where the current line begins in the literal. The first one begins with the quote.</summary>
    public int Start { get; private set; }

    /// <summary>The text of the current line, on the first one what stands behind the quote.</summary>
    public ReadOnlySpan<char> Line { get; private set; }

    /// <summary>Whether there is an empty line before the current one, and before that a line with something on it.</summary>
    public bool IsBehindEmptyLine { get; private set; }

    /// <summary>Whether the line before the current one ends with a semicolon.</summary>
    public bool IsBehindSemicolon { get; private set; }

    /// <summary>Whether the current line is not the first one of the literal, and is indented.</summary>
    public readonly bool IsIndented => Start > 0 && char.IsWhiteSpace(Line[0]);

    /// <summary>
    /// Whether the current line begins like a statement, as far as its first word can tell:
    /// <list type="bullet">
    /// <item>with a word that is hardly used for anything else, all of it in upper or in lower case. "Select" and "Update" are
    /// rather words of a sentence, and so is "with" if no table expression follows;</item>
    /// <item>or, if it is not indented, with any other word that begins statements, in upper case. Behind an empty line or a
    /// semicolon that can be lower case too, because no sentence begins so.</item>
    /// </list>
    /// </summary>
    public readonly bool BeginsStatement
    {
        get
        {
            ReadOnlySpan<char> text = Line.TrimStart();
            ReadOnlySpan<char> word = text[..WordLength(text)];
            SyntaxKind kind = default(SqlKeywords).Lookup(word);
            bool isUpper = !word.ContainsAnyInRange('a', 'z');
            bool isLower = !word.ContainsAnyInRange('A', 'Z');
            return Parser.IsStrongWord(kind)
                ? (isUpper || isLower) && (kind != SyntaxKind.WithKeyword || BeginsTableExpression(text[word.Length..].TrimStart()))
                : (isUpper || (isLower && (IsBehindEmptyLine || IsBehindSemicolon))) && text.Length == Line.Length
                    && (Parser.OtherStatementStarts.Contains(kind) || kind is SyntaxKind.TableKeyword or SyntaxKind.ValuesKeyword);
        }
    }

    /// <summary>
    /// Whether the current line begins with a word in lower case that begins statements, but also lines of prose, and is not
    /// indented. Behind an empty line or a semicolon <see cref="BeginsStatement"/> holds as well.
    /// </summary>
    public readonly bool MayBeginStatement
    {
        get
        {
            ReadOnlySpan<char> word = Line[..WordLength(Line)];
            SyntaxKind kind = default(SqlKeywords).Lookup(word);
            return !word.ContainsAnyInRange('A', 'Z') && (Parser.OtherStatementStarts.Contains(kind) || kind is SyntaxKind.TableKeyword or SyntaxKind.ValuesKeyword);
        }
    }

    private static int WordLength(ReadOnlySpan<char> text)
    {
        int length = 0;
        while (length < text.Length && (char.IsLetterOrDigit(text[length]) || text[length] == '_'))
        {
            length++;
        }

        return length;
    }

    /// <summary>Whether what follows WITH on its line can be a name with AS or a parenthesis behind it. The line can end anywhere.</summary>
    private static bool BeginsTableExpression(ReadOnlySpan<char> text)
    {
        int length = WordLength(text);
        ReadOnlySpan<char> rest = text[length..].TrimStart();
        return length == 0 ? text.IsEmpty || text[0] == '"'
            : rest.IsEmpty || rest[0] == '(' || text[..length].Equals("recursive", StringComparison.OrdinalIgnoreCase)
                || (rest.StartsWith("as", StringComparison.OrdinalIgnoreCase) && WordLength(rest) == 2);
    }

    /// <summary>
    /// Whether the current line, in the body of a function, can be the first one behind it: it begins like a statement, but it
    /// is not indented, and is not the BEGIN or the END of the body.
    /// </summary>
    public readonly bool CanFollowBody =>
        BeginsStatement && !IsIndented && default(SqlKeywords).Lookup(Line[..WordLength(Line)]) is not (SyntaxKind.BeginKeyword or SyntaxKind.EndKeyword);

    /// <summary>
    /// Whether the literal is meant to have statements in it, as the body of a function: it begins like one, on its first line
    /// or below that.
    /// </summary>
    public static bool IsBody(ReadOnlySpan<char> literal)
    {
        var lines = new LiteralLines(literal);
        return lines.MoveNext() && lines.BeginsStatement;
    }

    /// <summary>Goes to the next line with something on it. Returns whether there is one.</summary>
    public bool MoveNext()
    {
        bool isFirst = _next == 0;
        bool hasText = !isFirst && !Line.IsEmpty;
        IsBehindEmptyLine = false;
        IsBehindSemicolon = _endsWithSemicolon;
        bool isInComment = false;
        while (_next < _literal.Length)
        {
            Start = _next;
            int from = _next == 0 ? _literal.IndexOfAny('\'', '"') + 1 : _next;
            int rest = _literal[from..].IndexOfAny('\r', '\n');
            int end = rest < 0 ? _literal.Length : from + rest;
            _next = end + (_literal[end..].StartsWith("\r\n") ? 2 : 1);
            ReadOnlySpan<char> line = _literal[from..end];
            if (line.IsWhiteSpace())
            {
                IsBehindEmptyLine |= hasText;
            }
            else if (isInComment || (IsBehindEmptyLine && line.StartsWith("/*")))
            {
                isInComment = !line.Contains("*/", StringComparison.Ordinal);
            }
            else if (!(IsBehindEmptyLine && line.StartsWith("--")))
            {
                Line = line;
                _endsWithSemicolon = line.TrimEnd().EndsWith(";");
                return true;
            }
        }

        return false;
    }
}
