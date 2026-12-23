using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The signatures that name a function, an aggregate or an operator, and the DROP statements that use them
/// (docs/grammar-spec/chunk-07.md, DP-07-13 to DP-07-18, DP-07-23 to DP-07-25; chunk-06.md, DP-06-03;
/// chunk-08.md, DP-08-04).
/// </content>
internal sealed partial class Parser
{
    private enum ArgMode : byte
    {
        None,
        In,
        Variadic,

        /// <summary>OUT, INOUT or IN OUT: what an aggregate may not have.</summary>
        Output,
    }

    /// <summary>One parsed func_arg, as far as the checks of aggregates ask about it.</summary>
    /// <param name="First">Its first token.</param>
    /// <param name="TypeFirst">The first token of its type.</param>
    /// <param name="TypeLast">The last token of its type.</param>
    /// <param name="Closed">Whether its type ends so that bison completes the argument without reading on.</param>
    private readonly record struct FuncArg(ArgMode Mode, int First, int TypeFirst, int TypeLast, bool Closed);

    private static bool BeginsArgClass(SyntaxKind kind) =>
        kind is SyntaxKind.InKeyword or SyntaxKind.OutKeyword or SyntaxKind.InoutKeyword or SyntaxKind.VariadicKeyword;

    /// <summary>gram.y: arg_class. IN, OUT, INOUT, IN OUT or VARIADIC (DP-07-14).</summary>
    private ArgMode ParseArgClass()
    {
        int m = LrMark();
        SyntaxKind keyword = _cur;
        EatToken();
        if (keyword == SyntaxKind.InKeyword && _cur == SyntaxKind.OutKeyword)
        {
            EatToken();
            LrReduce(m);
            return ArgMode.Output;
        }

        return keyword switch
        {
            SyntaxKind.InKeyword => ArgMode.In,
            SyntaxKind.VariadicKeyword => ArgMode.Variadic,
            _ => ArgMode.Output,
        };
    }

    /// <summary>
    /// gram.y: func_arg, param_name. A leading name is the parameter's name unless the token after it shows that
    /// it is the type; the set of those tokens is the one bison's merged state has (DP-07-13).
    /// </summary>
    private FuncArg ParseFuncArg()
    {
        int m = LrMark();
        int first = _pos;
        ArgMode mode = ArgMode.None;
        if (BeginsArgClass(_cur))
        {
            mode = ParseArgClass();
        }

        if (ParserKinds.IsTypeFunctionName(_cur) && !(_cur == SyntaxKind.DoubleKeyword && Peek() == SyntaxKind.PrecisionKeyword)
            && Peek() is not (SyntaxKind.OpenParenToken or SyntaxKind.DotToken or SyntaxKind.CommaToken or SyntaxKind.CloseParenToken
                or SyntaxKind.OpenBracketToken or SyntaxKind.ArrayKeyword or SyntaxKind.OrderKeyword or SyntaxKind.DefaultKeyword
                or SyntaxKind.EqualsToken))
        {
            EatToken();     // param_name
            if (mode == ArgMode.None && BeginsArgClass(_cur))
            {
                mode = ParseArgClass();
            }
        }

        int typeFirst = _pos;
        bool closed = ParseFuncType();
        int typeLast = _last;
        LrReduce(m);
        return new FuncArg(mode, first, typeFirst, typeLast, closed);
    }

    /// <summary>
    /// gram.y: func_type. A Typename, or <c>[SETOF] name.attribute%TYPE</c>, which is told from a qualified type
    /// name only at the <c>%</c> (DP-07-15). Returns whether it ends in <c>%TYPE</c> or <c>ARRAY [ number ]</c>.
    /// </summary>
    private bool ParseFuncType()
    {
        int m = LrMark();
        bool setof = _cur == SyntaxKind.SetofKeyword;
        SyntaxKind name = setof ? Peek() : _cur;
        SyntaxKind after = setof ? PeekSecond() : Peek();
        if (!ParserKinds.IsTypeFunctionName(name) || after != SyntaxKind.DotToken)
        {
            return ParseTypename();
        }

        if (setof)
        {
            EatToken();
        }

        int simple = LrMark();
        EatToken();
        int attrs = LrMark();
        do
        {
            EatToken();
            ExpectColLabel();
            LrReduce(attrs);
        }
        while (_cur == SyntaxKind.DotToken);

        if (_cur == SyntaxKind.PercentToken)
        {
            EatToken();
            Expect(SyntaxKind.TypeKeyword);
            LrReduce(m);
            return true;
        }

        // A qualified type name after all: GenericType, then the rest of a Typename.
        ParseOptTypeModifiers();
        LrReduce(simple);
        bool closed = ParseArraySuffix();
        LrReduce(m);
        return closed;
    }

