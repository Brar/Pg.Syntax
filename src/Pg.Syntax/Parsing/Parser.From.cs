using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The FROM clause: table references, their aliases, joins, and the parentheses that hold a select or a join
/// (docs/grammar-spec/chunk-11.md, DP-11-14 to DP-11-16; chunk-12.md, DP-12-01 to DP-12-13, DP-12-27, DP-12-28).
/// </content>
internal sealed partial class Parser
{
    /// <summary>What a pair of parentheses at a table reference turned out to hold.</summary>
    private enum FromParen : byte
    {
        /// <summary>A select, closed as select_with_parens. <see cref="_parenSelect"/> says what it has.</summary>
        Select,

        /// <summary>
        /// A join. Its <c>)</c> is shifted, but nothing is closed: with an alias it is a table_ref of its own,
        /// without one a joined_table, and bison decides that on the next token.
        /// </summary>
        Join,
    }

    /// <summary>A name with indirection, before it is known whether it names a relation or a function.</summary>
    private readonly record struct DottedName(int First, bool HasIndirection, bool OnlyNames, int Names);

    /// <summary>gram.y: from_clause (after FROM), from_list.</summary>
    private void ParseFromList()
    {
        int m = LrMark();
        ParseTableRef();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseTableRef();
            LrReduce(m);
        }
    }

    /// <summary>gram.y: table_ref, joined_table. A table reference and every join that follows it.</summary>
    private void ParseTableRef()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        ParseTableRefPrimary();
        ParseJoins(m, required: false);
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: joined_table, join_type, opt_outer, join_qual, opt_alias_clause_for_join_using. The joins after a
    /// table reference that is closed at <paramref name="m"/> + 1. CROSS and NATURAL joins take one table
    /// reference on the right and are left-associative; a join with a condition takes everything up to its ON or
    /// USING, further joins included (DP-12-02).
    /// </summary>
    /// <param name="required">Inside parentheses a single table reference is no join: at least one join must follow.</param>
    private void ParseJoins(int m, bool required)
    {
        while (true)
        {
            switch (_cur)
            {
                case SyntaxKind.CrossKeyword:
                    EatToken();
                    Expect(SyntaxKind.JoinKeyword);
                    ParseTableRefPrimary();
                    break;

                case SyntaxKind.NaturalKeyword:
                    EatToken();
                    ParseOptJoinType();
                    Expect(SyntaxKind.JoinKeyword);
                    ParseTableRefPrimary();
                    break;

                case SyntaxKind.JoinKeyword:
                case SyntaxKind.FullKeyword:
                case SyntaxKind.LeftKeyword:
                case SyntaxKind.RightKeyword:
                case SyntaxKind.InnerKeyword:
                    {
                        ParseOptJoinType();
                        Expect(SyntaxKind.JoinKeyword);
                        ParseTableRef();
                        int qual = LrMark();
                        if (_cur == SyntaxKind.OnKeyword)
                        {
                            EatToken();
                            ParseExpr(0, ExprFlags.None);
                        }
                        else if (_cur == SyntaxKind.UsingKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.OpenParenToken);
                            ParseNameList();
                            Expect(SyntaxKind.CloseParenToken);

                            // Only AS name may name the join; a bare name is not taken (DP-12-04).
                            int alias = LrMark();
                            if (_cur == SyntaxKind.AsKeyword)
                            {
                                EatToken();
                                ExpectColId();
                            }

                            LrReduce(alias);
                        }
                        else
                        {
                            SyntaxError();
                        }

                        LrReduce(qual);
                        break;
                    }

                default:
                    if (required)
                    {
                        SyntaxError();
                    }

                    return;
            }

            LrReduce(m);
            required = false;
        }
    }

    /// <summary>gram.y: join_type, opt_outer, where JOIN may also follow at once.</summary>
    private void ParseOptJoinType()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.FullKeyword or SyntaxKind.LeftKeyword or SyntaxKind.RightKeyword)
        {
            EatToken();
            int outer = LrMark();
            TryEat(SyntaxKind.OuterKeyword);
            LrReduce(outer);
            LrReduce(m);
        }
        else if (_cur == SyntaxKind.InnerKeyword)
        {
            EatToken();
        }
    }

    /// <summary>
    /// gram.y: table_ref (every form but the joins), relation_expr, extended_relation_expr, func_table. One table
    /// reference with its alias (DP-11-15, DP-11-16).
    /// </summary>
    private void ParseTableRefPrimary()
    {
        int m = LrMark();
        SyntaxKind kind = _cur;
        SyntaxKind next = Peek();
        switch (kind)
        {
            case SyntaxKind.OpenParenToken:
                if (ParseFromParen() == FromParen.Select)
                {
                    ParseOptAliasClause();
                }
                else if (_cur == SyntaxKind.AsKeyword || ParserKinds.IsColId(_cur))
                {
                    ParseAliasClause();     // table_ref: '(' joined_table ')' alias_clause
                }

                LrReduce(m);
                return;

            case SyntaxKind.LateralKeyword:
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    // After LATERAL the parentheses hold a select and nothing else (DP-12-27).
                    ParseSelectOperand();
                    ParseOptAliasClause();
                }
                else if (_cur == SyntaxKind.XmltableKeyword && Peek() == SyntaxKind.OpenParenToken)
                {
                    ParseXmlTable();
                    ParseOptAliasClause();
                }
                else if (_cur == SyntaxKind.JsonTableKeyword && Peek() == SyntaxKind.OpenParenToken)
                {
                    ParseJsonTable();
                    ParseOptAliasClause();
                }
                else
                {
                    ParseFuncTable();
                    ParseFuncAliasClause();
                }

                LrReduce(m);
                return;

            case SyntaxKind.OnlyKeyword:
                ParseRelationExpr();
                ParseOptAliasClause();
                ParseOptTablesample();
                LrReduce(m);
                return;

            case SyntaxKind.RowsKeyword when next == SyntaxKind.FromKeyword:
                ParseFuncTable();
                ParseFuncAliasClause();
                LrReduce(m);
                return;

            case SyntaxKind.XmltableKeyword when next == SyntaxKind.OpenParenToken:
                ParseXmlTable();
                ParseOptAliasClause();
                LrReduce(m);
                return;

            case SyntaxKind.JsonTableKeyword when next == SyntaxKind.OpenParenToken:
                ParseJsonTable();
                ParseOptAliasClause();
                LrReduce(m);
                return;
        }

        switch (TryParseKeywordFunction(m, windowless: true))
        {
            case KeywordFunction.Unsupported:
                return;
            case KeywordFunction.None:
                break;
            default:
                // func_expr_windowless: func_expr_common_subexpr
                ParseOptOrdinality();
                LrReduce(m);
                ParseFuncAliasClause();
                LrReduce(m);
                return;
        }

        if (ParserKinds.IsColId(kind))
        {
            // A relation and a function begin alike: the token after the name decides.
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(kind);
            DottedName name = ParseDottedName();
            if (_cur == SyntaxKind.OpenParenToken && (!columnNameKeyword || name.HasIndirection))
            {
                if (!name.OnlyNames)
                {
                    CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                    return;
                }

                LrReduce(m);    // func_name
                ParseFunctionArguments(m, decorations: false);
                ParseOptOrdinality();
                LrReduce(m);    // func_table
                ParseFuncAliasClause();
            }
            else if (!columnNameKeyword && !name.HasIndirection && NeedsFunctionName(_cur))
            {
                SyntaxError();
                return;
            }
            else
            {
                CheckQualifiedName(name);
                LrReduce(m);
                TryEat(SyntaxKind.AsteriskToken);
                LrReduce(m);    // relation_expr
                ParseOptAliasClause();
                ParseOptTablesample();
            }

            LrReduce(m);
            return;
        }

        if (ParserKinds.IsTypeFunctionName(kind))
        {
            // A type-or-function-name keyword can only be a function here.
            EatToken();
            if (_cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return;
            }

            LrReduce(m);
            ParseFunctionArguments(m, decorations: false);
            ParseOptOrdinality();
            LrReduce(m);
            ParseFuncAliasClause();
            LrReduce(m);
            return;
        }

        SyntaxError();
    }

    /// <summary>
    /// The one pass over parentheses at a table reference (DP-12-01): a select, as many parentheses as it can
    /// take, or a join. The decision is made at the first token that is not <c>(</c> and after each inner <c>)</c>.
    /// </summary>
    private FromParen ParseFromParen()
    {
        if (!EnterRecursion())
        {
            return FromParen.Select;
        }

        int m = LrMark();
        EatToken();
        int im = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            if (ParseFromParen() == FromParen.Select)
            {
                if (_cur == SyntaxKind.CloseParenToken)
                {
                    // select_with_parens: '(' select_with_parens ')'
                    EatToken();
                    LrReduce(m);
                    LeaveRecursion();
                    return FromParen.Select;
                }

                if (ContinuesSelect(_cur))
                {
                    SelectInfo select = ContinueSelect(im, im, _parenSelect, -1);
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                    _parenSelect = select;
                    LeaveRecursion();
                    return FromParen.Select;
                }

                // The inner select is a table reference, the left side of a join.
                ParseOptAliasClause();
                LrReduce(im);
                ParseJoins(im, required: true);
            }
            else if (_cur == SyntaxKind.CloseParenToken)
            {
                LrReduce(im);       // joined_table: '(' joined_table ')'
            }
            else
            {
                if (_cur == SyntaxKind.AsKeyword || ParserKinds.IsColId(_cur))
                {
                    ParseAliasClause();
                }

                LrReduce(im);
                ParseJoins(im, required: true);
            }
        }
        else if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            SelectInfo select = ParseSelectStmt();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
            _parenSelect = select;
            LeaveRecursion();
            return FromParen.Select;
        }
        else
        {
            ParseTableRefPrimary();
            ParseJoins(im, required: true);
        }

        Expect(SyntaxKind.CloseParenToken);
        LeaveRecursion();
        return FromParen.Join;
    }

    /// <summary>gram.y: relation_expr, extended_relation_expr. A relation name, where no function can stand.</summary>
    private void ParseRelationExpr()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OnlyKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseQualifiedName();
                Expect(SyntaxKind.CloseParenToken);
            }
            else
            {
                ParseQualifiedName();
            }
        }
        else
        {
            ParseQualifiedName();
            TryEat(SyntaxKind.AsteriskToken);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_alias_clause. An alias is there if AS or a ColId comes (DP-12-05).</summary>
    private void ParseOptAliasClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.AsKeyword || ParserKinds.IsColId(_cur))
        {
            ParseAliasClause();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: alias_clause. <c>[AS] name [(names)]</c>; the current token is AS or the name.</summary>
    private void ParseAliasClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            ExpectColId();
        }
        else
        {
            EatToken();
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: func_alias_clause. An alias with names, or with column definitions; which of the two is decided at
    /// the token after the first name in the parentheses, and only there (DP-12-06).
    /// </summary>
    private void ParseFuncAliasClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseTableFuncElementList();
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                return;
            }

            ExpectColId();
        }
        else if (ParserKinds.IsColId(_cur))
        {
            EatToken();
        }
        else
        {
            LrReduce(m);        // EMPTY
            return;
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            if (ParserKinds.IsColId(_cur) && Peek() is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken)
            {
                ParseNameList();
            }
            else
            {
                ParseTableFuncElementList();
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: TableFuncElementList.</summary>
    private void ParseTableFuncElementList()
    {
        int m = LrMark();
        while (true)
        {
            ParseTableFuncElement();
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>gram.y: TableFuncElement, opt_collate_clause. A column's name, type and collation.</summary>
    private void ParseTableFuncElement()
    {
        int element = LrMark();
        ExpectColId();
        ParseTypename();
        int collate = LrMark();
        if (_cur == SyntaxKind.CollateKeyword)
        {
            EatToken();
            ParseAnyName();
        }

        LrReduce(collate);
        LrReduce(element);
    }

    /// <summary>gram.y: name_list, name.</summary>
    private void ParseNameList()
    {
        int m = LrMark();
        ExpectColId();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ExpectColId();
            LrReduce(m);
        }
    }

    /// <summary>gram.y: ColId, where one is required.</summary>
    private void ExpectColId()
    {
        if (ParserKinds.IsColId(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: tablesample_clause, opt_repeatable_clause, func_name (the sampling method). TABLESAMPLE is never an
    /// alias, so it is there if the keyword comes (DP-12-13, DP-12-28).
    /// </summary>
    private void ParseOptTablesample()
    {
        if (_cur != SyntaxKind.TablesampleKeyword)
        {
            return;
        }

        int m = LrMark();
        EatToken();
        ParseFuncName();
        Expect(SyntaxKind.OpenParenToken);
        ParseExprList();
        Expect(SyntaxKind.CloseParenToken);
        int repeatable = LrMark();
        if (_cur == SyntaxKind.RepeatableKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(repeatable);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: func_table, rowsfrom_list, rowsfrom_item, opt_col_def_list. A function in FROM where no relation can
    /// stand: after LATERAL, and ROWS FROM (DP-12-09, DP-12-11).
    /// </summary>
    private void ParseFuncTable()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.RowsKeyword && Peek() == SyntaxKind.FromKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            while (true)
            {
                int item = LrMark();
                ParseFuncExprWindowless();
                int definitions = LrMark();
                if (_cur == SyntaxKind.AsKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.OpenParenToken);
                    ParseTableFuncElementList();
                    Expect(SyntaxKind.CloseParenToken);
                }

                LrReduce(definitions);
                LrReduce(item);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            ParseFuncExprWindowless();
        }

        ParseOptOrdinality();
        LrReduce(m);
    }

    /// <summary>gram.y: opt_ordinality. WITH is this clause only before ORDINALITY, as the filter tells (DP-12-10).</summary>
    private void ParseOptOrdinality()
    {
        int m = LrMark();
        if (_cur == ParserKinds.WithLa)
        {
            EatToken();
            Expect(SyntaxKind.OrdinalityKeyword);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: func_expr_windowless. A function call or a special function form, with nothing of what may follow
    /// a call in an expression.
    /// </summary>
    private void ParseFuncExprWindowless()
    {
        int m = LrMark();
        if (TryParseKeywordFunction(m, windowless: true) != KeywordFunction.None)
        {
            return;
        }

        if (ParserKinds.IsColId(_cur))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
            DottedName name = ParseDottedName();
            if (!name.OnlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return;
            }

            if ((columnNameKeyword && !name.HasIndirection) || _cur != SyntaxKind.OpenParenToken)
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

        LrReduce(m);            // func_name
        ParseFunctionArguments(m, decorations: false);
    }

    /// <summary>
    /// gram.y: ColId with indirection, as qualified_name and func_name begin. The current token is a ColId.
    /// </summary>
    private DottedName ParseDottedName()
    {
        int first = EatToken();
        if (_cur is not (SyntaxKind.DotToken or SyntaxKind.OpenBracketToken))
        {
            return new DottedName(first, false, true, 1);
        }

        int list = LrMark();
        bool onlyNames = true;
        int names = 1;
        do
        {
            if (ParseIndirectionEl() == IndirectionKind.Name)
            {
                names++;
            }
            else
            {
                onlyNames = false;
            }

            LrReduce(list);
        }
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);

        return new DottedName(first, true, onlyNames, names);
    }

    /// <summary>
    /// gram.y: qualified_name's action (makeRangeVarFromQualifiedName). Only names, and at most three of them
    /// (CHK-14-11, CHK-14-12). Bison reduces a qualified name on any token, so these come before a syntax error at
    /// the token after it.
    /// </summary>
    private void CheckQualifiedName(DottedName name) => CheckQualifiedNameLater(name, _last, Trigger.Lookahead);

    /// <summary>The same where the check runs later than the name ends.</summary>
    /// <param name="last">The last token of the name.</param>
    /// <param name="trigger">Whether bison has read the next token when it runs the check.</param>
    private void CheckQualifiedNameLater(DottedName name, int last, Trigger trigger)
    {
        if (!name.OnlyNames)
        {
            // check_qualified_name: parser_yyerror("syntax error"), which reads like bison's own.
            CheckNear(ParseErrorCode.SyntaxError, trigger);
        }
        else if (name.Names > 3 && !_stopped)
        {
            // The names, joined as NameListToString joins them. They are the tokens between the dots.
            string text = "";
            for (int token = name.First; token <= last; token++)
            {
                if (_tokens[token].Kind != SyntaxKind.DotToken && (_tokens[token].Flags & Lexing.TokenFlags.UescapeClause) == 0)
                {
                    text = text.Length == 0 ? NameOf(token) : string.Concat(text, ".", NameOf(token));
                }
            }

            Check(ParseErrorCode.ImproperQualifiedName, trigger, name.First, text);
        }
    }
}
