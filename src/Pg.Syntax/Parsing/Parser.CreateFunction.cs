using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// CREATE FUNCTION and PROCEDURE with their options and SQL bodies, and ALTER FUNCTION, PROCEDURE and ROUTINE
/// (docs/grammar-spec/chunk-07.md, DP-07-11, DP-07-12, DP-07-17, DP-07-19 to DP-07-22, DP-07-27, DP-07-31,
/// CHK-07-03).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: CreateFunctionStmt, func_args_with_defaults, func_args_with_defaults_list, func_arg_with_default,
    /// func_return, table_func_column_list, table_func_column, opt_createfunc_opt_list, createfunc_opt_list.
    /// CREATE and opt_or_replace are done; the current token is FUNCTION or PROCEDURE. RETURNS after the
    /// parameters is the result unless NULL follows it: then it is the option RETURNS NULL ON NULL INPUT
    /// (DP-07-11).
    /// </summary>
    private void ParseCreateFunctionStmt(int m)
    {
        bool function = _cur == SyntaxKind.FunctionKeyword;
        EatToken();
        ParseFuncName();
        int arguments = LrMark();
        Expect(SyntaxKind.OpenParenToken);
        int firstOutput = -1;
        if (_cur != SyntaxKind.CloseParenToken)
        {
            int list = LrMark();
            while (true)
            {
                int item = LrMark();
                FuncArg argument = ParseFuncArg();
                if (argument.Mode == ArgMode.Output && firstOutput < 0)
                {
                    firstOutput = argument.First;
                }

                if (_cur is SyntaxKind.DefaultKeyword or SyntaxKind.EqualsToken)
                {
                    EatToken();
                    ParseExpr(0, ExprFlags.None);
                }

                LrReduce(item);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(arguments);
        bool table = false;
        if (function && _cur == SyntaxKind.ReturnsKeyword && Peek() != SyntaxKind.NullKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.TableKeyword)
            {
                // RETURNS TABLE ( name type, ... ): a column's name is a type_function_name (DP-07-27).
                table = true;
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                int list = LrMark();
                while (true)
                {
                    int column = LrMark();
                    if (ParserKinds.IsTypeFunctionName(_cur))
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    ParseFuncType();
                    LrReduce(column);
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
                ParseFuncType();
            }
        }

        int options = LrMark();
        while (TryParseFuncOptItem(create: true))
        {
            LrReduce(options);
        }

        LrReduce(options);          // opt_createfunc_opt_list, also when empty
        bool closed = ParseOptRoutineBody();
        if (table && firstOutput >= 0)
        {
            // mergeTableFuncParameters, when the statement is complete: after END bison does not read on.
            Check(ParseErrorCode.TableFunctionOutArguments, closed ? Trigger.LastShifted : Trigger.Lookahead, firstOutput);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: common_func_opt_item, createfunc_opt_item, func_as, transform_type_list, FunctionSetResetClause.
    /// One option of a function, if the current token begins one. The first token commits: what must follow it is
    /// checked inside the option (DP-07-19).
    /// </summary>
    /// <param name="create">Whether the options of CREATE are allowed; ALTER has the common ones only.</param>
    private bool TryParseFuncOptItem(bool create)
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.CalledKeyword:
                EatToken();
                Expect(SyntaxKind.OnKeyword);
                Expect(SyntaxKind.NullKeyword);
                Expect(SyntaxKind.InputKeyword);
                break;

            case SyntaxKind.ReturnsKeyword:
                EatToken();
                Expect(SyntaxKind.NullKeyword);
                Expect(SyntaxKind.OnKeyword);
                Expect(SyntaxKind.NullKeyword);
                Expect(SyntaxKind.InputKeyword);
                break;

            case SyntaxKind.StrictKeyword:
            case SyntaxKind.ImmutableKeyword:
            case SyntaxKind.StableKeyword:
            case SyntaxKind.VolatileKeyword:
            case SyntaxKind.LeakproofKeyword:
                EatToken();
                break;

            case SyntaxKind.ExternalKeyword:
            case SyntaxKind.SecurityKeyword:
                if (_cur == SyntaxKind.ExternalKeyword)
                {
                    EatToken();
                }

                Expect(SyntaxKind.SecurityKeyword);
                if (_cur is SyntaxKind.DefinerKeyword or SyntaxKind.InvokerKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                break;

            case SyntaxKind.NotKeyword:
                EatToken();
                Expect(SyntaxKind.LeakproofKeyword);
                break;

            case SyntaxKind.CostKeyword:
            case SyntaxKind.RowsKeyword:
                EatToken();
                ParseNumericOnly();
                break;

            case SyntaxKind.SupportKeyword:
                EatToken();
                ParseAnyName();
                break;

            case SyntaxKind.SetKeyword:
                EatToken();
                ParseSetRest(transactionModes: false);
                break;

            case SyntaxKind.ResetKeyword:
                ParseResetOrShowStmt();
                break;

            case SyntaxKind.ParallelKeyword:
                EatToken();
                ExpectColId();
                break;

            case SyntaxKind.AsKeyword when create:
                {
                    EatToken();
                    int body = LrMark();
                    Expect(SyntaxKind.StringLiteralToken);
                    if (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        Expect(SyntaxKind.StringLiteralToken);
                        LrReduce(body);
                    }

                    break;
                }

            case SyntaxKind.LanguageKeyword when create:
                EatToken();
                if (_cur == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                break;

            case SyntaxKind.TransformKeyword when create:
                {
                    EatToken();
                    int list = LrMark();
                    while (true)
                    {
                        Expect(SyntaxKind.ForKeyword);
                        Expect(SyntaxKind.TypeKeyword);
                        ParseTypename();
                        LrReduce(list);
                        if (_cur != SyntaxKind.CommaToken)
                        {
                            break;
                        }

                        EatToken();
                    }

                    break;
                }

            case SyntaxKind.WindowKeyword when create:
                EatToken();
                break;

            default:
                return false;
        }

        LrReduce(m);
        return true;
    }

    /// <summary>
    /// gram.y: opt_routine_body, ReturnStmt, routine_body_stmt_list, routine_body_stmt. The SQL body of a
    /// function: RETURN with an expression, or statements between BEGIN ATOMIC and END, each followed by a
    /// semicolon. The legacy BEGIN and END are no statements there (DP-07-20). Returns whether the body ends in
    /// END, after which bison completes it without reading on.
    /// </summary>
    private bool ParseOptRoutineBody()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.ReturnKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
            LrReduce(m);
            return false;
        }

        if (_cur != SyntaxKind.BeginKeyword)
        {
            LrReduce(m);            // opt_routine_body: EMPTY
            return false;
        }

        if (!EnterRecursion())
        {
            return false;
        }

        EatToken();
        Expect(SyntaxKind.AtomicKeyword);
        int list = LrMark();
        LrReduce(list, Trigger.LastShifted);    // routine_body_stmt_list: EMPTY, which bison pushes before it reads on
        while (_cur != SyntaxKind.EndKeyword && !_stopped)
        {
            if (_cur == SyntaxKind.BeginKeyword)
            {
                SyntaxErrorAfterEmptyRule();        // opt_with_clause
                break;
            }

            if (_cur == SyntaxKind.ReturnKeyword)
            {
                int statement = LrMark();
                EatToken();
                ParseExpr(0, ExprFlags.None);
                LrReduce(statement);
            }
            else
            {
                ParseToplevelStmt();
            }

            Expect(SyntaxKind.SemicolonToken);
            LrReduce(list);
        }

        Expect(SyntaxKind.EndKeyword);
        LrReduce(m);
        LeaveRecursion();
        return true;
    }

    /// <summary>
    /// gram.y: AlterFunctionStmt, alterfunc_opt_list, opt_restrict. The current token is FUNCTION, PROCEDURE or
    /// ROUTINE. Other statements share the beginning up to the signature; SET SCHEMA is the other statement only
    /// before a name (DP-07-21, DP-07-22).
    /// </summary>
    private void ParseAlterFunctionStmt(int m)
    {
        EatToken();
        ParseFunctionWithArgtypes();
        if (_stopped)
        {
            return;
        }

        if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword or SyntaxKind.NoKeyword or SyntaxKind.DependsKeyword
            || (_cur == SyntaxKind.SetKeyword && Peek() == SyntaxKind.SchemaKeyword && ParserKinds.IsColId(PeekSecond())))
        {
            if (_cur is SyntaxKind.NoKeyword or SyntaxKind.DependsKeyword)
            {
                ParseDependsOnExtension();
            }
            else
            {
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
            }

            LrReduce(m);
            return;
        }

        int list = LrMark();
        if (!TryParseFuncOptItem(create: false))
        {
            SyntaxErrorAfterEmptyRule();            // opt_no, before DEPENDS ON EXTENSION
            return;
        }

        LrReduce(list);
        while (TryParseFuncOptItem(create: false))
        {
            LrReduce(list);
        }

        ParseOptKeyword(SyntaxKind.RestrictKeyword);
        LrReduce(m);
    }
}
