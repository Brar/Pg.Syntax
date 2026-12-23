using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// CREATE and ALTER of roles, databases and tablespaces, and ALTER SYSTEM (docs/grammar-spec/chunk-01.md,
/// DP-01-05 to DP-01-07, DP-01-18, DP-01-21, DP-01-28, CHK-01-01, CHK-01-02; chunk-15.md, DP-15-03, CHK-15-01 to
/// CHK-15-04; chunk-10.md, DP-10-01, DP-10-02, DP-10-05; chunk-04.md, DP-04-19; chunk-08.md, DP-08-08).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: RoleId. A role's name where the role itself is named: PUBLIC and the keywords that stand for a
    /// role are refused (CHK-15-01 to CHK-15-04).
    /// </summary>
    /// <param name="trigger">Whether bison has read the next token when it turns the RoleSpec into a RoleId.</param>
    private void ParseRoleId(Trigger trigger)
    {
        int token = _pos;
        CheckRoleId(ParseRoleSpec(), token, trigger);
    }

    private void CheckRoleId(RoleKind kind, int token, Trigger trigger)
    {
        switch (kind)
        {
            case RoleKind.Public:
                Check(ParseErrorCode.RoleNameReserved, trigger, token, "public");
                break;
            case RoleKind.CurrentRole:
                Check(ParseErrorCode.RoleKeywordNotAllowed, trigger, token, "CURRENT_ROLE");
                break;
            case RoleKind.CurrentUser:
                Check(ParseErrorCode.RoleKeywordNotAllowed, trigger, token, "CURRENT_USER");
                break;
            case RoleKind.SessionUser:
                Check(ParseErrorCode.RoleKeywordNotAllowed, trigger, token, "SESSION_USER");
                break;
        }
    }

    /// <summary>
    /// gram.y: CreateRoleStmt, CreateUserStmt, CreateGroupStmt, OptRoleList. The current token is ROLE, USER or
    /// GROUP. The name is checked as soon as it is read (DP-01-05, DP-01-21).
    /// </summary>
    private void ParseCreateRoleStmt(int m)
    {
        EatToken();
        ParseRoleId(Trigger.LastShifted);
        ParseRoleOptions(create: true, ParseOptWith() ? Trigger.LastShifted : Trigger.Lookahead);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: OptRoleList, AlterOptRoleList, CreateOptRoleElem, AlterOptRoleElem. The options of a role, without
    /// separators. An identifier is an option by its value, and is checked as soon as it is read; so is
    /// UNENCRYPTED PASSWORD, which is always refused (CHK-01-01, CHK-01-02).
    /// </summary>
    /// <param name="create">Whether the options of CREATE are allowed: SYSID, ADMIN, ROLE and IN ROLE.</param>
    /// <param name="empty">Whether bison has read the next token when it begins the list: not after WITH.</param>
    private void ParseRoleOptions(bool create, Trigger empty)
    {
        int list = LrMark();
        LrReduce(list, empty);      // the list begins empty
        while (true)
        {
            int item = LrMark();
            switch (_cur)
            {
                case SyntaxKind.PasswordKeyword:
                    EatToken();
                    if (_cur is SyntaxKind.StringLiteralToken or SyntaxKind.NullKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    break;

                case SyntaxKind.EncryptedKeyword:
                    EatToken();
                    Expect(SyntaxKind.PasswordKeyword);
                    Expect(SyntaxKind.StringLiteralToken);
                    break;

                case SyntaxKind.UnencryptedKeyword:
                    {
                        int first = EatToken();
                        Expect(SyntaxKind.PasswordKeyword);
                        Expect(SyntaxKind.StringLiteralToken);
                        Check(ParseErrorCode.UnencryptedPassword, Trigger.LastShifted, first);
                        break;
                    }

                case SyntaxKind.InheritKeyword:
                    EatToken();
                    break;

                case SyntaxKind.ConnectionKeyword:
                    EatToken();
                    Expect(SyntaxKind.LimitKeyword);
                    ParseSignedIconst();
                    break;

                case SyntaxKind.ValidKeyword:
                    EatToken();
                    Expect(SyntaxKind.UntilKeyword);
                    Expect(SyntaxKind.StringLiteralToken);
                    break;

                case SyntaxKind.UserKeyword:
                    EatToken();
                    ParseRoleList();
                    break;

                case SyntaxKind.IdentifierToken:
                    {
                        int option = EatToken();
                        if (!_stopped && NameOf(option) is not ("superuser" or "nosuperuser" or "createrole" or "nocreaterole" or "replication"
                            or "noreplication" or "createdb" or "nocreatedb" or "login" or "nologin" or "bypassrls" or "nobypassrls" or "noinherit"))
                        {
                            Check(ParseErrorCode.UnrecognizedRoleOption, Trigger.LastShifted, option, NameOf(option));
                        }

                        break;
                    }

                case SyntaxKind.SysidKeyword when create:
                    EatToken();
                    Expect(SyntaxKind.IntegerLiteralToken);
                    break;

                case SyntaxKind.AdminKeyword or SyntaxKind.RoleKeyword when create:
                    EatToken();
                    ParseRoleList();
                    break;

                case SyntaxKind.InKeyword when create:
                    EatToken();
                    if (_cur is SyntaxKind.RoleKeyword or SyntaxKind.GroupKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    ParseRoleList();
                    break;

                default:
                    return;
            }

            LrReduce(item);
            LrReduce(list);
        }
    }

    /// <summary>
    /// gram.y: AlterRoleStmt, AlterRoleSetStmt, opt_in_database, AlterGroupStmt, add_drop, and the RenameStmt of a
    /// role. The current token is ROLE, USER or GROUP. After the role, the next token chooses the statement; a
    /// role that is renamed must be a plain name, which is checked once that token is read (DP-01-06, DP-01-07,
    /// DP-15-03).
    /// </summary>
    private void ParseAlterRoleStmt(int m)
    {
        bool group = _cur == SyntaxKind.GroupKeyword;
        EatToken();
        if (!group && _cur == SyntaxKind.AllKeyword)
        {
            EatToken();
            ParseOptInDatabase();
            ParseSetResetClause();
            LrReduce(m);
            return;
        }

        int role = _pos;
        RoleKind kind = ParseRoleSpec();
        if (_stopped)
        {
            return;
        }

        if (group && _cur is SyntaxKind.AddKeyword or SyntaxKind.DropKeyword)
        {
            EatToken();
            Expect(SyntaxKind.UserKeyword);
            ParseRoleList();
        }
        else if (group || _cur == SyntaxKind.RenameKeyword)
        {
            // RenameStmt: ALTER ROLE | USER | GROUP RoleId RENAME TO RoleId
            CheckRoleId(kind, role, Trigger.Lookahead);
            Expect(SyntaxKind.RenameKeyword);
            Expect(SyntaxKind.ToKeyword);
            ParseRoleId(Trigger.LastShifted);
        }
        else if (_cur is SyntaxKind.SetKeyword or SyntaxKind.ResetKeyword or SyntaxKind.InKeyword)
        {
            ParseOptInDatabase();
            ParseSetResetClause();
        }
        else
        {
            ParseRoleOptions(create: false, ParseOptWith() ? Trigger.LastShifted : Trigger.Lookahead);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_in_database. <c>IN DATABASE name</c>, or nothing.</summary>
    private void ParseOptInDatabase()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.InKeyword)
        {
            EatToken();
            Expect(SyntaxKind.DatabaseKeyword);
            ExpectColId();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: SetResetClause. SET with what follows SET in a statement of its own but for the scope, or RESET
    /// (DP-01-18).
    /// </summary>
    private void ParseSetResetClause()
    {
        if (_cur == SyntaxKind.SetKeyword)
        {
            int m = LrMark();
            EatToken();
            ParseSetRest(transactionModes: true);
            LrReduce(m);
        }
        else if (_cur == SyntaxKind.ResetKeyword)
        {
            ParseResetOrShowStmt();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: CreatedbStmt, CreateTableSpaceStmt, OptTableSpaceOwner. The current token is DATABASE or TABLESPACE
    /// (DP-04-19).
    /// </summary>
    private void ParseCreateDatabaseOrTablespace(int m)
    {
        bool database = _cur == SyntaxKind.DatabaseKeyword;
        EatToken();
        ExpectColId();
        if (database)
        {
            ParseOptWith();
            ParseCreatedbOptList();
        }
        else
        {
            int owner = LrMark();
            if (_cur == SyntaxKind.OwnerKeyword)
            {
                EatToken();
                ParseRoleSpec();
            }

            LrReduce(owner);        // OptTableSpaceOwner, also when empty
            Expect(SyntaxKind.LocationKeyword);
            Expect(SyntaxKind.StringLiteralToken);
            ParseOptReloptions();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: createdb_opt_list, createdb_opt_items, createdb_opt_item, createdb_opt_name, opt_equal. The options
    /// of a database, without separators. A name is an identifier or one of six keywords; a value is one token, or
    /// two with a sign (DP-10-02).
    /// </summary>
    private void ParseCreatedbOptList()
    {
        int list = LrMark();
        bool any = false;
        while (_cur is SyntaxKind.IdentifierToken or SyntaxKind.ConnectionKeyword or SyntaxKind.EncodingKeyword or SyntaxKind.LocationKeyword
            or SyntaxKind.OwnerKeyword or SyntaxKind.TablespaceKeyword or SyntaxKind.TemplateKeyword)
        {
            int item = LrMark();
            if (_cur == SyntaxKind.ConnectionKeyword)
            {
                EatToken();
                Expect(SyntaxKind.LimitKeyword);
                LrReduce(item);
            }
            else
            {
                EatToken();
            }

            int equal = LrMark();
            TryEat(SyntaxKind.EqualsToken);
            LrReduce(equal);        // opt_equal, also when empty
            if (_cur == SyntaxKind.DefaultKeyword)
            {
                EatToken();
            }
            else if (BeginsVarValue(_cur))
            {
                ParseVarValue();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(item);
            LrReduce(list);
            any = true;
        }

        if (!any)
        {
            LrReduce(list);         // createdb_opt_list: EMPTY
        }
    }

    /// <summary>
    /// gram.y: AlterDatabaseStmt, AlterDatabaseSetStmt, AlterTblSpcStmt, and the RenameStmt and AlterOwnerStmt of
    /// a database or a tablespace. The current token is DATABASE or TABLESPACE. SET TABLESPACE moves a database
    /// only before a name; OWNER is the other statement only before TO (DP-10-01, DP-08-08).
    /// </summary>
    private void ParseAlterDatabaseOrTablespace(int m)
    {
        bool database = _cur == SyntaxKind.DatabaseKeyword;
        EatToken();
        ExpectColId();
        if (_stopped)
        {
            return;
        }

        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.RenameKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ToKeyword);
            ExpectColId();
        }
        else if (_cur == SyntaxKind.OwnerKeyword && (next == SyntaxKind.ToKeyword || !database))
        {
            EatToken();
            Expect(SyntaxKind.ToKeyword);
            ParseRoleSpec();
        }
        else if (!database)
        {
            if (_cur is SyntaxKind.SetKeyword or SyntaxKind.ResetKeyword)
            {
                EatToken();
                ParseReloptions();
            }
            else
            {
                SyntaxError();
                return;
            }
        }
        else if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            ParseCreatedbOptList();
        }
        else if (_cur == SyntaxKind.SetKeyword && next == SyntaxKind.TablespaceKeyword && ParserKinds.IsColId(PeekSecond()))
        {
            EatToken();
            EatToken();
            EatToken();
        }
        else if (_cur is SyntaxKind.SetKeyword or SyntaxKind.ResetKeyword)
        {
            ParseSetResetClause();
        }
        else if (_cur == SyntaxKind.RefreshKeyword)
        {
            EatToken();
            Expect(SyntaxKind.CollationKeyword);
            Expect(SyntaxKind.VersionKeyword);
        }
        else
        {
            ParseCreatedbOptList();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterSystemStmt, generic_set, generic_reset. The current token is SYSTEM. Only a setting's name
    /// can follow SET and RESET here, none of the keyword forms (DP-10-05).
    /// </summary>
    private void ParseAlterSystemStmt(int m)
    {
        EatToken();
        int rest = LrMark();
        if (_cur == SyntaxKind.SetKeyword)
        {
            EatToken();
            rest = LrMark();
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
            else
            {
                SyntaxError();
            }
        }
        else
        {
            Expect(SyntaxKind.ResetKeyword);
            rest = LrMark();
            if (_cur == SyntaxKind.AllKeyword)
            {
                EatToken();
            }
            else
            {
                ParseVarName();
            }
        }

        LrReduce(rest);
        LrReduce(m);
    }
}
