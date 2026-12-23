using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Extensions, foreign-data wrappers, foreign servers, foreign tables, user mappings and IMPORT FOREIGN SCHEMA
/// (docs/grammar-spec/chunk-04.md, DP-04-20 to DP-04-23, CHK-04-04; chunk-05.md, DP-05-02 to DP-05-08).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: CreateExtensionStmt, create_extension_opt_list, create_extension_opt_item. The current token is
    /// EXTENSION. FROM is always refused, as soon as its argument is read (DP-04-20, CHK-04-04).
    /// </summary>
    private void ParseCreateExtensionStmt(int m)
    {
        EatToken();
        ParseOptIfNotExists();
        ExpectColId();
        Trigger empty = ParseOptWith() ? Trigger.LastShifted : Trigger.Lookahead;
        int list = LrMark();
        LrReduce(list, empty);      // create_extension_opt_list: EMPTY
        while (true)
        {
            int item = LrMark();
            switch (_cur)
            {
                case SyntaxKind.SchemaKeyword:
                    EatToken();
                    ExpectColId();
                    break;

                case SyntaxKind.VersionKeyword:
                    EatToken();
                    ExpectNonReservedWordOrSconst();
                    break;

                case SyntaxKind.FromKeyword:
                    {
                        int from = EatToken();
                        ExpectNonReservedWordOrSconst();
                        Check(ParseErrorCode.ExtensionFromNotSupported, Trigger.LastShifted, from);
                        break;
                    }

                case SyntaxKind.CascadeKeyword:
                    EatToken();
                    break;

                default:
                    LrReduce(m);
                    return;
            }

            LrReduce(item);
            LrReduce(list);
        }
    }

    /// <summary>gram.y: NonReservedWord_or_Sconst, where one is required.</summary>
    private void ExpectNonReservedWordOrSconst()
    {
        if (_cur == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: AlterExtensionStmt, alter_extension_opt_list, alter_extension_opt_item,
    /// AlterExtensionContentsStmt, and the AlterObjectSchemaStmt of an extension. The current token is EXTENSION.
    /// The kind of the object that is added or dropped decides how it is named (DP-04-21).
    /// </summary>
    private void ParseAlterExtensionStmt(int m)
    {
        EatToken();
        ExpectColId();
        if (_cur == SyntaxKind.UpdateKeyword)
        {
            EatToken();
            int list = LrMark();
            LrReduce(list, Trigger.LastShifted);    // alter_extension_opt_list: EMPTY
            while (_cur == SyntaxKind.ToKeyword)
            {
                EatToken();
                ExpectNonReservedWordOrSconst();
                LrReduce(list);
            }
        }
        else if (_cur == SyntaxKind.SetKeyword)
        {
            ParseSetSchema();
        }
        else if (_cur is SyntaxKind.AddKeyword or SyntaxKind.DropKeyword)
        {
            EatToken();
            if (TryParseObjectTypeAnyName())
            {
                ParseAnyName();
            }
            else if (TryParseObjectTypeName())
            {
                ExpectColId();
            }
            else
            {
                switch (_cur)
                {
                    case SyntaxKind.TypeKeyword:
                    case SyntaxKind.DomainKeyword:
                        EatToken();
                        ParseTypename(out _);
                        break;

                    case SyntaxKind.AggregateKeyword:
                        EatToken();
                        ParseAggregateWithArgtypes();
                        break;

                    case SyntaxKind.FunctionKeyword:
                    case SyntaxKind.ProcedureKeyword:
                    case SyntaxKind.RoutineKeyword:
                        EatToken();
                        ParseFunctionWithArgtypes();
                        break;

                    case SyntaxKind.OperatorKeyword:
                        EatToken();
                        if (_cur is SyntaxKind.ClassKeyword or SyntaxKind.FamilyKeyword && Peek() != SyntaxKind.DotToken)
                        {
                            EatToken();
                            ParseAnyName();
                            Expect(SyntaxKind.UsingKeyword);
                            ExpectColId();
                        }
                        else
                        {
                            ParseOperatorWithArgtypes();
                        }

                        break;

                    case SyntaxKind.TransformKeyword:
                        EatToken();
                        Expect(SyntaxKind.ForKeyword);
                        ParseTypename(out _);
                        Expect(SyntaxKind.LanguageKeyword);
                        ExpectColId();
                        break;

                    case SyntaxKind.CastKeyword:
                        EatToken();
                        Expect(SyntaxKind.OpenParenToken);
                        ParseTypename(out _);
                        Expect(SyntaxKind.AsKeyword);
                        ParseTypename(out _);
                        Expect(SyntaxKind.CloseParenToken);
                        break;

                    default:
                        SyntaxErrorAfterEmptyRule();        // opt_procedural
                        return;
                }
            }
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: opt_fdw_options, fdw_options, fdw_option. The handlers of a foreign-data wrapper, without
    /// separators; NO must be followed by one of the three words (DP-04-22). Returns how many there are.
    /// </summary>
    private int ParseOptFdwOptions()
    {
        int list = LrMark();
        int count = 0;
        while (true)
        {
            int option = LrMark();
            if (_cur == SyntaxKind.NoKeyword)
            {
                EatToken();
                if (_cur is SyntaxKind.HandlerKeyword or SyntaxKind.ValidatorKeyword or SyntaxKind.ConnectionKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }
            }
            else if (_cur is SyntaxKind.HandlerKeyword or SyntaxKind.ValidatorKeyword or SyntaxKind.ConnectionKeyword)
            {
                EatToken();
                ParseAnyName();     // handler_name has the shape of any_name
            }
            else
            {
                break;
            }

            LrReduce(option);
            LrReduce(list);
            count++;
        }

        return count;
    }

    /// <summary>
    /// gram.y: CreateFdwStmt, CreateForeignServerStmt, opt_type, opt_foreign_server_version,
    /// foreign_server_version, CreateForeignTableStmt, CreateUserMappingStmt, auth_ident. The current token is
    /// FOREIGN, SERVER or USER (before MAPPING). A foreign table has the elements of a table, or is a partition,
    /// and then names its server (DP-05-02 to DP-05-04).
    /// </summary>
    private void ParseCreateForeignStmt(int m)
    {
        switch (_cur)
        {
            case SyntaxKind.ServerKeyword:
                {
                    EatToken();
                    ParseOptIfNotExists();
                    ExpectColId();
                    int type = LrMark();
                    if (_cur == SyntaxKind.TypeKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.StringLiteralToken);
                    }

                    LrReduce(type);         // opt_type, also when empty
                    int version = LrMark();
                    if (_cur == SyntaxKind.VersionKeyword)
                    {
                        ParseForeignServerVersion();
                    }

                    LrReduce(version);      // opt_foreign_server_version, also when empty
                    Expect(SyntaxKind.ForeignKeyword);
                    Expect(SyntaxKind.DataKeyword);
                    Expect(SyntaxKind.WrapperKeyword);
                    ExpectColId();
                    ParseCreateGenericOptions();
                    break;
                }

            case SyntaxKind.UserKeyword:
                EatToken();
                EatToken();
                if (_cur == SyntaxKind.IfKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.NotKeyword);
                    Expect(SyntaxKind.ExistsKeyword);
                }

                ParseUserMappingTarget();
                ParseCreateGenericOptions();
                break;

            default:
                EatToken();
                if (_cur == SyntaxKind.DataKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.WrapperKeyword);
                    ExpectColId();
                    if (ParseOptFdwOptions() == 0)
                    {
                        LrReduce(LrMark());     // opt_fdw_options: EMPTY
                    }

                    ParseCreateGenericOptions();
                    break;
                }

                Expect(SyntaxKind.TableKeyword);
                ParseOptIfNotExists();
                ParseQualifiedName();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    ParseTableElementsAndInherit();
                }
                else
                {
                    Expect(SyntaxKind.PartitionKeyword);
                    Expect(SyntaxKind.OfKeyword);
                    ParseQualifiedName();
                    ParseOptTypedTableElementList();
                    ParsePartitionBoundSpec();
                }

                Expect(SyntaxKind.ServerKeyword);
                ExpectColId();
                ParseCreateGenericOptions();
                break;
        }

        LrReduce(m);
    }

    /// <summary>gram.y: foreign_server_version. <c>VERSION 'string' | NULL</c>. The current token is VERSION.</summary>
    private void ParseForeignServerVersion()
    {
        int m = LrMark();
        EatToken();
        if (_cur is SyntaxKind.StringLiteralToken or SyntaxKind.NullKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: auth_ident, within <c>FOR role SERVER name</c> of a user mapping.</summary>
    private void ParseUserMappingTarget()
    {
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
    }

    /// <summary>
    /// gram.y: AlterFdwStmt, AlterForeignServerStmt, AlterUserMappingStmt, and the RenameStmt and AlterOwnerStmt
    /// of a wrapper or a server. The current token is FOREIGN (before DATA), SERVER or USER (before MAPPING FOR).
    /// A wrapper needs a handler option or OPTIONS, a server a version or OPTIONS (DP-04-23, DP-05-06, DP-05-07).
    /// </summary>
    private void ParseAlterForeignStmt(int m)
    {
        switch (_cur)
        {
            case SyntaxKind.UserKeyword:
                EatToken();
                EatToken();
                ParseUserMappingTarget();
                if (_cur == SyntaxKind.OptionsKeyword)
                {
                    ParseAlterGenericOptions();
                }
                else
                {
                    SyntaxError();
                }

                break;

            case SyntaxKind.ServerKeyword:
                EatToken();
                ExpectColId();
                if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword)
                {
                    ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
                }
                else if (_cur == SyntaxKind.VersionKeyword)
                {
                    ParseForeignServerVersion();
                    if (_cur == SyntaxKind.OptionsKeyword)
                    {
                        ParseAlterGenericOptions();
                    }
                }
                else if (_cur == SyntaxKind.OptionsKeyword)
                {
                    ParseAlterGenericOptions();
                }
                else
                {
                    SyntaxError();
                }

                break;

            default:
                EatToken();
                EatToken();
                Expect(SyntaxKind.WrapperKeyword);
                ExpectColId();
                if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword)
                {
                    ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
                    break;
                }

                int options = ParseOptFdwOptions();
                if (_cur == SyntaxKind.OptionsKeyword)
                {
                    if (options == 0)
                    {
                        LrReduce(LrMark());     // opt_fdw_options: EMPTY
                    }

                    ParseAlterGenericOptions();
                }
                else if (options == 0)
                {
                    SyntaxErrorAfterEmptyRule();    // opt_fdw_options
                }

                break;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: ImportForeignSchemaStmt, import_qualification, import_qualification_type. LIMIT must be followed by
    /// TO (DP-05-08).
    /// </summary>
    private void ParseImportForeignSchemaStmt()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.ForeignKeyword);
        Expect(SyntaxKind.SchemaKeyword);
        ExpectColId();
        int qualification = LrMark();
        if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.ExceptKeyword)
        {
            if (_cur == SyntaxKind.LimitKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ToKeyword);
                LrReduce(qualification);
            }
            else
            {
                EatToken();
            }

            Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            ParseRelationExpr();
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseRelationExpr();
                LrReduce(list);
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(qualification);    // import_qualification, also when empty
        Expect(SyntaxKind.FromKeyword);
        Expect(SyntaxKind.ServerKeyword);
        ExpectColId();
        Expect(SyntaxKind.IntoKeyword);
        ExpectColId();
        ParseCreateGenericOptions();
        LrReduce(m);
    }
}
