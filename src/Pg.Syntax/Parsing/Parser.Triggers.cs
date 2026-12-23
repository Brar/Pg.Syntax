using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Triggers, event triggers, assertions, rules and policies (docs/grammar-spec/chunk-05.md, DP-05-09 to DP-05-20,
/// CHK-05-01 to CHK-05-10; chunk-09.md, DP-09-15 to DP-09-17).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: CreateTrigStmt, TriggerActionTime, TriggerReferencing, TriggerTransitions, TriggerTransition,
    /// TransitionOldOrNew, TransitionRowOrTable, TransitionRelName, TriggerForSpec, TriggerForOptEach,
    /// TriggerForType, OptConstrFromTable. The current token is TRIGGER or CONSTRAINT. A constraint trigger is
    /// AFTER and FOR EACH ROW, and its marks and OR REPLACE are checked right after the closing parenthesis
    /// (DP-05-14, DP-05-15, CHK-05-02 to CHK-05-05).
    /// </summary>
    /// <param name="create">The CREATE token.</param>
    /// <param name="orReplace">Whether OR REPLACE is written.</param>
    private void ParseCreateTrigStmt(int m, int create, bool orReplace)
    {
        bool constraint = _cur == SyntaxKind.ConstraintKeyword;
        EatToken();
        ConstraintMarks marks = ConstraintMarks.None;
        int firstMark = -1;
        if (constraint)
        {
            Expect(SyntaxKind.TriggerKeyword);
            ExpectColId();
            Expect(SyntaxKind.AfterKeyword);
            ParseTriggerEvents();
            Expect(SyntaxKind.OnKeyword);
            ParseQualifiedName();
            int from = LrMark();
            if (_cur == SyntaxKind.FromKeyword)
            {
                EatToken();
                ParseQualifiedName();
            }

            LrReduce(from);         // OptConstrFromTable, also when empty
            marks = ParseConstraintAttributeSpec(Trigger.Lookahead, out firstMark);
            Expect(SyntaxKind.ForKeyword);
            Expect(SyntaxKind.EachKeyword);
            Expect(SyntaxKind.RowKeyword);
        }
        else
        {
            ExpectColId();
            int time = LrMark();
            if (_cur is SyntaxKind.BeforeKeyword or SyntaxKind.AfterKeyword)
            {
                EatToken();
            }
            else
            {
                Expect(SyntaxKind.InsteadKeyword);
                Expect(SyntaxKind.OfKeyword);
                LrReduce(time);
            }

            ParseTriggerEvents();
            Expect(SyntaxKind.OnKeyword);
            ParseQualifiedName();
            int referencing = LrMark();
            if (_cur == SyntaxKind.ReferencingKeyword)
            {
                EatToken();
                int transitions = LrMark();
                do
                {
                    // (NEW | OLD) (TABLE | ROW) [AS] name, where the name can be NEW or OLD too.
                    int transition = LrMark();
                    if (_cur is SyntaxKind.NewKeyword or SyntaxKind.OldKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    if (_cur is SyntaxKind.TableKeyword or SyntaxKind.RowKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    ParseOptKeyword(SyntaxKind.AsKeyword);
                    ExpectColId();
                    LrReduce(transition);
                    LrReduce(transitions);
                }
                while (_cur is SyntaxKind.NewKeyword or SyntaxKind.OldKeyword);
            }

            LrReduce(referencing);  // TriggerReferencing, also when empty
            int spec = LrMark();
            if (_cur == SyntaxKind.ForKeyword)
            {
                EatToken();
                ParseOptKeyword(SyntaxKind.EachKeyword);
                if (_cur is SyntaxKind.RowKeyword or SyntaxKind.StatementKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }
            }

            LrReduce(spec);         // TriggerForSpec, also when empty
        }

        int when = LrMark();
        if (_cur == SyntaxKind.WhenKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(when);             // TriggerWhen, also when empty
        ParseExecuteFunction();
        Expect(SyntaxKind.OpenParenToken);
        ParseTriggerFuncArgs();
        Expect(SyntaxKind.CloseParenToken);
        if (constraint && !_stopped)
        {
            string? refused = (marks & ConstraintMarks.NotValid) != 0 ? "NOT VALID"
                : (marks & ConstraintMarks.NoInherit) != 0 ? "NO INHERIT"
                : (marks & ConstraintMarks.NotEnforced) != 0 ? "NOT ENFORCED"
                : null;
            if (refused is not null)
            {
                Check(ParseErrorCode.ConstraintTriggerMarked, Trigger.LastShifted, firstMark, refused);
            }
            else if (orReplace)
            {
                Check(ParseErrorCode.OrReplaceConstraintTrigger, Trigger.LastShifted, create);
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: <c>EXECUTE FUNCTION_or_PROCEDURE func_name</c>, as triggers and event triggers end.</summary>
    private void ParseExecuteFunction()
    {
        Expect(SyntaxKind.ExecuteKeyword);
        if (_cur is SyntaxKind.FunctionKeyword or SyntaxKind.ProcedureKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        ParseFuncName();
    }

    /// <summary>
    /// gram.y: TriggerEvents, TriggerOneEvent. Events joined by OR. An event that is there twice is refused where
    /// bison stands then: at the event itself, or for UPDATE at the token after it, which bison has read to see
    /// whether OF follows (DP-05-12, DP-05-13, CHK-05-07).
    /// </summary>
    private void ParseTriggerEvents()
    {
        int list = LrMark();
        int seen = 0;
        while (true)
        {
            int e = LrMark();
            int bit;
            Trigger trigger = Trigger.LastShifted;
            switch (_cur)
            {
                case SyntaxKind.InsertKeyword:
                    bit = 1;
                    EatToken();
                    break;
                case SyntaxKind.DeleteKeyword:
                    bit = 2;
                    EatToken();
                    break;
                case SyntaxKind.TruncateKeyword:
                    bit = 4;
                    EatToken();
                    break;
                case SyntaxKind.UpdateKeyword:
                    bit = 8;
                    trigger = Trigger.Lookahead;
                    EatToken();
                    if (_cur == SyntaxKind.OfKeyword)
                    {
                        EatToken();
                        ParseNameList();    // columnList has the shape of name_list
                    }

                    break;
                default:
                    SyntaxError();
                    return;
            }

            LrReduce(e);
            LrReduce(list);
            if ((seen & bit) != 0)
            {
                CheckNear(ParseErrorCode.DuplicateTriggerEvents, trigger);
            }

            seen |= bit;
            if (_cur != SyntaxKind.OrKeyword)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>
    /// gram.y: TriggerFuncArgs, TriggerFuncArg. Numbers, strings and labels separated by commas; the first may be
    /// missing (DP-05-16).
    /// </summary>
    private void ParseTriggerFuncArgs()
    {
        int list = LrMark();
        if (BeginsTriggerFuncArg(_cur))
        {
            EatToken();
        }
        else
        {
            LrReduce(list);         // TriggerFuncArgs: EMPTY
        }

        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            if (BeginsTriggerFuncArg(_cur))
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(list);
        }

        static bool BeginsTriggerFuncArg(SyntaxKind kind) =>
            kind is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken or SyntaxKind.StringLiteralToken || ParserKinds.IsColLabel(kind);
    }

    /// <summary>
    /// gram.y: CreateEventTrigStmt, event_trigger_when_list, event_trigger_when_item, event_trigger_value_list.
    /// The current token is EVENT. The event's name is any label (DP-05-19).
    /// </summary>
    private void ParseCreateEventTrigStmt(int m)
    {
        EatToken();
        Expect(SyntaxKind.TriggerKeyword);
        ExpectColId();
        Expect(SyntaxKind.OnKeyword);
        ExpectColLabel();
        if (_cur == SyntaxKind.WhenKeyword)
        {
            EatToken();
            int list = LrMark();
            while (true)
            {
                int item = LrMark();
                ExpectColId();
                Expect(SyntaxKind.InKeyword);
                Expect(SyntaxKind.OpenParenToken);
                int values = LrMark();
                Expect(SyntaxKind.StringLiteralToken);
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    Expect(SyntaxKind.StringLiteralToken);
                    LrReduce(values);
                }

                Expect(SyntaxKind.CloseParenToken);
                LrReduce(item);
                LrReduce(list);
                if (_cur != SyntaxKind.AndKeyword)
                {
                    break;
                }

                EatToken();
            }
        }

        ParseExecuteFunction();
        Expect(SyntaxKind.OpenParenToken);
        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateAssertionStmt. The current token is ASSERTION. The statement is always refused, when its
    /// marks end (DP-05-18, CHK-05-10).
    /// </summary>
    private void ParseCreateAssertionStmt(int m, int create)
    {
        EatToken();
        ParseAnyName();
        Expect(SyntaxKind.CheckKeyword);
        Expect(SyntaxKind.OpenParenToken);
        ParseExpr(0, ExprFlags.None);
        Expect(SyntaxKind.CloseParenToken);
        ParseConstraintAttributeSpec(Trigger.LastShifted, out _);
        Check(ParseErrorCode.AssertionNotImplemented, Trigger.Lookahead, create);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RuleStmt, event, opt_instead. The current token is RULE.
    /// </summary>
    private void ParseRuleStmt(int m)
    {
        EatToken();
        ExpectColId();
        Expect(SyntaxKind.AsKeyword);
        Expect(SyntaxKind.OnKeyword);
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.UpdateKeyword or SyntaxKind.DeleteKeyword or SyntaxKind.InsertKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        Expect(SyntaxKind.ToKeyword);
        ParseQualifiedName();
        ParseWhereClause();
        Expect(SyntaxKind.DoKeyword);
        int instead = LrMark();
        if (_cur is SyntaxKind.InsteadKeyword or SyntaxKind.AlsoKeyword)
        {
            EatToken();
        }

        LrReduce(instead);          // opt_instead, also when empty
        ParseRuleActionList();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RuleActionList, RuleActionMulti, RuleActionStmtOrEmpty. NOTHING, one action, or actions in
    /// parentheses separated by semicolons. A parenthesis can also begin a select: which it is shows after the
    /// first item, where a closing parenthesis after a select makes it a select in parentheses that goes on
    /// (DP-09-15, DP-09-17).
    /// </summary>
    private void ParseRuleActionList()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.NothingKeyword)
        {
            EatToken();
            return;
        }

        if (_cur != SyntaxKind.OpenParenToken)
        {
            ParseRuleActionStmt(out _);
            return;
        }

        if (!EnterRecursion())
        {
            return;
        }

        EatToken();
        int list = LrMark();
        bool isSelect = false;
        SelectInfo select = default;
        if (_cur is SyntaxKind.CloseParenToken or SyntaxKind.SemicolonToken)
        {
            LrReduce(list);         // RuleActionStmtOrEmpty: EMPTY
        }
        else
        {
            select = ParseRuleActionStmt(out isSelect);
        }

        if (isSelect && _cur == SyntaxKind.CloseParenToken)
        {
            EatToken();
            LrReduce(m);            // select_with_parens
            select.Parenthesized = true;
            ContinueSelect(m, m, select, null, -1);
            LeaveRecursion();
            return;
        }

        if (isSelect && select.Parenthesized && _cur != SyntaxKind.SemicolonToken)
        {
            SyntaxErrorAfterEmptyRule();    // opt_sort_clause: a select in parentheses that goes on
        }

        LrReduce(list);
        while (_cur == SyntaxKind.SemicolonToken)
        {
            EatToken();
            if (_cur is SyntaxKind.CloseParenToken or SyntaxKind.SemicolonToken)
            {
                LrReduce(LrMark());     // RuleActionStmtOrEmpty: EMPTY
            }
            else
            {
                ParseRuleActionStmt(out _);
            }

            LrReduce(list);
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: RuleActionStmt. A select, INSERT, UPDATE, DELETE or NOTIFY. After a WITH clause the statement can
    /// still be any of the first four, but not MERGE (DP-09-16). Returns the select's state.
    /// </summary>
    /// <param name="isSelect">Whether the action is a select.</param>
    private SelectInfo ParseRuleActionStmt(out bool isSelect)
    {
        isSelect = false;
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.InsertKeyword:
            case SyntaxKind.UpdateKeyword:
            case SyntaxKind.DeleteKeyword:
                LrReduce(m);        // opt_with_clause: EMPTY
                ParseDataModification(m);
                return default;

            case SyntaxKind.NotifyKeyword:
                ParseSmallUtilityStmt();
                return default;

            case SyntaxKind.WithKeyword:
            case ParserKinds.WithLa:
                {
                    int withToken = _pos;
                    WithClauseSyntax with = ParseWithClause();
                    if (_cur is SyntaxKind.InsertKeyword or SyntaxKind.UpdateKeyword or SyntaxKind.DeleteKeyword)
                    {
                        ParseDataModification(m);
                        return default;
                    }

                    if (_cur == SyntaxKind.MergeKeyword)
                    {
                        SyntaxError();
                        return default;
                    }

                    isSelect = true;
                    int clause = LrMark();
                    SelectInfo operand = ParseSelectOperand();
                    return ContinueSelect(m, clause, operand, with, withToken);
                }

            case SyntaxKind.SelectKeyword:
            case SyntaxKind.ValuesKeyword:
            case SyntaxKind.TableKeyword:
            case SyntaxKind.OpenParenToken:
                isSelect = true;
                return ParseSelectStmt();

            default:
                SyntaxErrorAfterEmptyRule();        // opt_with_clause
                return default;
        }
    }

    /// <summary>
    /// gram.y: CreatePolicyStmt, RowSecurityDefaultPermissive, RowSecurityDefaultForCmd, row_security_cmd,
    /// RowSecurityDefaultToRole. The current token is POLICY. The word after AS is an identifier, which is checked
    /// as soon as it is read (DP-05-10, CHK-05-01).
    /// </summary>
    private void ParseCreatePolicyStmt(int m)
    {
        EatToken();
        ExpectColId();
        Expect(SyntaxKind.OnKeyword);
        ParseQualifiedName();
        int q = LrMark();
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            int option = _pos;
            Expect(SyntaxKind.IdentifierToken);
            if (!_stopped && NameOf(option) is not ("permissive" or "restrictive"))
            {
                Check(ParseErrorCode.UnrecognizedRowSecurityOption, Trigger.LastShifted, option, NameOf(option));
            }
        }

        LrReduce(q);                // RowSecurityDefaultPermissive, also when empty
        q = LrMark();
        if (_cur == SyntaxKind.ForKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.SelectKeyword or SyntaxKind.InsertKeyword or SyntaxKind.UpdateKeyword
                or SyntaxKind.DeleteKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(q);                // RowSecurityDefaultForCmd, also when empty
        ParsePolicyTail();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RowSecurityDefaultToRole, RowSecurityOptionalToRole, RowSecurityOptionalExpr,
    /// RowSecurityOptionalWithCheck. <c>[TO roles] [USING (expr)] [WITH CHECK (expr)]</c>, in this order.
    /// </summary>
    private void ParsePolicyTail()
    {
        int q = LrMark();
        if (_cur == SyntaxKind.ToKeyword)
        {
            EatToken();
            ParseRoleList();
        }

        LrReduce(q);
        q = LrMark();
        if (_cur == SyntaxKind.UsingKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
        q = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            Expect(SyntaxKind.CheckKeyword);
            Expect(SyntaxKind.OpenParenToken);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
    }

    /// <summary>
    /// gram.y: AlterPolicyStmt, AlterEventTrigStmt, enable_trigger, and the RenameStmt, AlterOwnerStmt and
    /// AlterObjectDependsStmt of a policy, a rule, a trigger or an event trigger. The current token is POLICY,
    /// RULE, TRIGGER or EVENT. A policy with IF EXISTS can only be renamed (DP-05-09, DP-05-20).
    /// </summary>
    private void ParseAlterTriggerOrPolicy(int m)
    {
        SyntaxKind kind = _cur;
        EatToken();
        if (kind == SyntaxKind.EventKeyword)
        {
            Expect(SyntaxKind.TriggerKeyword);
            ExpectColId();
            if (_cur == SyntaxKind.EnableKeyword)
            {
                int enable = LrMark();
                EatToken();
                if (_cur is SyntaxKind.ReplicaKeyword or SyntaxKind.AlwaysKeyword)
                {
                    EatToken();
                    LrReduce(enable);
                }
            }
            else if (_cur == SyntaxKind.DisableKeyword)
            {
                EatToken();
            }
            else
            {
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
            }

            LrReduce(m);
            return;
        }

        bool ifExists = kind == SyntaxKind.PolicyKeyword && _cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.ExistsKeyword;
        if (ifExists)
        {
            EatToken();
            EatToken();
        }

        ExpectColId();
        Expect(SyntaxKind.OnKeyword);
        ParseQualifiedName();
        if (_stopped)
        {
            return;
        }

        if (_cur == SyntaxKind.RenameKeyword)
        {
            ParseRenameTo();
        }
        else if (kind == SyntaxKind.TriggerKeyword)
        {
            ParseDependsOnExtension();
        }
        else if (kind == SyntaxKind.PolicyKeyword && !ifExists)
        {
            ParsePolicyTail();
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);
    }
}
