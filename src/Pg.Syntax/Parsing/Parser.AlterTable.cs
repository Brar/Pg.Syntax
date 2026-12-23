using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// ALTER TABLE and its kin (ALTER INDEX, SEQUENCE, VIEW, MATERIALIZED VIEW, FOREIGN TABLE), ALTER SEQUENCE with
/// sequence options and ALTER STATISTICS (docs/grammar-spec/chunk-02.md, DP-02-03 to DP-02-15, DP-02-18 to
/// DP-02-20, CHK-02-01 to CHK-02-04; chunk-04.md, DP-04-14, DP-04-15, DP-04-24).
/// </content>
internal sealed partial class Parser
{
    private enum AlterKind : byte
    {
        Table,
        Index,
        Sequence,
        View,
        MaterializedView,
        ForeignTable,
    }

    /// <summary>
    /// gram.y: AlterTableStmt, AlterSeqStmt, and the statements that begin with ALTER. The kind of object, IF
    /// EXISTS and the name are common to several statements; the token after the name decides which it is
    /// (DP-02-03, DP-02-04, DP-02-19).
    /// </summary>
    private void ParseAlterStmt()
    {
        int m = LrMark();
        EatToken();
        AlterKind kind;
        switch (_cur)
        {
            case SyntaxKind.TableKeyword:
                kind = AlterKind.Table;
                break;
            case SyntaxKind.IndexKeyword:
                kind = AlterKind.Index;
                break;
            case SyntaxKind.SequenceKeyword:
                kind = AlterKind.Sequence;
                break;
            case SyntaxKind.ViewKeyword:
                kind = AlterKind.View;
                break;
            case SyntaxKind.MaterializedKeyword:
                EatToken();
                kind = AlterKind.MaterializedView;
                if (_cur != SyntaxKind.ViewKeyword)
                {
                    SyntaxError();
                    return;
                }

                break;

            case SyntaxKind.ForeignKeyword when Peek() == SyntaxKind.TableKeyword:
                EatToken();
                kind = AlterKind.ForeignTable;
                break;

            case SyntaxKind.ForeignKeyword when Peek() != SyntaxKind.DataKeyword:
                EatToken();
                SyntaxError();
                return;

            case SyntaxKind.StatisticsKeyword:
                ParseAlterStatsStmt(m);
                return;

            case SyntaxKind.FunctionKeyword:
            case SyntaxKind.ProcedureKeyword:
            case SyntaxKind.RoutineKeyword:
                ParseAlterFunctionStmt(m);
                return;

            case SyntaxKind.TypeKeyword:
                ParseAlterTypeStmt(m);
                return;

            case SyntaxKind.OperatorKeyword:
                ParseAlterOperatorStmt(m);
                return;

            case SyntaxKind.DomainKeyword:
                ParseAlterDomainStmt(m);
                return;

            case SyntaxKind.CollationKeyword:
            case SyntaxKind.TextKeyword:
                ParseAlterCollationOrTextSearch(m);
                return;

            // MAPPING after USER is the keyword only before FOR; otherwise it is the user's name.
            case SyntaxKind.UserKeyword when Peek() == SyntaxKind.MappingKeyword && PeekSecond() == SyntaxKind.ForKeyword:
            case SyntaxKind.ForeignKeyword when Peek() == SyntaxKind.DataKeyword:
            case SyntaxKind.ServerKeyword:
                ParseAlterForeignStmt(m);
                return;

            case SyntaxKind.ExtensionKeyword:
                ParseAlterExtensionStmt(m);
                return;

            case SyntaxKind.RoleKeyword:
            case SyntaxKind.UserKeyword:
            case SyntaxKind.GroupKeyword:
                ParseAlterRoleStmt(m);
                return;

            case SyntaxKind.DatabaseKeyword:
            case SyntaxKind.TablespaceKeyword:
                ParseAlterDatabaseOrTablespace(m);
                return;

            case SyntaxKind.SystemKeyword:
                ParseAlterSystemStmt(m);
                return;

            case SyntaxKind.AggregateKeyword:
            case SyntaxKind.ConversionKeyword:
            case SyntaxKind.LargeKeyword:
            case SyntaxKind.SchemaKeyword:
            case SyntaxKind.ProceduralKeyword:
            case SyntaxKind.LanguageKeyword:
                ParseAlterSimpleObject(m);
                return;

            case SyntaxKind.DefaultKeyword:
                ParseAlterDefaultPrivilegesStmt(m);
                return;

            case SyntaxKind.EventKeyword:
            case SyntaxKind.PolicyKeyword:
            case SyntaxKind.RuleKeyword:
            case SyntaxKind.TriggerKeyword:
                ParseAlterTriggerOrPolicy(m);
                return;

            case SyntaxKind.PublicationKeyword:
                ParseAlterPublicationStmt(m);
                return;

            case SyntaxKind.SubscriptionKeyword:
                ParseAlterSubscriptionStmt(m);
                return;

            default:
                SyntaxErrorAfterEmptyRule();        // opt_procedural
                return;
        }

        EatToken();
        if (kind is AlterKind.Table or AlterKind.Index or AlterKind.MaterializedView && _cur == SyntaxKind.AllKeyword)
        {
            // ALL IN TABLESPACE name [OWNED BY roles] SET TABLESPACE name [NOWAIT]
            EatToken();
            Expect(SyntaxKind.InKeyword);
            Expect(SyntaxKind.TablespaceKeyword);
            ExpectColId();
            if (_cur == SyntaxKind.OwnedKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ByKeyword);
                ParseRoleList();
            }

            Expect(SyntaxKind.SetKeyword);
            Expect(SyntaxKind.TablespaceKeyword);
            ExpectColId();
            ParseOptKeyword(SyntaxKind.NowaitKeyword);
            LrReduce(m);
            return;
        }

