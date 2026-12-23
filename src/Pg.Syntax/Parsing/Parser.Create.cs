using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The statements that begin with CREATE: which one it is, and sequences, views, indexes and statistics
/// (docs/grammar-spec/chunk-03.md, DP-03-04; chunk-04.md, DP-04-02, DP-04-03, DP-04-13; chunk-07.md, DP-07-07,
/// DP-07-10; chunk-09.md, DP-09-14, DP-09-22, DP-09-23).
/// </content>
internal sealed partial class Parser
{
    /// <summary>Where a CREATE statement stands, which decides what it can be.</summary>
    private enum CreateContext : byte
    {
        Statement,
        Explain,
        SchemaElement,
    }

    /// <summary>
    /// gram.y: OptTemp, OptNoLog, and the statements that begin with CREATE. UNLOGGED belongs to a table or to a
    /// materialized view; LOCAL and GLOBAL need TEMP or TEMPORARY after them. OR REPLACE is part of a view's own
    /// rule, and a nonterminal for the other statements (DP-03-04, DP-04-03, DP-09-14).
    /// </summary>
    /// <param name="context">
    /// Where the statement stands. Under EXPLAIN only CREATE TABLE AS and CREATE MATERIALIZED VIEW can (DP-03-29);
    /// as an element of CREATE SCHEMA only tables, indexes, sequences, triggers and views can (DP-01-10, DP-09-25).
    /// </param>
    private void ParseCreateStmt(CreateContext context)
    {
        bool explain = context == CreateContext.Explain;
        bool schema = context == CreateContext.SchemaElement;
        int m = LrMark();
        int create = EatToken();
        bool orReplace = false;
        if (schema)
        {
            switch (_cur)
            {
                case SyntaxKind.OrKeyword:
                    if (Peek() != SyntaxKind.ReplaceKeyword)
                    {
                        EatToken();
                        SyntaxError();
                        return;
                    }

                    if (PeekSecond() is SyntaxKind.TriggerKeyword or SyntaxKind.ConstraintKeyword)
                    {
                        int replace = LrMark();
                        EatToken();
                        EatToken();
                        LrReduce(replace);      // opt_or_replace
                        ParseCreateTrigStmt(m, create, orReplace: true);
                        return;
                    }

                    EatToken();
                    EatToken();
                    if (_cur is not (SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword or SyntaxKind.LocalKeyword
                        or SyntaxKind.GlobalKeyword or SyntaxKind.UnloggedKeyword or SyntaxKind.ViewKeyword or SyntaxKind.RecursiveKeyword))
                    {
                        SyntaxError();
                        return;
                    }

                    orReplace = true;
                    break;

                case SyntaxKind.UniqueKeyword:
                case SyntaxKind.IndexKeyword:
                    ParseIndexStmt(m);
                    return;

                case SyntaxKind.TriggerKeyword:
                case SyntaxKind.ConstraintKeyword:
                    LrReduce(LrMark());         // opt_or_replace: EMPTY
                    ParseCreateTrigStmt(m, create, orReplace: false);
                    return;
            }
        }
        else if (!explain)
        {
            switch (_cur)
            {
                case SyntaxKind.OrKeyword:
                    if (Peek() != SyntaxKind.ReplaceKeyword)
                    {
                        EatToken();
                        SyntaxError();
                        return;
                    }

                    if (PeekSecond() is SyntaxKind.FunctionKeyword or SyntaxKind.ProcedureKeyword or SyntaxKind.AggregateKeyword
                        or SyntaxKind.TransformKeyword or SyntaxKind.TrustedKeyword or SyntaxKind.ProceduralKeyword or SyntaxKind.LanguageKeyword
                        or SyntaxKind.TriggerKeyword or SyntaxKind.ConstraintKeyword or SyntaxKind.RuleKeyword)
                    {
                        int replace = LrMark();
                        EatToken();
                        EatToken();
                        LrReduce(replace);      // opt_or_replace
                        ParseCreateAfterOptOrReplace(m, create, orReplace: true);
                        return;
                    }

                    if (PeekSecond() is not (SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword or SyntaxKind.LocalKeyword
                        or SyntaxKind.GlobalKeyword or SyntaxKind.UnloggedKeyword or SyntaxKind.ViewKeyword or SyntaxKind.RecursiveKeyword))
                    {
                        // Nothing else follows OR REPLACE.
                        int replace = LrMark();
                        EatToken();
                        EatToken();
                        LrReduce(replace);          // opt_or_replace
                        LrReduce(LrMark());         // opt_trusted
                        SyntaxErrorAfterEmptyRule();    // opt_procedural
                        return;
                    }

                    EatToken();
                    EatToken();
                    orReplace = true;
                    break;

                case SyntaxKind.UniqueKeyword:
                case SyntaxKind.IndexKeyword:
                    ParseIndexStmt(m);
                    return;

                case SyntaxKind.StatisticsKeyword:
                    ParseCreateStatsStmt(m);
                    return;

                case SyntaxKind.FunctionKeyword:
                case SyntaxKind.ProcedureKeyword:
                case SyntaxKind.AggregateKeyword:
                case SyntaxKind.TransformKeyword:
                case SyntaxKind.TrustedKeyword:
                case SyntaxKind.ProceduralKeyword:
                case SyntaxKind.LanguageKeyword:
                case SyntaxKind.TriggerKeyword:
                case SyntaxKind.ConstraintKeyword:
                case SyntaxKind.RuleKeyword:
                    LrReduce(LrMark());         // opt_or_replace: EMPTY
                    ParseCreateAfterOptOrReplace(m, create, orReplace: false);
                    return;

                case SyntaxKind.EventKeyword:
                    ParseCreateEventTrigStmt(m);
                    return;

                case SyntaxKind.AssertionKeyword:
                    ParseCreateAssertionStmt(m, create);
                    return;

                case SyntaxKind.PolicyKeyword:
                    ParseCreatePolicyStmt(m);
                    return;

                case SyntaxKind.PublicationKeyword:
                    ParseCreatePublicationStmt(m);
                    return;

                case SyntaxKind.SubscriptionKeyword:
                    ParseCreateSubscriptionStmt(m);
                    return;

                case SyntaxKind.SchemaKeyword:
                    ParseCreateSchemaStmt(m);
                    return;

                case SyntaxKind.AccessKeyword:
                case SyntaxKind.CastKeyword:
                case SyntaxKind.DefaultKeyword:
                case SyntaxKind.ConversionKeyword:
                    ParseCreateCastOrConversion(m);
                    return;

                // MAPPING after USER is the keyword only before FOR or IF; otherwise it is the user's name.
                case SyntaxKind.UserKeyword when Peek() == SyntaxKind.MappingKeyword && PeekSecond() is SyntaxKind.ForKeyword or SyntaxKind.IfKeyword:
                case SyntaxKind.ForeignKeyword:
                case SyntaxKind.ServerKeyword:
                    ParseCreateForeignStmt(m);
                    return;

                case SyntaxKind.ExtensionKeyword:
                    ParseCreateExtensionStmt(m);
                    return;

                case SyntaxKind.RoleKeyword:
                case SyntaxKind.UserKeyword:
                case SyntaxKind.GroupKeyword:
                    ParseCreateRoleStmt(m);
                    return;

                case SyntaxKind.DatabaseKeyword:
                case SyntaxKind.TablespaceKeyword:
                    ParseCreateDatabaseOrTablespace(m);
                    return;

                case SyntaxKind.OperatorKeyword:
                case SyntaxKind.TypeKeyword:
                case SyntaxKind.TextKeyword:
                case SyntaxKind.CollationKeyword:
                case SyntaxKind.DomainKeyword:
                    ParseDefineStmt(m);
                    return;
            }
        }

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
                materializable = !schema;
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
            case SyntaxKind.MaterializedKeyword when !schema:
            case SyntaxKind.SequenceKeyword:
            case SyntaxKind.ViewKeyword:
            case SyntaxKind.RecursiveKeyword:
                LrReduce(temp);     // OptTemp or OptNoLog: EMPTY
                materializable = true;
                break;

            default:
                // No other token follows CREATE. Bison finds that only after it has taken every optional word that
                // could stand here as absent.
                LrReduce(LrMark());                 // OptTemp, or opt_or_replace
                if (context == CreateContext.Statement)
                {
                    LrReduce(LrMark());             // opt_trusted
                    LrReduce(LrMark());             // opt_procedural
                }

                SyntaxError();
                return;
        }

