using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The SQL/JSON function forms (docs/grammar-spec/chunk-13.md, DP-13-26 to DP-13-28; chunk-14.md, DP-14-28 to
/// DP-14-36).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: func_expr_common_subexpr (the JSON forms), json_aggregate_func, func_expr (json_aggregate_func
    /// filter_clause over_clause). The keyword and its <c>(</c> are the next two tokens. The form is closed at
    /// <paramref name="m"/> + 1.
    /// </summary>
    /// <param name="windowless">Whether this is a func_expr_windowless: then FILTER and OVER do not follow an aggregate.</param>
    private ExpressionSyntax ParseJsonForm(int m, SyntaxKind kind, bool windowless)
    {
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        ExpressionSyntax node;
        switch (kind)
        {
            case SyntaxKind.JsonKeyword:
                // JSON '(' json_value_expr json_key_uniqueness_constraint_opt ')'
                node = new JsonParseExpressionSyntax(_tree, keyword, open, ParseJsonValueExpr(), ParseJsonKeyUniqueness(), Expect(SyntaxKind.CloseParenToken));
                break;

            case SyntaxKind.JsonSerializeKeyword:
                node = new JsonSerializeExpressionSyntax(_tree, keyword, open, ParseJsonValueExpr(), ParseJsonReturning(), Expect(SyntaxKind.CloseParenToken));
                break;

            case SyntaxKind.JsonObjectKeyword:
                node = ParseJsonObject(keyword, open);
                break;

            case SyntaxKind.JsonArrayKeyword:
                node = ParseJsonArray(keyword, open);
                break;

            case SyntaxKind.JsonObjectaggKeyword:
                {
                    // One key and value; there is no list (DP-14-36).
                    JsonKeyValueSyntax member = ParseJsonNameAndValue(out _)!;
                    JsonNullClauseSyntax? nulls = ParseJsonNullClause();
                    JsonKeyUniquenessClauseSyntax? unique = ParseJsonKeyUniqueness();
                    JsonReturningClauseSyntax? returning = ParseJsonReturning();
                    int close = Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                    return new JsonObjectAggregateExpressionSyntax(
                        _tree, keyword, open, member, nulls, unique, returning, close,
                        windowless ? null : ParseOptFilterClause(), windowless ? null : FinishAggregate(m));
                }

            case SyntaxKind.JsonArrayaggKeyword:
                {
                    JsonValueExpressionSyntax element = ParseJsonValueExpr();
                    int order = LrMark();

                    // json_array_aggregate_order_by_clause_opt has the shape of sort_clause
                    OrderByClauseSyntax? orderBy = _cur == SyntaxKind.OrderKeyword ? ParseSortClause(out _) : null;
                    LrReduce(order);
                    JsonNullClauseSyntax? nulls = ParseJsonNullClause();
                    JsonReturningClauseSyntax? returning = ParseJsonReturning();
                    int close = Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                    return new JsonArrayAggregateExpressionSyntax(
                        _tree, keyword, open, element, orderBy, nulls, returning, close,
                        windowless ? null : ParseOptFilterClause(), windowless ? null : FinishAggregate(m));
                }

            default:
                {
                    // JSON_QUERY, JSON_EXISTS, JSON_VALUE: the clauses come in a fixed order (DP-13-28).
                    JsonValueExpressionSyntax document = ParseJsonValueExpr();
                    int comma = Expect(SyntaxKind.CommaToken);
                    ExpressionSyntax path = ParseAExpr();
                    JsonPassingClauseSyntax? passing = ParseJsonPassing();
                    bool isExists = kind == SyntaxKind.JsonExistsKeyword;
                    JsonReturningClauseSyntax? returning = isExists ? null : ParseJsonReturning();
                    JsonWrapperClauseSyntax? wrapper = kind == SyntaxKind.JsonQueryKeyword ? ParseJsonWrapper() : null;
                    JsonQuotesClauseSyntax? quotes = kind == SyntaxKind.JsonQueryKeyword ? ParseJsonQuotes() : null;
                    (JsonBehaviorClauseSyntax? onEmpty, JsonBehaviorClauseSyntax? onError) = ParseJsonBehaviorClause(onErrorOnly: isExists);
                    node = new JsonQueryExpressionSyntax(
                        _tree, keyword, open, document, comma, path, passing, returning, wrapper, quotes, onEmpty, onError,
                        Expect(SyntaxKind.CloseParenToken));
                    break;
                }
        }

        LrReduce(m);
        return node;
    }

    /// <summary>The over_clause of a JSON aggregate, and the end of its func_expr.</summary>
    private OverClauseSyntax? FinishAggregate(int m)
    {
        OverClauseSyntax? over = ParseOptOverClause();
        LrReduce(m);
        return over;
    }

    /// <summary>gram.y: json_value_expr, json_format_clause_opt.</summary>
    private JsonValueExpressionSyntax ParseJsonValueExpr()
    {
        int m = LrMark();
        var value = new JsonValueExpressionSyntax(_tree, ParseAExpr(), ParseJsonFormat());
        LrReduce(m);
        return value;
    }

    /// <summary>
    /// gram.y: json_format_clause_opt, json_format_clause. Only FORMAT before JSON begins it, as the filter tells
    /// (DP-14-31). The encoding is checked as soon as its name is read (CHK-14-07).
    /// </summary>
    private JsonFormatClauseSyntax? ParseJsonFormat()
    {
        int m = LrMark();
        JsonFormatClauseSyntax? format = null;
        if (_cur == ParserKinds.FormatLa)
        {
            int keyword = Eat();
            int json = Expect(SyntaxKind.JsonKeyword);
            int encodingKeyword = EatOptional(SyntaxKind.EncodingKeyword);
            int encoding = TokenHandle.None;
            if (encodingKeyword != TokenHandle.None)
            {
                int token = _pos;
                encoding = ExpectColId();
                if (!_stopped)
                {
                    string name = NameOf(token);
                    if (!name.Equals("utf8", StringComparison.OrdinalIgnoreCase) && !name.Equals("utf16", StringComparison.OrdinalIgnoreCase)
                        && !name.Equals("utf32", StringComparison.OrdinalIgnoreCase))
                    {
                        Check(ParseErrorCode.UnrecognizedJsonEncoding, Trigger.LastShifted, token, name);
                    }
                }
            }

            format = new JsonFormatClauseSyntax(_tree, keyword, json, encodingKeyword, encoding);
        }

        LrReduce(m);
        return format;
    }

    /// <summary>gram.y: json_returning_clause_opt.</summary>
    private JsonReturningClauseSyntax? ParseJsonReturning()
    {
        int m = LrMark();
        JsonReturningClauseSyntax? returning = _cur == SyntaxKind.ReturningKeyword
            ? new JsonReturningClauseSyntax(_tree, Eat(), ParseTypename(out _), ParseJsonFormat())
            : null;
        LrReduce(m);
        return returning;
    }

    /// <summary>
    /// gram.y: json_key_uniqueness_constraint_opt. WITH and WITHOUT always begin it, and KEYS is always taken
    /// (PREC-13-25).
    /// </summary>
    private JsonKeyUniquenessClauseSyntax? ParseJsonKeyUniqueness()
    {
        int m = LrMark();
        JsonKeyUniquenessClauseSyntax? unique = _cur is SyntaxKind.WithKeyword or SyntaxKind.WithoutKeyword
            ? new JsonKeyUniquenessClauseSyntax(_tree, Eat(), Expect(SyntaxKind.UniqueKeyword), EatOptional(SyntaxKind.KeysKeyword))
            : null;
        LrReduce(m);
        return unique;
    }

    /// <summary>gram.y: json_object_constructor_null_clause_opt, json_array_constructor_null_clause_opt.</summary>
    private JsonNullClauseSyntax? ParseJsonNullClause()
    {
        int m = LrMark();
        JsonNullClauseSyntax? nulls = _cur is SyntaxKind.NullKeyword or SyntaxKind.AbsentKeyword
            ? new JsonNullClauseSyntax(_tree, Eat(), Expect(SyntaxKind.OnKeyword), Expect(SyntaxKind.NullKeyword))
            : null;
        LrReduce(m);
        return nulls;
    }

    /// <summary>
    /// gram.y: json_name_and_value. <c>c_expr VALUE value</c> or <c>a_expr : value</c>: VALUE is taken only right
    /// after a primary (DP-14-33).
    /// </summary>
    /// <param name="plain">
    /// For the first argument of JSON_OBJECT: the expression, if neither VALUE nor a colon follows it. That means an
    /// ordinary argument list, and no node is returned. Otherwise null.
    /// </param>
    private JsonKeyValueSyntax? ParseJsonNameAndValue(out ExpressionSyntax? plain, bool firstOfJsonObject = false)
    {
        plain = null;

        // The key is parsed without ParseExpr, which guards the recursion of expressions: guard it here.
        if (!EnterRecursion())
        {
            return new JsonKeyValueSyntax(_tree, MissingExpression(), Missing(SyntaxKind.ColonToken), MissingJsonValue());
        }

        int m = LrMark();
        Operand key = ParseOperand(m, ExprFlags.None);
        int separator;
        if (key.Kind is not (OperandKind.Other or OperandKind.SignedNumber) && _cur == SyntaxKind.ValueKeyword)
        {
            separator = Eat();
        }
        else
        {
            key = ParseOperators(m, key, 0, ExprFlags.None);
            if (_cur != SyntaxKind.ColonToken && firstOfJsonObject)
            {
                plain = key.Node;
                LeaveRecursion();
                return null;
            }

            separator = Expect(SyntaxKind.ColonToken);
        }

        var member = new JsonKeyValueSyntax(_tree, key.Node, separator, _stopped ? MissingJsonValue() : ParseJsonValueExpr());
        LrReduce(m);
        LeaveRecursion();
        return member;
    }

    private JsonValueExpressionSyntax MissingJsonValue() => new(_tree, MissingExpression(), null);

    /// <summary>
    /// gram.y: func_expr_common_subexpr (JSON_OBJECT), json_name_and_value_list. Nothing but RETURNING, an ordinary
    /// argument list, or keys and values; the first argument decides (DP-13-26, DP-14-34).
    /// </summary>
    private ExpressionSyntax ParseJsonObject(int keyword, int open)
    {
        if (!IsAExprStart(_cur))
        {
            return new JsonObjectExpressionSyntax(_tree, keyword, open, [], [], null, null, ParseJsonReturning(), Expect(SyntaxKind.CloseParenToken));
        }

        int list = LrMark();
        FunctionArgumentSyntax? argument = null;
        JsonKeyValueSyntax? member = null;
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            argument = ParseFuncArgExpr(TokenHandle.None, out _);
        }
        else
        {
            member = ParseJsonNameAndValue(out ExpressionSyntax? plain, firstOfJsonObject: true);
            if (plain is not null)
            {
                argument = new FunctionArgumentSyntax(_tree, TokenHandle.None, TokenHandle.None, TokenHandle.None, plain);
            }
        }

        LrReduce(list);
        if (argument is not null)
        {
            return KeywordCall(keyword, open, ParseFuncArgListRest(list, argument));
        }

        NodeListMark nodes = BeginNodes();
        Add(member!);
        while (_cur == SyntaxKind.CommaToken)
        {
            AddSeparator(Eat());
            Add(ParseJsonNameAndValue(out _)!);
            LrReduce(list);
        }

        Separated<JsonKeyValueSyntax> members = TakeSeparated<JsonKeyValueSyntax>(nodes);
        return new JsonObjectExpressionSyntax(
            _tree, keyword, open, members.Nodes, members.Separators, ParseJsonNullClause(), ParseJsonKeyUniqueness(), ParseJsonReturning(),
            Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (JSON_ARRAY), json_value_expr_list. Nothing but RETURNING, a query, or
    /// values. A parenthesized select is the query only if a set operation or one of the select's clauses follows
    /// it (DP-13-27, DP-14-35).
    /// </summary>
    private ExpressionSyntax ParseJsonArray(int keyword, int open)
    {
        int list = LrMark();
        QuerySyntax? query = null;
        JsonValueExpressionSyntax? first = null;
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            query = ParseSelectStmt().Query;
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            int group = _pos;
            ParenKind inner = ParseParen(ParenMode.Primary, out Operand seed);
            if (inner == ParenKind.Subquery && ContinuesSelect(_cur))
            {
                query = ContinueSelect(list, list, _parenSelect, null, -1).Query;
            }
            else
            {
                // The group is the first primary of the first value.
                if (inner == ParenKind.Subquery)
                {
                    seed = FinishSubqueryPrimary(list, group);
                }

                if (seed.Kind == OperandKind.Row && _cur == SyntaxKind.OverlapsKeyword)
                {
                    seed = ParseOverlaps(list, seed);
                }

                ExpressionSyntax value = ParseOperators(list, seed, 0, ExprFlags.None).Node;
                first = new JsonValueExpressionSyntax(_tree, value, ParseJsonFormat());
                LrReduce(list);     // json_value_expr
            }
        }
        else if (IsAExprStart(_cur))
        {
            first = ParseJsonValueExpr();
        }
        else
        {
            // No values: also what bison tries before any token that does not fit.
            return new JsonArrayExpressionSyntax(_tree, keyword, open, [], [], null, ParseJsonReturning(), Expect(SyntaxKind.CloseParenToken));
        }

        if (query is not null)
        {
            return new JsonArrayQueryExpressionSyntax(
                _tree, keyword, open, query, ParseJsonFormat(), ParseJsonReturning(), Expect(SyntaxKind.CloseParenToken));
        }

        LrReduce(list);
        NodeListMark nodes = BeginNodes();
        Add(first!);
        while (_cur == SyntaxKind.CommaToken)
        {
            AddSeparator(Eat());
            Add(ParseJsonValueExpr());
            LrReduce(list);
        }

        Separated<JsonValueExpressionSyntax> values = TakeSeparated<JsonValueExpressionSyntax>(nodes);
        return new JsonArrayExpressionSyntax(
            _tree, keyword, open, values.Nodes, values.Separators, ParseJsonNullClause(), ParseJsonReturning(), Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>gram.y: json_passing_clause_opt, json_arguments, json_argument.</summary>
    private JsonPassingClauseSyntax? ParseJsonPassing()
    {
        int m = LrMark();
        JsonPassingClauseSyntax? passing = null;
        if (_cur == SyntaxKind.PassingKeyword)
        {
            int keyword = Eat();
            int list = LrMark();
            NodeListMark nodes = BeginNodes();
            while (true)
            {
                int argument = LrMark();
                Add(new JsonArgumentSyntax(_tree, ParseJsonValueExpr(), Expect(SyntaxKind.AsKeyword), ExpectColLabel()));
                LrReduce(argument);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                AddSeparator(Eat());
            }

            Separated<JsonArgumentSyntax> arguments = TakeSeparated<JsonArgumentSyntax>(nodes);
            passing = new JsonPassingClauseSyntax(_tree, keyword, arguments.Nodes, arguments.Separators);
        }

        LrReduce(m);
        return passing;
    }

    /// <summary>gram.y: json_wrapper_behavior. A plain WITH or WITHOUT here always begins it (DP-14-28).</summary>
    private JsonWrapperClauseSyntax? ParseJsonWrapper()
    {
        int m = LrMark();
        JsonWrapperClauseSyntax? wrapper = null;
        if (_cur is SyntaxKind.WithKeyword or SyntaxKind.WithoutKeyword)
        {
            bool canHaveCondition = _cur == SyntaxKind.WithKeyword;
            int with = Eat();
            int condition = canHaveCondition && _cur is SyntaxKind.ConditionalKeyword or SyntaxKind.UnconditionalKeyword ? Eat() : TokenHandle.None;
            wrapper = new JsonWrapperClauseSyntax(_tree, with, condition, EatOptional(SyntaxKind.ArrayKeyword), Expect(SyntaxKind.WrapperKeyword));
        }

        LrReduce(m);
        return wrapper;
    }

    /// <summary>gram.y: json_quotes_clause_opt.</summary>
    private JsonQuotesClauseSyntax? ParseJsonQuotes()
    {
        int m = LrMark();
        JsonQuotesClauseSyntax? quotes = null;
        if (_cur is SyntaxKind.KeepKeyword or SyntaxKind.OmitKeyword)
        {
            int behavior = Eat();
            int keyword = Expect(SyntaxKind.QuotesKeyword);
            int on = EatOptional(SyntaxKind.OnKeyword);
            quotes = on == TokenHandle.None
                ? new JsonQuotesClauseSyntax(_tree, behavior, keyword, on, TokenHandle.None, TokenHandle.None)
                : new JsonQuotesClauseSyntax(_tree, behavior, keyword, on, Expect(SyntaxKind.ScalarKeyword), Expect(SyntaxKind.StringKeyword));
        }

        LrReduce(m);
        return quotes;
    }

    /// <summary>
    /// gram.y: json_behavior_clause_opt, json_on_error_clause_opt, json_behavior, json_behavior_type. A behavior
    /// ON EMPTY may be followed by a behavior ON ERROR, not the other way round (DP-14-29, DP-14-30).
    /// </summary>
    private (JsonBehaviorClauseSyntax? OnEmpty, JsonBehaviorClauseSyntax? OnError) ParseJsonBehaviorClause(bool onErrorOnly)
    {
        int m = LrMark();
        JsonBehaviorClauseSyntax? onEmpty = null;
        JsonBehaviorClauseSyntax? onError = null;
        if (BeginsJsonBehavior(_cur))
        {
            JsonBehavior behavior = ParseJsonBehavior();
            int on = Expect(SyntaxKind.OnKeyword);
            if (_cur == SyntaxKind.EmptyKeyword && !onErrorOnly)
            {
                onEmpty = Clause(behavior, on, Eat());
                if (BeginsJsonBehavior(_cur))
                {
                    behavior = ParseJsonBehavior();
                    onError = Clause(behavior, Expect(SyntaxKind.OnKeyword), Expect(SyntaxKind.ErrorKeyword));
                }
            }
            else
            {
                onError = Clause(behavior, on, Expect(SyntaxKind.ErrorKeyword));
            }
        }

        LrReduce(m);
        return (onEmpty, onError);

        JsonBehaviorClauseSyntax Clause(JsonBehavior behavior, int on, int what) =>
            new(_tree, behavior.Keyword, behavior.EmptyKind, behavior.Default, on, what);
    }

    private static bool BeginsJsonBehavior(SyntaxKind kind) => kind is SyntaxKind.DefaultKeyword or SyntaxKind.ErrorKeyword
        or SyntaxKind.NullKeyword or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.UnknownKeyword or SyntaxKind.EmptyKeyword;

    /// <summary>gram.y: json_behavior, without the ON that follows it.</summary>
    private readonly record struct JsonBehavior(int Keyword, int EmptyKind, ExpressionSyntax? Default);

    private JsonBehavior ParseJsonBehavior()
    {
        int m = LrMark();
        SyntaxKind kind = _cur;
        int keyword = Eat();
        int emptyKind = kind == SyntaxKind.EmptyKeyword && _cur is SyntaxKind.ArrayKeyword or SyntaxKind.ObjectKeyword ? Eat() : TokenHandle.None;
        ExpressionSyntax? value = kind == SyntaxKind.DefaultKeyword ? ParseAExpr() : null;
        LrReduce(m);
        return new JsonBehavior(keyword, emptyKind, value);
    }
}
