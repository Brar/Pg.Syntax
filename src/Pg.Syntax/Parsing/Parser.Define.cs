using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The definitions of aggregates, operators, types, text search objects, collations and domains, and ALTER TYPE,
/// ALTER OPERATOR and ALTER DOMAIN (docs/grammar-spec/chunk-05.md, DP-05-02, DP-05-21 to DP-05-27, CHK-05-11,
/// CHK-05-12; chunk-03.md, DP-03-24, DP-03-25, DP-03-27, CHK-03-01, CHK-03-14, CHK-03-15; chunk-09.md, DP-09-05,
/// DP-09-06).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: DefineStmt (AGGREGATE), old_aggr_definition, old_aggr_list, old_aggr_elem. The current token is
    /// AGGREGATE. The old form is known by an identifier and <c>=</c> behind the parenthesis; its names must be
    /// identifiers (DP-05-21).
    /// </summary>
    private void ParseCreateAggregate(int m)
    {
        EatToken();
        ParseFuncName();
        if (_cur == SyntaxKind.OpenParenToken && Peek() == SyntaxKind.IdentifierToken && PeekSecond() == SyntaxKind.EqualsToken)
        {
            int definition = LrMark();
            EatToken();
            int list = LrMark();
            while (true)
            {
                int element = LrMark();
                Expect(SyntaxKind.IdentifierToken);
                Expect(SyntaxKind.EqualsToken);
                ParseDefArg();
                LrReduce(element);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
            LrReduce(definition);
        }
        else
        {
            ParseAggrArgs();
            ParseDefinition();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: DefineStmt (OPERATOR, TYPE, TEXT SEARCH, COLLATION), opt_enum_val_list, enum_val_list,
    /// OptTableFuncElementList, and CreateDomainStmt. The current token is the kind of object. CLASS and FAMILY
    /// after OPERATOR are keywords unless a dot follows; a type's name alone is a complete statement
    /// (DP-05-02, DP-05-22, DP-05-23, CHK-05-11).
    /// </summary>
    private void ParseDefineStmt(int m)
    {
        SyntaxKind kind = _cur;
        EatToken();
        switch (kind)
        {
            case SyntaxKind.OperatorKeyword:
                if (_cur is SyntaxKind.ClassKeyword or SyntaxKind.FamilyKeyword && Peek() != SyntaxKind.DotToken)
                {
                    ParseCreateOpClassOrFamily(m);
                    return;
                }

                ParseAnyOperator();
                ParseDefinition();
                break;

            case SyntaxKind.TypeKeyword:
                {
                    AnyName name = ParseAnyName();
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        ParseDefinition();
                    }
                    else if (_cur == SyntaxKind.AsKeyword)
                    {
                        EatToken();
                        if (_cur == SyntaxKind.OpenParenToken)
                        {
                            EatToken();
                            if (ParserKinds.IsColId(_cur))
                            {
                                ParseTableFuncElementList();
                            }
                            else
                            {
                                LrReduce(LrMark());     // OptTableFuncElementList: EMPTY
                            }

                            Expect(SyntaxKind.CloseParenToken);
                            CheckRangeVarFromAnyName(name, Trigger.LastShifted);
                        }
                        else if (_cur == SyntaxKind.EnumKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.OpenParenToken);
                            int list = LrMark();
                            if (_cur == SyntaxKind.StringLiteralToken)
                            {
                                EatToken();
                                while (_cur == SyntaxKind.CommaToken)
                                {
                                    EatToken();
                                    Expect(SyntaxKind.StringLiteralToken);
                                    LrReduce(list);
                                }
                            }
                            else
                            {
                                LrReduce(list);         // opt_enum_val_list: EMPTY
                            }

                            Expect(SyntaxKind.CloseParenToken);
                        }
                        else if (_cur == SyntaxKind.RangeKeyword)
                        {
                            EatToken();
                            ParseDefinition();
                        }
                        else
                        {
                            SyntaxError();
                        }
                    }

                    break;
                }

            case SyntaxKind.TextKeyword:
                Expect(SyntaxKind.SearchKeyword);
                if (_cur is SyntaxKind.ParserKeyword or SyntaxKind.DictionaryKeyword or SyntaxKind.TemplateKeyword or SyntaxKind.ConfigurationKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                ParseAnyName();
                ParseDefinition();
                break;

            case SyntaxKind.CollationKeyword:
                ParseOptIfNotExists();
                ParseAnyName();
                if (_cur == SyntaxKind.FromKeyword)
                {
                    EatToken();
                    ParseAnyName();
                }
                else
                {
                    ParseDefinition();
                }

                break;

            default:
                {
                    // CreateDomainStmt: CREATE DOMAIN any_name opt_as Typename ColQualList
                    ParseAnyName();
                    ParseOptKeyword(SyntaxKind.AsKeyword);
                    ParseTypename(out bool typeClosed);
                    int secondCollate = ParseColQualList(typeClosed ? Trigger.LastShifted : Trigger.Lookahead);
                    if (secondCollate >= 0)
                    {
                        Check(ParseErrorCode.MultipleCollate, Trigger.Lookahead, secondCollate);
                    }

                    break;
                }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y's makeRangeVarFromAnyName: a name that stands for a relation has at most three parts. The message
    /// shows the parts joined with dots.
    /// </summary>
    private void CheckRangeVarFromAnyName(AnyName name, Trigger trigger)
    {
        if (name.Names <= 3 || _stopped)
        {
            return;
        }

        string text = "";
        for (int token = name.First; token <= name.Last; token++)
        {
            if (_tokens[token].Kind != SyntaxKind.DotToken && (_tokens[token].Flags & Lexing.TokenFlags.UescapeClause) == 0)
            {
                text = text.Length == 0 ? NameOf(token) : string.Concat(text, ".", NameOf(token));
            }
        }

        Check(ParseErrorCode.ImproperQualifiedName, trigger, name.First, text);
    }

    /// <summary>
    /// gram.y: AlterEnumStmt, AlterCompositeTypeStmt, AlterTypeStmt, alter_type_cmds, opt_if_not_exists. The
    /// current token is TYPE. The two tokens after the name choose the statement; dropping an enum's value is
    /// always refused, as soon as the value is read (DP-03-24, DP-05-27, CHK-03-01, CHK-05-12).
    /// </summary>
    private void ParseAlterTypeStmt(int m)
    {
        EatToken();
        AnyName name = ParseAnyName();
        if (_stopped)
        {
            return;
        }

        SyntaxKind next = Peek();
        switch (_cur)
        {
            case SyntaxKind.AddKeyword when next == SyntaxKind.ValueKeyword:
                {
                    EatToken();
                    EatToken();
                    int exists = LrMark();
                    if (_cur == SyntaxKind.IfKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.NotKeyword);
                        Expect(SyntaxKind.ExistsKeyword);
                    }

                    LrReduce(exists);       // opt_if_not_exists, also when empty
                    Expect(SyntaxKind.StringLiteralToken);
                    if (_cur is SyntaxKind.BeforeKeyword or SyntaxKind.AfterKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.StringLiteralToken);
                    }

                    break;
                }

            case SyntaxKind.RenameKeyword when next == SyntaxKind.ValueKeyword:
                EatToken();
                EatToken();
                Expect(SyntaxKind.StringLiteralToken);
                Expect(SyntaxKind.ToKeyword);
                Expect(SyntaxKind.StringLiteralToken);
                break;

            case SyntaxKind.DropKeyword when next == SyntaxKind.ValueKeyword:
                {
                    int drop = EatToken();
                    EatToken();
                    Expect(SyntaxKind.StringLiteralToken);
                    Check(ParseErrorCode.EnumDropValue, Trigger.LastShifted, drop);
                    break;
                }

            case SyntaxKind.AddKeyword or SyntaxKind.DropKeyword when next == SyntaxKind.AttributeKeyword:
            case SyntaxKind.AlterKeyword:
                {
                    int list = LrMark();
                    ParseAlterTypeCmd();
                    LrReduce(list);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        ParseAlterTypeCmd();
                        LrReduce(list);
                    }

                    // makeRangeVarFromAnyName, when the statement is complete.
                    CheckRangeVarFromAnyName(name, Trigger.Lookahead);
                    break;
                }

            case SyntaxKind.SetKeyword when next == SyntaxKind.OpenParenToken:
                EatToken();
                EatToken();
                ParseDefList();         // operator_def_list has the shape of def_list
                Expect(SyntaxKind.CloseParenToken);
                break;

            case SyntaxKind.RenameKeyword when next == SyntaxKind.AttributeKeyword:
                {
                    // RenameStmt: RENAME ATTRIBUTE name TO name opt_drop_behavior. The type's name is checked when the
                    // statement is complete: after CASCADE or RESTRICT bison does not read on.
                    EatToken();
                    EatToken();
                    ExpectColId();
                    Expect(SyntaxKind.ToKeyword);
                    ExpectColId();
                    bool written = _cur is SyntaxKind.CascadeKeyword or SyntaxKind.RestrictKeyword;
                    ParseOptDropBehavior();
                    CheckRangeVarFromAnyName(name, written ? Trigger.LastShifted : Trigger.Lookahead);
                    break;
                }

            case SyntaxKind.RenameKeyword when next == SyntaxKind.ToKeyword:
            case SyntaxKind.SetKeyword when next == SyntaxKind.SchemaKeyword:
            case SyntaxKind.OwnerKeyword:
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
                break;

            case SyntaxKind.AddKeyword:
            case SyntaxKind.DropKeyword:
            case SyntaxKind.RenameKeyword:
            case SyntaxKind.SetKeyword:
                EatToken();
                SyntaxError();
                return;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: alter_type_cmd. A command on an attribute of a composite type. IF after DROP ATTRIBUTE is IF EXISTS
    /// only before EXISTS (DP-03-25).
    /// </summary>
    private void ParseAlterTypeCmd()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.AddKeyword:
                EatToken();
                Expect(SyntaxKind.AttributeKeyword);
                ParseTableFuncElement();
                break;

            case SyntaxKind.DropKeyword:
                EatToken();
                Expect(SyntaxKind.AttributeKeyword);
                ParseOptIfExists();
                ExpectColId();
                break;

            case SyntaxKind.AlterKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.AttributeKeyword);
                    ExpectColId();
                    int data = LrMark();
                    if (_cur == SyntaxKind.SetKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.DataKeyword);
                    }

                    LrReduce(data);         // opt_set_data, also when empty
                    Expect(SyntaxKind.TypeKeyword);
                    ParseTypename(out _);
                    int collate = LrMark();
                    if (_cur == SyntaxKind.CollateKeyword)
                    {
                        EatToken();
                        ParseAnyName();
                    }

                    LrReduce(collate);      // opt_collate_clause, also when empty
                    break;
                }

            default:
                SyntaxError();
                return;
        }

        ParseOptDropBehavior();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterOperatorStmt, operator_def_list, operator_def_elem, operator_def_arg. The current token is
    /// OPERATOR. After the operator only SET with a parenthesis is this statement (DP-09-05, DP-09-06).
    /// </summary>
    private void ParseAlterOperatorStmt(int m)
    {
        EatToken();
        if (_cur == SyntaxKind.FamilyKeyword && Peek() != SyntaxKind.DotToken)
        {
            ParseAlterOpFamilyStmt(m);
            return;
        }

        if (_cur == SyntaxKind.ClassKeyword && Peek() != SyntaxKind.DotToken)
        {
            // ALTER OPERATOR CLASS any_name USING name can only be renamed, moved or given an owner.
            EatToken();
            ParseAnyName();
            Expect(SyntaxKind.UsingKeyword);
            ExpectColId();
            ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
            LrReduce(m);
            return;
        }

        ParseOperatorWithArgtypes();
        if (_stopped)
        {
            return;
        }

        if (_cur == SyntaxKind.OwnerKeyword || (_cur == SyntaxKind.SetKeyword && Peek() == SyntaxKind.SchemaKeyword))
        {
            ParseRenameOwnerOrSchema(rename: false, owner: true, schema: true);
            LrReduce(m);
            return;
        }

        Expect(SyntaxKind.SetKeyword);
        Expect(SyntaxKind.OpenParenToken);
        ParseDefList();
        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterDomainStmt, DomainConstraint, DomainConstraintElem. The current token is DOMAIN. A domain's
    /// constraint is CHECK or NOT NULL, and may be marked with less than a table's (DP-03-27, CHK-03-14,
    /// CHK-03-15).
    /// </summary>
    private void ParseAlterDomainStmt(int m)
    {
        EatToken();
        ParseAnyName();
        if (_stopped)
        {
            return;
        }

        SyntaxKind next = Peek();
        switch (_cur)
        {
            case SyntaxKind.RenameKeyword when next == SyntaxKind.ConstraintKeyword:
                EatToken();
                EatToken();
                ExpectColId();
                Expect(SyntaxKind.ToKeyword);
                ExpectColId();
                break;

            case SyntaxKind.SetKeyword when next == SyntaxKind.SchemaKeyword:
            case SyntaxKind.RenameKeyword:
            case SyntaxKind.OwnerKeyword:
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
                break;

            case SyntaxKind.SetKeyword:
                EatToken();
                if (_cur == SyntaxKind.DefaultKeyword)
                {
                    EatToken();
                    ParseExpr(0, ExprFlags.None);
                }
                else
                {
                    Expect(SyntaxKind.NotKeyword);
                    Expect(SyntaxKind.NullKeyword);
                }

                break;

            case SyntaxKind.DropKeyword:
                EatToken();
                if (_cur == SyntaxKind.DefaultKeyword)
                {
                    EatToken();
                }
                else if (_cur == SyntaxKind.NotKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.NullKeyword);
                }
                else
                {
                    Expect(SyntaxKind.ConstraintKeyword);
                    ParseOptIfExists();
                    ExpectColId();
                    ParseOptDropBehavior();
                }

                break;

            case SyntaxKind.AddKeyword:
                {
                    EatToken();
                    int constraint = LrMark();
                    if (_cur == SyntaxKind.ConstraintKeyword)
                    {
                        EatToken();
                        ExpectColId();
                    }

                    string kind;
                    ConstraintMarks allowed;
                    if (_cur == SyntaxKind.CheckKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.OpenParenToken);
                        ParseExpr(0, ExprFlags.None);
                        Expect(SyntaxKind.CloseParenToken);
                        kind = "CHECK";
                        allowed = ConstraintMarks.NotValid | ConstraintMarks.NoInherit;
                    }
                    else
                    {
                        Expect(SyntaxKind.NotKeyword);
                        Expect(SyntaxKind.NullKeyword);
                        kind = "NOT NULL";
                        allowed = ConstraintMarks.None;
                    }

                    ConstraintMarks marks = ParseConstraintAttributeSpec(Trigger.LastShifted, out int first);
                    CheckConstraintMarks(marks, first, kind, allowed);
                    LrReduce(constraint);
                    break;
                }

            case SyntaxKind.ValidateKeyword:
                EatToken();
                Expect(SyntaxKind.ConstraintKeyword);
                ExpectColId();
                break;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateOpClassStmt, CreateOpFamilyStmt, opt_default, opt_opfamily. CREATE OPERATOR is shifted; the
    /// current token is CLASS or FAMILY. The access method after USING is one name, also if it is FAMILY
    /// (DP-06-01, DP-06-07).
    /// </summary>
    private void ParseCreateOpClassOrFamily(int m)
    {
        bool family = _cur == SyntaxKind.FamilyKeyword;
        EatToken();
        ParseAnyName();
        if (family)
        {
            Expect(SyntaxKind.UsingKeyword);
            ExpectColId();
            LrReduce(m);
            return;
        }

        ParseOptKeyword(SyntaxKind.DefaultKeyword);
        Expect(SyntaxKind.ForKeyword);
        Expect(SyntaxKind.TypeKeyword);
        ParseTypename(out _);
        Expect(SyntaxKind.UsingKeyword);
        ExpectColId();
        int opfamily = LrMark();
        if (_cur == SyntaxKind.FamilyKeyword)
        {
            EatToken();
            ParseAnyName();
        }

        LrReduce(opfamily);         // opt_opfamily, also when empty
        Expect(SyntaxKind.AsKeyword);
        ParseOpclassItemList();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: opclass_item_list, opclass_item, opclass_purpose. The operators, support functions and the storage
    /// type of an operator class. An operator's argument types are optional here; a function's types in
    /// parentheses come before its name (DP-06-05, DP-06-06).
    /// </summary>
    private void ParseOpclassItemList()
    {
        int list = LrMark();
        while (true)
        {
            int item = LrMark();
            switch (_cur)
            {
                case SyntaxKind.OperatorKeyword:
                    {
                        EatToken();
                        Expect(SyntaxKind.IntegerLiteralToken);
                        ParseOperatorWithArgtypes(argtypesRequired: false);
                        int purpose = LrMark();
                        if (_cur == SyntaxKind.ForKeyword)
                        {
                            EatToken();
                            if (_cur == SyntaxKind.SearchKeyword)
                            {
                                EatToken();
                            }
                            else
                            {
                                Expect(SyntaxKind.OrderKeyword);
                                Expect(SyntaxKind.ByKeyword);
                                ParseAnyName();
                            }
                        }

                        LrReduce(purpose);  // opclass_purpose, also when empty
                        break;
                    }

                case SyntaxKind.FunctionKeyword:
                    EatToken();
                    Expect(SyntaxKind.IntegerLiteralToken);
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                        ParseTypeList();
                        Expect(SyntaxKind.CloseParenToken);
                    }

                    ParseFunctionWithArgtypes();
                    break;

                case SyntaxKind.StorageKeyword:
                    EatToken();
                    ParseTypename(out _);
                    break;

                default:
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

    /// <summary>gram.y: type_list. Type names separated by commas.</summary>
    private void ParseTypeList()
    {
        int list = LrMark();
        ParseTypename(out _);
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseTypename(out _);
            LrReduce(list);
        }
    }

    /// <summary>
    /// gram.y: AlterOpFamilyStmt, opclass_drop_list, opclass_drop. ALTER OPERATOR is shifted; the current token is
    /// FAMILY. Other statements share the beginning up to the access method (DP-06-02).
    /// </summary>
    private void ParseAlterOpFamilyStmt(int m)
    {
        EatToken();
        ParseAnyName();
        Expect(SyntaxKind.UsingKeyword);
        ExpectColId();
        if (_stopped)
        {
            return;
        }

        if (_cur == SyntaxKind.AddKeyword)
        {
            EatToken();
            ParseOpclassItemList();
        }
        else if (_cur == SyntaxKind.DropKeyword)
        {
            EatToken();
            int list = LrMark();
            while (true)
            {
                int item = LrMark();
                if (_cur is SyntaxKind.OperatorKeyword or SyntaxKind.FunctionKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                    return;
                }

                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.OpenParenToken);
                ParseTypeList();
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(item);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }
        }
        else if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword or SyntaxKind.SetKeyword)
        {
            ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);
    }
}
