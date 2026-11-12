using System.Text;

namespace Pg.Syntax.GrammarTools;

/// <summary>What a precedence declaration says about its tokens.</summary>
public enum Associativity
{
    /// <summary>The token has no precedence.</summary>
    None,
    Left,
    Right,
    NonAssoc,
}

/// <summary>One alternative of a nonterminal, as written in gram.y.</summary>
/// <param name="Lhs">The nonterminal.</param>
/// <param name="Rhs">The right-hand symbols by name; character tokens keep their quotes (<c>'('</c>).</param>
/// <param name="Line">The line bison records for the rule (yyrline): that of the alternative's first token (a symbol,
/// <c>%prec</c> or the action), or of the preceding <c>:</c> or <c>|</c> if it has none.</param>
/// <param name="PrecToken">The token of an explicit <c>%prec</c>, or null.</param>
/// <param name="Action">The action with its braces, or the empty string.</param>
/// <param name="ActionLine">The line the action starts on; 0 without an action.</param>
public sealed record GramYRule(string Lhs, IReadOnlyList<string> Rhs, int Line, string? PrecToken, string Action, int ActionLine);

/// <summary>A token or nonterminal declaration of gram.y.</summary>
/// <param name="TypeTag">The <c>&lt;tag&gt;</c> of its %type or %token line, or null.</param>
/// <param name="PrecedenceLevel">1 for the first precedence line, counting up; 0 if the symbol has none.</param>
public sealed record GramYSymbol(string Name, bool IsToken, string? TypeTag, int PrecedenceLevel, Associativity Associativity);

/// <summary>A C function of gram.y's epilogue.</summary>
public sealed record GramYFunction(string Name, int Line, string Body);

/// <summary>gram.y as its author wrote it: declarations, rules in source order, and the helper functions.</summary>
public sealed class GramYFile
{
    public required IReadOnlyList<GramYSymbol> Symbols { get; init; }

    public required IReadOnlyList<GramYRule> Rules { get; init; }

    public required IReadOnlyList<GramYFunction> Functions { get; init; }

    /// <summary>The C code before the grammar (<c>%{ … %}</c>), for the macros it defines.</summary>
    public required string Prologue { get; init; }

    public required int LineCount { get; init; }
}

/// <summary>
/// Reads gram.y (oracle.md 6.1): the prologue, the declarations, the rules with their actions and the epilogue.
/// It understands what gram.y uses, not all of bison: there are no mid-rule actions and no string aliases.
/// </summary>
public static class GramYReader
{
    public static GramYFile Read(string text)
    {
        var lexer = new Lexer(text);
        var symbols = new Dictionary<string, GramYSymbol>(StringComparer.Ordinal);
        var order = new List<string>();
        string prologue = "";
        int level = 0;

        // Declarations.
        Token token = lexer.Next();
        while (token.Kind != TokenKind.SectionSeparator)
        {
            switch (token.Kind)
            {
                case TokenKind.Prologue:
                    prologue = token.Text;
                    token = lexer.Next();
                    break;
                case TokenKind.Directive when token.Text is "%type" or "%token" or "%left" or "%right" or "%nonassoc":
                    string directive = token.Text;
                    token = lexer.Next();
                    string? tag = null;
                    if (token.Kind == TokenKind.Tag)
                    {
                        tag = token.Text;
                        token = lexer.Next();
                    }

                    Associativity associativity = directive switch
                    {
                        "%left" => Associativity.Left,
                        "%right" => Associativity.Right,
                        "%nonassoc" => Associativity.NonAssoc,
                        _ => Associativity.None,
                    };
                    if (associativity != Associativity.None)
                    {
                        level++;
                    }

                    for (; token.Kind is TokenKind.Identifier or TokenKind.CharLiteral; token = lexer.Next())
                    {
                        bool known = symbols.TryGetValue(token.Text, out GramYSymbol? symbol);
                        symbol ??= new GramYSymbol(token.Text, IsToken: directive != "%type", tag, 0, Associativity.None);
                        if (!known)
                        {
                            order.Add(token.Text);
                        }

                        if (associativity != Associativity.None)
                        {
                            symbol = symbol with { PrecedenceLevel = level, Associativity = associativity };
                        }
                        else if (tag is not null)
                        {
                            symbol = symbol with { TypeTag = tag };
                        }

                        symbols[token.Text] = symbol;
                    }

                    break;
                case TokenKind.End:
                    throw new InvalidDataException("gram.y: no %% found.");
                default:
                    token = lexer.Next();   // %union and its body, %expect 0, %parse-param {...}, ...
                    break;
            }
        }

        // Rules.
        var rules = new List<GramYRule>();
        token = lexer.Next();
        while (token.Kind == TokenKind.Identifier)
        {
            string lhs = token.Text;
            Token separator = lexer.Next();
            Expect(separator, TokenKind.Colon, "':' after " + lhs);
            while (true)
            {
                var rhs = new List<string>();
                int line = 0;
                string? prec = null;
                string action = "";
                int actionLine = 0;
                for (token = lexer.Next(); ; token = lexer.Next())
                {
                    // Bison's location of a rule starts at its first token of any kind: a symbol, %prec or the action.
                    if (line == 0 && token.Kind is TokenKind.Identifier or TokenKind.CharLiteral or TokenKind.Directive or TokenKind.Action)
                    {
                        line = token.Line;
                    }

                    if (token.Kind is TokenKind.Identifier or TokenKind.CharLiteral)
                    {
                        if (actionLine != 0)
                        {
                            throw new InvalidDataException($"gram.y:{token.Line}: a symbol follows an action (mid-rule actions are not expected).");
                        }

                        rhs.Add(token.Text);
                    }
                    else if (token.Kind == TokenKind.Directive && token.Text == "%prec")
                    {
                        token = lexer.Next();
                        Expect(token, TokenKind.Identifier, "a token after %prec");
                        prec = token.Text;
                    }
                    else if (token.Kind == TokenKind.Action)
                    {
                        if (actionLine != 0)
                        {
                            throw new InvalidDataException($"gram.y:{token.Line}: a second action in one alternative.");
                        }

                        action = token.Text;
                        actionLine = token.Line;
                    }
                    else
                    {
                        break;
                    }
                }

                // A rule without any token is located at the end of the ':' or '|' before it.
                rules.Add(new GramYRule(lhs, rhs, line == 0 ? separator.Line : line, prec, action, actionLine));
                if (token.Kind == TokenKind.Semicolon)
                {
                    break;
                }

                Expect(token, TokenKind.Pipe, "'|' or ';' in " + lhs);
                separator = token;
            }

            if (!symbols.ContainsKey(lhs))
            {
                symbols[lhs] = new GramYSymbol(lhs, IsToken: false, null, 0, Associativity.None);
                order.Add(lhs);
            }

            token = lexer.Next();
        }

        Expect(token, TokenKind.SectionSeparator, "the second %%");

        return new GramYFile
        {
            Symbols = [.. order.Select(name => symbols[name])],
            Rules = rules,
            Functions = ReadFunctions(text, lexer.Position, lexer.Line),
            Prologue = prologue,
            LineCount = text.AsSpan().Count('\n'),
        };
    }

