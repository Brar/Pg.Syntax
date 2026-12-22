using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The SQL/JSON function forms (docs/grammar-spec/chunk-13.md, DP-13-26 to DP-13-28; chunk-14.md, DP-14-28 to
/// DP-14-36).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: func_expr_common_subexpr (the JSON forms), json_aggregate_func. The keyword and its <c>(</c> are the
    /// next two tokens; this parses up to the <c>)</c>, which the caller shifts.
    /// </summary>
    private void ParseJsonForm(SyntaxKind kind)
    {
        EatToken();
        EatToken();
        switch (kind)
        {
            case SyntaxKind.JsonKeyword:
                // JSON '(' json_value_expr json_key_uniqueness_constraint_opt ')'
                ParseJsonValueExpr();
                ParseJsonKeyUniqueness();
                break;

            case SyntaxKind.JsonSerializeKeyword:
                ParseJsonValueExpr();
                ParseJsonReturning();
                break;

            case SyntaxKind.JsonObjectKeyword:
                ParseJsonObjectArguments();
                break;

            case SyntaxKind.JsonArrayKeyword:
                ParseJsonArrayArguments();
                break;

            case SyntaxKind.JsonObjectaggKeyword:
                // One key and value; there is no list (DP-14-36).
                ParseJsonNameAndValue(out _);
                ParseJsonNullClause();
                ParseJsonKeyUniqueness();
                ParseJsonReturning();
                break;

            case SyntaxKind.JsonArrayaggKeyword:
                {
                    ParseJsonValueExpr();
                    int order = LrMark();
                    if (_cur == SyntaxKind.OrderKeyword)
                    {
                        ParseSortClause();      // json_array_aggregate_order_by_clause_opt has the shape of sort_clause
                    }

                    LrReduce(order);
                    ParseJsonNullClause();
                    ParseJsonReturning();
                    break;
                }

            default:
                // JSON_QUERY, JSON_EXISTS, JSON_VALUE: the clauses come in a fixed order (DP-13-28).
                ParseJsonValueExpr();
                Expect(SyntaxKind.CommaToken);
                ParseExpr(0, ExprFlags.None);
                ParseJsonPassing();
                if (kind == SyntaxKind.JsonExistsKeyword)
                {
                    ParseJsonBehaviorClause(onErrorOnly: true);
                    break;
                }

                ParseJsonReturning();
                if (kind == SyntaxKind.JsonQueryKeyword)
                {
                    ParseJsonWrapper();
                    ParseJsonQuotes();
                }

                ParseJsonBehaviorClause(onErrorOnly: false);
                break;
        }
    }

    /// <summary>gram.y: json_value_expr, json_format_clause_opt.</summary>
    private void ParseJsonValueExpr()
    {
        int m = LrMark();
        ParseExpr(0, ExprFlags.None);
        ParseJsonFormat();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: json_format_clause_opt, json_format_clause. Only FORMAT before JSON begins it, as the filter tells
    /// (DP-14-31). The encoding is checked as soon as its name is read (CHK-14-07).
    /// </summary>
    private void ParseJsonFormat()
    {
        int m = LrMark();
        if (_cur == ParserKinds.FormatLa)
        {
            EatToken();
            Expect(SyntaxKind.JsonKeyword);
            if (_cur == SyntaxKind.EncodingKeyword)
            {
                EatToken();
                int name = _pos;
                ExpectColId();
                if (!_stopped)
                {
                    string encoding = NameOf(name);
                    if (!encoding.Equals("utf8", StringComparison.OrdinalIgnoreCase) && !encoding.Equals("utf16", StringComparison.OrdinalIgnoreCase)
                        && !encoding.Equals("utf32", StringComparison.OrdinalIgnoreCase))
                    {
                        Report(ParseErrorCode.UnrecognizedJsonEncoding, _last, _tokens[name].Start, -1, encoding);
                    }
                }
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: json_returning_clause_opt.</summary>
    private void ParseJsonReturning()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.ReturningKeyword)
        {
            EatToken();
            ParseTypename();
            ParseJsonFormat();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: json_key_uniqueness_constraint_opt. WITH and WITHOUT always begin it, and KEYS is always taken
    /// (PREC-13-25).
    /// </summary>
    private void ParseJsonKeyUniqueness()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.WithKeyword or SyntaxKind.WithoutKeyword)
        {
            EatToken();
            Expect(SyntaxKind.UniqueKeyword);
            TryEat(SyntaxKind.KeysKeyword);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: json_object_constructor_null_clause_opt, json_array_constructor_null_clause_opt.</summary>
    private void ParseJsonNullClause()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.NullKeyword or SyntaxKind.AbsentKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OnKeyword);
            Expect(SyntaxKind.NullKeyword);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: json_name_and_value. <c>c_expr VALUE value</c> or <c>a_expr : value</c>: VALUE is taken only right
    /// after a primary (DP-14-33).
    /// </summary>
    /// <param name="plainExpression">
    /// Whether neither VALUE nor a colon followed the expression. For the first argument of JSON_OBJECT that
    /// means an ordinary argument list; nothing is closed then. Otherwise it is a syntax error, already reported.
    /// </param>
    private void ParseJsonNameAndValue(out bool plainExpression, bool firstOfJsonObject = false)
    {
        plainExpression = false;

        // The key is parsed without ParseExpr, which guards the recursion of expressions: guard it here.
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        Operand key = ParseOperand(m, ExprFlags.None);
        if (key.Kind is OperandKind.Primary or OperandKind.Row && _cur == SyntaxKind.ValueKeyword)
        {
            EatToken();
        }
        else
        {
            ParseOperators(m, key, 0, ExprFlags.None);
            if (_cur == SyntaxKind.ColonToken)
            {
                EatToken();
            }
            else if (firstOfJsonObject)
            {
                plainExpression = true;
                LeaveRecursion();
                return;
            }
            else
            {
                SyntaxError();
                LeaveRecursion();
                return;
            }
        }

        ParseJsonValueExpr();
        LrReduce(m);
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (JSON_OBJECT), json_name_and_value_list. Nothing but RETURNING, an ordinary
    /// argument list, or keys and values; the first argument decides (DP-13-26, DP-14-34).
    /// </summary>
    private void ParseJsonObjectArguments()
    {
        if (_cur is SyntaxKind.CloseParenToken or SyntaxKind.ReturningKeyword)
        {
            ParseJsonReturning();
            return;
        }

        int list = LrMark();
        bool plain;
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            ParseFuncArgExpr();
            plain = true;
        }
        else
        {
            ParseJsonNameAndValue(out plain, firstOfJsonObject: true);
        }

        LrReduce(list);
        if (plain)
        {
            // func_arg_list: the first argument is its first element.
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseFuncArgExpr();
                LrReduce(list);
            }

            return;
        }

        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseJsonNameAndValue(out _);
            LrReduce(list);
        }

        ParseJsonNullClause();
        ParseJsonKeyUniqueness();
        ParseJsonReturning();
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (JSON_ARRAY), json_value_expr_list. Nothing but RETURNING, a query, or
    /// values. A parenthesized select is the query only if a set operation or one of the select's clauses follows
    /// it (DP-13-27, DP-14-35).
    /// </summary>
    private void ParseJsonArrayArguments()
    {
        if (_cur is SyntaxKind.CloseParenToken or SyntaxKind.ReturningKeyword)
        {
            ParseJsonReturning();
            return;
        }

        int list = LrMark();
        bool query = false;
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            ParseSelectStmt();
            query = true;
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            int open = _pos;
            ParenKind inner = ParseParen(ParenMode.Primary, out Operand seed);
            if (inner == ParenKind.Subquery && ContinuesSelect(_cur))
            {
                ContinueSelect(list, list, _parenSelect, -1);
                query = true;
            }
            else
            {
                // The group is the first primary of the first value.
                if (inner == ParenKind.Subquery)
                {
                    seed = FinishSubqueryPrimary(list) ? Unlocated(open) : Primary(open);
                }

                if (seed.Kind == OperandKind.Row && _cur == SyntaxKind.OverlapsKeyword)
                {
                    seed = ParseOverlaps(list, seed);
                }

                ParseOperators(list, seed, 0, ExprFlags.None);
                ParseJsonFormat();
                LrReduce(list);     // json_value_expr
            }
        }
        else
        {
            ParseJsonValueExpr();
        }

        if (query)
        {
            ParseJsonFormat();
            ParseJsonReturning();
            return;
        }

        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseJsonValueExpr();
            LrReduce(list);
        }

        ParseJsonNullClause();
        ParseJsonReturning();
    }

    /// <summary>gram.y: json_passing_clause_opt, json_arguments, json_argument.</summary>
    private void ParseJsonPassing()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.PassingKeyword)
        {
            EatToken();
            int list = LrMark();
            while (true)
            {
                int argument = LrMark();
                ParseJsonValueExpr();
                Expect(SyntaxKind.AsKeyword);
                ExpectColLabel();
                LrReduce(argument);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: json_wrapper_behavior. A plain WITH or WITHOUT here always begins it (DP-14-28).</summary>
    private void ParseJsonWrapper()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.ConditionalKeyword or SyntaxKind.UnconditionalKeyword)
            {
                EatToken();
            }

            TryEat(SyntaxKind.ArrayKeyword);
            Expect(SyntaxKind.WrapperKeyword);
        }
        else if (_cur == SyntaxKind.WithoutKeyword)
        {
            EatToken();
            TryEat(SyntaxKind.ArrayKeyword);
            Expect(SyntaxKind.WrapperKeyword);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: json_quotes_clause_opt.</summary>
    private void ParseJsonQuotes()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.KeepKeyword or SyntaxKind.OmitKeyword)
        {
            EatToken();
            Expect(SyntaxKind.QuotesKeyword);
            if (_cur == SyntaxKind.OnKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ScalarKeyword);
                Expect(SyntaxKind.StringKeyword);
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: json_behavior_clause_opt, json_on_error_clause_opt, json_behavior, json_behavior_type. A behavior
    /// ON EMPTY may be followed by a behavior ON ERROR, not the other way round (DP-14-29, DP-14-30).
    /// </summary>
    private void ParseJsonBehaviorClause(bool onErrorOnly)
    {
        int m = LrMark();
        if (BeginsJsonBehavior(_cur))
        {
            ParseJsonBehavior();
            Expect(SyntaxKind.OnKeyword);
            if (_cur == SyntaxKind.ErrorKeyword)
            {
                EatToken();
            }
            else if (_cur == SyntaxKind.EmptyKeyword && !onErrorOnly)
            {
                EatToken();
                if (BeginsJsonBehavior(_cur))
                {
                    ParseJsonBehavior();
                    Expect(SyntaxKind.OnKeyword);
                    Expect(SyntaxKind.ErrorKeyword);
                }
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
    }

    private static bool BeginsJsonBehavior(SyntaxKind kind) => kind is SyntaxKind.DefaultKeyword or SyntaxKind.ErrorKeyword
        or SyntaxKind.NullKeyword or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.UnknownKeyword or SyntaxKind.EmptyKeyword;

    private void ParseJsonBehavior()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.DefaultKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }
        else if (_cur == SyntaxKind.EmptyKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.ArrayKeyword or SyntaxKind.ObjectKeyword)
            {
                EatToken();
            }
        }
        else
        {
            EatToken();
        }

        LrReduce(m);
    }
}
