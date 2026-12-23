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
    /// position_list, trim_list, extract_list, extract_arg, func_arg_list_opt, xml_attributes, xml_root_version,
    /// opt_xml_root_standalone, document_or_content, xml_whitespace_option, xmlexists_argument, xml_passing_mech. The
    /// current token is the keyword and <c>(</c> follows it. The form is closed at <paramref name="m"/> + 1.
    /// </summary>
    private ExpressionSyntax ParseFunctionForm(int m, SyntaxKind kind, bool windowless)
    {
        ExpressionSyntax node;
        switch (kind)
        {
            case SyntaxKind.CoalesceKeyword:
            case SyntaxKind.GreatestKeyword:
            case SyntaxKind.LeastKeyword:
            case SyntaxKind.XmlconcatKeyword:
                {
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    ExprList arguments = ParseExprList();
                    node = new KeywordFunctionExpressionSyntax(
                        _tree, keyword, open, arguments.Nodes, arguments.Separators, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.NullifKeyword:
                {
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    ExpressionSyntax first = ParseAExpr();
                    int comma = Expect(SyntaxKind.CommaToken);
                    node = new KeywordFunctionExpressionSyntax(_tree, keyword, open, [first, ParseAExpr()], [comma], Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.MergeActionKeyword:
                node = new KeywordFunctionExpressionSyntax(_tree, Eat(), Expect(SyntaxKind.OpenParenToken), [], [], Expect(SyntaxKind.CloseParenToken));
                break;

            case SyntaxKind.NormalizeKeyword:
                {
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    ExpressionSyntax value = ParseAExpr();
                    int comma = EatOptional(SyntaxKind.CommaToken);
                    int form = comma == TokenHandle.None ? TokenHandle.None
                        : ExpectOneOf(SyntaxKind.NfcKeyword, SyntaxKind.NfdKeyword, SyntaxKind.NfkcKeyword, SyntaxKind.NfkdKeyword);
                    node = new NormalizeExpressionSyntax(_tree, keyword, open, value, comma, form, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.PositionKeyword:
                {
                    // position_list: b_expr IN_P b_expr
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    int list = LrMark();
                    ExpressionSyntax part = ParseBExpr();
                    int inKeyword = Expect(SyntaxKind.InKeyword);
                    ExpressionSyntax text = ParseBExpr();
                    LrReduce(list);
                    node = new PositionExpressionSyntax(_tree, keyword, open, part, inKeyword, text, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.JsonScalarKeyword:
                node = new JsonScalarExpressionSyntax(_tree, Eat(), Expect(SyntaxKind.OpenParenToken), ParseAExpr(), Expect(SyntaxKind.CloseParenToken));
                break;

            case SyntaxKind.TreatKeyword:
                node = ParseCast();
                break;

            case SyntaxKind.XmlserializeKeyword:
                {
                    // XMLSERIALIZE '(' document_or_content a_expr AS SimpleTypename xml_indent_option ')'
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    int what = ExpectOneOf(SyntaxKind.DocumentKeyword, SyntaxKind.ContentKeyword);
                    ExpressionSyntax value = ParseAExpr();
                    int asKeyword = Expect(SyntaxKind.AsKeyword);
                    SimpleTypeNameSyntax type = ParseSimpleTypename(out _);
                    int option = LrMark();
                    int no = EatOptional(SyntaxKind.NoKeyword);
                    int indent = no != TokenHandle.None ? Expect(SyntaxKind.IndentKeyword) : EatOptional(SyntaxKind.IndentKeyword);
                    LrReduce(option);
                    node = new XmlSerializeExpressionSyntax(_tree, keyword, open, what, value, asKeyword, type, no, indent, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.TrimKeyword:
                node = ParseTrim();
                break;

            case SyntaxKind.OverlayKeyword:
            case SyntaxKind.SubstringKeyword:
                node = ParseOverlayOrSubstring(kind == SyntaxKind.SubstringKeyword);
                break;

            case SyntaxKind.ExtractKeyword:
                {
                    // extract_list: extract_arg FROM a_expr (DP-13-23)
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    int list = LrMark();
                    int field = ExpectOneOf(
                        SyntaxKind.IdentifierToken, SyntaxKind.YearKeyword, SyntaxKind.MonthKeyword, SyntaxKind.DayKeyword, SyntaxKind.HourKeyword,
                        SyntaxKind.MinuteKeyword, SyntaxKind.SecondKeyword, SyntaxKind.StringLiteralToken);
                    int from = Expect(SyntaxKind.FromKeyword);
                    ExpressionSyntax value = ParseAExpr();
                    LrReduce(list);
                    node = new ExtractExpressionSyntax(_tree, keyword, open, field, from, value, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.XmlelementKeyword:
                node = ParseXmlElement();
                break;

            case SyntaxKind.XmlexistsKeyword:
                // XMLEXISTS '(' c_expr xmlexists_argument ')': BY is the passing mechanism only before REF or VALUE.
                node = new XmlExistsExpressionSyntax(
                    _tree, Eat(), Expect(SyntaxKind.OpenParenToken), ParsePrimaryOnly(), ParseXmlExistsArgument(), Expect(SyntaxKind.CloseParenToken));
                break;

            case SyntaxKind.XmlforestKeyword:
                {
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    Separated<LabeledExpressionSyntax> elements = ParseLabeledExprList();
                    node = new XmlForestExpressionSyntax(_tree, keyword, open, elements.Nodes, elements.Separators, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.XmlparseKeyword:
                {
                    // XMLPARSE '(' document_or_content a_expr xml_whitespace_option ')'
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    int what = ExpectOneOf(SyntaxKind.DocumentKeyword, SyntaxKind.ContentKeyword);
                    ExpressionSyntax value = ParseAExpr();
                    int option = LrMark();
                    int keep = _cur is SyntaxKind.PreserveKeyword or SyntaxKind.StripKeyword ? Eat() : TokenHandle.None;
                    int whitespace = keep != TokenHandle.None ? Expect(SyntaxKind.WhitespaceKeyword) : TokenHandle.None;
                    LrReduce(option);
                    node = new XmlParseExpressionSyntax(_tree, keyword, open, what, value, keep, whitespace, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.XmlpiKeyword:
                {
                    int keyword = Eat();
                    int open = Expect(SyntaxKind.OpenParenToken);
                    int nameKeyword = Expect(SyntaxKind.NameKeyword);
                    int name = ExpectColLabel();
                    int comma = EatOptional(SyntaxKind.CommaToken);
                    ExpressionSyntax? content = comma != TokenHandle.None ? ParseAExpr() : null;
                    node = new XmlPiExpressionSyntax(_tree, keyword, open, nameKeyword, name, comma, content, Expect(SyntaxKind.CloseParenToken));
                    break;
                }

            case SyntaxKind.XmlrootKeyword:
                node = ParseXmlRoot();
                break;

            default:
                return ParseJsonForm(m, kind, windowless);
        }

        LrReduce(m);
        return node;
    }

    /// <summary>gram.y: func_expr_common_subexpr. <c>CAST '(' a_expr AS Typename ')'</c>, and TREAT, which looks the same.</summary>
    private CastExpressionSyntax ParseCast() => new(
        _tree, Eat(), Expect(SyntaxKind.OpenParenToken), ParseAExpr(), Expect(SyntaxKind.AsKeyword), ParseTypename(out _), Expect(SyntaxKind.CloseParenToken));

    /// <summary>
    /// gram.y: func_expr_common_subexpr (TRIM), trim_list. <c>TRIM '(' [BOTH | LEADING | TRAILING] trim_list ')'</c>
    /// (DP-13-22).
    /// </summary>
    private TrimExpressionSyntax ParseTrim()
    {
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        int side = _cur is SyntaxKind.BothKeyword or SyntaxKind.LeadingKeyword or SyntaxKind.TrailingKeyword ? Eat() : TokenHandle.None;
        int list = LrMark();
        ExpressionSyntax? characters = null;
        int from = EatOptional(SyntaxKind.FromKeyword);
        Separated<ExpressionSyntax> arguments;
        if (from == TokenHandle.None)
        {
            ExpressionSyntax first = ParseAExpr();
            from = EatOptional(SyntaxKind.FromKeyword);
            if (from == TokenHandle.None)
            {
                // expr_list
                NodeListMark nodes = BeginNodes();
                Add(first);
                while (_cur == SyntaxKind.CommaToken)
                {
                    AddSeparator(Eat());
                    Add(ParseAExpr());
                    LrReduce(list);
                }

                arguments = TakeSeparated<ExpressionSyntax>(nodes);
                LrReduce(list);
                return new TrimExpressionSyntax(
                    _tree, keyword, open, side, null, from, arguments.Nodes, arguments.Separators, Expect(SyntaxKind.CloseParenToken));
            }

            characters = first;
        }

        ExprList texts = ParseExprList();
        LrReduce(list);
        return new TrimExpressionSyntax(_tree, keyword, open, side, characters, from, texts.Nodes, texts.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (XMLELEMENT), xml_attributes.
    /// <c>XMLELEMENT '(' NAME_P ColLabel [',' xml_attributes] [',' expr_list] ')'</c> (DP-13-24).
    /// </summary>
    private XmlElementExpressionSyntax ParseXmlElement()
    {
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        int nameKeyword = Expect(SyntaxKind.NameKeyword);
        int name = ExpectColLabel();
        int attributesComma = TokenHandle.None;
        XmlAttributesSyntax? attributes = null;
        int contentComma = EatOptional(SyntaxKind.CommaToken);
        if (contentComma != TokenHandle.None && _cur == SyntaxKind.XmlattributesKeyword && Peek() == SyntaxKind.OpenParenToken)
        {
            attributesComma = contentComma;
            int mark = LrMark();
            int xmlAttributes = Eat();
            int attributesOpen = Expect(SyntaxKind.OpenParenToken);
            Separated<LabeledExpressionSyntax> list = ParseLabeledExprList();
            attributes = new XmlAttributesSyntax(_tree, xmlAttributes, attributesOpen, list.Nodes, list.Separators, Expect(SyntaxKind.CloseParenToken));
            LrReduce(mark);
            contentComma = EatOptional(SyntaxKind.CommaToken);
        }

        ExprList content = contentComma != TokenHandle.None ? ParseExprList() : new ExprList([], [], -1);
        return new XmlElementExpressionSyntax(
            _tree, keyword, open, nameKeyword, name, attributesComma, attributes, contentComma, content.Nodes, content.Separators,
            Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (XMLROOT), xml_root_version, opt_xml_root_standalone.
    /// <c>XMLROOT '(' a_expr ',' xml_root_version opt_xml_root_standalone ')'</c>: NO is "no value" only before VALUE.
    /// </summary>
    private XmlRootExpressionSyntax ParseXmlRoot()
    {
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        ExpressionSyntax value = ParseAExpr();
        int comma = Expect(SyntaxKind.CommaToken);
        int versionMark = LrMark();
        int versionKeyword = Expect(SyntaxKind.VersionKeyword);
        ExpressionSyntax? version = null;
        int no = TokenHandle.None;
        int noValue = TokenHandle.None;
        if (_cur == SyntaxKind.NoKeyword && Peek() == SyntaxKind.ValueKeyword)
        {
            no = Eat();
            noValue = Expect(SyntaxKind.ValueKeyword);
        }
        else
        {
            version = ParseAExpr();
        }

        LrReduce(versionMark);
        int standaloneMark = LrMark();
        XmlRootStandaloneSyntax? standalone = null;
        if (_cur == SyntaxKind.CommaToken)
        {
            int standaloneComma = Eat();
            int standaloneKeyword = Expect(SyntaxKind.StandaloneKeyword);
            bool isNo = _cur == SyntaxKind.NoKeyword;
            int answer = ExpectOneOf(SyntaxKind.YesKeyword, SyntaxKind.NoKeyword);
            standalone = new XmlRootStandaloneSyntax(
                _tree, standaloneComma, standaloneKeyword, answer, isNo ? EatOptional(SyntaxKind.ValueKeyword) : TokenHandle.None);
        }

        LrReduce(standaloneMark);
        return new XmlRootExpressionSyntax(
            _tree, keyword, open, value, comma, versionKeyword, version, no, noValue, standalone, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr (OVERLAY, SUBSTRING), overlay_list, substr_list, func_arg_list_opt. The
    /// keyword form or an ordinary argument list, decided after the first argument (DP-13-21, DP-13-12).
    /// </summary>
    private ExpressionSyntax ParseOverlayOrSubstring(bool substring)
    {
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        int list = LrMark();
        if (_cur == SyntaxKind.CloseParenToken)
        {
            LrReduce(list);     // func_arg_list_opt: EMPTY
            return KeywordCall(keyword, open, new Separated<FunctionArgumentSyntax>([], []));
        }

        if (!IsAExprStart(_cur))
        {
            SyntaxErrorAfterEmptyRule();
            return KeywordCall(keyword, open, new Separated<FunctionArgumentSyntax>([], []));
        }

        FunctionArgumentSyntax argument;
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            argument = ParseFuncArgExpr(TokenHandle.None, out _);
        }
        else
        {
            ExpressionSyntax first = ParseExpr(0, substring ? ExprFlags.StopAtSimilar : ExprFlags.None).Node;
            if (substring && _cur is SyntaxKind.FromKeyword or SyntaxKind.ForKeyword or SyntaxKind.SimilarKeyword)
            {
                // substr_list: FROM and FOR in either order and FOR or FROM alone, or SIMILAR and ESCAPE.
                NodeListMark parts = BeginNodes();
                SyntaxKind second = _cur switch
                {
                    SyntaxKind.FromKeyword => SyntaxKind.ForKeyword,
                    SyntaxKind.ForKeyword => SyntaxKind.FromKeyword,
                    _ => SyntaxKind.EscapeKeyword,
                };
                Add(new SubstringPartSyntax(_tree, Eat(), ParseAExpr()));
                if (_cur == second || second == SyntaxKind.EscapeKeyword)
                {
                    Add(new SubstringPartSyntax(_tree, Expect(second), ParseAExpr()));
                }

                LrReduce(list);
                return new SubstringExpressionSyntax(_tree, keyword, open, first, TakeNodes<SubstringPartSyntax>(parts), Expect(SyntaxKind.CloseParenToken));
            }

            if (!substring && _cur == SyntaxKind.PlacingKeyword)
            {
                int placing = Eat();
                ExpressionSyntax replacement = ParseAExpr();
                int from = Expect(SyntaxKind.FromKeyword);
                ExpressionSyntax start = ParseAExpr();
                int forKeyword = EatOptional(SyntaxKind.ForKeyword);
                ExpressionSyntax? length = forKeyword != TokenHandle.None ? ParseAExpr() : null;
                LrReduce(list);
                return new OverlayExpressionSyntax(
                    _tree, keyword, open, first, placing, replacement, from, start, forKeyword, length, Expect(SyntaxKind.CloseParenToken));
            }

            argument = new FunctionArgumentSyntax(_tree, TokenHandle.None, TokenHandle.None, TokenHandle.None, first);
        }

        return KeywordCall(keyword, open, ParseFuncArgListRest(list, argument));
    }

    /// <summary>gram.y: func_arg_list, whose first argument is already parsed.</summary>
    private Separated<FunctionArgumentSyntax> ParseFuncArgListRest(int list, FunctionArgumentSyntax first)
    {
        NodeListMark arguments = BeginNodes();
        Add(first);
        while (_cur == SyntaxKind.CommaToken)
        {
            AddSeparator(Eat());
            Add(ParseFuncArgExpr(TokenHandle.None, out _));
            LrReduce(list);
        }

        LrReduce(list);
        return TakeSeparated<FunctionArgumentSyntax>(arguments);
    }

    /// <summary>
    /// An ordinary call of a function whose name is a keyword with a syntax of its own, which was not used here. The
    /// keyword is then the function's name.
    /// </summary>
    private FunctionCallExpressionSyntax KeywordCall(int keyword, int open, Separated<FunctionArgumentSyntax> arguments)
    {
        _tokens[TokenHandle.RawIndex(keyword)].Flags |= Lexing.TokenFlags.AsName;
        return new FunctionCallExpressionSyntax(
            _tree,
            new QualifiedNameSyntax(_tree, keyword, []),
            new FunctionArgumentListSyntax(
                _tree, open, TokenHandle.None, TokenHandle.None, arguments.Nodes, arguments.Separators, null, Expect(SyntaxKind.CloseParenToken)),
            null, null, null, null);
    }

    /// <summary>gram.y: labeled_expr_list, labeled_expr.</summary>
    private Separated<LabeledExpressionSyntax> ParseLabeledExprList()
    {
        int m = LrMark();
        NodeListMark list = BeginNodes();
        while (true)
        {
            int element = LrMark();
            ExpressionSyntax value = ParseAExpr();
            int asKeyword = EatOptional(SyntaxKind.AsKeyword);
            Add(new LabeledExpressionSyntax(_tree, value, asKeyword, asKeyword != TokenHandle.None ? ExpectColLabel() : TokenHandle.None));
            LrReduce(element);
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return TakeSeparated<LabeledExpressionSyntax>(list);
            }

            AddSeparator(Eat());
        }
    }

    /// <summary>gram.y: ColLabel, where one is required. Returns its handle.</summary>
    private int ExpectColLabel()
    {
        if (ParserKinds.IsColLabel(_cur))
        {
            return EatName();
        }

        SyntaxError();
        return Missing(SyntaxKind.IdentifierToken);
    }

    /// <summary>gram.y: c_expr, where no operator may follow (XMLEXISTS).</summary>
    private ExpressionSyntax ParsePrimaryOnly()
    {
        if (!EnterRecursion())
        {
            return MissingExpression();
        }

        ExpressionSyntax node = ParseCExpr(LrMark()).Node;
        LeaveRecursion();
        return node;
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
        int name;
        IndirectionSyntax[] indirection = [];
        if (ParserKinds.IsColId(_cur))
        {
            name = EatName();
            NodeListMark steps = BeginNodes();
            bool onlyNames = true;
            int list = LrMark();
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
            {
                IndirectionSyntax step = ParseIndirectionEl();
                Add(step);
                onlyNames &= step is FieldSelectionSyntax;
                LrReduce(list);
            }

            indirection = TakeNodes<IndirectionSyntax>(steps);

            // func_name: ColId indirection is reduced on any token, and check_func_name with it.
            if (!onlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);
                return;
            }

            if ((columnNameKeyword && indirection.Length == 0) || _cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return;
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            name = EatName();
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
        ParseFunctionArguments(application, name, indirection, decorations: false);
        LrReduce(m);
    }
}
