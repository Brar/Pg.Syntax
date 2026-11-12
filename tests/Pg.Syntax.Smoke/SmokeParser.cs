namespace Pg.Syntax.Smoke;

/// <summary>A tiny lexer and precedence-climbing parser for arithmetic, to build real trees for the smoke checks.</summary>
public sealed class SmokeParser
{
    private readonly SmokeTree _tree;
    private readonly List<SmokeToken> _tokens;
    private int _position;
    private int _errorCount;

    private SmokeParser(SmokeTree tree, List<SmokeToken> tokens)
    {
        _tree = tree;
        _tokens = tokens;
    }

    private SmokeToken Current => _tokens[_position];

    /// <summary>Parses <c>[expression] [';']</c>. Never throws: errors become missing nodes and tokens.</summary>
    public static SmokeRootSyntax Parse(string text, out int errorCount)
    {
        var tree = new SmokeTree(text);
        var parser = new SmokeParser(tree, Lex(tree, text));
        SmokeRootSyntax root = parser.ParseRoot();
        tree.SetRoot(root);
        tree.ErrorCount = errorCount = parser._errorCount;
        return root;
    }

    public static long Evaluate(SmokeExpressionSyntax expression) => expression switch
    {
        // No default arm: SmokeExpressionSyntax is closed, so the compiler checks that every node type is handled.
        NumberExpressionSyntax number => number.Value,
        ParenthesizedExpressionSyntax parenthesized => Evaluate(parenthesized.Expression),
        BinaryExpressionSyntax binary => binary.Operator.Kind switch
        {
            SmokeSyntaxKind.PlusToken => Evaluate(binary.Left) + Evaluate(binary.Right),
            SmokeSyntaxKind.MinusToken => Evaluate(binary.Left) - Evaluate(binary.Right),
            SmokeSyntaxKind.StarToken => Evaluate(binary.Left) * Evaluate(binary.Right),
            _ => Evaluate(binary.Right) is var divisor and not 0 ? Evaluate(binary.Left) / divisor : 0,
        },
        MissingSmokeExpressionSyntax => 0,
    };

    private static List<SmokeToken> Lex(SmokeTree tree, string text)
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

                    tokens.Add(tree.AddToken(SmokeSyntaxKind.NumberToken, text[start..position], start));
                    continue scan;
            }

            SmokeSyntaxKind kind = c switch
            {
                '+' => SmokeSyntaxKind.PlusToken,
                '-' => SmokeSyntaxKind.MinusToken,
                '*' => SmokeSyntaxKind.StarToken,
                '/' => SmokeSyntaxKind.SlashToken,
                '(' => SmokeSyntaxKind.OpenParenToken,
                ')' => SmokeSyntaxKind.CloseParenToken,
                ';' => SmokeSyntaxKind.SemicolonToken,
                _ => SmokeSyntaxKind.BadToken,
            };
            tokens.Add(tree.AddToken(kind, text.Substring(position, 1), position));
            position++;
        }

        tokens.Add(tree.AddToken(SmokeSyntaxKind.EndOfFileToken, "", text.Length));
        return tokens;
    }

    private static int Precedence(SmokeSyntaxKind kind) => kind switch
    {
        SmokeSyntaxKind.PlusToken or SmokeSyntaxKind.MinusToken => 1,
        SmokeSyntaxKind.StarToken or SmokeSyntaxKind.SlashToken => 2,
        _ => 0,
    };

    private SmokeToken Eat() => _tokens[_position++];

    private SmokeToken Missing(SmokeSyntaxKind kind)
    {
        _errorCount++;
        return _tree.AddToken(kind, "", Current.Position, isMissing: true);
    }

    private SmokeRootSyntax ParseRoot()
    {
        SmokeExpressionSyntax? expression =
            Current.Kind is SmokeSyntaxKind.SemicolonToken or SmokeSyntaxKind.EndOfFileToken ? null : ParseExpression(1);
        SmokeToken? semicolon = Current.Kind == SmokeSyntaxKind.SemicolonToken ? Eat() : null;
        while (Current.Kind != SmokeSyntaxKind.EndOfFileToken)
        {
            // Junk after the statement: skipped, one error each.
            _errorCount++;
            _position++;
        }

        return new SmokeRootSyntax(_tree, expression, semicolon, Eat());
    }

    private SmokeExpressionSyntax ParseExpression(int minPrecedence)
    {
        SmokeExpressionSyntax left = ParsePrimary();
        while (Precedence(Current.Kind) is var precedence && precedence >= minPrecedence && precedence > 0)
        {
            SmokeToken @operator = Eat();
            SmokeExpressionSyntax right = ParseExpression(precedence + 1);
            left = new BinaryExpressionSyntax(_tree, left, @operator, right);
        }

        return left;
    }

    private SmokeExpressionSyntax ParsePrimary()
    {
        switch (Current.Kind)
        {
            case SmokeSyntaxKind.NumberToken:
                return new NumberExpressionSyntax(_tree, Eat());
            case SmokeSyntaxKind.OpenParenToken:
                SmokeToken open = Eat();
                SmokeExpressionSyntax expression = ParseExpression(1);
                SmokeToken close = Current.Kind == SmokeSyntaxKind.CloseParenToken ? Eat() : Missing(SmokeSyntaxKind.CloseParenToken);
                return new ParenthesizedExpressionSyntax(_tree, open, expression, close);
            default:
                return new MissingSmokeExpressionSyntax(_tree, Missing(SmokeSyntaxKind.NumberToken));
        }
    }
}
