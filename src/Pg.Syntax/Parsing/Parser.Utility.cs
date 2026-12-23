using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Utility statements: SET, RESET, SHOW, EXPLAIN, PREPARE, EXECUTE, DEALLOCATE and the small ones
/// (docs/grammar-spec/chunk-01.md, DP-01-11 to DP-01-20 and DP-01-27).
/// </content>
internal sealed partial class Parser
{
    /// <summary>The tokens after a name that make it the name of a setting (DP-01-11, DP-01-12).</summary>
    private static bool FollowsVariableName(SyntaxKind kind) =>
        kind is SyntaxKind.ToKeyword or SyntaxKind.EqualsToken or SyntaxKind.DotToken or SyntaxKind.FromKeyword;

    /// <summary>
    /// gram.y: VariableSetStmt, ConstraintsSetStmt, constraints_set_list, constraints_set_mode. LOCAL, SESSION and
    /// CONSTRAINTS after SET are keywords unless what follows makes them the name of a setting (DP-01-11).
    /// </summary>
    private void ParseSetStmt()
    {
        int m = LrMark();
        EatToken();
        SyntaxKind next = Peek();
        if (!FollowsVariableName(next))
        {
            switch (_cur)
            {
                case SyntaxKind.ConstraintsKeyword:
                    {
                        // SET CONSTRAINTS constraints_set_list constraints_set_mode
                        EatToken();
                        int list = LrMark();
                        if (_cur == SyntaxKind.AllKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            ParseQualifiedNameList();
                            LrReduce(list);
                        }

                        if (_cur is SyntaxKind.DeferredKeyword or SyntaxKind.ImmediateKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }

                        LrReduce(m);
                        return;
                    }

                case SyntaxKind.LocalKeyword:
                    EatToken();
                    break;

                // SESSION is the scope unless it begins SESSION AUTHORIZATION or SESSION CHARACTERISTICS AS.
                case SyntaxKind.SessionKeyword
                    when next != SyntaxKind.AuthorizationKeyword && !(next == SyntaxKind.CharacteristicsKeyword && PeekSecond() == SyntaxKind.AsKeyword):
                    EatToken();
                    break;
            }
        }

        ParseSetRest(transactionModes: true);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: set_rest, set_rest_more, generic_set, opt_encoding, NonReservedWord_or_Sconst. The keyword forms
    /// apply only where the token after the keyword fits; otherwise the keyword is the name of a setting
    /// (DP-01-12, DP-01-13, DP-01-16).
    /// </summary>
    /// <param name="transactionModes">Whether this is a set_rest: only that has the forms with transaction modes.</param>
    private void ParseSetRest(bool transactionModes)
    {
        int m = LrMark();
        SyntaxKind next = Peek();
        if (!FollowsVariableName(next))
        {
            switch (_cur)
            {
                case SyntaxKind.TransactionKeyword when next == SyntaxKind.SnapshotKeyword:
                    EatToken();
                    EatToken();
                    Expect(SyntaxKind.StringLiteralToken);
                    LrReduce(m);
                    return;

                case SyntaxKind.TransactionKeyword when transactionModes:
                    EatToken();
                    ParseTransactionModes(required: true);
                    LrReduce(m);
                    return;

                case SyntaxKind.SessionKeyword when next == SyntaxKind.CharacteristicsKeyword && transactionModes:
                    EatToken();
                    EatToken();
                    Expect(SyntaxKind.AsKeyword);
                    Expect(SyntaxKind.TransactionKeyword);
                    ParseTransactionModes(required: true);
                    LrReduce(m);
                    return;

                case SyntaxKind.SessionKeyword when next == SyntaxKind.AuthorizationKeyword:
                    EatToken();
                    EatToken();
                    if (_cur == SyntaxKind.DefaultKeyword || _cur == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(_cur))
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    LrReduce(m);
                    return;

                case SyntaxKind.TimeKeyword when next == SyntaxKind.ZoneKeyword:
                    EatToken();
                    EatToken();
                    ParseZoneValue();
                    LrReduce(m);
                    return;

                case SyntaxKind.CatalogKeyword when next == SyntaxKind.StringLiteralToken:
                    // CHK-01-05: always refused, before the next token is read.
                    EatToken();
                    Check(ParseErrorCode.CatalogCannotBeChanged, Trigger.LastShifted, EatToken());
                    LrReduce(m);
                    return;

                case SyntaxKind.SchemaKeyword when next == SyntaxKind.StringLiteralToken:
                    EatToken();
                    EatToken();
                    LrReduce(m);
                    return;

                case SyntaxKind.NamesKeyword:
                    {
                        EatToken();
                        int encoding = LrMark();
                        if (_cur is SyntaxKind.StringLiteralToken or SyntaxKind.DefaultKeyword)
                        {
                            EatToken();
                        }

                        LrReduce(encoding);     // opt_encoding, also when empty
                        LrReduce(m);
                        return;
                    }

                case SyntaxKind.RoleKeyword when next == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(next):
                    EatToken();
                    EatToken();
                    LrReduce(m);
                    return;

                case SyntaxKind.XmlKeyword when next == SyntaxKind.OptionKeyword:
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

                    LrReduce(m);
                    return;
            }
        }

        // generic_set, and var_name FROM CURRENT.
        ParseVarName();
        if (_cur is SyntaxKind.ToKeyword or SyntaxKind.EqualsToken)
        {
            EatToken();
            if (_cur is SyntaxKind.NullKeyword or SyntaxKind.DefaultKeyword)
            {
                EatToken();
            }
            else
            {
                int list = LrMark();
                ParseVarValue();
                LrReduce(list);
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    ParseVarValue();
                    LrReduce(list);
                }
            }
        }
        else if (_cur == SyntaxKind.FromKeyword)
        {
            EatToken();
            Expect(SyntaxKind.CurrentKeyword);
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: var_name. A setting's name, possibly qualified.</summary>
    private void ParseVarName()
    {
        int m = LrMark();
        ExpectColId();
        while (_cur == SyntaxKind.DotToken)
        {
            EatToken();
            ExpectColId();
            LrReduce(m);
        }
    }

    /// <summary>
    /// gram.y: var_value, opt_boolean_or_string, NonReservedWord_or_Sconst, NumericOnly, SignedIconst. A word, a
    /// string or a number with an optional sign (DP-01-14).
    /// </summary>
    private void ParseVarValue()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.TrueKeyword:
            case SyntaxKind.FalseKeyword:
            case SyntaxKind.OnKeyword:
            case SyntaxKind.StringLiteralToken:
            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
                EatToken();
                break;

            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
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
                break;

            default:
                if (ParserKinds.IsNonReservedWord(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                break;
        }
    }

    private static bool BeginsVarValue(SyntaxKind kind) =>
        kind is SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.OnKeyword or SyntaxKind.StringLiteralToken
            or SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken
        || ParserKinds.IsNonReservedWord(kind);

    /// <summary>
    /// gram.y: zone_value. A name, a number, an interval, DEFAULT or LOCAL. An interval's fields are checked when
    /// they are complete: before the next token if they end in a word that ends them (DP-01-15, CHK-01-06).
    /// </summary>
    private void ParseZoneValue()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.StringLiteralToken:
            case SyntaxKind.IdentifierToken:
            case SyntaxKind.DefaultKeyword:
            case SyntaxKind.LocalKeyword:
                EatToken();
                break;

            case SyntaxKind.IntervalKeyword:
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    EatToken();
                    Expect(SyntaxKind.IntegerLiteralToken);
                    Expect(SyntaxKind.CloseParenToken);
                    Expect(SyntaxKind.StringLiteralToken);
                }
                else
                {
                    Expect(SyntaxKind.StringLiteralToken);
                    int fields = _pos;
                    ParseOptInterval(out IntervalFields zone, out bool closed);
                    if (zone == IntervalFields.Other)
                    {
                        Check(ParseErrorCode.TimeZoneInterval, closed ? Trigger.LastShifted : Trigger.Lookahead, fields);
                    }
                }

                LrReduce(m);
                break;

            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
                ParseVarValue();
                break;

            default:
                SyntaxError();
                break;
        }
    }

    /// <summary>
    /// gram.y: VariableResetStmt, reset_rest, generic_reset, VariableShowStmt. TIME, TRANSACTION and SESSION begin
    /// their word sequences only before the next word of the sequence (DP-01-17).
    /// </summary>
    private void ParseResetOrShowStmt()
    {
        int m = LrMark();
        bool reset = _cur == SyntaxKind.ResetKeyword;
        EatToken();
        int rest = LrMark();
        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.TimeKeyword && next == SyntaxKind.ZoneKeyword)
        {
            EatToken();
            EatToken();
        }
        else if (_cur == SyntaxKind.TransactionKeyword && next == SyntaxKind.IsolationKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.LevelKeyword);
        }
        else if (_cur == SyntaxKind.SessionKeyword && next == SyntaxKind.AuthorizationKeyword)
        {
            EatToken();
            EatToken();
        }
        else if (_cur == SyntaxKind.AllKeyword)
        {
            EatToken();
        }
        else
        {
            ParseVarName();
        }

        if (reset)
        {
            LrReduce(rest);     // reset_rest; SHOW has no such nonterminal
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: ExplainStmt, ExplainableStmt, opt_verbose. A parenthesis after EXPLAIN begins the options unless a
    /// select begins inside it (DP-01-27).
    /// </summary>
    private void ParseExplainStmt()
    {
        int m = LrMark();
        EatToken();
        if (_cur is SyntaxKind.AnalyzeKeyword or SyntaxKind.AnalyseKeyword)
        {
            EatToken();
            int verbose = LrMark();
            TryEat(SyntaxKind.VerboseKeyword);
            LrReduce(verbose);
        }
        else if (_cur == SyntaxKind.VerboseKeyword)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            SyntaxKind inside = Peek();
            if (!(inside is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa or SyntaxKind.OpenParenToken
                || (inside == SyntaxKind.ValuesKeyword && PeekSecond() == SyntaxKind.OpenParenToken)))
            {
                EatToken();
                ParseUtilityOptionList();
                Expect(SyntaxKind.CloseParenToken);
            }
        }

        // ExplainableStmt
        int statement = LrMark();
        switch (_cur)
        {
            case SyntaxKind.SelectKeyword:
            case SyntaxKind.ValuesKeyword:
            case SyntaxKind.TableKeyword:
            case SyntaxKind.OpenParenToken:
            case SyntaxKind.WithKeyword:
            case ParserKinds.WithLa:
                ParseSelectStmt(dataModificationAllowed: true);
                break;
            case SyntaxKind.InsertKeyword:
            case SyntaxKind.UpdateKeyword:
            case SyntaxKind.DeleteKeyword:
            case SyntaxKind.MergeKeyword:
                LrReduce(statement);    // opt_with_clause: EMPTY
                ParseDataModification(statement);
                break;
            case SyntaxKind.ExecuteKeyword:
                ParseExecuteStmt();
                break;
            case SyntaxKind.DeclareKeyword:
                ParseDeclareCursorStmt();
                break;
            case SyntaxKind.RefreshKeyword:
                ParseRefreshMatViewStmt();
                break;
            case SyntaxKind.CreateKeyword:
                ParseCreateStmt(CreateContext.Explain);
                break;
            default:
                SyntaxErrorAfterEmptyRule();        // opt_with_clause
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: utility_option_list, utility_option_elem, utility_option_name, utility_option_arg. The options in
    /// parentheses of EXPLAIN, CHECKPOINT and others; an option's value is optional (DP-01-19).
    /// </summary>
    private void ParseUtilityOptionList()
    {
        int m = LrMark();
        while (true)
        {
            int element = LrMark();
            if (_cur is SyntaxKind.AnalyzeKeyword or SyntaxKind.AnalyseKeyword or ParserKinds.FormatLa || ParserKinds.IsNonReservedWord(_cur))
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(element);      // utility_option_name
            int argument = LrMark();
            if (BeginsVarValue(_cur))
            {
                ParseVarValue();
            }

            LrReduce(argument);     // utility_option_arg, also when empty
            LrReduce(element);
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>gram.y: ExecuteStmt (EXECUTE name execute_param_clause), execute_param_clause.</summary>
    private void ParseExecuteStmt()
    {
        int m = LrMark();
        EatToken();
        ExpectColId();
        int parameters = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(parameters);
        LrReduce(m);
    }

    /// <summary>gram.y: PrepareStmt, prep_type_clause, type_list, PreparableStmt.</summary>
    private void ParsePrepareStmt()
    {
        int m = LrMark();
        EatToken();
        ExpectColId();
        int types = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            int list = LrMark();
            ParseTypename(out _);
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseTypename(out _);
                LrReduce(list);
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(types);
        Expect(SyntaxKind.AsKeyword);
        if (IsDataModification(_cur))
        {
            int statement = LrMark();
            LrReduce(statement);    // opt_with_clause: EMPTY
            ParseDataModification(statement);
        }
        else
        {
            ParseSelectStmt(dataModificationAllowed: true);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: DeallocateStmt, ClosePortalStmt, ListenStmt, UnlistenStmt, NotifyStmt, notify_payload, LoadStmt,
    /// file_name, CheckPointStmt, opt_utility_option_list, DiscardStmt. The statements of a keyword and a name.
    /// </summary>
    private void ParseSmallUtilityStmt()
    {
        int m = LrMark();
        SyntaxKind keyword = _cur;
        EatToken();
        switch (keyword)
        {
            case SyntaxKind.DeallocateKeyword:
                // PREPARE is the keyword only before a name or ALL; otherwise it is the statement's name.
                if (_cur == SyntaxKind.PrepareKeyword && (Peek() == SyntaxKind.AllKeyword || ParserKinds.IsColId(Peek())))
                {
                    EatToken();
                }

                if (_cur == SyntaxKind.AllKeyword)
                {
                    EatToken();
                }
                else
                {
                    ExpectColId();
                }

                break;

            case SyntaxKind.CloseKeyword:
                if (_cur == SyntaxKind.AllKeyword)
                {
                    EatToken();
                }
                else
                {
                    ExpectColId();
                }

                break;

            case SyntaxKind.ListenKeyword:
                ExpectColId();
                break;

            case SyntaxKind.UnlistenKeyword:
                if (_cur == SyntaxKind.AsteriskToken)
                {
                    EatToken();
                }
                else
                {
                    ExpectColId();
                }

                break;

            case SyntaxKind.NotifyKeyword:
                {
                    ExpectColId();
                    int payload = LrMark();
                    if (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        Expect(SyntaxKind.StringLiteralToken);
                    }

                    LrReduce(payload);
                    break;
                }

            case SyntaxKind.LoadKeyword:
                Expect(SyntaxKind.StringLiteralToken);
                break;

            case SyntaxKind.CheckpointKeyword:
                {
                    int options = LrMark();
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                        ParseUtilityOptionList();
                        Expect(SyntaxKind.CloseParenToken);
                    }

                    LrReduce(options);
                    break;
                }

            default:
                // DISCARD ALL | TEMP | TEMPORARY | PLANS | SEQUENCES
                if (_cur is SyntaxKind.AllKeyword or SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword or SyntaxKind.PlansKeyword or SyntaxKind.SequencesKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                break;
        }

        LrReduce(m);
    }
}
