namespace Pg.Syntax.Smoke;

/// <summary>A tiny lexer and precedence-climbing parser for arithmetic, to build real trees for the smoke checks.</summary>
public sealed class SmokeParser
{
    private readonly List<SmokeToken> _tokens;
    private int _position;
    private int _errorCount;

    private SmokeParser(List<SmokeToken> tokens) => _tokens = tokens;

    private SmokeToken Current => _tokens[_position];

    /// <summary>Parses <c>[expression] [';']</c>. Never throws: errors become missing nodes and tokens.</summary>
    public static SmokeRootSyntax Parse(string text, out int errorCount)
    {
        var parser = new SmokeParser(Lex(text));
        SmokeRootSyntax root = parser.ParseRoot();
        errorCount = parser._errorCount;
        return root;
    }

    public static long Evaluate(SmokeExpressionSyntax expression) => expression switch
    {
        // No default arm: SmokeExpressionSyntax is closed, so the compiler checks that every node type is handled.
        NumberExpressionSyntax number => number.Value,
        ParenthesizedExpressionSyntax parenthesized => Evaluate(parenthesized.Expression),
        BinaryExpressionSyntax binary => binary.Operator.Kind switch
        {
            SmokeTokenKind.Plus => Evaluate(binary.Left) + Evaluate(binary.Right),
            SmokeTokenKind.Minus => Evaluate(binary.Left) - Evaluate(binary.Right),
            SmokeTokenKind.Star => Evaluate(binary.Left) * Evaluate(binary.Right),
            _ => Evaluate(binary.Right) is var divisor and not 0 ? Evaluate(binary.Left) / divisor : 0,
        },
        MissingSmokeExpressionSyntax => 0,
    };

    private static List<SmokeToken> Lex(string text)
    {
        List<SmokeToken> tokens = [with(capacity: text.Length + 1)];
        int position = 0;
        scan:
        while (true)
        {
            char c = position < text.Length ? text[position] : '\0';
            switch (c)
            {
                case '\0':
                    // A plain `break` would only leave the switch.
                    break scan;
                case ' ' or '\t' or '\r' or '\n':
                    position++;
                    continue scan;
                case >= '0' and <= '9':
                    int start = position;
                    while (position < text.Length && text[position] is >= '0' and <= '9')
                    {
                        position++;
                    }

                    tokens.Add(new SmokeToken(SmokeTokenKind.Number, text[start..position], start));
                    continue scan;
            }

            SmokeTokenKind kind = c switch
            {
                '+' => SmokeTokenKind.Plus,
                '-' => SmokeTokenKind.Minus,
                '*' => SmokeTokenKind.Star,
                '/' => SmokeTokenKind.Slash,
                '(' => SmokeTokenKind.OpenParen,
                ')' => SmokeTokenKind.CloseParen,
                ';' => SmokeTokenKind.Semicolon,
                _ => SmokeTokenKind.Bad,
            };
            tokens.Add(new SmokeToken(kind, text.Substring(position, 1), position));
            position++;
        }

        tokens.Add(new SmokeToken(SmokeTokenKind.EndOfFile, "", text.Length));
        return tokens;
    }

    private static int Precedence(SmokeTokenKind kind) => kind switch
    {
        SmokeTokenKind.Plus or SmokeTokenKind.Minus => 1,
        SmokeTokenKind.Star or SmokeTokenKind.Slash => 2,
        _ => 0,
    };

    private SmokeToken Eat() => _tokens[_position++];

    private SmokeToken Missing(SmokeTokenKind kind)
    {
        _errorCount++;
        return new SmokeToken(kind, "", Current.Position, IsMissing: true);
    }

    private SmokeRootSyntax ParseRoot()
    {
        SmokeExpressionSyntax? expression =
            Current.Kind is SmokeTokenKind.Semicolon or SmokeTokenKind.EndOfFile ? null : ParseExpression(1);
        SmokeToken? semicolon = Current.Kind == SmokeTokenKind.Semicolon ? Eat() : null;
        while (Current.Kind != SmokeTokenKind.EndOfFile)
        {
            // Junk after the statement: skipped, one error each.
            _errorCount++;
            _position++;
        }

        return new SmokeRootSyntax(expression, semicolon, Eat());
    }

    private SmokeExpressionSyntax ParseExpression(int minPrecedence)
    {
        SmokeExpressionSyntax left = ParsePrimary();
        while (Precedence(Current.Kind) is var precedence && precedence >= minPrecedence && precedence > 0)
        {
            SmokeToken @operator = Eat();
            SmokeExpressionSyntax right = ParseExpression(precedence + 1);
            left = new BinaryExpressionSyntax(left, @operator, right);
        }

        return left;
    }

    private SmokeExpressionSyntax ParsePrimary()
    {
        switch (Current.Kind)
        {
            case SmokeTokenKind.Number:
                return new NumberExpressionSyntax(Eat());
            case SmokeTokenKind.OpenParen:
                SmokeToken open = Eat();
                SmokeExpressionSyntax expression = ParseExpression(1);
                SmokeToken close = Current.Kind == SmokeTokenKind.CloseParen ? Eat() : Missing(SmokeTokenKind.CloseParen);
                return new ParenthesizedExpressionSyntax(open, expression, close);
            default:
                return new MissingSmokeExpressionSyntax(Missing(SmokeTokenKind.Number));
        }
    }
}
