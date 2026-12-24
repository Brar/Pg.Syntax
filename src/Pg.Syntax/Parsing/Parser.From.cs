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
    /// <param name="First">Its first token.</param>
    /// <param name="Name">The handle of that token.</param>
    /// <param name="Indirection">What follows the first name.</param>
    /// <param name="OnlyNames">Whether that is nothing but names.</param>
    private readonly record struct DottedName(int First, int Name, IndirectionSyntax[] Indirection, bool OnlyNames)
    {
        public bool HasIndirection => Indirection.Length > 0;
    }

    /// <summary>A join in parentheses, before it is known whether an alias follows it.</summary>
    private readonly record struct ParenJoin(int Open, TableReferenceSyntax Table, int Close);

    /// <summary>gram.y: from_clause (after FROM), from_list.</summary>
    private Separated<TableReferenceSyntax> ParseFromList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseTableRef());
        LrReduce(m);
        while (EatComma(Element.Table))
        {
            Add(ParseTableRef());
            LrReduce(m);
        }

        return TakeSeparated<TableReferenceSyntax>(nodes);
    }

    /// <summary>gram.y: table_ref, joined_table. A table reference and every join that follows it.</summary>
    private TableReferenceSyntax ParseTableRef()
    {
        if (!EnterRecursion())
        {
            return MissingTableReference();
        }

        int m = LrMark();
        TableReferenceSyntax table = ParseJoins(m, ParseTableRefPrimary(), required: false);
        LeaveRecursion();
        return table;
    }

    private MissingTableReferenceSyntax MissingTableReference() => new(_tree, MissingPlaceholder());

    /// <summary>
    /// gram.y: joined_table, join_type, opt_outer, join_qual, opt_alias_clause_for_join_using. The joins after a
    /// table reference that is closed at <paramref name="m"/> + 1. CROSS and NATURAL joins take one table
    /// reference on the right and are left-associative; a join with a condition takes everything up to its ON or
    /// USING, further joins included (DP-12-02).
    /// </summary>
    /// <param name="left">The table reference.</param>
    /// <param name="required">Inside parentheses a single table reference is no join: at least one join must follow.</param>
    private TableReferenceSyntax ParseJoins(int m, TableReferenceSyntax left, bool required)
    {
        while (true)
        {
            int natural = TokenHandle.None;
            int type;
            int outer = TokenHandle.None;
            switch (_cur)
            {
                case SyntaxKind.CrossKeyword:
                    type = Eat();
                    left = new JoinedTableSyntax(_tree, left, natural, type, outer, Expect(SyntaxKind.JoinKeyword), ParseTableRefPrimary(), null);
                    break;

                case SyntaxKind.NaturalKeyword:
                    natural = Eat();
                    type = ParseOptJoinType(out outer);
                    left = new JoinedTableSyntax(_tree, left, natural, type, outer, Expect(SyntaxKind.JoinKeyword), ParseTableRefPrimary(), null);
                    break;

                case SyntaxKind.JoinKeyword:
                case SyntaxKind.FullKeyword:
                case SyntaxKind.LeftKeyword:
                case SyntaxKind.RightKeyword:
                case SyntaxKind.InnerKeyword:
                    type = ParseOptJoinType(out outer);
                    left = new JoinedTableSyntax(
                        _tree, left, natural, type, outer, Expect(SyntaxKind.JoinKeyword), ParseTableRef(), ParseJoinQualification());
                    break;

                default:
                    if (required)
                    {
                        SyntaxError();
                    }

                    return left;
            }

            LrReduce(m);
            required = false;
        }
    }

    /// <summary>gram.y: join_qual, opt_alias_clause_for_join_using.</summary>
    private JoinQualificationSyntax ParseJoinQualification()
    {
        int m = LrMark();
        if (_recovering && _cur is not (SyntaxKind.OnKeyword or SyntaxKind.UsingKeyword))
        {
            RecoveryError();
            SkipToNear([SyntaxKind.OnKeyword, SyntaxKind.UsingKeyword]);
        }

        JoinQualificationSyntax qualification;
        if (_cur == SyntaxKind.OnKeyword)
        {
            qualification = new JoinOnClauseSyntax(_tree, Eat(), ParseAExpr());
        }
        else if (_cur == SyntaxKind.UsingKeyword)
        {
            int keyword = Eat();
            ColumnNameListSyntax columns = ParseColumnNameList();

            // Only AS name may name the join; a bare name is not taken (DP-12-04).
            int q = LrMark();
            int asKeyword = EatOptional(SyntaxKind.AsKeyword);
            int alias = asKeyword != TokenHandle.None ? ExpectColId() : TokenHandle.None;
            LrReduce(q);
            qualification = new JoinUsingClauseSyntax(_tree, keyword, columns, asKeyword, alias);
        }
        else
        {
            SyntaxError();
            qualification = new MissingJoinQualificationSyntax(_tree, MissingPlaceholder());
        }

        LrReduce(m);
        return qualification;
    }

    /// <summary>
    /// gram.y: join_type, opt_outer, where JOIN may also follow at once. Returns the handle of the type, or that of no
    /// token.
    /// </summary>
    private int ParseOptJoinType(out int outer)
    {
        outer = TokenHandle.None;
        int m = LrMark();
        if (_cur is SyntaxKind.FullKeyword or SyntaxKind.LeftKeyword or SyntaxKind.RightKeyword)
        {
            int type = Eat();
            int q = LrMark();
            outer = EatOptional(SyntaxKind.OuterKeyword);
            LrReduce(q);
            LrReduce(m);
            return type;
        }

        return EatOptional(SyntaxKind.InnerKeyword);
    }

    /// <summary>
    /// gram.y: table_ref (every form but the joins), relation_expr, extended_relation_expr, func_table. One table
    /// reference with its alias (DP-11-15, DP-11-16).
    /// </summary>
    private TableReferenceSyntax ParseTableRefPrimary()
    {
        int m = LrMark();
        SyntaxKind kind = _cur;
        SyntaxKind next = Peek();
        TableReferenceSyntax table;
        switch (kind)
        {
            case SyntaxKind.OpenParenToken:
                if (ParseFromParen(out ParenJoin join) == FromParen.Select)
                {
                    table = new SubqueryTableReferenceSyntax(
                        _tree, TokenHandle.None, (ParenthesizedQuerySyntax)_parenSelect.Query, ParseOptAliasClause());
                }
                else
                {
                    // table_ref: '(' joined_table ')' alias_clause
                    table = CloseJoin(join, _cur == SyntaxKind.AsKeyword || ParserKinds.IsColId(_cur) ? ParseAliasClause() : null);
                }

                LrReduce(m);
                return table;

            case SyntaxKind.LateralKeyword:
                int lateral = Eat();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    // After LATERAL the parentheses hold a select and nothing else (DP-12-27).
                    table = new SubqueryTableReferenceSyntax(_tree, lateral, ParseSelectWithParens(), ParseOptAliasClause());
                }
                else if (_cur == SyntaxKind.XmltableKeyword && Peek() == SyntaxKind.OpenParenToken)
                {
                    table = ParseXmlTable(lateral);
                }
                else if (_cur == SyntaxKind.JsonTableKeyword && Peek() == SyntaxKind.OpenParenToken)
                {
                    table = ParseJsonTable(lateral);
                }
                else
                {
                    table = ParseFuncTableReference(lateral);
                }

                LrReduce(m);
                return table;

            case SyntaxKind.OnlyKeyword:
                table = new RelationTableReferenceSyntax(_tree, ParseRelationExpr(), ParseOptAliasClause(), ParseOptTablesample());
                LrReduce(m);
                return table;

            case SyntaxKind.RowsKeyword when next == SyntaxKind.FromKeyword:
                table = ParseFuncTableReference(TokenHandle.None);
                LrReduce(m);
                return table;

            case SyntaxKind.XmltableKeyword when next == SyntaxKind.OpenParenToken:
                table = ParseXmlTable(TokenHandle.None);
                LrReduce(m);
                return table;

            case SyntaxKind.JsonTableKeyword when next == SyntaxKind.OpenParenToken:
                table = ParseJsonTable(TokenHandle.None);
                LrReduce(m);
                return table;
        }

        if (TryParseKeywordFunction(m, out ExpressionSyntax? function, windowless: true) != KeywordFunction.None)
        {
            // func_expr_windowless: func_expr_common_subexpr
            return FinishFunction(function!);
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
                    return Relation(name, TokenHandle.None, null, null);
                }

                LrReduce(m);    // func_name
                return FinishFunction(ParseFunctionArguments(m, name.Name, name.Indirection, decorations: false));
            }

            if (!columnNameKeyword && !name.HasIndirection && NeedsFunctionName(_cur))
            {
                SyntaxError();
                return Relation(name, TokenHandle.None, null, null);
            }

            CheckQualifiedName(name);
            LrReduce(m);
            int asterisk = EatOptional(SyntaxKind.AsteriskToken);
            LrReduce(m);        // relation_expr
            AliasClauseSyntax? alias = ParseOptAliasClause();
            TableSampleClauseSyntax? sample = ParseOptTablesample();
            LrReduce(m);
            return name.Name < 0 && !name.HasIndirection && asterisk == TokenHandle.None && alias is null && sample is null
                ? new MissingTableReferenceSyntax(_tree, name.Name)
                : Relation(name, asterisk, alias, sample);
        }

        if (ParserKinds.IsTypeFunctionName(kind))
        {
            // A type-or-function-name keyword can only be a function here.
            DottedName name = new(_pos, EatName(), [], true);
            if (_cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return Relation(name, TokenHandle.None, null, null);
            }

            LrReduce(m);
            return FinishFunction(ParseFunctionArguments(m, name.Name, [], decorations: false));
        }

        SyntaxError();
        return MissingTableReference();

        // table_ref: func_table func_alias_clause, from the opt_ordinality of the func_table.
        FunctionTableReferenceSyntax FinishFunction(ExpressionSyntax call)
        {
            int with = ParseOptOrdinality(out int ordinality);
            LrReduce(m);        // func_table
            var reference = new FunctionTableReferenceSyntax(
                _tree, TokenHandle.None, new FunctionCallTableSyntax(_tree, call), with, ordinality, ParseFuncAliasClause());
            LrReduce(m);
            return reference;
        }

        RelationTableReferenceSyntax Relation(DottedName name, int asterisk, AliasClauseSyntax? alias, TableSampleClauseSyntax? sample) =>
            new(_tree,
                new RelationExpressionSyntax(
                    _tree, TokenHandle.None, TokenHandle.None, new QualifiedNameSyntax(_tree, name.Name, name.Indirection), TokenHandle.None, asterisk),
                alias, sample);
    }

    /// <summary>
    /// The one pass over parentheses at a table reference (DP-12-01): a select, as many parentheses as it can
    /// take, or a join. The decision is made at the first token that is not <c>(</c> and after each inner <c>)</c>.
    /// </summary>
    /// <param name="join">For a join: its parentheses and what is in them.</param>
    private FromParen ParseFromParen(out ParenJoin join)
    {
        join = default;
        if (!EnterRecursion())
        {
            _parenSelect = new SelectInfo { Query = MissingSubquery() };
            return FromParen.Select;
        }

        int m = LrMark();
        int open = Eat();
        int im = LrMark();
        TableReferenceSyntax table;
        if (_cur == SyntaxKind.OpenParenToken)
        {
            if (ParseFromParen(out ParenJoin inner) == FromParen.Select)
            {
                if (_cur == SyntaxKind.CloseParenToken)
                {
                    // select_with_parens: '(' select_with_parens ')'
                    CloseSubquery(m, open, _parenSelect);
                    return FromParen.Select;
                }

                if (ContinuesSelect(_cur))
                {
                    CloseSubquery(m, open, ContinueSelect(im, im, _parenSelect, null, -1));
                    return FromParen.Select;
                }

                // The inner select is a table reference, the left side of a join.
                table = new SubqueryTableReferenceSyntax(_tree, TokenHandle.None, (ParenthesizedQuerySyntax)_parenSelect.Query, ParseOptAliasClause());
                LrReduce(im);
                table = ParseJoins(im, table, required: true);
            }
            else if (_cur == SyntaxKind.CloseParenToken)
            {
                table = CloseJoin(inner, null);
                LrReduce(im);       // joined_table: '(' joined_table ')'
            }
            else
            {
                table = CloseJoin(inner, _cur == SyntaxKind.AsKeyword || ParserKinds.IsColId(_cur) ? ParseAliasClause() : null);
                LrReduce(im);
                table = ParseJoins(im, table, required: true);
            }
        }
        else if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            CloseSubquery(m, open, ParseSelectStmt());
            return FromParen.Select;
        }
        else
        {
            table = ParseJoins(im, ParseTableRefPrimary(), required: true);
        }

        join = new ParenJoin(open, table, Expect(SyntaxKind.CloseParenToken));
        LeaveRecursion();
        return FromParen.Join;
    }

    private ParenthesizedJoinSyntax CloseJoin(ParenJoin join, AliasClauseSyntax? alias) => new(_tree, join.Open, join.Table, join.Close, alias);

    /// <summary>gram.y: relation_expr, extended_relation_expr. A relation name, where no function can stand.</summary>
    private RelationExpressionSyntax ParseRelationExpr()
    {
        int m = LrMark();
        int only = EatOptional(SyntaxKind.OnlyKeyword);
        int open = only != TokenHandle.None ? EatOptional(SyntaxKind.OpenParenToken) : TokenHandle.None;
        QualifiedNameSyntax name = ParseQualifiedName();
        int close = open != TokenHandle.None ? Expect(SyntaxKind.CloseParenToken) : TokenHandle.None;
        int asterisk = only == TokenHandle.None ? EatOptional(SyntaxKind.AsteriskToken) : TokenHandle.None;
        LrReduce(m);
        return new RelationExpressionSyntax(_tree, only, open, name, close, asterisk);
    }

    /// <summary>gram.y: opt_alias_clause. An alias is there if AS or a ColId comes (DP-12-05).</summary>
    private AliasClauseSyntax? ParseOptAliasClause()
    {
        int m = LrMark();
        AliasClauseSyntax? alias = _cur == SyntaxKind.AsKeyword || (ParserKinds.IsColId(_cur) && !IsNextStatement()) ? ParseAliasClause() : null;
        LrReduce(m);
        return alias;
    }

    /// <summary>gram.y: alias_clause. <c>[AS] name [(names)]</c>; the current token is AS or the name.</summary>
    private AliasClauseSyntax ParseAliasClause()
    {
        int m = LrMark();
        var alias = new AliasClauseSyntax(
            _tree, EatOptional(SyntaxKind.AsKeyword), ExpectColId(), _cur == SyntaxKind.OpenParenToken ? ParseColumnNameList() : null);
        LrReduce(m);
        return alias;
    }

    /// <summary>gram.y: '(' name_list ')'. Names in parentheses.</summary>
    private ColumnNameListSyntax ParseColumnNameList()
    {
        int open = Expect(SyntaxKind.OpenParenToken);
        Separated<NameSyntax> names = ParseNameList();
        return new ColumnNameListSyntax(_tree, open, names.Nodes, names.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: func_alias_clause. An alias with names, or with column definitions; which of the two is decided at
    /// the token after the first name in the parentheses, and only there (DP-12-06).
    /// </summary>
    private TableAliasSyntax? ParseFuncAliasClause()
    {
        int m = LrMark();
        int asKeyword = EatOptional(SyntaxKind.AsKeyword);
        int name = TokenHandle.None;
        if (asKeyword == TokenHandle.None || _cur != SyntaxKind.OpenParenToken)
        {
            if (asKeyword == TokenHandle.None && (!ParserKinds.IsColId(_cur) || IsNextStatement()))
            {
                LrReduce(m);        // EMPTY
                return null;
            }

            name = ExpectColId();
        }

        TableAliasSyntax alias;
        if (_cur != SyntaxKind.OpenParenToken)
        {
            alias = new AliasClauseSyntax(_tree, asKeyword, name, null);
        }
        else
        {
            int open = Eat();
            if (name != TokenHandle.None && ParserKinds.IsColId(_cur) && Peek() is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken)
            {
                Separated<NameSyntax> names = ParseNameList();
                alias = new AliasClauseSyntax(
                    _tree, asKeyword, name, new ColumnNameListSyntax(_tree, open, names.Nodes, names.Separators, Expect(SyntaxKind.CloseParenToken)));
            }
            else
            {
                Separated<TableFunctionElementSyntax> columns = ParseTableFuncElementList();
                alias = new ColumnDefinitionAliasSyntax(
                    _tree, asKeyword, name, open, columns.Nodes, columns.Separators, Expect(SyntaxKind.CloseParenToken));
            }
        }

        LrReduce(m);
        return alias;
    }

    /// <summary>gram.y: TableFuncElementList.</summary>
    private Separated<TableFunctionElementSyntax> ParseTableFuncElementList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        while (true)
        {
            Add(ParseTableFuncElement());
            LrReduce(m);
            if (!EatComma(Element.Name))
            {
                return TakeSeparated<TableFunctionElementSyntax>(nodes);
            }
        }
    }

    /// <summary>gram.y: TableFuncElement, opt_collate_clause. A column's name, type and collation.</summary>
    private TableFunctionElementSyntax ParseTableFuncElement()
    {
        int element = LrMark();
        int name = ExpectColId();
        TypeNameSyntax type = ParseTypename(out _);
        int q = LrMark();
        CollateClauseSyntax? collate = _cur == SyntaxKind.CollateKeyword ? new CollateClauseSyntax(_tree, Eat(), ParseAnyName().Node) : null;
        LrReduce(q);
        LrReduce(element);
        return new TableFunctionElementSyntax(_tree, name, type, collate);
    }

    /// <summary>gram.y: name_list, name.</summary>
    private Separated<NameSyntax> ParseNameList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(new NameSyntax(_tree, ExpectColId()));
        LrReduce(m);
        while (EatComma(Element.Name))
        {
            Add(new NameSyntax(_tree, ExpectColId()));
            LrReduce(m);
        }

        return TakeSeparated<NameSyntax>(nodes);
    }

    /// <summary>gram.y: ColId, where one is required. Returns its handle.</summary>
    private int ExpectColId()
    {
        if (ParserKinds.IsColId(_cur))
        {
            return EatName();
        }

        SyntaxError();
        return Missing(SyntaxKind.IdentifierToken);
    }

    /// <summary>
    /// gram.y: tablesample_clause, opt_repeatable_clause, func_name (the sampling method). TABLESAMPLE is never an
    /// alias, so it is there if the keyword comes (DP-12-13, DP-12-28).
    /// </summary>
    private TableSampleClauseSyntax? ParseOptTablesample()
    {
        if (_cur != SyntaxKind.TablesampleKeyword)
        {
            return null;
        }

        int m = LrMark();
        int keyword = Eat();
        FunctionNameSyntax method = ParseFuncName();
        int open = Expect(SyntaxKind.OpenParenToken);
        ExprList arguments = ParseExprList();
        int close = Expect(SyntaxKind.CloseParenToken);
        int q = LrMark();
        RepeatableClauseSyntax? repeatable = _cur == SyntaxKind.RepeatableKeyword
            ? new RepeatableClauseSyntax(_tree, Eat(), Expect(SyntaxKind.OpenParenToken), ParseAExpr(), Expect(SyntaxKind.CloseParenToken))
            : null;
        LrReduce(q);
        LrReduce(m);
        return new TableSampleClauseSyntax(_tree, keyword, method, open, arguments.Nodes, arguments.Separators, close, repeatable);
    }

    /// <summary>
    /// gram.y: table_ref ([LATERAL] func_table func_alias_clause), func_table, rowsfrom_list, rowsfrom_item,
    /// opt_col_def_list. A function in FROM where no relation can stand: after LATERAL, and ROWS FROM (DP-12-09,
    /// DP-12-11).
    /// </summary>
    /// <param name="lateral">The handle of the LATERAL before it, or of no token.</param>
    private FunctionTableReferenceSyntax ParseFuncTableReference(int lateral)
    {
        int m = LrMark();
        FunctionTableSyntax function;
        if (_cur == SyntaxKind.RowsKeyword && Peek() == SyntaxKind.FromKeyword)
        {
            int rows = Eat();
            int from = Expect(SyntaxKind.FromKeyword);
            int open = Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            NodeListMark nodes = BeginNodes();
            while (true)
            {
                int item = LrMark();
                ExpressionSyntax call = ParseFuncExprWindowless();
                int q = LrMark();
                ColumnDefinitionListSyntax? definitions = null;
                if (_cur == SyntaxKind.AsKeyword)
                {
                    int asKeyword = Eat();
                    int definitionsOpen = Expect(SyntaxKind.OpenParenToken);
                    Separated<TableFunctionElementSyntax> columns = ParseTableFuncElementList();
                    definitions = new ColumnDefinitionListSyntax(
                        _tree, asKeyword, definitionsOpen, columns.Nodes, columns.Separators, Expect(SyntaxKind.CloseParenToken));
                }

                LrReduce(q);
                LrReduce(item);
                LrReduce(list);
                Add(new RowsFromItemSyntax(_tree, call, definitions));
                if (!EatComma(Element.Table))
                {
                    break;
                }
            }

            Separated<RowsFromItemSyntax> items = TakeSeparated<RowsFromItemSyntax>(nodes);
            function = new RowsFromTableSyntax(_tree, rows, from, open, items.Nodes, items.Separators, Expect(SyntaxKind.CloseParenToken));
        }
        else
        {
            function = new FunctionCallTableSyntax(_tree, ParseFuncExprWindowless());
        }

        int with = ParseOptOrdinality(out int ordinality);
        LrReduce(m);
        return new FunctionTableReferenceSyntax(_tree, lateral, function, with, ordinality, ParseFuncAliasClause());
    }

    /// <summary>
    /// gram.y: opt_ordinality. WITH is this clause only before ORDINALITY, as the filter tells (DP-12-10). Returns the
    /// handle of the WITH, or that of no token.
    /// </summary>
    private int ParseOptOrdinality(out int ordinality)
    {
        int m = LrMark();
        int with = TokenHandle.None;
        ordinality = TokenHandle.None;
        if (_cur == ParserKinds.WithLa)
        {
            with = Eat();
            ordinality = Expect(SyntaxKind.OrdinalityKeyword);
        }

        LrReduce(m);
        return with;
    }

    /// <summary>
    /// gram.y: func_expr_windowless. A function call or a special function form, with nothing of what may follow
    /// a call in an expression.
    /// </summary>
    private ExpressionSyntax ParseFuncExprWindowless()
    {
        int m = LrMark();
        if (TryParseKeywordFunction(m, out ExpressionSyntax? function, windowless: true) != KeywordFunction.None)
        {
            return function!;
        }

        DottedName name;
        if (ParserKinds.IsColId(_cur))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
            name = ParseDottedName();
            if (!name.OnlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return Column();
            }

            if ((columnNameKeyword && !name.HasIndirection) || _cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return Column();
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            name = new DottedName(_pos, EatName(), [], true);
            if (_cur != SyntaxKind.OpenParenToken)
            {
                SyntaxError();
                return Column();
            }
        }
        else
        {
            SyntaxError();
            return MissingExpression();
        }

        LrReduce(m);            // func_name
        return ParseFunctionArguments(m, name.Name, name.Indirection, decorations: false);

        ExpressionSyntax Column() => ColumnOrMissing(name.Name, name.Indirection);
    }

    /// <summary>
    /// gram.y: ColId with indirection, as qualified_name and func_name begin. The current token is a ColId.
    /// </summary>
    private DottedName ParseDottedName()
    {
        int first = _pos;
        int name = EatName();
        if (_cur is not (SyntaxKind.DotToken or SyntaxKind.OpenBracketToken))
        {
            return new DottedName(first, name, [], true);
        }

        int list = LrMark();
        NodeListMark steps = BeginNodes();
        bool onlyNames = true;
        do
        {
            IndirectionSyntax step = ParseIndirectionEl();
            Add(step);
            onlyNames &= step is FieldSelectionSyntax;
            LrReduce(list);
        }
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);

        return new DottedName(first, name, TakeNodes<IndirectionSyntax>(steps), onlyNames);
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
        else if (name.Indirection.Length > 2 && !_stopped)
        {
            Check(ParseErrorCode.ImproperQualifiedName, trigger, name.First, NamesOf(name.First, last));
        }
    }

    /// <summary>The names from one token to another, joined with dots as NameListToString joins them.</summary>
    private string NamesOf(int first, int last)
    {
        var text = new System.Text.StringBuilder();
        for (int token = first; token <= last; token++)
        {
            CountToken();
            if (_tokens[token].Kind != SyntaxKind.DotToken && (_tokens[token].Flags & PassedOver) == 0)
            {
                text.Append(text.Length == 0 ? "" : ".").Append(NameOf(token));
            }
        }

        return text.ToString();
    }
}
