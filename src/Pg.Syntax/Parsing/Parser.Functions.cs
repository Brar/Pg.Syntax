using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The special function forms of gram.y's func_expr_common_subexpr (docs/grammar-spec/chunk-13.md, DP-13-20 to
/// DP-13-25) and the CALL statement.
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: func_expr_common_subexpr (the forms <c>KEYWORD ( … )</c>), and the small lists inside them:
    /// position_list, trim_list, overlay_list, substr_list, extract_list, extract_arg, func_arg_list_opt,
    /// xml_attributes, xml_root_version, opt_xml_root_standalone, document_or_content, xml_whitespace_option,
    /// xmlexists_argument, xml_passing_mech. The current token is the keyword and <c>(</c> follows it. Returns
    /// false, with nothing shifted, for a form the spike does not implement.
    /// </summary>
    private bool TryParseFunctionForm(int m, SyntaxKind kind)
    {
        switch (kind)
        {
            case SyntaxKind.CoalesceKeyword:
            case SyntaxKind.GreatestKeyword:
            case SyntaxKind.LeastKeyword:
            case SyntaxKind.XmlconcatKeyword:
                EatToken();
                EatToken();
                ParseExprList();
                break;

            case SyntaxKind.NullifKeyword:
                EatToken();
                EatToken();
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.CommaToken);
                ParseExpr(0, ExprFlags.None);
                break;

            case SyntaxKind.NormalizeKeyword:
                EatToken();
                EatToken();
                ParseExpr(0, ExprFlags.None);
                if (TryEat(SyntaxKind.CommaToken))
                {
                    if (_cur is SyntaxKind.NfcKeyword or SyntaxKind.NfdKeyword or SyntaxKind.NfkcKeyword or SyntaxKind.NfkdKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }
                }

                break;

            case SyntaxKind.PositionKeyword:
                {
                    // position_list: b_expr IN_P b_expr
                    EatToken();
                    EatToken();
                    int list = LrMark();
                    ParseExpr(0, ExprFlags.Restricted);
                    Expect(SyntaxKind.InKeyword);
                    ParseExpr(0, ExprFlags.Restricted);
                    LrReduce(list);
                    break;
                }

            case SyntaxKind.JsonScalarKeyword:
                EatToken();
                EatToken();
                ParseExpr(0, ExprFlags.None);
                break;

            case SyntaxKind.TreatKeyword:
                // TREAT '(' a_expr AS Typename ')'
                EatToken();
                EatToken();
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.AsKeyword);
                ParseTypename();
                break;

            case SyntaxKind.XmlserializeKeyword:
                {
                    // XMLSERIALIZE '(' document_or_content a_expr AS SimpleTypename xml_indent_option ')'
                    EatToken();
                    EatToken();
                    if (_cur is SyntaxKind.DocumentKeyword or SyntaxKind.ContentKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    ParseExpr(0, ExprFlags.None);
                    Expect(SyntaxKind.AsKeyword);
                    ParseSimpleTypename();
                    int indent = LrMark();
                    if (_cur == SyntaxKind.IndentKeyword)
                    {
                        EatToken();
                    }
                    else if (_cur == SyntaxKind.NoKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.IndentKeyword);
                    }

                    LrReduce(indent);
                    break;
                }

            case SyntaxKind.MergeActionKeyword:
                EatToken();
                EatToken();
                break;

            case SyntaxKind.TrimKeyword:
                {
                    // TRIM '(' [BOTH | LEADING | TRAILING] trim_list ')' (DP-13-22)
                    EatToken();
                    EatToken();
                    if (_cur is SyntaxKind.BothKeyword or SyntaxKind.LeadingKeyword or SyntaxKind.TrailingKeyword)
                    {
                        EatToken();
                    }

                    int list = LrMark();
                    if (_cur == SyntaxKind.FromKeyword)
                    {
                        EatToken();
                        ParseExprList();
                    }
                    else
                    {
                        ParseExpr(0, ExprFlags.None);
                        if (_cur == SyntaxKind.FromKeyword)
                        {
                            EatToken();
                            ParseExprList();
                        }
                        else
                        {
                            while (_cur == SyntaxKind.CommaToken)
                            {
                                EatToken();
                                ParseExpr(0, ExprFlags.None);
                                LrReduce(list);
                            }
                        }
                    }

                    LrReduce(list);
                    break;
                }

            case SyntaxKind.OverlayKeyword:
            case SyntaxKind.SubstringKeyword:
                ParseOverlayOrSubstring(kind == SyntaxKind.SubstringKeyword);
                break;

            case SyntaxKind.ExtractKeyword:
                {
                    // extract_list: extract_arg FROM a_expr (DP-13-23)
                    EatToken();
                    EatToken();
                    int list = LrMark();
                    if (_cur is SyntaxKind.IdentifierToken or SyntaxKind.YearKeyword or SyntaxKind.MonthKeyword or SyntaxKind.DayKeyword
                        or SyntaxKind.HourKeyword or SyntaxKind.MinuteKeyword or SyntaxKind.SecondKeyword or SyntaxKind.StringLiteralToken)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    Expect(SyntaxKind.FromKeyword);
                    ParseExpr(0, ExprFlags.None);
                    LrReduce(list);
                    break;
                }

            case SyntaxKind.XmlelementKeyword:
                // XMLELEMENT '(' NAME_P ColLabel [',' xml_attributes] [',' expr_list] ')' (DP-13-24)
                EatToken();
                EatToken();
                Expect(SyntaxKind.NameKeyword);
                ExpectColLabel();
                if (TryEat(SyntaxKind.CommaToken))
                {
                    if (_cur == SyntaxKind.XmlattributesKeyword && Peek() == SyntaxKind.OpenParenToken)
                    {
                        int attributes = LrMark();
                        EatToken();
                        EatToken();
                        ParseLabeledExprList();
                        Expect(SyntaxKind.CloseParenToken);
                        LrReduce(attributes);
                        if (TryEat(SyntaxKind.CommaToken))
                        {
                            ParseExprList();
                        }
                    }
                    else
                    {
                        ParseExprList();
                    }
                }

                break;

            case SyntaxKind.XmlexistsKeyword:
                {
                    // XMLEXISTS '(' c_expr xmlexists_argument ')': BY is the passing mechanism only before REF or VALUE.
                    EatToken();
                    EatToken();
                    ParsePrimaryOnly();
                    int argument = LrMark();
                    Expect(SyntaxKind.PassingKeyword);
                    if (_cur == SyntaxKind.ByKeyword && Peek() is SyntaxKind.RefKeyword or SyntaxKind.ValueKeyword)
                    {
                        int mechanism = LrMark();
                        EatToken();
                        EatToken();
                        LrReduce(mechanism);
                    }

                    ParsePrimaryOnly();
                    if (_cur == SyntaxKind.ByKeyword)
                    {
                        int mechanism = LrMark();
                        EatToken();
                        if (_cur is SyntaxKind.RefKeyword or SyntaxKind.ValueKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }

                        LrReduce(mechanism);
                    }

                    LrReduce(argument);
                    break;
                }

            case SyntaxKind.XmlforestKeyword:
                EatToken();
                EatToken();
                ParseLabeledExprList();
                break;

            case SyntaxKind.XmlparseKeyword:
                {
                    // XMLPARSE '(' document_or_content a_expr xml_whitespace_option ')'
                    EatToken();
                    EatToken();
                    if (_cur is SyntaxKind.DocumentKeyword or SyntaxKind.ContentKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    ParseExpr(0, ExprFlags.None);
                    int option = LrMark();
                    if (_cur is SyntaxKind.PreserveKeyword or SyntaxKind.StripKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.WhitespaceKeyword);
                    }

                    LrReduce(option);
                    break;
                }

            case SyntaxKind.XmlpiKeyword:
                EatToken();
                EatToken();
                Expect(SyntaxKind.NameKeyword);
                ExpectColLabel();
                if (TryEat(SyntaxKind.CommaToken))
                {
                    ParseExpr(0, ExprFlags.None);
                }

                break;

            case SyntaxKind.XmlrootKeyword:
                {
                    // XMLROOT '(' a_expr ',' xml_root_version opt_xml_root_standalone ')': NO is "no value" only before VALUE.
                    EatToken();
                    EatToken();
                    ParseExpr(0, ExprFlags.None);
                    Expect(SyntaxKind.CommaToken);
                    int version = LrMark();
                    Expect(SyntaxKind.VersionKeyword);
                    if (_cur == SyntaxKind.NoKeyword && Peek() == SyntaxKind.ValueKeyword)
                    {
                        EatToken();
                        EatToken();
                    }
                    else
                    {
                        ParseExpr(0, ExprFlags.None);
                    }

                    LrReduce(version);
                    int standalone = LrMark();
                    if (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        Expect(SyntaxKind.StandaloneKeyword);
                        if (_cur == SyntaxKind.YesKeyword)
                        {
                            EatToken();
                        }
                        else if (_cur == SyntaxKind.NoKeyword)
                        {
                            EatToken();
                            TryEat(SyntaxKind.ValueKeyword);
                        }
                        else
                        {
                            SyntaxError();
                        }
                    }

                    LrReduce(standalone);
                    break;
                }

            case SyntaxKind.JsonKeyword:
            case SyntaxKind.JsonSerializeKeyword:
            case SyntaxKind.JsonObjectKeyword:
            case SyntaxKind.JsonArrayKeyword:
            case SyntaxKind.JsonObjectaggKeyword:
            case SyntaxKind.JsonArrayaggKeyword:
            case SyntaxKind.JsonQueryKeyword:
            case SyntaxKind.JsonExistsKeyword:
            case SyntaxKind.JsonValueKeyword:
                ParseJsonForm(kind);
                break;

            default:
                return false;
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
        return true;
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (OVERLAY, SUBSTRING), overlay_list, substr_list, func_arg_list_opt. The
    /// keyword form or an ordinary argument list, decided after the first argument (DP-13-21, DP-13-12).
    /// </summary>
    private void ParseOverlayOrSubstring(bool substring)
    {
        EatToken();
        EatToken();
        int list = LrMark();
        if (_cur == SyntaxKind.CloseParenToken)
        {
            LrReduce(list);     // func_arg_list_opt: EMPTY
            return;
        }

        bool keywordForm = false;
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            ParseFuncArgExpr();
        }
        else
        {
            ParseExpr(0, substring ? ExprFlags.StopAtSimilar : ExprFlags.None);
            if (substring)
            {
                switch (_cur)
                {
                    case SyntaxKind.FromKeyword:
                        EatToken();
                        ParseExpr(0, ExprFlags.None);
                        if (TryEat(SyntaxKind.ForKeyword))
                        {
                            ParseExpr(0, ExprFlags.None);
                        }

                        keywordForm = true;
                        break;
                    case SyntaxKind.ForKeyword:
                        EatToken();
                        ParseExpr(0, ExprFlags.None);
                        if (TryEat(SyntaxKind.FromKeyword))
                        {
                            ParseExpr(0, ExprFlags.None);
                        }

                        keywordForm = true;
                        break;
                    case SyntaxKind.SimilarKeyword:
                        EatToken();
                        ParseExpr(0, ExprFlags.None);
                        Expect(SyntaxKind.EscapeKeyword);
                        ParseExpr(0, ExprFlags.None);
                        keywordForm = true;
                        break;
                }
            }
            else if (_cur == SyntaxKind.PlacingKeyword)
            {
                EatToken();
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.FromKeyword);
                ParseExpr(0, ExprFlags.None);
                if (TryEat(SyntaxKind.ForKeyword))
                {
                    ParseExpr(0, ExprFlags.None);
                }

                keywordForm = true;
            }
        }

        if (!keywordForm)
        {
            // func_arg_list: the first argument is its first element.
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseFuncArgExpr();
                LrReduce(list);
            }
        }

        LrReduce(list);
    }

    /// <summary>gram.y: labeled_expr_list, labeled_expr.</summary>
    private void ParseLabeledExprList()
    {
        int m = LrMark();
        while (true)
        {
            int element = LrMark();
            ParseExpr(0, ExprFlags.None);
            if (TryEat(SyntaxKind.AsKeyword))
            {
                ExpectColLabel();
            }

            LrReduce(element);
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>gram.y: ColLabel, where one is required.</summary>
    private void ExpectColLabel()
    {
        if (ParserKinds.IsColLabel(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>gram.y: c_expr, where no operator may follow (XMLEXISTS).</summary>
    private void ParsePrimaryOnly()
    {
        if (!EnterRecursion())
        {
            return;
        }

        ParseCExpr(LrMark());
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: CallStmt. <c>CALL func_application</c>: a function name and its arguments, with nothing after them.
    /// </summary>
    private void ParseCallStmt()
    {
        int m = LrMark();
        EatToken();
        int application = LrMark();
        bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
        if (ParserKinds.IsColId(_cur))
        {
            EatToken();
            bool hasIndirection = false;
            bool onlyNames = true;
            int list = LrMark();
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
            {
                hasIndirection = true;
                onlyNames &= ParseIndirectionEl() == IndirectionKind.Name;
                LrReduce(list);
            }

            // func_name: ColId indirection is reduced on any token, and check_func_name with it. Its "syntax error"
            // reads like bison's own.
            if (!onlyNames || (columnNameKeyword && !hasIndirection) || _cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return;
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            EatToken();
            if (_cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return;
            }
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(application);  // func_name
        ParseFunctionArguments(application, decorations: false);
        LrReduce(m);
    }
}
