using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Role names, and the statements that drop roles or reassign what they own (docs/grammar-spec/chunk-15.md,
/// DP-15-03, DP-15-04, CHK-15-05; chunk-01.md, DP-01-08; chunk-05.md, DP-05-05).
/// </content>
internal sealed partial class Parser
{
    private enum RoleKind : byte
    {
        Name,
        Public,
        CurrentRole,
        CurrentUser,
        SessionUser,
    }

    /// <summary>
    /// gram.y: RoleSpec. A name or one of CURRENT_ROLE, CURRENT_USER and SESSION_USER. The name <c>none</c> is
    /// refused as soon as it is read (CHK-15-05).
    /// </summary>
    private RoleKind ParseRoleSpec()
    {
        switch (_cur)
        {
            case SyntaxKind.CurrentRoleKeyword:
                EatToken();
                return RoleKind.CurrentRole;
            case SyntaxKind.CurrentUserKeyword:
                EatToken();
                return RoleKind.CurrentUser;
            case SyntaxKind.SessionUserKeyword:
                EatToken();
                return RoleKind.SessionUser;
        }

        if (!ParserKinds.IsNonReservedWord(_cur))
        {
            SyntaxError();
            return RoleKind.Name;
        }

        int token = EatToken();
        if (_stopped)
        {
            return RoleKind.Name;
        }

        string name = NameOf(token);
        if (name == "none")
        {
            Report(ParseErrorCode.RoleNameReserved, _last, _tokens[token].Start, -1, name);
        }

        return name == "public" ? RoleKind.Public : RoleKind.Name;
    }

    /// <summary>gram.y: role_list.</summary>
    private void ParseRoleList()
    {
        int m = LrMark();
        ParseRoleSpec();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseRoleSpec();
            LrReduce(m);
        }
    }

    /// <summary>
    /// gram.y: DropRoleStmt, DropUserMappingStmt, auth_ident, DropOwnedStmt. DROP is shifted; the current token is
    /// ROLE, USER, GROUP or OWNED. MAPPING after USER is the keyword only before FOR or IF (DP-01-08, DP-05-05).
    /// </summary>
    private void ParseDropRoles()
    {
        SyntaxKind kind = _cur;
        EatToken();
        if (kind == SyntaxKind.OwnedKeyword)
        {
            Expect(SyntaxKind.ByKeyword);
            ParseRoleList();
            ParseOptDropBehavior();
            return;
        }

        if (kind == SyntaxKind.UserKeyword && _cur == SyntaxKind.MappingKeyword && Peek() is SyntaxKind.ForKeyword or SyntaxKind.IfKeyword)
        {
            // DROP USER MAPPING [IF EXISTS] FOR auth_ident SERVER name
            EatToken();
            if (_cur == SyntaxKind.IfKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ExistsKeyword);
            }

            Expect(SyntaxKind.ForKeyword);
            if (_cur == SyntaxKind.UserKeyword)
            {
                EatToken();
            }
            else
            {
                ParseRoleSpec();
            }

            Expect(SyntaxKind.ServerKeyword);
            ExpectColId();
            return;
        }

        ParseOptIfExists();
        ParseRoleList();
    }

    /// <summary>gram.y: ReassignOwnedStmt. <c>REASSIGN OWNED BY roles TO role</c>.</summary>
    private void ParseReassignOwnedStmt()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.OwnedKeyword);
        Expect(SyntaxKind.ByKeyword);
        ParseRoleList();
        Expect(SyntaxKind.ToKeyword);
        ParseRoleSpec();
        LrReduce(m);
    }
}