    /// <summary>gram.y: func_args, func_args_list. <c>( [argument, ...] )</c>.</summary>
    private void ParseFuncArgs()
    {
        int m = LrMark();
        EatToken();
        if (_cur != SyntaxKind.CloseParenToken)
        {
            int list = LrMark();
            ParseFuncArg();
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseFuncArg();
                LrReduce(list);
            }
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: func_name, where a function must be named: one name that may be a function's, or a qualified name.
    /// A column-name keyword alone is neither.
    /// </summary>
    private void ParseFuncName()
    {
        int m = LrMark();
        if (ParserKinds.IsColId(_cur) && Peek() is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            if (!ParseDottedName().OnlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);      // check_func_name
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            EatToken();
        }
        else if (ParserKinds.IsColId(_cur))
        {
            // A column-name keyword alone is no function name: what follows it cannot be right.
            EatToken();
            SyntaxError();
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: function_with_argtypes. A function's name with or without its argument types; the token after the
    /// name decides (DP-07-16, CHK-07-04).
    /// </summary>
    private void ParseFunctionWithArgtypes()
    {
        int m = LrMark();
        if (ParserKinds.IsColId(_cur))
        {
            bool canBeCalled = !ParserKinds.IsColumnNameKeyword(_cur);
            DottedName name = ParseDottedName();
            if (name.HasIndirection)
            {
                if (!name.OnlyNames)
                {
                    CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);      // check_func_name
                    return;
                }

                canBeCalled = true;
            }

            if (_cur == SyntaxKind.OpenParenToken && canBeCalled)
            {
                LrReduce(m);            // func_name
                ParseFuncArgs();
            }
            else if (!name.HasIndirection && canBeCalled && NeedsFunctionName(_cur))
            {
                SyntaxError();
                return;
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                LrReduce(m);
                ParseFuncArgs();
            }
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: aggregate_with_argtypes, aggr_args, aggr_args_list, aggr_arg. An aggregate's name and its argument
    /// types, with ORDER BY for an ordered-set aggregate (DP-07-18, CHK-07-01, CHK-07-02).
    /// </summary>
    private void ParseAggregateWithArgtypes()
    {
        int m = LrMark();
        ParseFuncName();
        ParseAggrArgs();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: aggr_args. The argument types of an aggregate in parentheses: <c>*</c>, a list, or a list with
    /// ORDER BY and a second list. The checks of an ordered-set aggregate run right after the parenthesis.
    /// </summary>
    private void ParseAggrArgs()
    {
        int arguments = LrMark();
        Expect(SyntaxKind.OpenParenToken);
        if (_cur == SyntaxKind.AsteriskToken)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.OrderKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            ParseAggrArgsList(out _, out _);
        }
        else
        {
            FuncArg lastDirect = ParseAggrArgsList(out _, out _);
            if (_cur == SyntaxKind.OrderKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ByKeyword);
                FuncArg firstOrdered = ParseAggrArgsList(out int ordered, out FuncArg first);
                _ = firstOrdered;
                Expect(SyntaxKind.CloseParenToken);

                // makeOrderedSetArgs, right after the parenthesis: a VARIADIC direct argument needs exactly one
                // VARIADIC ordered argument of the same type.
                if (lastDirect.Mode == ArgMode.Variadic && !_stopped)
                {
                    if (ordered != 1 || first.Mode != ArgMode.Variadic)
                    {
                        Check(ParseErrorCode.OrderedSetVariadic, Trigger.LastShifted, first.First);
                    }
                    else if (!SameTokens(lastDirect.TypeFirst, lastDirect.TypeLast, first.TypeFirst, first.TypeLast))
                    {
                        // PostgreSQL compares the two types as nodes: INT and INTEGER are the same, INT and INT4
                        // are not. Without nodes the spike knows that for the common forms of a type.
                        string? direct = TypeIdentity(lastDirect.TypeFirst, lastDirect.TypeLast);
                        string? aggregated = TypeIdentity(first.TypeFirst, first.TypeLast);
                        if (direct is null || aggregated is null)
                        {
                            Unsupported("comparing two types that are written differently");
                        }
                        else if (direct != aggregated)
                        {
                            Check(ParseErrorCode.OrderedSetVariadic, Trigger.LastShifted, first.First);
                        }
                    }
                }

                LrReduce(arguments);
                return;
            }
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(arguments);
    }

    /// <summary>gram.y: aggr_args_list, aggr_arg. Returns the last argument.</summary>
    private FuncArg ParseAggrArgsList(out int count, out FuncArg first)
    {
        int m = LrMark();
        count = 0;
        first = default;
        FuncArg argument;
        while (true)
        {
            argument = ParseFuncArg();
            if (count++ == 0)
            {
                first = argument;
            }

            // CHK-07-01: as soon as the argument is complete.
            if (argument.Mode == ArgMode.Output)
            {
                Check(ParseErrorCode.AggregateOutputArgument, argument.Closed ? Trigger.LastShifted : Trigger.Lookahead, argument.First);
            }

            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return argument;
            }

            EatToken();
        }
    }

    /// <summary>
    /// What PostgreSQL's type node is for the tokens of a Typename, as a text that is equal exactly when the nodes
    /// are: INT and INTEGER are both <c>pg_catalog.int4</c>, a name written out is itself, and <c>ARRAY</c> is
    /// <c>[]</c>. Returns null for the forms this does not cover (bit, character, time and interval types, and
    /// <c>%TYPE</c>); the caller then knows only that equal tokens give equal nodes.
    /// </summary>
    private string? TypeIdentity(int first, int last)
    {
        int i = first;
        var identity = new System.Text.StringBuilder();
        if (_tokens[i].Kind == SyntaxKind.SetofKeyword)
        {
            identity.Append("setof ");
            i++;
        }

        bool modifiers = false;
        switch (_tokens[i].Kind)
        {
            case SyntaxKind.IntKeyword or SyntaxKind.IntegerKeyword:
                identity.Append("pg_catalog.int4");
                i++;
                break;
            case SyntaxKind.SmallintKeyword:
                identity.Append("pg_catalog.int2");
                i++;
                break;
            case SyntaxKind.BigintKeyword:
                identity.Append("pg_catalog.int8");
                i++;
                break;
            case SyntaxKind.RealKeyword:
                identity.Append("pg_catalog.float4");
                i++;
                break;
            case SyntaxKind.BooleanKeyword:
                identity.Append("pg_catalog.bool");
                i++;
                break;
            case SyntaxKind.JsonKeyword:
                identity.Append("pg_catalog.json");
                i++;
                break;
            case SyntaxKind.DoubleKeyword when i < last && _tokens[i + 1].Kind == SyntaxKind.PrecisionKeyword:
                identity.Append("pg_catalog.float8");
                i += 2;
                break;
            case SyntaxKind.FloatKeyword:
                // FLOAT(p) is float4 up to 24 bits, else float8; the precision leaves no modifier.
                if (i + 3 <= last && _tokens[i + 1].Kind == SyntaxKind.OpenParenToken)
                {
                    identity.Append(_tokens[i + 2].Aux <= 24 ? "pg_catalog.float4" : "pg_catalog.float8");
                    i += 4;
                }
                else
                {
                    identity.Append("pg_catalog.float8");
                    i++;
                }

                break;
            case SyntaxKind.DecimalKeyword or SyntaxKind.DecKeyword or SyntaxKind.NumericKeyword:
                identity.Append("pg_catalog.numeric");
                i++;
                modifiers = true;
                break;
            default:
                if (!ParserKinds.IsTypeFunctionName(KindAt(i)))
                {
                    return null;
                }

                identity.Append(NameOf(i++));
                while (i < last && _tokens[i].Kind == SyntaxKind.DotToken)
                {
                    identity.Append('.').Append(NameOf(i + 1));
                    i += 2;
                }

                modifiers = true;
                break;
        }

        if (modifiers && i <= last && _tokens[i].Kind == SyntaxKind.OpenParenToken)
        {
            // The modifiers, token by token; the partner of the parenthesis is its end.
            int close = _tokens[i].Aux;
            if (close < 0 || close > last)
            {
                return null;
            }

            for (; i <= close; i++)
            {
                identity.Append(' ').Append((int)_tokens[i].Kind).Append(':').Append(_tokens[i].Kind == SyntaxKind.IntegerLiteralToken
                    ? _tokens[i].Aux.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : _lexed.FilteredValueOf(i) ?? "");
            }
        }

        // The array bounds: ARRAY is one dimension of any size.
        if (i <= last && _tokens[i].Kind == SyntaxKind.ArrayKeyword)
        {
            i++;
            if (i <= last && _tokens[i].Kind == SyntaxKind.OpenBracketToken)
            {
                identity.Append('[').Append(_tokens[i + 1].Aux).Append(']');
                i += 3;
            }
            else
            {
                identity.Append("[]");
            }
        }
        else
        {
            while (i <= last && _tokens[i].Kind == SyntaxKind.OpenBracketToken)
            {
                if (_tokens[i + 1].Kind == SyntaxKind.IntegerLiteralToken)
                {
                    identity.Append('[').Append(_tokens[i + 1].Aux).Append(']');
                    i += 3;
                }
                else
                {
                    identity.Append("[]");
                    i += 2;
                }
            }
        }

        return i == last + 1 ? identity.ToString() : null;
    }

    /// <summary>Whether two ranges of tokens are the same tokens: the same kinds, and the same names and values.</summary>
    private bool SameTokens(int first, int last, int otherFirst, int otherLast)
    {
        int a = first;
        int b = otherFirst;
        while (a <= last && b <= otherLast)
        {
            if (_tokens[a].Kind != _tokens[b].Kind || (_tokens[a].Flags & Lexing.TokenFlags.Lookahead) != (_tokens[b].Flags & Lexing.TokenFlags.Lookahead)
                || !string.Equals(_lexed.FilteredValueOf(a), _lexed.FilteredValueOf(b), StringComparison.Ordinal)
                || (_tokens[a].Kind == SyntaxKind.IntegerLiteralToken && _tokens[a].Aux != _tokens[b].Aux))
            {
                return false;
            }

            a++;
            b++;
        }

        return a > last && b > otherLast;
    }

    /// <summary>
    /// gram.y: operator_with_argtypes, oper_argtypes. An operator and the types of its operands; NONE stands for a
    /// missing one, and a single type is refused right after the parenthesis (DP-07-25, CHK-07-05).
    /// </summary>
    /// <param name="argtypesRequired">
    /// False where the operator alone is a complete element: then the types are there if a parenthesis follows.
    /// </param>
    private void ParseOperatorWithArgtypes(bool argtypesRequired = true)
    {
        int m = LrMark();
        ParseAnyOperator();
        if (!argtypesRequired && _cur != SyntaxKind.OpenParenToken)
        {
            return;
        }

        int arguments = LrMark();
        Expect(SyntaxKind.OpenParenToken);
        if (_cur == SyntaxKind.NoneKeyword)
        {
            EatToken();
            Expect(SyntaxKind.CommaToken);
            ParseTypename();
            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            ParseTypename();
            if (_cur == SyntaxKind.CloseParenToken)
            {
                Check(ParseErrorCode.OperatorMissingArgument, Trigger.LastShifted, EatToken());
            }
            else
            {
                Expect(SyntaxKind.CommaToken);
                if (_cur == SyntaxKind.NoneKeyword)
                {
                    EatToken();
                }
                else
                {
                    ParseTypename();
                }

                Expect(SyntaxKind.CloseParenToken);
            }
        }

        LrReduce(arguments);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RemoveFuncStmt, RemoveAggrStmt, RemoveOperStmt, DropOpClassStmt, DropOpFamilyStmt, DropCastStmt,
    /// DropTransformStmt, opt_if_exists, and the lists of signatures. DROP is shifted; the current token is the
    /// kind of object (DP-07-23, DP-07-24, DP-06-03, DP-08-04).
    /// </summary>
    private void ParseDropBySignature()
    {
        SyntaxKind kind = _cur;
        EatToken();
        switch (kind)
        {
            case SyntaxKind.OperatorKeyword when _cur is SyntaxKind.ClassKeyword or SyntaxKind.FamilyKeyword && Peek() != SyntaxKind.DotToken:
                EatToken();
                ParseOptIfExists();
                ParseAnyName();
                Expect(SyntaxKind.UsingKeyword);
                ExpectColId();
                break;

            case SyntaxKind.CastKeyword:
            case SyntaxKind.TransformKeyword:
                {
                    // opt_if_exists is a nonterminal here: IF must be followed by EXISTS.
                    int ifExists = LrMark();
                    if (_cur == SyntaxKind.IfKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.ExistsKeyword);
                    }

                    LrReduce(ifExists);
                    if (kind == SyntaxKind.CastKeyword)
                    {
                        Expect(SyntaxKind.OpenParenToken);
                        ParseTypename();
                        Expect(SyntaxKind.AsKeyword);
                        ParseTypename();
                        Expect(SyntaxKind.CloseParenToken);
                    }
                    else
                    {
                        Expect(SyntaxKind.ForKeyword);
                        ParseTypename();
                        Expect(SyntaxKind.LanguageKeyword);
                        ExpectColId();
                    }

                    break;
                }

            default:
                {
                    ParseOptIfExists();
                    int list = LrMark();
                    while (true)
                    {
                        if (kind == SyntaxKind.AggregateKeyword)
                        {
                            ParseAggregateWithArgtypes();
                        }
                        else if (kind == SyntaxKind.OperatorKeyword)
                        {
                            ParseOperatorWithArgtypes();
                        }
                        else
                        {
                            ParseFunctionWithArgtypes();
                        }

                        LrReduce(list);
                        if (_cur != SyntaxKind.CommaToken)
                        {
                            break;
                        }

                        EatToken();
                    }

                    break;
                }
        }

        ParseOptDropBehavior();
    }
}