        bool ifExists = _cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.ExistsKeyword;
        ParseOptIfExists();
        if (kind is AlterKind.Table or AlterKind.ForeignTable)
        {
            ParseRelationExpr();
        }
        else
        {
            ParseQualifiedName();
        }

        if (_stopped)
        {
            return;
        }

        // The statements that share this beginning.
        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.RenameKeyword)
        {
            // RenameStmt: every kind can be renamed; a column only of the kinds that have columns of their own,
            // and a constraint only of a table (DP-02-20).
            EatToken();
            if (_cur == SyntaxKind.ToKeyword)
            {
                EatToken();
                ExpectColId();
            }
            else if (kind == AlterKind.Table && _cur == SyntaxKind.ConstraintKeyword)
            {
                EatToken();
                ExpectColId();
                Expect(SyntaxKind.ToKeyword);
                ExpectColId();
            }
            else if (kind is not (AlterKind.Index or AlterKind.Sequence) && (_cur == SyntaxKind.ColumnKeyword || ParserKinds.IsColId(_cur)))
            {
                ParseOptKeyword(SyntaxKind.ColumnKeyword);
                ExpectColId();
                Expect(SyntaxKind.ToKeyword);
                ExpectColId();
            }
            else if (kind is AlterKind.Index or AlterKind.Sequence)
            {
                SyntaxError();
            }
            else
            {
                SyntaxErrorAfterEmptyRule();        // opt_column
            }

            LrReduce(m);
            return;
        }

        if (_cur == SyntaxKind.SetKeyword && next == SyntaxKind.SchemaKeyword && kind != AlterKind.Index)
        {
            ParseSetSchema();
            LrReduce(m);
            return;
        }

        if (kind is AlterKind.Index or AlterKind.MaterializedView && !ifExists
            && (_cur == SyntaxKind.DependsKeyword || (_cur == SyntaxKind.NoKeyword && next == SyntaxKind.DependsKeyword)))
        {
            ParseDependsOnExtension();
            LrReduce(m);
            return;
        }

        if (kind == AlterKind.Sequence
            && (_cur == SyntaxKind.NoKeyword
                ? next is not (SyntaxKind.InheritKeyword or SyntaxKind.ForceKeyword)
                : BeginsSeqOptElem(_cur)))
        {
            ParseSeqOptList();      // AlterSeqStmt
        }
        else if (kind == AlterKind.Table && _cur is SyntaxKind.AttachKeyword or SyntaxKind.DetachKeyword)
        {
            // partition_cmd: nothing may follow it.
            int command = LrMark();
            bool attach = _cur == SyntaxKind.AttachKeyword;
            EatToken();
            Expect(SyntaxKind.PartitionKeyword);
            ParseQualifiedName();
            if (attach)
            {
                ParsePartitionBoundSpec();
            }
            else if (_cur == SyntaxKind.FinalizeKeyword)
            {
                EatToken();
            }
            else
            {
                ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
            }

            LrReduce(command);
        }
        else if (kind == AlterKind.Index && !ifExists && _cur == SyntaxKind.AttachKeyword)
        {
            // index_partition_cmd
            int command = LrMark();
            EatToken();
            Expect(SyntaxKind.PartitionKeyword);
            ParseQualifiedName();
            LrReduce(command);
        }
        else
        {
            int list = LrMark();
            ParseAlterTableCmd(orDepends: kind is AlterKind.Index or AlterKind.MaterializedView && !ifExists);
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseAlterTableCmd();
                LrReduce(list);
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterStatsStmt, set_statistics_value. The current token is STATISTICS. Other statements share the
    /// beginning up to the name (DP-04-14).
    /// </summary>
    private void ParseAlterStatsStmt(int m)
    {
        EatToken();
        bool ifExists = _cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.ExistsKeyword;
        ParseOptIfExists();
        ParseAnyName();
        if (_stopped)
        {
            return;
        }

        if (!ifExists && (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword || (_cur == SyntaxKind.SetKeyword && Peek() == SyntaxKind.SchemaKeyword)))
        {
            ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
            LrReduce(m);
            return;
        }

        Expect(SyntaxKind.SetKeyword);
        Expect(SyntaxKind.StatisticsKeyword);
        ParseSetStatisticsValue();
        LrReduce(m);
    }

    /// <summary>gram.y: set_statistics_value. An integer with an optional sign, or DEFAULT.</summary>
    private void ParseSetStatisticsValue()
    {
        if (_cur == SyntaxKind.DefaultKeyword)
        {
            EatToken();
        }
        else
        {
            ParseSignedIconst();
        }
    }

    /// <summary>
    /// gram.y: alter_table_cmd, opt_column, replica_identity, set_access_method_name. One command of ALTER TABLE
    /// (DP-02-07, DP-02-10 to DP-02-12).
    /// </summary>
    /// <param name="orDepends">Whether [NO] DEPENDS ON EXTENSION could stand here as well.</param>
    private void ParseAlterTableCmd(bool orDepends = false)
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.AddKeyword:
                {
                    // IF is IF NOT EXISTS only before NOT, and EXCLUDE a constraint only before '(' or USING; otherwise
                    // each is the column's name.
                    EatToken();
                    bool column = TryEat(SyntaxKind.ColumnKeyword);
                    if (_cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.NotKeyword)
                    {
                        EatToken();
                        EatToken();
                        Expect(SyntaxKind.ExistsKeyword);
                        ParseColumn(typed: false);
                    }
                    else if (!column && (_cur is SyntaxKind.ConstraintKeyword or SyntaxKind.CheckKeyword or SyntaxKind.NotKeyword
                        or SyntaxKind.UniqueKeyword or SyntaxKind.PrimaryKeyword or SyntaxKind.ForeignKeyword
                        || (_cur == SyntaxKind.ExcludeKeyword && Peek() is SyntaxKind.OpenParenToken or SyntaxKind.UsingKeyword)))
                    {
                        ParseTableConstraint();
                    }
                    else
                    {
                        ParseColumn(typed: false);
                    }

                    break;
                }

            case SyntaxKind.AlterKeyword:
                EatToken();
                if (_cur == SyntaxKind.ConstraintKeyword)
                {
                    EatToken();
                    ExpectColId();
                    if (_cur == SyntaxKind.InheritKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        // The marks may be none. NOT VALID is refused when they end, whatever follows (CHK-02-02).
                        ConstraintMarks marks = ParseConstraintAttributeSpec(Trigger.Lookahead, out int first);
                        if ((marks & ConstraintMarks.NotValid) != 0)
                        {
                            Check(ParseErrorCode.ConstraintNotValidAlter, Trigger.Lookahead, first);
                        }
                    }
                }
                else
                {
                    ParseAlterColumn();
                }

                break;

            case SyntaxKind.DropKeyword:
                EatToken();
                if (_cur == SyntaxKind.ConstraintKeyword)
                {
                    EatToken();
                }
                else
                {
                    ParseOptKeyword(SyntaxKind.ColumnKeyword);
                }

                ParseOptIfExists();
                ExpectColId();
                ParseOptDropBehavior();
                break;

            case SyntaxKind.ValidateKeyword:
                EatToken();
                Expect(SyntaxKind.ConstraintKeyword);
                ExpectColId();
                break;

            case SyntaxKind.SetKeyword:
                EatToken();
                switch (_cur)
                {
                    case SyntaxKind.WithoutKeyword:
                        EatToken();
                        if (_cur is SyntaxKind.OidsKeyword or SyntaxKind.ClusterKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }

                        break;

                    case SyntaxKind.LoggedKeyword:
                    case SyntaxKind.UnloggedKeyword:
                        EatToken();
                        break;

                    case SyntaxKind.AccessKeyword:
                        EatToken();
                        Expect(SyntaxKind.MethodKeyword);
                        ExpectColIdOrDefault();
                        break;

                    case SyntaxKind.TablespaceKeyword:
                        EatToken();
                        ExpectColId();
                        break;

                    case SyntaxKind.OpenParenToken:
                        ParseReloptions();
                        break;

                    default:
                        SyntaxError();
                        break;
                }

                break;

            case SyntaxKind.ResetKeyword:
                EatToken();
                ParseReloptions();
                break;

            case SyntaxKind.ClusterKeyword:
                EatToken();
                Expect(SyntaxKind.OnKeyword);
                ExpectColId();
                break;

            case SyntaxKind.EnableKeyword:
            case SyntaxKind.DisableKeyword:
                {
                    bool enable = _cur == SyntaxKind.EnableKeyword;
                    EatToken();
                    switch (_cur)
                    {
                        case SyntaxKind.TriggerKeyword:
                            EatToken();
                            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.UserKeyword)
                            {
                                EatToken();
                            }
                            else
                            {
                                ExpectColId();
                            }

                            break;

                        case SyntaxKind.AlwaysKeyword or SyntaxKind.ReplicaKeyword when enable:
                            EatToken();
                            if (_cur is SyntaxKind.TriggerKeyword or SyntaxKind.RuleKeyword)
                            {
                                EatToken();
                                ExpectColId();
                            }
                            else
                            {
                                SyntaxError();
                            }

                            break;

                        case SyntaxKind.RuleKeyword:
                            EatToken();
                            ExpectColId();
                            break;

                        case SyntaxKind.RowKeyword:
                            EatToken();
                            Expect(SyntaxKind.LevelKeyword);
                            Expect(SyntaxKind.SecurityKeyword);
                            break;

                        default:
                            SyntaxError();
                            break;
                    }

                    break;
                }

            case SyntaxKind.InheritKeyword:
                EatToken();
                ParseQualifiedName();
                break;

            case SyntaxKind.NoKeyword:
                EatToken();
                if (_cur == SyntaxKind.InheritKeyword)
                {
                    EatToken();
                    ParseQualifiedName();
                }
                else
                {
                    Expect(SyntaxKind.ForceKeyword);
                    Expect(SyntaxKind.RowKeyword);
                    Expect(SyntaxKind.LevelKeyword);
                    Expect(SyntaxKind.SecurityKeyword);
                }

                break;

            case SyntaxKind.ForceKeyword:
                EatToken();
                Expect(SyntaxKind.RowKeyword);
                Expect(SyntaxKind.LevelKeyword);
                Expect(SyntaxKind.SecurityKeyword);
                break;

            case SyntaxKind.OfKeyword:
                EatToken();
                ParseAnyName();
                break;

            case SyntaxKind.NotKeyword:
                EatToken();
                Expect(SyntaxKind.OfKeyword);
                break;

            case SyntaxKind.OwnerKeyword:
                EatToken();
                Expect(SyntaxKind.ToKeyword);
                ParseRoleSpec();
                break;

            case SyntaxKind.ReplicaKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.IdentityKeyword);
                    int identity = LrMark();
                    if (_cur is SyntaxKind.NothingKeyword or SyntaxKind.FullKeyword or SyntaxKind.DefaultKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        Expect(SyntaxKind.UsingKeyword);
                        Expect(SyntaxKind.IndexKeyword);
                        ExpectColId();
                    }

                    LrReduce(identity);
                    break;
                }

            case SyntaxKind.OptionsKeyword:
                ParseAlterGenericOptions();
                break;

            default:
                if (orDepends)
                {
                    LrReduce(LrMark());     // opt_no
                }

                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: alter_table_cmd (the ALTER [COLUMN] forms), alter_column_default, opt_set_data, opt_collate_clause,
    /// alter_using. ALTER is shifted. The column is a name, or a number for SET STATISTICS alone; SET and DROP
    /// each begin several actions, told apart by the token after them (DP-02-08, DP-02-15, CHK-02-01).
    /// </summary>
    private void ParseAlterColumn()
    {
        ParseOptKeyword(SyntaxKind.ColumnKeyword);
        if (_cur == SyntaxKind.IntegerLiteralToken)
        {
            int number = EatToken();
            Expect(SyntaxKind.SetKeyword);
            Expect(SyntaxKind.StatisticsKeyword);
            ParseSetStatisticsValue();
            if (!_stopped && _tokens[number].Aux is <= 0 or > short.MaxValue)
            {
                Check(ParseErrorCode.ColumnNumberOutOfRange, Trigger.LastShifted, number);
            }

            return;
        }

        ExpectColId();
        switch (_cur)
        {
            case SyntaxKind.SetKeyword:
                switch (Peek())
                {
                    case SyntaxKind.DefaultKeyword:
                        EatToken();
                        EatToken();
                        ParseExpr(0, ExprFlags.None);
                        break;

                    case SyntaxKind.NotKeyword:
                        EatToken();
                        EatToken();
                        Expect(SyntaxKind.NullKeyword);
                        break;

                    case SyntaxKind.ExpressionKeyword:
                        EatToken();
                        EatToken();
                        Expect(SyntaxKind.AsKeyword);
                        Expect(SyntaxKind.OpenParenToken);
                        ParseExpr(0, ExprFlags.None);
                        Expect(SyntaxKind.CloseParenToken);
                        break;

                    case SyntaxKind.StatisticsKeyword:
                        EatToken();
                        EatToken();
                        ParseSetStatisticsValue();
                        break;

                    case SyntaxKind.OpenParenToken:
                        EatToken();
                        ParseReloptions();
                        break;

                    case SyntaxKind.StorageKeyword:
                    case SyntaxKind.CompressionKeyword:
                        {
                            EatToken();
                            int q = LrMark();
                            EatToken();
                            ExpectColIdOrDefault();
                            LrReduce(q);        // column_storage or column_compression
                            break;
                        }

                    case SyntaxKind.DataKeyword:
                        {
                            int q = LrMark();
                            EatToken();
                            EatToken();
                            LrReduce(q);        // opt_set_data
                            Expect(SyntaxKind.TypeKeyword);
                            ParseAlterColumnType();
                            break;
                        }

                    case SyntaxKind.GeneratedKeyword:
                        ParseAlterIdentityColumnOptionList();
                        break;

                    default:
                        if (BeginsSeqOptElem(Peek()))
                        {
                            ParseAlterIdentityColumnOptionList();
                        }
                        else
                        {
                            EatToken();
                            SyntaxError();
                        }

                        break;
                }

                break;

            case SyntaxKind.DropKeyword:
                EatToken();
                switch (_cur)
                {
                    case SyntaxKind.DefaultKeyword:
                        EatToken();
                        break;

                    case SyntaxKind.NotKeyword:
                        EatToken();
                        Expect(SyntaxKind.NullKeyword);
                        break;

                    case SyntaxKind.ExpressionKeyword:
                    case SyntaxKind.IdentityKeyword:
                        EatToken();
                        if (_cur == SyntaxKind.IfKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.ExistsKeyword);
                        }

                        break;

                    default:
                        SyntaxError();
                        break;
                }

                break;

            case SyntaxKind.ResetKeyword:
                EatToken();
                ParseReloptions();
                break;

            case SyntaxKind.AddKeyword:
                EatToken();
                Expect(SyntaxKind.GeneratedKeyword);
                ParseGeneratedWhen();
                Expect(SyntaxKind.AsKeyword);
                Expect(SyntaxKind.IdentityKeyword);
                ParseOptParenthesizedSeqOptList();
                break;

            case SyntaxKind.RestartKeyword:
                ParseAlterIdentityColumnOptionList();
                break;

            case SyntaxKind.TypeKeyword:
                LrReduce(LrMark());         // opt_set_data: EMPTY
                EatToken();
                ParseAlterColumnType();
                break;

            case SyntaxKind.OptionsKeyword:
                ParseAlterGenericOptions();
                break;

            default:
                SyntaxErrorAfterEmptyRule();        // opt_set_data
                break;
        }
    }

    /// <summary>The rest of ALTER COLUMN ... TYPE after TYPE: the type, a collation and a USING expression.</summary>
    private void ParseAlterColumnType()
    {
        ParseTypename(out _);
        int q = LrMark();
        if (_cur == SyntaxKind.CollateKeyword)
        {
            EatToken();
            ParseAnyName();
        }

        LrReduce(q);                // opt_collate_clause, also when empty
        q = LrMark();
        if (_cur == SyntaxKind.UsingKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(q);                // alter_using, also when empty
    }

    /// <summary>gram.y: generated_when. <c>ALWAYS</c> or <c>BY DEFAULT</c>.</summary>
    private void ParseGeneratedWhen()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.AlwaysKeyword)
        {
            EatToken();
        }
        else
        {
            Expect(SyntaxKind.ByKeyword);
            Expect(SyntaxKind.DefaultKeyword);
            LrReduce(m);
        }
    }

    /// <summary>
    /// gram.y: alter_identity_column_option_list, alter_identity_column_option. The options of an identity
    /// column, without separators: RESTART, SET GENERATED, or SET with a sequence option. Of the sequence options
    /// AS, RESTART and OWNED BY are refused as soon as the option is complete (DP-02-13, DP-02-14, CHK-02-04).
    /// </summary>
    private void ParseAlterIdentityColumnOptionList()
    {
        int list = LrMark();
        do
        {
            int element = LrMark();
            if (_cur == SyntaxKind.RestartKeyword)
            {
                EatToken();
                if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa or SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken
                    or SyntaxKind.PlusToken or SyntaxKind.MinusToken)
                {
                    ParseOptWith();
                    ParseNumericOnly();
                }
            }
            else
            {
                EatToken();
                if (_cur == SyntaxKind.GeneratedKeyword)
                {
                    EatToken();
                    ParseGeneratedWhen();
                }
                else
                {
                    int option = _pos;
                    string? refused = _cur switch
                    {
                        SyntaxKind.AsKeyword => "as",
                        SyntaxKind.RestartKeyword => "restart",
                        SyntaxKind.OwnedKeyword => "owned_by",
                        _ => null,
                    };
                    bool closed = ParseSeqOptElem();
                    if (refused is not null)
                    {
                        Check(ParseErrorCode.SequenceOptionNotSupported, closed ? Trigger.LastShifted : Trigger.Lookahead, option, refused);
                    }
                }
            }

            LrReduce(element);
            LrReduce(list);
        }
        while (_cur is SyntaxKind.SetKeyword or SyntaxKind.RestartKeyword);
    }

    /// <summary>
    /// gram.y: alter_generic_options, alter_generic_option_list, alter_generic_option_elem. <c>OPTIONS (...)</c>
    /// where an option can be set, added or dropped. SET, ADD and DROP are labels too: each is the option's name
    /// if its value follows it (DP-04-24).
    /// </summary>
    private void ParseAlterGenericOptions()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.OpenParenToken);
        int list = LrMark();
        while (true)
        {
            int element = LrMark();
            bool action = _cur is SyntaxKind.SetKeyword or SyntaxKind.AddKeyword or SyntaxKind.DropKeyword && Peek() != SyntaxKind.StringLiteralToken;
            bool drop = _cur == SyntaxKind.DropKeyword;
            if (action)
            {
                EatToken();
            }

            ExpectColLabel();
            if (!(action && drop))
            {
                Expect(SyntaxKind.StringLiteralToken);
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
}