        if (orReplace)
        {
            if (_cur is SyntaxKind.ViewKeyword or SyntaxKind.RecursiveKeyword)
            {
                ParseViewStmt(m);
            }
            else
            {
                SyntaxError();
            }
        }
        else if (_cur == SyntaxKind.TableKeyword)
        {
            EatToken();
            ParseCreateTable(m, context);
        }
        else if (_cur == SyntaxKind.MaterializedKeyword && materializable)
        {
            ParseCreateMatView(m);
        }
        else if (!explain && _cur == SyntaxKind.SequenceKeyword)
        {
            // CreateSeqStmt: CREATE OptTemp SEQUENCE [IF NOT EXISTS] qualified_name OptSeqOptList
            EatToken();
            ParseOptIfNotExists();
            ParseQualifiedName();
            int options = LrMark();
            if (BeginsSeqOptElem(_cur))
            {
                ParseSeqOptList();
            }

            LrReduce(options);      // OptSeqOptList, also when empty
            LrReduce(m);
        }
        else if (!explain && _cur is SyntaxKind.ViewKeyword or SyntaxKind.RecursiveKeyword)
        {
            ParseViewStmt(m);
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>gram.y: opt_reloptions. <c>WITH (storage parameters)</c>, or nothing.</summary>
    private void ParseOptReloptions()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            ParseReloptions();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: ViewStmt, opt_check_option. The current token is VIEW or RECURSIVE. A recursive view needs its
    /// column names, and cannot have a check option: that is refused as soon as OPTION is read (DP-09-22,
    /// DP-09-23, CHK-09-15, CHK-09-16).
    /// </summary>
    private void ParseViewStmt(int m)
    {
        bool recursive = TryEat(SyntaxKind.RecursiveKeyword);
        Expect(SyntaxKind.ViewKeyword);
        ParseQualifiedName();
        if (recursive)
        {
            Expect(SyntaxKind.OpenParenToken);
            ParseNameList();        // columnList has the shape of name_list
            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            ParseOptColumnList();
        }

        ParseOptReloptions();
        Expect(SyntaxKind.AsKeyword);
        ParseSelectStmt();
        int option = LrMark();
        int with = -1;
        if (_cur == SyntaxKind.WithKeyword)
        {
            with = EatToken();
            if (_cur is SyntaxKind.CascadedKeyword or SyntaxKind.LocalKeyword)
            {
                EatToken();
            }

            Expect(SyntaxKind.CheckKeyword);
            Expect(SyntaxKind.OptionKeyword);
        }

        LrReduce(option);           // opt_check_option, also when empty
        if (recursive && with >= 0)
        {
            Check(ParseErrorCode.RecursiveViewCheckOption, Trigger.LastShifted, with);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: IndexStmt, opt_unique, opt_concurrently, opt_single_name, opt_include, index_including_params.
    /// CREATE is shifted. IF is IF NOT EXISTS only before NOT; otherwise it is the index's name. The clauses after
    /// the columns come in a fixed order (DP-07-07, DP-07-10).
    /// </summary>
    private void ParseIndexStmt(int m)
    {
        ParseOptKeyword(SyntaxKind.UniqueKeyword);
        Expect(SyntaxKind.IndexKeyword);
        ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
        if (_cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.NotKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.ExistsKeyword);
            ExpectColId();
        }
        else
        {
            int name = LrMark();
            if (ParserKinds.IsColId(_cur))
            {
                EatToken();
            }

            LrReduce(name);         // opt_single_name, also when empty
        }

        Expect(SyntaxKind.OnKeyword);
        ParseRelationExpr();
        ParseTableAccessMethodClause();
        Expect(SyntaxKind.OpenParenToken);
        ParseIndexParams();
        Expect(SyntaxKind.CloseParenToken);
        int include = LrMark();
        if (_cur == SyntaxKind.IncludeKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseIndexParams();     // index_including_params has the shape of index_params
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(include);          // opt_include, also when empty
        ParseOptUniqueNullTreatment();
        ParseOptReloptions();
        ParseOptTableSpace();
        ParseWhereClause();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateStatsStmt, stats_params, stats_param. CREATE is shifted. The name is optional; a parameter is
    /// a column, a function call or an expression in parentheses, and nothing may follow it but a comma or FROM
    /// (DP-04-13, DP-04-04).
    /// </summary>
    private void ParseCreateStatsStmt(int m)
    {
        EatToken();
        if (_cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.NotKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.ExistsKeyword);
            ParseAnyName();
        }
        else
        {
            int name = LrMark();
            if (ParserKinds.IsColId(_cur))
            {
                ParseAnyName();
            }

            LrReduce(name);         // opt_qualified_name, also when empty
        }

        int kinds = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(kinds);            // opt_name_list, also when empty
        Expect(SyntaxKind.OnKeyword);
        int list = LrMark();
        while (true)
        {
            ParseIndexElemHead();
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken)
            {
                break;
            }

            EatToken();
        }

        Expect(SyntaxKind.FromKeyword);
        ParseFromList();
        LrReduce(m);
    }
}