    private static void Expect(Token token, TokenKind kind, string what)
    {
        if (token.Kind != kind)
        {
            throw new InvalidDataException($"gram.y:{token.Line}: expected {what}, found {token.Kind} '{token.Text}'.");
        }
    }

    /// <summary>
    /// The functions of the epilogue. PostgreSQL's style puts the function name at the start of a line, directly
    /// followed by its parameter list, and the body's braces in column 0.
    /// </summary>
    private static List<GramYFunction> ReadFunctions(string text, int start, int startLine)
    {
        var functions = new List<GramYFunction>();
        int line = startLine;
        int headerStart = start;
        int i = start;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (CCode.TrySkipNonCode(text, ref i, ref line))
            {
            }
            else if (c == ';')
            {
                i++;
                headerStart = i;
            }
            else if (c == '{')
            {
                int bodyLine = line;
                int bodyStart = i;
                CCode.SkipBlock(text, ref i, ref line);
                string header = text[headerStart..bodyStart];
                string? name = null;
                foreach (string headerLine in header.Split('\n'))
                {
                    int paren = headerLine.IndexOf('(', StringComparison.Ordinal);
                    if (paren > 0 && headerLine.AsSpan(0, paren).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_") < 0)
                    {
                        name = headerLine[..paren];
                        break;
                    }
                }

                if (name is not null)
                {
                    functions.Add(new GramYFunction(name, bodyLine, text[bodyStart..i]));
                }

                headerStart = i;
            }
            else
            {
                i++;
            }
        }

        return functions;
    }

    private enum TokenKind
    {
        End,
        Identifier,
        CharLiteral,
        Colon,
        Pipe,
        Semicolon,
        Directive,
        Tag,
        Action,
        Prologue,
        SectionSeparator,
        Other,
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Line);

    private sealed class Lexer(string text)
    {
        private int _position;

        public int Position => _position;

        public int Line { get; private set; } = 1;

