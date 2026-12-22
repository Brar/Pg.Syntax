using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// GRANT, REVOKE and ALTER DEFAULT PRIVILEGES (docs/grammar-spec/chunk-06.md, DP-06-17 to DP-06-21, DP-06-23;
/// chunk-07.md, DP-07-01 to DP-07-06).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: GrantStmt, GrantRoleStmt, opt_grant_grant_option, grant_role_opt_list, grant_role_opt,
    /// grant_role_opt_value. Privileges on objects and roles granted to roles begin alike; ON or TO after the
    /// list tells them apart (DP-06-18, DP-07-03, DP-07-04).
    /// </summary>
    /// <param name="schemaElement">Whether the statement is an element of CREATE SCHEMA, where roles cannot be granted.</param>
    private void ParseGrantStmt(bool schemaElement = false)
    {
        int m = LrMark();
        EatToken();
        bool list = ParsePrivileges();
        if (_cur == SyntaxKind.OnKeyword)
        {
            EatToken();
            ParsePrivilegeTarget();
            Expect(SyntaxKind.ToKeyword);
            ParseGranteeList();
            ParseOptGrantGrantOption();
            ParseOptGrantedBy();
        }
        else if (list && !schemaElement && _cur == SyntaxKind.ToKeyword)
        {
            EatToken();
            ParseRoleList();
            if (_cur == SyntaxKind.WithKeyword)
            {
                EatToken();
                int options = LrMark();
                while (true)
                {
                    int option = LrMark();
                    ExpectColLabel();
                    if (_cur is SyntaxKind.OptionKeyword or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    LrReduce(option);
                    LrReduce(options);
                    if (_cur != SyntaxKind.CommaToken)
                    {
                        break;
                    }

                    EatToken();
                }
            }

            ParseOptGrantedBy();
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RevokeStmt, RevokeRoleStmt. GRANT OPTION FOR belongs to privileges on objects; a name before OPTION
    /// FOR is a role's option (DP-06-19, DP-07-02).
    /// </summary>
    private void ParseRevokeStmt()
    {
        int m = LrMark();
        EatToken();
        bool list;
        if (_cur == SyntaxKind.GrantKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OptionKeyword);
            Expect(SyntaxKind.ForKeyword);
            ParsePrivileges();
            list = false;
        }
        else if (ParserKinds.IsColId(_cur) && Peek() == SyntaxKind.OptionKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.ForKeyword);
            ParsePrivilegeList();
            Expect(SyntaxKind.FromKeyword);
            ParseRoleList();
            ParseOptGrantedBy();
            ParseOptDropBehavior();
            LrReduce(m);
            return;
        }
        else
        {
            list = ParsePrivileges();
        }

        if (_cur == SyntaxKind.OnKeyword)
        {
            EatToken();
            ParsePrivilegeTarget();
            Expect(SyntaxKind.FromKeyword);
            ParseGranteeList();
        }
        else if (list && _cur == SyntaxKind.FromKeyword)
        {
            EatToken();
            ParseRoleList();
        }
        else
        {
            SyntaxError();
            return;
        }

        ParseOptGrantedBy();
        ParseOptDropBehavior();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: privileges. ALL with optional PRIVILEGES and columns, or a list. Returns whether it is a list:
    /// only a list can be roles (DP-06-17).
    /// </summary>
    private bool ParsePrivileges()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.AllKeyword)
        {
            ParsePrivilegeList();
            return true;
        }

        EatToken();
        TryEat(SyntaxKind.PrivilegesKeyword);
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();        // columnList has the shape of name_list
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
        return false;
    }

    /// <summary>
    /// gram.y: privilege_list, privilege. ALTER is the privilege ALTER SYSTEM only before SYSTEM; otherwise it
    /// is a name like any other.
    /// </summary>
    private void ParsePrivilegeList()
    {
        int list = LrMark();
        while (true)
        {
            int item = LrMark();
            if (_cur == SyntaxKind.AlterKeyword && Peek() == SyntaxKind.SystemKeyword)
            {
                EatToken();
                EatToken();
            }
            else if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.ReferencesKeyword or SyntaxKind.CreateKeyword || ParserKinds.IsColId(_cur))
            {
                EatToken();
                ParseOptColumnList();
            }
            else
            {
                SyntaxError();
                return;
            }

            LrReduce(item);
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>
    /// gram.y: privilege_target, parameter_name_list, parameter_name, NumericOnly_list. The objects of a GRANT.
    /// The unreserved words for a kind of object are that only before what can begin their list; otherwise the
    /// word is a table's name (DP-06-20, DP-06-21).
    /// </summary>
    private void ParsePrivilegeTarget()
    {
        int m = LrMark();
        SyntaxKind next = Peek();
        switch (_cur)
        {
            case SyntaxKind.TableKeyword:
            case SyntaxKind.SequenceKeyword when ParserKinds.IsColId(next):
                EatToken();
                ParseQualifiedNameList();
                break;

            case SyntaxKind.ForeignKeyword:
                EatToken();
                if (_cur == SyntaxKind.DataKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.WrapperKeyword);
                }
                else
                {
                    Expect(SyntaxKind.ServerKeyword);
                }

                ParseNameList();
                break;

            case SyntaxKind.AllKeyword:
                EatToken();
                if (_cur is SyntaxKind.TablesKeyword or SyntaxKind.SequencesKeyword or SyntaxKind.FunctionsKeyword or SyntaxKind.ProceduresKeyword
                    or SyntaxKind.RoutinesKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                Expect(SyntaxKind.InKeyword);
                Expect(SyntaxKind.SchemaKeyword);
                ParseNameList();
                break;

            case SyntaxKind.FunctionKeyword or SyntaxKind.ProcedureKeyword or SyntaxKind.RoutineKeyword
                when ParserKinds.IsColId(next) || ParserKinds.IsTypeFunctionName(next):
                EatToken();
                ParseFunctionWithArgtypesList();
                break;

            case SyntaxKind.DatabaseKeyword or SyntaxKind.LanguageKeyword or SyntaxKind.SchemaKeyword or SyntaxKind.TablespaceKeyword
                when ParserKinds.IsColId(next):
                EatToken();
                ParseNameList();
                break;

            case SyntaxKind.DomainKeyword or SyntaxKind.TypeKeyword when ParserKinds.IsColId(next):
                EatToken();
                ParseAnyNameList();
                break;

            case SyntaxKind.LargeKeyword when next == SyntaxKind.ObjectKeyword:
                {
                    EatToken();
                    EatToken();
                    int list = LrMark();
                    ParseNumericOnly();
                    LrReduce(list);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        ParseNumericOnly();
                        LrReduce(list);
                    }

                    break;
                }

            case SyntaxKind.ParameterKeyword when ParserKinds.IsColId(next):
                {
                    EatToken();
                    int list = LrMark();
                    ParseVarName();         // parameter_name has the shape of var_name
                    LrReduce(list);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        ParseVarName();
                        LrReduce(list);
                    }

                    break;
                }

            default:
                ParseQualifiedNameList();
                break;
        }

        LrReduce(m);
    }

    /// <summary>gram.y: function_with_argtypes_list.</summary>
    private void ParseFunctionWithArgtypesList()
    {
        int list = LrMark();
        ParseFunctionWithArgtypes();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseFunctionWithArgtypes();
            LrReduce(list);
        }
    }

    /// <summary>gram.y: grantee_list, grantee. Roles, each with an optional GROUP before it.</summary>
    private void ParseGranteeList()
    {
        int list = LrMark();
        while (true)
        {
            int grantee = LrMark();
            TryEat(SyntaxKind.GroupKeyword);
            ParseRoleSpec();
            LrReduce(grantee);
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>gram.y: opt_grant_grant_option. <c>WITH GRANT OPTION</c>, or nothing.</summary>
    private void ParseOptGrantGrantOption()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            Expect(SyntaxKind.GrantKeyword);
            Expect(SyntaxKind.OptionKeyword);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_granted_by. <c>GRANTED BY role</c>, or nothing.</summary>
    private void ParseOptGrantedBy()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.GrantedKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            ParseRoleSpec();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterDefaultPrivilegesStmt, DefACLOptionList, DefACLOption, DefACLAction,
    /// defacl_privilege_target. The current token is DEFAULT. The action grants or revokes privileges on a kind
    /// of object, without GRANTED BY (DP-07-05, DP-07-06).
    /// </summary>
    private void ParseAlterDefaultPrivilegesStmt(int m)
    {
        EatToken();
        Expect(SyntaxKind.PrivilegesKeyword);
        int list = LrMark();
        LrReduce(list, Trigger.LastShifted);    // DefACLOptionList: EMPTY, which bison pushes before it reads on
        while (_cur is SyntaxKind.InKeyword or SyntaxKind.ForKeyword)
        {
            int option = LrMark();
            if (_cur == SyntaxKind.InKeyword)
            {
                EatToken();
                Expect(SyntaxKind.SchemaKeyword);
                ParseNameList();
            }
            else
            {
                EatToken();
                if (_cur is SyntaxKind.RoleKeyword or SyntaxKind.UserKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                ParseRoleList();
            }

            LrReduce(option);
            LrReduce(list);
        }

        int action = LrMark();
        bool grant = _cur == SyntaxKind.GrantKeyword;
        if (!grant && _cur != SyntaxKind.RevokeKeyword)
        {
            SyntaxError();
            return;
        }

        EatToken();
        if (!grant && _cur == SyntaxKind.GrantKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OptionKeyword);
            Expect(SyntaxKind.ForKeyword);
        }

        ParsePrivileges();
        Expect(SyntaxKind.OnKeyword);
        if (_cur == SyntaxKind.LargeKeyword)
        {
            int target = LrMark();
            EatToken();
            Expect(SyntaxKind.ObjectsKeyword);
            LrReduce(target);
        }
        else if (_cur is SyntaxKind.TablesKeyword or SyntaxKind.FunctionsKeyword or SyntaxKind.RoutinesKeyword or SyntaxKind.SequencesKeyword
            or SyntaxKind.TypesKeyword or SyntaxKind.SchemasKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        Expect(grant ? SyntaxKind.ToKeyword : SyntaxKind.FromKeyword);
        ParseGranteeList();
        if (grant)
        {
            ParseOptGrantGrantOption();
        }
        else
        {
            ParseOptDropBehavior();
        }

        LrReduce(action);
        LrReduce(m);
    }
}
