using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// CREATE TABLE, CREATE TABLE AS and CREATE MATERIALIZED VIEW (docs/grammar-spec/chunk-03.md, DP-03-01 to
/// DP-03-19, DP-03-29; chunk-04.md, DP-04-01 to DP-04-12, DP-04-25 to DP-04-29; chunk-02.md, DP-02-17).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: OptTemp, OptNoLog, and the statements that begin with CREATE. UNLOGGED belongs to a table or to a
    /// materialized view; LOCAL and GLOBAL need TEMP or TEMPORARY after them (DP-03-04, DP-04-03).
    /// </summary>
    /// <param name="explain">
    /// Whether the statement stands under EXPLAIN, where only CREATE TABLE AS and CREATE MATERIALIZED VIEW can
    /// (DP-03-29).
    /// </param>
    private void ParseCreateStmt(bool explain)
    {
        int m = LrMark();
        EatToken();
        int temp = LrMark();
        bool materializable = false;
        switch (_cur)
        {
            case SyntaxKind.TempKeyword:
            case SyntaxKind.TemporaryKeyword:
                EatToken();
                break;

            case SyntaxKind.UnloggedKeyword:
                EatToken();
                materializable = true;
                break;

            case SyntaxKind.LocalKeyword:
            case SyntaxKind.GlobalKeyword:
                {
                    int first = _pos;
                    bool global = _cur == SyntaxKind.GlobalKeyword;
                    EatToken();
                    if (_cur is not (SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword))
                    {
                        SyntaxError();
                        return;
                    }

                    EatToken();
                    if (global)
                    {
                        Warn(ParseErrorCode.GlobalIsDeprecated, Trigger.LastShifted, first);
                    }

                    LrReduce(temp);
                    break;
                }

            case SyntaxKind.TableKeyword:
            case SyntaxKind.MaterializedKeyword:
                LrReduce(temp);     // OptTemp or OptNoLog: EMPTY
                materializable = true;
                break;

            default:
                if (explain)
                {
                    SyntaxError();
                }
                else
                {
                    Unsupported("a CREATE statement other than CREATE TABLE and CREATE MATERIALIZED VIEW");
                }

                return;
        }

        if (_cur == SyntaxKind.TableKeyword)
        {
            EatToken();
            ParseCreateTable(m, explain);
        }
        else if (_cur == SyntaxKind.MaterializedKeyword && materializable)
        {
            ParseCreateMatView(m);
        }
        else if (!explain && _cur is SyntaxKind.SequenceKeyword or SyntaxKind.ViewKeyword or SyntaxKind.RecursiveKeyword)
        {
            Unsupported("CREATE SEQUENCE and CREATE VIEW");
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>IF NOT EXISTS before a name: IF is that only before NOT; otherwise it is the name (DP-03-02).</summary>
    private void ParseOptIfNotExists()
    {
        if (_cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.NotKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.ExistsKeyword);
        }
    }

    /// <summary>
    /// gram.y: CreateStmt, CreateAsStmt, create_as_target, ExecuteStmt (the CREATE TABLE AS EXECUTE forms),
    /// OptInherit. TABLE is shifted. The token after the name decides the form; after a parenthesis the two tokens
    /// behind it tell a list of column names from a list of table elements (DP-03-01, DP-03-03).
    /// </summary>
    private void ParseCreateTable(int m, bool explain)
    {
        ParseOptIfNotExists();
        int target = LrMark();
        ParseQualifiedName();
        if (!explain)
        {
            switch (_cur)
            {
                case SyntaxKind.OpenParenToken
                    when !(ParserKinds.IsColId(Peek()) && PeekSecond() is SyntaxKind.CommaToken or SyntaxKind.CloseParenToken):
                    {
                        EatToken();
                        int list = LrMark();
                        if (_cur == SyntaxKind.CloseParenToken)
                        {
                            LrReduce(list);     // OptTableElementList: EMPTY
                        }
                        else
                        {
                            ParseTableElement(typed: false);
                            LrReduce(list);
                            while (_cur == SyntaxKind.CommaToken)
                            {
                                EatToken();
                                ParseTableElement(typed: false);
                                LrReduce(list);
                            }
                        }

                        Expect(SyntaxKind.CloseParenToken);
                        int inherit = LrMark();
                        if (_cur == SyntaxKind.InheritsKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.OpenParenToken);
                            ParseQualifiedNameList();
                            Expect(SyntaxKind.CloseParenToken);
                        }

                        LrReduce(inherit);      // OptInherit, also when empty
                        ParseCreateTableTail();
                        LrReduce(m);
                        return;
                    }

                case SyntaxKind.OfKeyword:
                    EatToken();
                    ParseAnyName();
                    ParseOptTypedTableElementList();
                    ParseCreateTableTail();
                    LrReduce(m);
                    return;

                case SyntaxKind.PartitionKeyword:
                    EatToken();
                    Expect(SyntaxKind.OfKeyword);
                    ParseQualifiedName();
                    ParseOptTypedTableElementList();
                    ParsePartitionBoundSpec();
                    ParseCreateTableTail();
                    LrReduce(m);
                    return;
            }
        }

        // create_as_target: the rest of the target, then AS and the query or EXECUTE.
        ParseOptColumnList();
        ParseTableAccessMethodClause();
        ParseOptWithOrWithoutOids();
        ParseOnCommitOption();
        ParseOptTableSpace();
        LrReduce(target);
        Expect(SyntaxKind.AsKeyword);
        if (_cur == SyntaxKind.ExecuteKeyword)
        {
            EatToken();
            ExpectColId();
            int parameters = LrMark();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
            }

            LrReduce(parameters);   // execute_param_clause, also when empty
        }
        else
        {
            ParseSelectStmt();
        }

        ParseOptWithData();
        LrReduce(m);
    }

    /// <summary>gram.y: CreateMatViewStmt, create_mv_target, opt_reloptions. The current token is MATERIALIZED.</summary>
    private void ParseCreateMatView(int m)
    {
        EatToken();
        Expect(SyntaxKind.ViewKeyword);
        ParseOptIfNotExists();
        int target = LrMark();
        ParseQualifiedName();
        ParseOptColumnList();
        ParseTableAccessMethodClause();
        int options = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            ParseReloptions();
        }

        LrReduce(options);          // opt_reloptions, also when empty
        ParseOptTableSpace();
        LrReduce(target);
        Expect(SyntaxKind.AsKeyword);
        ParseSelectStmt();
        ParseOptWithData();
        LrReduce(m);
    }

    /// <summary>gram.y: opt_column_list. Column names in parentheses, or nothing.</summary>
    private void ParseOptColumnList()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();        // columnList has the shape of name_list
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: opt_with_data. WITH is the clause only as the plain token: before TIME or ORDINALITY the filter
    /// makes another token of it, which nothing accepts here (DP-04-12).
    /// </summary>
    private void ParseOptWithData()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            TryEat(SyntaxKind.NoKeyword);
            Expect(SyntaxKind.DataKeyword);
        }

        LrReduce(m);
    }

    /// <summary>
    /// The clauses after the elements of a CREATE TABLE, each at most once and in this order: OptPartitionSpec,
    /// table_access_method_clause, OptWith, OnCommitOption, OptTableSpace (DP-03-19, DP-04-25).
    /// </summary>
    private void ParseCreateTableTail()
    {
        ParseOptPartitionSpec();
        ParseTableAccessMethodClause();
        ParseOptWithOrWithoutOids();
        ParseOnCommitOption();
        ParseOptTableSpace();
    }

    /// <summary>gram.y: table_access_method_clause, access_method_clause. <c>USING name</c>, or nothing.</summary>
    private void ParseTableAccessMethodClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.UsingKeyword)
        {
            EatToken();
            ExpectColId();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: OptWith. <c>WITH (storage parameters)</c>, <c>WITHOUT OIDS</c>, or nothing (DP-04-11).</summary>
    private void ParseOptWithOrWithoutOids()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            ParseReloptions();
        }
        else if (_cur == SyntaxKind.WithoutKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OidsKeyword);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: OnCommitOption. <c>ON COMMIT DROP | DELETE ROWS | PRESERVE ROWS</c>, or nothing.</summary>
    private void ParseOnCommitOption()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OnKeyword)
        {
            EatToken();
            Expect(SyntaxKind.CommitKeyword);
            if (_cur == SyntaxKind.DropKeyword)
            {
                EatToken();
            }
            else if (_cur is SyntaxKind.DeleteKeyword or SyntaxKind.PreserveKeyword)
            {
                EatToken();
                Expect(SyntaxKind.RowsKeyword);
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: OptTableSpace. <c>TABLESPACE name</c>, or nothing.</summary>
    private void ParseOptTableSpace()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.TablespaceKeyword)
        {
            EatToken();
            ExpectColId();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: OptTypedTableElementList, TypedTableElementList. Elements in parentheses, or nothing.</summary>
    private void ParseOptTypedTableElementList()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            int list = LrMark();
            ParseTableElement(typed: true);
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseTableElement(typed: true);
                LrReduce(list);
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: TableElement, TypedTableElement, columnDef, columnOptions, column_storage, opt_column_storage,
    /// column_compression, opt_column_compression, create_generic_options. A column, LIKE, or a constraint.
    /// EXCLUDE begins a constraint only before a parenthesis or USING; otherwise it is a column's name
    /// (DP-03-05 to DP-03-07, CHK-03-05, CHK-03-06).
    /// </summary>
    /// <param name="typed">Whether the table has its columns from a type or a parent: then a column has no type.</param>
    private void ParseTableElement(bool typed)
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.LikeKeyword when !typed:
                ParseTableLikeClause();
                return;

            case SyntaxKind.ConstraintKeyword:
            case SyntaxKind.CheckKeyword:
            case SyntaxKind.UniqueKeyword:
            case SyntaxKind.PrimaryKeyword:
            case SyntaxKind.ForeignKeyword:
            case SyntaxKind.NotKeyword:
            case SyntaxKind.ExcludeKeyword when Peek() is SyntaxKind.OpenParenToken or SyntaxKind.UsingKeyword:
                ParseTableConstraint();
                return;
        }

        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return;
        }

        EatToken();
        if (typed)
        {
            if (_cur == SyntaxKind.WithKeyword)
            {
                EatToken();
                Expect(SyntaxKind.OptionsKeyword);
            }
        }
        else
        {
            ParseTypename();
            int q = LrMark();
            if (_cur == SyntaxKind.StorageKeyword)
            {
                EatToken();
                ExpectColIdOrDefault();
            }

            LrReduce(q);            // opt_column_storage, also when empty
            q = LrMark();
            if (_cur == SyntaxKind.CompressionKeyword)
            {
                EatToken();
                ExpectColIdOrDefault();
            }

            LrReduce(q);            // opt_column_compression, also when empty
            ParseCreateGenericOptions();
        }

        int secondCollate = ParseColQualList();
        if (secondCollate >= 0)
        {
            // SplitColQualList, when the column is complete: bison has read the token after it.
            Check(ParseErrorCode.MultipleCollate, Trigger.Lookahead, secondCollate);
        }

        LrReduce(m);
    }

    private void ExpectColIdOrDefault()
    {
        if (_cur == SyntaxKind.DefaultKeyword || ParserKinds.IsColId(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: create_generic_options, generic_option_list, generic_option_elem, generic_option_name,
    /// generic_option_arg. <c>OPTIONS (label 'value', ...)</c>, or nothing.
    /// </summary>
    private void ParseCreateGenericOptions()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OptionsKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            while (true)
            {
                int element = LrMark();
                ExpectColLabel();
                Expect(SyntaxKind.StringLiteralToken);
                LrReduce(element);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: ColQualList, ColConstraint, ConstraintAttr. A column's constraints and its collation, without
    /// separators; the list ends at the first token that begins none (DP-03-08). Returns the second COLLATE of
    /// the list, or -1.
    /// </summary>
    private int ParseColQualList()
    {
        int list = LrMark();
        LrReduce(list);             // ColQualList: EMPTY
        int collations = 0;
        int second = -1;
        while (true)
        {
            int item = LrMark();
            switch (_cur)
            {
                case SyntaxKind.ConstraintKeyword:
                    EatToken();
                    ExpectColId();
                    if (!TryParseColConstraintElem())
                    {
                        SyntaxError();
                    }

                    break;

                case SyntaxKind.CollateKeyword:
                    if (++collations == 2)
                    {
                        second = _pos;
                    }

                    EatToken();
                    ParseAnyName();
                    break;

                case SyntaxKind.DeferrableKeyword:
                case SyntaxKind.EnforcedKeyword:
                    EatToken();
                    break;

                case SyntaxKind.InitiallyKeyword:
                    EatToken();
                    if (_cur is SyntaxKind.DeferredKeyword or SyntaxKind.ImmediateKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    break;

                case SyntaxKind.NotKeyword when Peek() is SyntaxKind.DeferrableKeyword or SyntaxKind.EnforcedKeyword:
                    EatToken();
                    EatToken();
                    break;

                default:
                    if (!TryParseColConstraintElem())
                    {
                        return second;
                    }

                    break;
            }

            LrReduce(item);
            LrReduce(list);
        }
    }

    /// <summary>
    /// gram.y: ColConstraintElem, opt_unique_null_treatment, generated_when, opt_virtual_or_stored. One constraint
    /// of a column, if the current token begins one. A default is a b_expr, so that NOT after it begins the next
    /// constraint (DP-03-09 to DP-03-12, CHK-03-07).
    /// </summary>
    private bool TryParseColConstraintElem()
    {
        switch (_cur)
        {
            case SyntaxKind.NotKeyword:
                EatToken();
                Expect(SyntaxKind.NullKeyword);
                ParseOptNoInherit();
                return true;

            case SyntaxKind.NullKeyword:
                EatToken();
                return true;

            case SyntaxKind.UniqueKeyword:
                EatToken();
                ParseOptUniqueNullTreatment();
                ParseOptDefinition();
                ParseOptConsTableSpace();
                return true;

            case SyntaxKind.PrimaryKeyword:
                EatToken();
                Expect(SyntaxKind.KeyKeyword);
                ParseOptDefinition();
                ParseOptConsTableSpace();
                return true;

            case SyntaxKind.CheckKeyword:
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.CloseParenToken);
                ParseOptNoInherit();
                return true;

            case SyntaxKind.DefaultKeyword:
                EatToken();
                ParseExpr(0, ExprFlags.Restricted);
                return true;

            case SyntaxKind.GeneratedKeyword:
                {
                    EatToken();
                    int when = LrMark();
                    int by = -1;
                    if (_cur == SyntaxKind.AlwaysKeyword)
                    {
                        EatToken();
                    }
                    else if (_cur == SyntaxKind.ByKeyword)
                    {
                        by = _pos;
                        EatToken();
                        Expect(SyntaxKind.DefaultKeyword);
                        LrReduce(when);
                    }
                    else
                    {
                        SyntaxError();
                        return true;
                    }

                    Expect(SyntaxKind.AsKeyword);
                    if (_cur == SyntaxKind.IdentityKeyword)
                    {
                        EatToken();
                        ParseOptParenthesizedSeqOptList();
                    }
                    else if (_cur == SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                        ParseExpr(0, ExprFlags.None);
                        Expect(SyntaxKind.CloseParenToken);
                        int kind = LrMark();
                        bool written = _cur is SyntaxKind.StoredKeyword or SyntaxKind.VirtualKeyword;
                        if (written)
                        {
                            EatToken();
                        }

                        LrReduce(kind);     // opt_virtual_or_stored, also when empty
                        if (by >= 0)
                        {
                            // After STORED or VIRTUAL bison completes the constraint without reading on.
                            Check(ParseErrorCode.GeneratedAlwaysRequired, written ? Trigger.LastShifted : Trigger.Lookahead, by);
                        }
                    }
                    else
                    {
                        SyntaxError();
                    }

                    return true;
                }

            case SyntaxKind.ReferencesKeyword:
                EatToken();
                ParseQualifiedName();
                ParseOptColumnList();
                ParseKeyMatch();
                ParseKeyActions();
                return true;

            default:
                return false;
        }
    }

    /// <summary>gram.y: opt_no_inherit. <c>NO INHERIT</c>, or nothing (DP-04-27).</summary>
    private void ParseOptNoInherit()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.NoKeyword)
        {
            EatToken();
            Expect(SyntaxKind.InheritKeyword);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_unique_null_treatment. <c>NULLS [NOT] DISTINCT</c>, or nothing.</summary>
    private void ParseOptUniqueNullTreatment()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.NullsKeyword)
        {
            EatToken();
            TryEat(SyntaxKind.NotKeyword);
            Expect(SyntaxKind.DistinctKeyword);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: opt_definition, definition, def_list, def_elem. <c>WITH (label [= value], ...)</c>, or nothing.
    /// </summary>
    private void ParseOptDefinition()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            ParseDefinition();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: definition, def_list, def_elem. <c>(label [= value], ...)</c>.</summary>
    private void ParseDefinition()
    {
        int m = LrMark();
        Expect(SyntaxKind.OpenParenToken);
        int list = LrMark();
        while (true)
        {
            int element = LrMark();
            ExpectColLabel();
            if (_cur == SyntaxKind.EqualsToken)
            {
                EatToken();
                ParseDefArg();
            }

            LrReduce(element);
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken)
            {
                break;
            }

            EatToken();
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>gram.y: OptConsTableSpace. <c>USING INDEX TABLESPACE name</c>, or nothing (DP-04-28).</summary>
    private void ParseOptConsTableSpace()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.UsingKeyword)
        {
            EatToken();
            Expect(SyntaxKind.IndexKeyword);
            Expect(SyntaxKind.TablespaceKeyword);
            ExpectColId();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: key_match. <c>MATCH FULL | PARTIAL | SIMPLE</c>, or nothing. PARTIAL is refused as soon as it is
    /// read (CHK-04-01).
    /// </summary>
    private void ParseKeyMatch()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.MatchKeyword)
        {
            int match = EatToken();
            if (_cur == SyntaxKind.PartialKeyword)
            {
                EatToken();
                Check(ParseErrorCode.MatchPartialNotImplemented, Trigger.LastShifted, match);
            }
            else if (_cur is SyntaxKind.FullKeyword or SyntaxKind.SimpleKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: key_actions, key_update, key_delete, key_action. Up to two ON clauses, one for UPDATE and one for
    /// DELETE in either order. Bison shifts ON before it sees which, so ON commits to a clause; a list of columns
    /// is refused for ON UPDATE right after its parenthesis (DP-04-08, DP-04-09, CHK-04-02).
    /// </summary>
    private void ParseKeyActions()
    {
        int m = LrMark();
        bool update = false;
        bool delete = false;
        while (_cur == SyntaxKind.OnKeyword && !(update && delete))
        {
            int clause = LrMark();
            int on = EatToken();
            bool isUpdate = _cur == SyntaxKind.UpdateKeyword;
            if (isUpdate && !update)
            {
                update = true;
            }
            else if (_cur == SyntaxKind.DeleteKeyword && !delete)
            {
                delete = true;
            }
            else
            {
                SyntaxError();
                return;
            }

            EatToken();
            int action = LrMark();
            switch (_cur)
            {
                case SyntaxKind.NoKeyword:
                    EatToken();
                    Expect(SyntaxKind.ActionKeyword);
                    break;

                case SyntaxKind.RestrictKeyword:
                case SyntaxKind.CascadeKeyword:
                    EatToken();
                    break;

                case SyntaxKind.SetKeyword:
                    {
                        EatToken();
                        bool setNull = _cur == SyntaxKind.NullKeyword;
                        if (_cur is not (SyntaxKind.NullKeyword or SyntaxKind.DefaultKeyword))
                        {
                            SyntaxError();
                            return;
                        }

                        EatToken();
                        int columns = LrMark();
                        if (_cur == SyntaxKind.OpenParenToken)
                        {
                            EatToken();
                            ParseNameList();
                            Expect(SyntaxKind.CloseParenToken);
                            if (isUpdate)
                            {
                                Check(ParseErrorCode.KeyActionColumnList, Trigger.LastShifted, on, setNull ? "SET NULL" : "SET DEFAULT");
                            }
                        }

                        LrReduce(columns);  // opt_column_list, also when empty
                        break;
                    }

                default:
                    SyntaxError();
                    return;
            }

            LrReduce(action);
            LrReduce(clause);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: TableLikeClause, TableLikeOptionList, TableLikeOption. <c>LIKE table</c> and what to include or
    /// exclude (DP-03-18).
    /// </summary>
    private void ParseTableLikeClause()
    {
        int m = LrMark();
        EatToken();
        ParseQualifiedName();
        int list = LrMark();
        LrReduce(list);             // TableLikeOptionList: EMPTY
        while (_cur is SyntaxKind.IncludingKeyword or SyntaxKind.ExcludingKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.CommentsKeyword or SyntaxKind.CompressionKeyword or SyntaxKind.ConstraintsKeyword or SyntaxKind.DefaultsKeyword
                or SyntaxKind.IdentityKeyword or SyntaxKind.GeneratedKeyword or SyntaxKind.IndexesKeyword or SyntaxKind.StatisticsKeyword
                or SyntaxKind.StorageKeyword or SyntaxKind.AllKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(list);
        }

        LrReduce(m);
    }

    /// <summary>What a constraint is marked with: the bits of gram.y's ConstraintAttributeSpec.</summary>
    [Flags]
    private enum ConstraintMarks
    {
        None = 0,
        NotDeferrable = 1,
        Deferrable = 2,
        InitiallyImmediate = 4,
        InitiallyDeferred = 8,
        NotValid = 16,
        NoInherit = 32,
        NotEnforced = 64,
        Enforced = 128,
    }

    /// <summary>
    /// gram.y: TableConstraint, ConstraintElem, ExistingIndex, opt_without_overlaps, opt_c_include,
    /// ExclusionConstraintList, ExclusionConstraintElem, OptWhereClause, optionalPeriodName,
    /// opt_column_and_period_list. A table's constraint, with or without a name. What it may be marked with
    /// depends on its kind, and is checked when it is complete (DP-03-13 to DP-03-17, CHK-03-08 to CHK-03-13).
    /// </summary>
    private void ParseTableConstraint()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.ConstraintKeyword)
        {
            EatToken();
            ExpectColId();
        }

        string kind;
        ConstraintMarks allowed;
        switch (_cur)
        {
            case SyntaxKind.CheckKeyword:
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.CloseParenToken);
                kind = "CHECK";
                allowed = ConstraintMarks.Enforced | ConstraintMarks.NotValid | ConstraintMarks.NoInherit;
                break;

            case SyntaxKind.NotKeyword:
                EatToken();
                Expect(SyntaxKind.NullKeyword);
                ExpectColId();
                kind = "NOT NULL";
                allowed = ConstraintMarks.NotValid | ConstraintMarks.NoInherit;
                break;

            case SyntaxKind.UniqueKeyword:
            case SyntaxKind.PrimaryKeyword:
                {
                    // USING directly after the keywords names an index; otherwise the columns follow in parentheses.
                    bool existing;
                    if (_cur == SyntaxKind.UniqueKeyword)
                    {
                        kind = "UNIQUE";
                        EatToken();
                        existing = _cur == SyntaxKind.UsingKeyword;
                        if (!existing)
                        {
                            ParseOptUniqueNullTreatment();
                        }
                    }
                    else
                    {
                        kind = "PRIMARY KEY";
                        EatToken();
                        Expect(SyntaxKind.KeyKeyword);
                        existing = _cur == SyntaxKind.UsingKeyword;
                    }

                    if (existing)
                    {
                        int index = LrMark();
                        EatToken();
                        Expect(SyntaxKind.IndexKeyword);
                        ExpectColId();
                        LrReduce(index);
                    }
                    else
                    {
                        Expect(SyntaxKind.OpenParenToken);
                        ParseNameList();
                        int overlaps = LrMark();
                        if (_cur == SyntaxKind.WithoutKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.OverlapsKeyword);
                        }

                        LrReduce(overlaps);     // opt_without_overlaps, also when empty
                        Expect(SyntaxKind.CloseParenToken);
                        ParseOptCInclude();
                        ParseOptDefinition();
                        ParseOptConsTableSpace();
                    }

                    allowed = ConstraintMarks.Deferrable;
                    break;
                }

            case SyntaxKind.ExcludeKeyword:
                {
                    EatToken();
                    ParseTableAccessMethodClause();
                    Expect(SyntaxKind.OpenParenToken);
                    int list = LrMark();
                    while (true)
                    {
                        int element = LrMark();
                        ParseIndexElem();
                        Expect(SyntaxKind.WithKeyword);
                        if (_cur == SyntaxKind.OperatorKeyword && Peek() == SyntaxKind.OpenParenToken)
                        {
                            EatToken();
                            EatToken();
                            ParseAnyOperator();
                            Expect(SyntaxKind.CloseParenToken);
                        }
                        else
                        {
                            ParseAnyOperator();
                        }

                        LrReduce(element);
                        LrReduce(list);
                        if (_cur != SyntaxKind.CommaToken)
                        {
                            break;
                        }

                        EatToken();
                    }

                    Expect(SyntaxKind.CloseParenToken);
                    ParseOptCInclude();
                    ParseOptDefinition();
                    ParseOptConsTableSpace();
                    int where = LrMark();
                    if (_cur == SyntaxKind.WhereKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.OpenParenToken);
                        ParseExpr(0, ExprFlags.None);
                        Expect(SyntaxKind.CloseParenToken);
                    }

                    LrReduce(where);        // OptWhereClause, also when empty
                    kind = "EXCLUDE";
                    allowed = ConstraintMarks.Deferrable;
                    break;
                }

            case SyntaxKind.ForeignKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.KeyKeyword);
                    Expect(SyntaxKind.OpenParenToken);
                    ParseColumnListWithPeriod();
                    Expect(SyntaxKind.CloseParenToken);
                    Expect(SyntaxKind.ReferencesKeyword);
                    ParseQualifiedName();
                    int columns = LrMark();
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                        ParseColumnListWithPeriod();
                        Expect(SyntaxKind.CloseParenToken);
                    }

                    LrReduce(columns);      // opt_column_and_period_list, also when empty
                    ParseKeyMatch();
                    ParseKeyActions();
                    kind = "FOREIGN KEY";
                    allowed = ConstraintMarks.Deferrable | ConstraintMarks.Enforced | ConstraintMarks.NotValid;
                    break;
                }

            default:
                SyntaxError();
                return;
        }

        ConstraintMarks marks = ParseConstraintAttributeSpec(out int first);
        CheckConstraintMarks(marks, first, kind, allowed);
        LrReduce(m);
    }

    /// <summary>gram.y: opt_c_include. <c>INCLUDE (columns)</c>, or nothing.</summary>
    private void ParseOptCInclude()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.IncludeKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseNameList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: columnList optionalPeriodName. The columns of a foreign key; <c>, PERIOD column</c> ends them, and
    /// PERIOD is that only before a name (DP-03-15, DP-04-06).
    /// </summary>
    private void ParseColumnListWithPeriod()
    {
        int list = LrMark();
        ExpectColId();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            if (Peek() == SyntaxKind.PeriodKeyword && ParserKinds.IsColId(PeekSecond()))
            {
                int period = LrMark();
                EatToken();
                EatToken();
                EatToken();
                LrReduce(period);
                return;
            }

            EatToken();
            ExpectColId();
            LrReduce(list);
        }

        LrReduce(LrMark());         // optionalPeriodName: EMPTY
    }

    /// <summary>
    /// gram.y: ConstraintAttributeSpec, ConstraintAttributeElem. What a constraint is marked with, without
    /// separators. Marks that contradict each other are refused at the second of them, as soon as it is read.
    /// </summary>
    /// <param name="first">The first token of the first mark, or -1.</param>
    private ConstraintMarks ParseConstraintAttributeSpec(out int first)
    {
        int list = LrMark();
        LrReduce(list);             // ConstraintAttributeSpec: EMPTY
        ConstraintMarks marks = ConstraintMarks.None;
        first = -1;
        while (true)
        {
            int element = _pos;
            ConstraintMarks mark;
            switch (_cur)
            {
                case SyntaxKind.NotKeyword:
                    EatToken();
                    mark = _cur switch
                    {
                        SyntaxKind.DeferrableKeyword => ConstraintMarks.NotDeferrable,
                        SyntaxKind.ValidKeyword => ConstraintMarks.NotValid,
                        SyntaxKind.EnforcedKeyword => ConstraintMarks.NotEnforced,
                        _ => ConstraintMarks.None,
                    };
                    break;

                case SyntaxKind.InitiallyKeyword:
                    EatToken();
                    mark = _cur switch
                    {
                        SyntaxKind.ImmediateKeyword => ConstraintMarks.InitiallyImmediate,
                        SyntaxKind.DeferredKeyword => ConstraintMarks.InitiallyDeferred,
                        _ => ConstraintMarks.None,
                    };
                    break;

                case SyntaxKind.NoKeyword:
                    EatToken();
                    mark = _cur == SyntaxKind.InheritKeyword ? ConstraintMarks.NoInherit : ConstraintMarks.None;
                    break;

                case SyntaxKind.DeferrableKeyword:
                    mark = ConstraintMarks.Deferrable;
                    break;

                case SyntaxKind.EnforcedKeyword:
                    mark = ConstraintMarks.Enforced;
                    break;

                default:
                    return marks;
            }

            if (mark == ConstraintMarks.None)
            {
                SyntaxError();
                return marks;
            }

            EatToken();
            LrReduce(list);         // the element, and the list with it
            if (first < 0)
            {
                first = element;
            }

            marks |= mark;
            if (Has(marks, ConstraintMarks.NotDeferrable | ConstraintMarks.InitiallyDeferred))
            {
                Check(ParseErrorCode.InitiallyDeferredNotDeferrable, Trigger.LastShifted, element);
            }
            else if (Has(marks, ConstraintMarks.NotDeferrable | ConstraintMarks.Deferrable)
                || Has(marks, ConstraintMarks.InitiallyImmediate | ConstraintMarks.InitiallyDeferred)
                || Has(marks, ConstraintMarks.NotEnforced | ConstraintMarks.Enforced))
            {
                Check(ParseErrorCode.ConflictingConstraintProperties, Trigger.LastShifted, element);
            }
        }

        static bool Has(ConstraintMarks marks, ConstraintMarks all) => (marks & all) == all;
    }

    /// <summary>
    /// gram.y's processCASbits: refuses the marks that a kind of constraint cannot have, in PostgreSQL's order.
    /// It runs when the constraint is complete, which is after bison has read the token behind the marks.
    /// </summary>
    /// <param name="allowed">
    /// Deferrable stands for DEFERRABLE and INITIALLY DEFERRED, Enforced for ENFORCED and NOT ENFORCED.
    /// </param>
    private void CheckConstraintMarks(ConstraintMarks marks, int first, string kind, ConstraintMarks allowed)
    {
        string? refused = null;
        if ((marks & (ConstraintMarks.Deferrable | ConstraintMarks.InitiallyDeferred)) != 0 && (allowed & ConstraintMarks.Deferrable) == 0)
        {
            refused = "DEFERRABLE";
        }
        else if ((marks & ConstraintMarks.NotValid) != 0 && (allowed & ConstraintMarks.NotValid) == 0)
        {
            refused = "NOT VALID";
        }
        else if ((marks & ConstraintMarks.NoInherit) != 0 && (allowed & ConstraintMarks.NoInherit) == 0)
        {
            refused = "NO INHERIT";
        }
        else if ((marks & ConstraintMarks.NotEnforced) != 0 && (allowed & ConstraintMarks.Enforced) == 0)
        {
            refused = "NOT ENFORCED";
        }
        else if ((marks & ConstraintMarks.Enforced) != 0 && (allowed & ConstraintMarks.Enforced) == 0)
        {
            refused = "ENFORCED";
        }

        if (refused is not null)
        {
            Check(ParseErrorCode.ConstraintCannotBeMarked, Trigger.Lookahead, first, kind + " constraints cannot be marked " + refused);
        }
    }

    /// <summary>
    /// gram.y: OptPartitionSpec, PartitionSpec, part_params, part_elem. <c>PARTITION BY strategy (keys)</c>, or
    /// nothing. The strategy is any name; it is checked after the parenthesis (DP-04-26, CHK-04-03).
    /// </summary>
    private void ParseOptPartitionSpec()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.PartitionKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            int strategy = _pos;
            ExpectColId();
            Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            while (true)
            {
                int element = LrMark();
                ParseIndexElemHead();
                int q = LrMark();
                if (_cur == SyntaxKind.CollateKeyword)
                {
                    EatToken();
                    ParseAnyName();
                }

                LrReduce(q);        // opt_collate, also when empty
                q = LrMark();
                if (ParserKinds.IsColId(_cur))
                {
                    ParseAnyName();
                }

                LrReduce(q);        // opt_qualified_name, also when empty
                LrReduce(element);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
            if (!_stopped)
            {
                // pg_strcasecmp folds ASCII letters only.
                string name = NameOf(strategy);
                if (!EqualsFoldingAscii(name, "list") && !EqualsFoldingAscii(name, "range") && !EqualsFoldingAscii(name, "hash"))
                {
                    Check(ParseErrorCode.UnrecognizedPartitionStrategy, Trigger.LastShifted, strategy, name);
                }
            }
        }

        LrReduce(m);
    }

    /// <summary>Whether a name equals a lower-case ASCII word when only ASCII letters are folded.</summary>
    private static bool EqualsFoldingAscii(string name, string word)
    {
        if (name.Length != word.Length)
        {
            return false;
        }

        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c is >= 'A' and <= 'Z')
            {
                c = (char)(c + ('a' - 'A'));
            }

            if (c != word[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// gram.y: PartitionBoundSpec, hash_partbound, hash_partbound_elem. The values of a partition: DEFAULT, or
    /// FOR VALUES with a list, a range or a hash's modulus and remainder. The hash's words are checked after the
    /// parenthesis, in their order (DP-02-17, DP-03-28, CHK-02-05 to CHK-02-09).
    /// </summary>
    private void ParsePartitionBoundSpec()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.DefaultKeyword)
        {
            EatToken();
            return;
        }

        Expect(SyntaxKind.ForKeyword);
        Expect(SyntaxKind.ValuesKeyword);
        switch (_cur)
        {
            case SyntaxKind.WithKeyword:
                {
                    int with = EatToken();
                    Expect(SyntaxKind.OpenParenToken);
                    int list = LrMark();
                    var names = new List<int>();
                    while (true)
                    {
                        int element = LrMark();
                        names.Add(_pos);
                        if (ParserKinds.IsNonReservedWord(_cur))
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }

                        Expect(SyntaxKind.IntegerLiteralToken);
                        LrReduce(element);
                        LrReduce(list);
                        if (_cur != SyntaxKind.CommaToken)
                        {
                            break;
                        }

                        EatToken();
                    }

                    Expect(SyntaxKind.CloseParenToken);
                    bool modulus = false;
                    bool remainder = false;
                    foreach (int token in names)
                    {
                        if (_stopped)
                        {
                            break;
                        }

                        string name = NameOf(token);
                        if (name == "modulus")
                        {
                            if (modulus)
                            {
                                Check(ParseErrorCode.HashBoundModulusTwice, Trigger.LastShifted, token);
                            }

                            modulus = true;
                        }
                        else if (name == "remainder")
                        {
                            if (remainder)
                            {
                                Check(ParseErrorCode.HashBoundRemainderTwice, Trigger.LastShifted, token);
                            }

                            remainder = true;
                        }
                        else
                        {
                            Check(ParseErrorCode.HashBoundUnrecognized, Trigger.LastShifted, token, name);
                        }
                    }

                    if (!modulus)
                    {
                        Check(ParseErrorCode.HashBoundModulusMissing, Trigger.LastShifted, with);
                    }
                    else if (!remainder)
                    {
                        Check(ParseErrorCode.HashBoundRemainderMissing, Trigger.LastShifted, with);
                    }

                    break;
                }

            case SyntaxKind.InKeyword:
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
                break;

            case SyntaxKind.FromKeyword:
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
                Expect(SyntaxKind.ToKeyword);
                Expect(SyntaxKind.OpenParenToken);
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
                break;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>gram.y: OptParenthesizedSeqOptList. A sequence's options in parentheses, or nothing.</summary>
    private void ParseOptParenthesizedSeqOptList()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseSeqOptList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    private static bool BeginsSeqOptElem(SyntaxKind kind) =>
        kind is SyntaxKind.AsKeyword or SyntaxKind.CacheKeyword or SyntaxKind.CycleKeyword or SyntaxKind.NoKeyword or SyntaxKind.IncrementKeyword
            or SyntaxKind.LoggedKeyword or SyntaxKind.MaxvalueKeyword or SyntaxKind.MinvalueKeyword or SyntaxKind.OwnedKeyword
            or SyntaxKind.SequenceKeyword or SyntaxKind.StartKeyword or SyntaxKind.RestartKeyword or SyntaxKind.UnloggedKeyword;

    /// <summary>
    /// gram.y: SeqOptList, SeqOptElem, opt_by. One or more options of a sequence, without separators. RESTART
    /// takes a value only if WITH, a number or a sign follows (DP-04-16).
    /// </summary>
    private void ParseSeqOptList()
    {
        int list = LrMark();
        do
        {
            int m = LrMark();
            switch (_cur)
            {
                case SyntaxKind.AsKeyword:
                    EatToken();
                    ParseSimpleTypename();
                    break;

                case SyntaxKind.CacheKeyword:
                case SyntaxKind.MaxvalueKeyword:
                case SyntaxKind.MinvalueKeyword:
                    EatToken();
                    ParseNumericOnly();
                    break;

                case SyntaxKind.CycleKeyword:
                case SyntaxKind.LoggedKeyword:
                case SyntaxKind.UnloggedKeyword:
                    EatToken();
                    break;

                case SyntaxKind.NoKeyword:
                    EatToken();
                    if (_cur is SyntaxKind.CycleKeyword or SyntaxKind.MaxvalueKeyword or SyntaxKind.MinvalueKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    break;

                case SyntaxKind.IncrementKeyword:
                    EatToken();
                    ParseOptKeyword(SyntaxKind.ByKeyword);
                    ParseNumericOnly();
                    break;

                case SyntaxKind.OwnedKeyword:
                    EatToken();
                    Expect(SyntaxKind.ByKeyword);
                    ParseAnyName();
                    break;

                case SyntaxKind.SequenceKeyword:
                    EatToken();
                    Expect(SyntaxKind.NameKeyword);
                    ParseAnyName();
                    break;

                case SyntaxKind.StartKeyword:
                    EatToken();
                    ParseOptWith();
                    ParseNumericOnly();
                    break;

                case SyntaxKind.RestartKeyword:
                    EatToken();
                    if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa or SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken
                        or SyntaxKind.PlusToken or SyntaxKind.MinusToken)
                    {
                        ParseOptWith();
                        ParseNumericOnly();
                    }

                    break;

                default:
                    SyntaxError();
                    return;
            }

            LrReduce(m);
            LrReduce(list);
        }
        while (BeginsSeqOptElem(_cur));
    }

    /// <summary>gram.y: NumericOnly, SignedIconst. A number with an optional sign (DP-04-17).</summary>
    private void ParseNumericOnly()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
        {
            EatToken();
            if (_cur is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(m);
        }
        else if (_cur is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }
}