        public Token Next()
        {
            while (true)
            {
                if (_position >= text.Length)
                {
                    return new Token(TokenKind.End, "", Line);
                }

                char c = text[_position];
                if (c == '\n')
                {
                    Line++;
                    _position++;
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    _position++;
                    continue;
                }

                int line = Line;
                int start = _position;
                if (c == '/' && Peek(1) is '*' or '/')
                {
                    int lineNumber = Line;
                    CCode.TrySkipNonCode(text, ref _position, ref lineNumber);
                    Line = lineNumber;
                    continue;
                }

                if (c == '%')
                {
                    if (Peek(1) == '%')
                    {
                        _position += 2;
                        return new Token(TokenKind.SectionSeparator, "%%", line);
                    }

                    if (Peek(1) == '{')
                    {
                        int end = text.IndexOf("%}", _position, StringComparison.Ordinal);
                        string body = text[(_position + 2)..end];
                        Line += body.AsSpan().Count('\n');
                        _position = end + 2;
                        return new Token(TokenKind.Prologue, body, line);
                    }

                    _position++;
                    while (_position < text.Length && (char.IsAsciiLetterOrDigit(text[_position]) || text[_position] is '-' or '_'))
                    {
                        _position++;
                    }

                    return new Token(TokenKind.Directive, text[start.._position], line);
                }

                if (c == '{')
                {
                    int lineNumber = Line;
                    CCode.SkipBlock(text, ref _position, ref lineNumber);
                    Line = lineNumber;
                    return new Token(TokenKind.Action, text[start.._position], line);
                }

                if (c == '\'')
                {
                    _position++;
                    if (text[_position] == '\\')
                    {
                        _position++;
                    }

                    _position += 2;
                    return new Token(TokenKind.CharLiteral, text[start.._position], line);
                }

                if (c == '<')
                {
                    int end = text.IndexOf(">", _position, StringComparison.Ordinal);
                    _position = end + 1;
                    return new Token(TokenKind.Tag, text[(start + 1)..end], line);
                }

                if (char.IsAsciiLetter(c) || c == '_')
                {
                    while (_position < text.Length && (char.IsAsciiLetterOrDigit(text[_position]) || text[_position] == '_'))
                    {
                        _position++;
                    }

                    return new Token(TokenKind.Identifier, text[start.._position], line);
                }

                _position++;
                TokenKind kind = c switch
                {
                    ':' => TokenKind.Colon,
                    '|' => TokenKind.Pipe,
                    ';' => TokenKind.Semicolon,
                    _ => TokenKind.Other,
                };
                if (c == '"')
                {
                    _position = text.IndexOf("\"", _position, StringComparison.Ordinal) + 1;
                }

                return new Token(kind, text[start.._position], line);
            }
        }

        private char Peek(int offset) => _position + offset < text.Length ? text[_position + offset] : '\0';
    }
}

/// <summary>Just enough C lexing to find the ends of blocks and to read code without its comments and literals.</summary>
internal static class CCode
{
    /// <summary>Skips a comment, a string literal or a character literal that starts at <paramref name="i"/>, if there is one.</summary>
    public static bool TrySkipNonCode(string text, ref int i, ref int line)
    {
        char c = text[i];
        char next = i + 1 < text.Length ? text[i + 1] : '\0';
        if (c == '/' && next == '*')
        {
            int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
            end = end < 0 ? text.Length : end + 2;
            line += text.AsSpan(i, end - i).Count('\n');
            i = end;
            return true;
        }

        if (c == '/' && next == '/')
        {
            int end = text.IndexOf("\n", i, StringComparison.Ordinal);
            i = end < 0 ? text.Length : end;
            return true;
        }

        if (c is '"' or '\'')
        {
            int j = i + 1;
            while (j < text.Length && text[j] != c)
            {
                if (text[j] == '\\')
                {
                    j++;
                }

                if (text[j] == '\n')
                {
                    line++;
                }

                j++;
            }

            i = j + 1;
            return true;
        }

        return false;
    }

    /// <summary>Moves <paramref name="i"/> from an opening brace to just after its closing brace.</summary>
    public static void SkipBlock(string text, ref int i, ref int line)
    {
        int depth = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (TrySkipNonCode(text, ref i, ref line))
            {
            }
            else
            {
                i++;
                if (c == '{')
                {
                    depth++;
                }
                else if (c == '}' && --depth == 0)
                {
                    return;
                }
            }
        }

        throw new InvalidDataException($"gram.y:{line}: a block is not closed.");
    }

    /// <summary>
    /// The code with every comment removed and every string and character literal reduced to its quotes, so that
    /// pattern matching sees code only. Line breaks are kept, so offsets still map to lines.
    /// </summary>
    public static string StripNonCode(string text, bool keepStrings = false)
    {
        var result = new StringBuilder(text.Length);
        int i = 0;
        int line = 0;
        while (i < text.Length)
        {
            int start = i;
            if (TrySkipNonCode(text, ref i, ref line))
            {
                ReadOnlySpan<char> skipped = text.AsSpan(start, i - start);
                if (skipped[0] is '"' or '\'')
                {
                    if (keepStrings)
                    {
                        result.Append(skipped);
                        continue;
                    }

                    result.Append(skipped[0]).Append(skipped[0]);
                }

                result.Append('\n', skipped.Count('\n'));
            }
            else
            {
                result.Append(text[i]);
                i++;
            }
        }

        return result.ToString();
    }
}
