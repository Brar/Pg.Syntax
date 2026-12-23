using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// INSERT, UPDATE, DELETE and MERGE (docs/grammar-spec/chunk-10.md, DP-10-20 to DP-10-29; chunk-11.md, DP-11-17 to
/// DP-11-19; chunk-07.md, DP-07-08, DP-07-09).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: InsertStmt, UpdateStmt, DeleteStmt, MergeStmt. The current token is the statement's keyword;
    /// opt_with_clause is closed at <paramref name="m"/> + 1, also when there is no WITH.
    /// </summary>
    private void ParseDataModification(int m)
    {
        // A statement can hold a select, and a select's WITH clause a statement.
        if (!EnterRecursion())
        {
            return;
        }

        switch (_cur)
        {
            case SyntaxKind.InsertKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.IntoKeyword);

                    // insert_target: an alias needs AS (DP-10-20).
                    int target = LrMark();
                    ParseQualifiedName();
                    if (_cur == SyntaxKind.AsKeyword)
                    {
                        EatToken();
                        ExpectColId();
                    }

                    LrReduce(target);
                    ParseInsertRest();
                    ParseOptOnConflict();
                    break;
                }

            case SyntaxKind.UpdateKeyword:
                EatToken();
                ParseRelationExprOptAlias();
                Expect(SyntaxKind.SetKeyword);
                ParseSetClauseList();
                ParseFromClause();
                ParseWhereOrCurrentClause();
                break;

            case SyntaxKind.DeleteKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.FromKeyword);
                    ParseRelationExprOptAlias();
                    int usingClause = LrMark();
                    if (_cur == SyntaxKind.UsingKeyword)
                    {
                        EatToken();
                        ParseFromList();
                    }

                    LrReduce(usingClause);
                    ParseWhereOrCurrentClause();
                    break;
                }

            default:
                // MERGE INTO target USING table_ref ON a_expr merge_when_list (DP-11-19)
                EatToken();
                Expect(SyntaxKind.IntoKeyword);
                ParseRelationExprOptAlias();
                Expect(SyntaxKind.UsingKeyword);
                ParseTableRef();
                Expect(SyntaxKind.OnKeyword);
                ParseExpr(0, ExprFlags.None);
                ParseMergeWhenList();
                break;
        }

        ParseReturningClause();
        LrReduce(m);
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: insert_rest, override_kind. After the target: DEFAULT VALUES, or a select with an optional column
    /// list and OVERRIDING clause before it. A parenthesis begins the column list unless a select begins inside it
    /// (DP-10-21, DP-10-22).
    /// </summary>
    private void ParseInsertRest()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.DefaultKeyword:
                EatToken();
                Expect(SyntaxKind.ValuesKeyword);
                break;

            case SyntaxKind.OverridingKeyword:
                ParseOverriding();
                ParseSelectStmt();
                break;

            case SyntaxKind.OpenParenToken:
                {
                    SyntaxKind inside = Peek();
                    if (inside is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa or SyntaxKind.OpenParenToken
                        || (inside == SyntaxKind.ValuesKeyword && PeekSecond() == SyntaxKind.OpenParenToken))
                    {
                        ParseSelectStmt();
                        break;
                    }

                    EatToken();
                    if (!ParserKinds.IsColId(_cur))
                    {
                        SyntaxError();
                        return;
                    }

                    // insert_column_list. A column named VALUES is a name only by the token after it, so bison has
                    // read that when it begins the indirection.
                    int list = LrMark();
                    Trigger empty = _cur == SyntaxKind.ValuesKeyword ? Trigger.Lookahead : Trigger.LastShifted;
                    while (true)
                    {
                        int item = LrMark();
                        ExpectColId();
                        ParseOptIndirection(LrMark(), empty);
                        empty = Trigger.LastShifted;
                        LrReduce(item);
                        LrReduce(list);
                        if (_cur != SyntaxKind.CommaToken)
                        {
                            break;
                        }

                        EatToken();
                    }

                    Expect(SyntaxKind.CloseParenToken);
                    if (_cur == SyntaxKind.OverridingKeyword)
                    {
                        ParseOverriding();
                    }

                    ParseSelectStmt();
                    break;
                }

            default:
                ParseSelectStmt();
                break;
        }

        LrReduce(m);
    }

    private void ParseOverriding()
    {
        EatToken();
        if (_cur is SyntaxKind.UserKeyword or SyntaxKind.SystemKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        Expect(SyntaxKind.ValueKeyword);
    }

    /// <summary>gram.y: opt_on_conflict, opt_conf_expr, opt_for_locking_strength (DP-10-24).</summary>
    private void ParseOptOnConflict()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OnKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ConflictKeyword);
            int target = LrMark();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseIndexParams();
                Expect(SyntaxKind.CloseParenToken);
                ParseWhereClause();
            }
            else if (_cur == SyntaxKind.OnKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ConstraintKeyword);
                ExpectColId();
            }

            LrReduce(target);       // opt_conf_expr, also when empty
            Expect(SyntaxKind.DoKeyword);
            switch (_cur)
            {
                case SyntaxKind.SelectKeyword:
                    {
                        // DO SELECT takes a locking strength and nothing else of a locking clause.
                        EatToken();
                        int strength = LrMark();
                        if (_cur == SyntaxKind.ForKeyword)
                        {
                            ParseForLockingStrength();
                        }

                        LrReduce(strength);
                        ParseWhereClause();
                        break;
                    }

                case SyntaxKind.UpdateKeyword:
                    EatToken();
                    Expect(SyntaxKind.SetKeyword);
                    ParseSetClauseList();
                    ParseWhereClause();
                    break;

                case SyntaxKind.NothingKeyword:
                    EatToken();
                    break;

                default:
                    SyntaxError();
                    break;
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: returning_clause, returning_with_clause, returning_options, returning_option, returning_option_kind.
    /// WITH directly after RETURNING begins the options (DP-10-25).
    /// </summary>
    private void ParseReturningClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.ReturningKeyword)
        {
            EatToken();
            int with = LrMark();
            if (_cur == SyntaxKind.WithKeyword)
            {
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                int list = LrMark();
                while (true)
                {
                    int option = LrMark();
                    if (_cur is SyntaxKind.OldKeyword or SyntaxKind.NewKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    Expect(SyntaxKind.AsKeyword);
                    ExpectColId();
                    LrReduce(option);
                    LrReduce(list);
                    if (_cur != SyntaxKind.CommaToken)
                    {
                        break;
                    }

                    EatToken();
                }

                Expect(SyntaxKind.CloseParenToken);
            }

            LrReduce(with);         // returning_with_clause, also when empty
            ParseTargetList();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: relation_expr_opt_alias. The target of UPDATE, DELETE and MERGE: SET is never an alias without AS
    /// (DP-10-26, DP-12-07).
    /// </summary>
    private void ParseRelationExprOptAlias()
    {
        int m = LrMark();
        ParseRelationExpr();
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            ExpectColId();
        }
        else if (_cur != SyntaxKind.SetKeyword && ParserKinds.IsColId(_cur))
        {
            EatToken();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: from_clause. <c>FROM from_list</c>, or nothing.</summary>
    private void ParseFromClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.FromKeyword)
        {
            EatToken();
            ParseFromList();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: where_clause. <c>WHERE a_expr</c>, or nothing.</summary>
    private void ParseWhereClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WhereKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: where_or_current_clause, cursor_name. CURRENT is the keyword only before OF; otherwise it is a
    /// column (DP-12-12).
    /// </summary>
    private void ParseWhereOrCurrentClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WhereKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.CurrentKeyword && Peek() == SyntaxKind.OfKeyword)
            {
                EatToken();
                EatToken();
                ExpectColId();
            }
            else
            {
                ParseExpr(0, ExprFlags.None);
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: set_clause_list, set_clause, set_target_list, set_target (CHK-11-01).</summary>
    private void ParseSetClauseList()
    {
        int m = LrMark();
        while (true)
        {
            int clause = LrMark();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                int list = LrMark();
                ParseSetTarget();
                LrReduce(list);
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    ParseSetTarget();
                    LrReduce(list);
                }

                Expect(SyntaxKind.CloseParenToken);
            }
            else
            {
                ParseSetTarget();
            }

            Expect(SyntaxKind.EqualsToken);
            ParseExpr(0, ExprFlags.None);
            LrReduce(clause);
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    private void ParseSetTarget()
    {
        int m = LrMark();
        ExpectColId();
        ParseOptIndirection(LrMark(), Trigger.LastShifted);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: merge_when_list, merge_when_clause, merge_when_tgt_matched, merge_when_tgt_not_matched,
    /// opt_merge_when_condition, merge_update, merge_delete, merge_insert, merge_values_clause. What a WHEN may do
    /// depends on whether it is for matched rows (DP-11-17).
    /// </summary>
    private void ParseMergeWhenList()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.WhenKeyword)
        {
            SyntaxError();
            return;
        }

        do
        {
            int clause = LrMark();
            EatToken();
            bool matched = true;
            if (_cur == SyntaxKind.NotKeyword)
            {
                EatToken();
                Expect(SyntaxKind.MatchedKeyword);
                matched = false;
                if (_cur == SyntaxKind.ByKeyword)
                {
                    EatToken();
                    if (_cur == SyntaxKind.SourceKeyword)
                    {
                        EatToken();
                        matched = true;
                    }
                    else
                    {
                        Expect(SyntaxKind.TargetKeyword);
                    }
                }
            }
            else
            {
                Expect(SyntaxKind.MatchedKeyword);
            }

            LrReduce(clause);       // merge_when_tgt_matched or merge_when_tgt_not_matched
            int condition = LrMark();
            if (_cur == SyntaxKind.AndKeyword)
            {
                EatToken();
                ParseExpr(0, ExprFlags.None);
            }

            LrReduce(condition);
            Expect(SyntaxKind.ThenKeyword);
            int action = LrMark();
            if (_cur == SyntaxKind.DoKeyword)
            {
                EatToken();
                Expect(SyntaxKind.NothingKeyword);
            }
            else if (matched && _cur == SyntaxKind.UpdateKeyword)
            {
                EatToken();
                Expect(SyntaxKind.SetKeyword);
                ParseSetClauseList();
                LrReduce(action);
            }
            else if (matched && _cur == SyntaxKind.DeleteKeyword)
            {
                EatToken();
            }
            else if (!matched && _cur == SyntaxKind.InsertKeyword)
            {
                EatToken();
                if (_cur == SyntaxKind.DefaultKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.ValuesKeyword);
                }
                else
                {
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                        int list = LrMark();
                        while (true)
                        {
                            int item = LrMark();
                            ExpectColId();
                            ParseOptIndirection(LrMark(), Trigger.LastShifted);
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

                    if (_cur == SyntaxKind.OverridingKeyword)
                    {
                        ParseOverriding();
                    }

                    // merge_values_clause: one row
                    int values = LrMark();
                    Expect(SyntaxKind.ValuesKeyword);
                    Expect(SyntaxKind.OpenParenToken);
                    ParseExprList();
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(values);
                }

                LrReduce(action);
            }
            else
            {
                SyntaxError();
            }

            LrReduce(clause);
            LrReduce(m);
        }
        while (_cur == SyntaxKind.WhenKeyword);
    }

    /// <summary>gram.y: index_params.</summary>
    private void ParseIndexParams()
    {
        int m = LrMark();
        ParseIndexElem();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseIndexElem();
            LrReduce(m);
        }
    }

    /// <summary>
    /// What an index element, a partition key and a statistics parameter begin with: a column, a function call, or
    /// an expression in its own parentheses. A name is a column unless what follows makes it a function
    /// (DP-04-04, DP-04-05).
    /// </summary>
    private void ParseIndexElemHead()
    {
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }
        else if (ParserKinds.IsColId(_cur) && (Peek() is not (SyntaxKind.OpenParenToken or SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
            || (Peek() == SyntaxKind.OpenParenToken && ParserKinds.IsColumnNameKeyword(_cur) && !s_functionForms.Contains(_cur))))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
            EatToken();
            if (!columnNameKeyword && NeedsFunctionName(_cur))
            {
                SyntaxError();
            }
        }
        else
        {
            ParseFuncExprWindowless();
        }
    }

    /// <summary>
    /// gram.y: index_elem, index_elem_options, opt_collate, opt_qualified_name. A column, a function call, or an
    /// expression in parentheses; then an optional collation, operator class and ordering. A name is a column
    /// unless what follows makes it a function (DP-07-08, DP-07-09).
    /// </summary>
    private void ParseIndexElem()
    {
        int m = LrMark();
        ParseIndexElemHead();
        int options = LrMark();
        int q = LrMark();
        if (_cur == SyntaxKind.CollateKeyword)
        {
            EatToken();
            ParseAnyName();
        }

        LrReduce(q);            // opt_collate, also when empty

        // Any ColId here is the operator class, also the words that begin clauses elsewhere. Its parameters
        // follow in parentheses.
        q = LrMark();
        if (ParserKinds.IsColId(_cur))
        {
            ParseAnyName();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                ParseReloptions();
            }
        }
        else
        {
            LrReduce(q);        // opt_qualified_name: EMPTY
        }

        q = LrMark();
        if (_cur is SyntaxKind.AscKeyword or SyntaxKind.DescKeyword)
        {
            EatToken();
        }

        LrReduce(q);            // opt_asc_desc
        q = LrMark();
        if (_cur == ParserKinds.NullsLa)
        {
            EatToken();
            if (_cur is SyntaxKind.FirstKeyword or SyntaxKind.LastKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(q);            // opt_nulls_order
        LrReduce(options);
        LrReduce(m);
    }
}
