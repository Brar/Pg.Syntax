using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Publications, subscriptions and CREATE SCHEMA (docs/grammar-spec/chunk-09.md, DP-09-07 to DP-09-12, DP-09-26,
/// CHK-09-01 to CHK-09-13; chunk-01.md, DP-01-09, DP-01-10, CHK-01-03, CHK-01-04; chunk-07.md, DP-07-30).
/// </content>
internal sealed partial class Parser
{
    private enum PubKind : byte
    {
        /// <summary>An object without TABLE or TABLES IN SCHEMA before it: it has the kind of the one before.</summary>
        Continuation,
        Table,
        TablesInSchema,
        TablesInCurrentSchema,
    }

    /// <summary>One object of a publication, as far as preprocess_pubobj_list asks about it.</summary>
    /// <param name="HasName">Whether it is one plain name.</param>
    /// <param name="HasTable">Whether it is a table: a relation, or a name with columns or a row filter.</param>
    /// <param name="Position">The position PostgreSQL gives the object; 0 where it gives none.</param>
    private readonly record struct PubObject(PubKind Kind, bool HasName, bool HasTable, bool HasWhere, bool HasColumns, int Position);

    /// <summary>
    /// gram.y: CreatePublicationStmt. The current token is PUBLICATION. The objects are checked when the statement
    /// is complete: after the options in parentheses bison does not read on, otherwise it has (DP-09-07).
    /// </summary>
    private void ParseCreatePublicationStmt(int m)
    {
        EatToken();
        ExpectColId();
        if (_cur != SyntaxKind.ForKeyword)
        {
            ParseOptDefinition();
            LrReduce(m);
            return;
        }

        EatToken();
        if (_cur == SyntaxKind.AllKeyword)
        {
            List<(bool Tables, int All)> kinds = ParsePubAllObjTypeList();
            Trigger trigger = _cur == SyntaxKind.WithKeyword ? Trigger.LastShifted : Trigger.Lookahead;
            ParseOptDefinition();
            CheckPubAllObjTypeList(kinds, trigger);
        }
        else
        {
            List<PubObject> objects = ParsePubObjList();
            Trigger trigger = _cur == SyntaxKind.WithKeyword ? Trigger.LastShifted : Trigger.Lookahead;
            ParseOptDefinition();
            CheckPubObjList(objects, trigger);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: pub_all_obj_type_list, PublicationAllObjSpec, opt_pub_except_clause, pub_except_obj_list,
    /// PublicationExceptObjSpec. <c>ALL TABLES [EXCEPT (TABLE ...)]</c> and <c>ALL SEQUENCES</c>, separated by
    /// commas (DP-09-10).
    /// </summary>
    private List<(bool Tables, int All)> ParsePubAllObjTypeList()
    {
        var kinds = new List<(bool Tables, int All)>();
        int list = LrMark();
        while (true)
        {
            int spec = LrMark();
            int all = _pos;
            Expect(SyntaxKind.AllKeyword);
            if (_cur == SyntaxKind.SequencesKeyword)
            {
                EatToken();
                kinds.Add((false, all));
            }
            else
            {
                Expect(SyntaxKind.TablesKeyword);
                kinds.Add((true, all));
                int except = LrMark();
                if (_cur == SyntaxKind.ExceptKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.OpenParenToken);
                    Expect(SyntaxKind.TableKeyword);
                    int tables = LrMark();
                    ParseRelationExpr();
                    LrReduce(tables);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        ParseOptTable();
                        ParseRelationExpr();
                        LrReduce(tables);
                    }

                    Expect(SyntaxKind.CloseParenToken);
                }

                LrReduce(except);   // opt_pub_except_clause, also when empty
            }

            LrReduce(spec);
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken || _stopped)
            {
                return kinds;
            }

            EatToken();
        }
    }

    /// <summary>gram.y's preprocess_pub_all_objtype_list: each kind at most once (CHK-09-01, CHK-09-02).</summary>
    private void CheckPubAllObjTypeList(List<(bool Tables, int All)> kinds, Trigger trigger)
    {
        bool tables = false;
        bool sequences = false;
        foreach ((bool isTables, int all) in kinds)
        {
            if (isTables ? tables : sequences)
            {
                Check(isTables ? ParseErrorCode.PublicationAllTablesTwice : ParseErrorCode.PublicationAllSequencesTwice, trigger, all);
                return;
            }

            tables |= isTables;
            sequences |= !isTables;
        }
    }

    /// <summary>gram.y: pub_obj_list.</summary>
    private List<PubObject> ParsePubObjList()
    {
        var objects = new List<PubObject>();
        int list = LrMark();
        while (true)
        {
            objects.Add(ParsePublicationObjSpec());
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken || _stopped)
            {
                return objects;
            }

            EatToken();
        }
    }

    /// <summary>
    /// gram.y: PublicationObjSpec. <c>TABLE relation</c>, <c>TABLES IN SCHEMA name</c>, or a continuation: a name,
    /// a qualified name, a relation with ONLY or <c>*</c>, or CURRENT_SCHEMA. TABLES is the keyword only before
    /// IN. A qualified name is checked when the object is complete: after a row filter's parenthesis bison does
    /// not read on (DP-09-08, DP-09-09, CHK-09-08, CHK-09-09).
    /// </summary>
    private PubObject ParsePublicationObjSpec()
    {
        int m = LrMark();
        int position = _tokens[_pos].Start;
        int nowhere = _lexed.Start;     // gram.y sets no location for some objects, so PostgreSQL reports the beginning of the text
        bool columns;
        bool where;
        switch (_cur)
        {
            case SyntaxKind.TableKeyword:
                EatToken();
                ParseRelationExpr();
                columns = ParsePubColumns();
                where = ParseOptWhereClauseInParens();
                LrReduce(m);
                return new PubObject(PubKind.Table, false, true, where, columns, nowhere);

            case SyntaxKind.TablesKeyword when Peek() == SyntaxKind.InKeyword:
                EatToken();
                EatToken();
                Expect(SyntaxKind.SchemaKeyword);
                position = _tokens[_pos].Start;
                if (_cur == SyntaxKind.CurrentSchemaKeyword)
                {
                    EatToken();
                    LrReduce(m);
                    return new PubObject(PubKind.TablesInCurrentSchema, false, false, false, false, position);
                }

                ExpectColId();
                LrReduce(m);
                return new PubObject(PubKind.TablesInSchema, true, false, false, false, position);

            case SyntaxKind.CurrentSchemaKeyword:
                EatToken();
                return new PubObject(PubKind.Continuation, false, false, false, false, position);

            case SyntaxKind.OnlyKeyword:
                // extended_relation_expr: ONLY qualified_name | ONLY '(' qualified_name ')'
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    EatToken();
                    ParseQualifiedName();
                    Expect(SyntaxKind.CloseParenToken);
                }
                else
                {
                    ParseQualifiedName();
                }

                LrReduce(m);
                columns = ParsePubColumns();
                where = ParseOptWhereClauseInParens();
                LrReduce(m);
                return new PubObject(PubKind.Continuation, false, true, where, columns, nowhere);
        }

        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return default;
        }

        DottedName name = ParseDottedName();
        int last = _last;
        if (_cur == SyntaxKind.AsteriskToken)
        {
            // extended_relation_expr: qualified_name '*'
            CheckQualifiedNameLater(name, last, Trigger.Lookahead);
            LrReduce(m);
            EatToken();
            LrReduce(m);
            columns = ParsePubColumns();
            where = ParseOptWhereClauseInParens();
            LrReduce(m);
            return new PubObject(PubKind.Continuation, false, true, where, columns, nowhere);
        }

        columns = ParsePubColumns();
        where = ParseOptWhereClauseInParens();
        if (name.HasIndirection)
        {
            CheckQualifiedNameLater(name, last, where ? Trigger.LastShifted : Trigger.Lookahead);
        }

        LrReduce(m);
        bool table = name.HasIndirection || columns || where;
        return new PubObject(PubKind.Continuation, !table, table, where, columns, position);
    }

    /// <summary>gram.y: opt_column_list. Returns whether it is there.</summary>
    private bool ParsePubColumns()
    {
        bool written = _cur == SyntaxKind.OpenParenToken;
        ParseOptColumnList();
        return written;
    }

    /// <summary>gram.y: OptWhereClause. <c>WHERE (expr)</c>, or nothing. Returns whether it is there.</summary>
    private bool ParseOptWhereClauseInParens()
    {
        int m = LrMark();
        bool written = _cur == SyntaxKind.WhereKeyword;
        if (written)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
        return written;
    }

    /// <summary>
    /// gram.y's preprocess_pubobj_list: the first object needs TABLE or TABLES IN SCHEMA; an object without
    /// them has the kind of the one before, and must then be what that kind takes (CHK-09-03 to CHK-09-07).
    /// </summary>
    private void CheckPubObjList(List<PubObject> objects, Trigger trigger)
    {
        if (_stopped || objects.Count == 0)
        {
            return;
        }

        if (objects[0].Kind == PubKind.Continuation)
        {
            CheckAt(ParseErrorCode.PublicationListNoPrefix, trigger, objects[0].Position);
            return;
        }

        PubKind previous = PubKind.Continuation;
        foreach (PubObject o in objects)
        {
            PubKind kind = o.Kind == PubKind.Continuation ? previous : o.Kind;
            if (kind == PubKind.Table)
            {
                if (!o.HasName && !o.HasTable)
                {
                    CheckAt(ParseErrorCode.PublicationInvalidTableName, trigger, o.Position);
                    return;
                }
            }
            else
            {
                if (o.HasTable && o.HasWhere)
                {
                    CheckAt(ParseErrorCode.PublicationWhereForSchema, trigger, o.Position);
                    return;
                }

                if (o.HasTable && o.HasColumns)
                {
                    CheckAt(ParseErrorCode.PublicationColumnsForSchema, trigger, o.Position);
                    return;
                }

                if (o.HasName)
                {
                    kind = PubKind.TablesInSchema;
                }
                else if (!o.HasTable)
                {
                    kind = PubKind.TablesInCurrentSchema;
                }
                else
                {
                    CheckAt(ParseErrorCode.PublicationInvalidSchemaName, trigger, o.Position);
                    return;
                }
            }

            previous = kind;
        }
    }

    /// <summary>
    /// gram.y: AlterPublicationStmt, and the RenameStmt and AlterOwnerStmt of a publication. The current token is
    /// PUBLICATION. After SET, a parenthesis begins options and ALL the kinds; anything else is objects
    /// (DP-09-11, CHK-09-10 to CHK-09-13).
    /// </summary>
    private void ParseAlterPublicationStmt(int m)
    {
        EatToken();
        ExpectColId();
        if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.OwnerKeyword)
        {
            ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
        }
        else if (_cur is SyntaxKind.AddKeyword or SyntaxKind.DropKeyword)
        {
            EatToken();
            CheckPubObjList(ParsePubObjList(), Trigger.Lookahead);
        }
        else
        {
            Expect(SyntaxKind.SetKeyword);
            if (_cur == SyntaxKind.OpenParenToken)
            {
                ParseDefinition();
            }
            else if (_cur == SyntaxKind.AllKeyword)
            {
                CheckPubAllObjTypeList(ParsePubAllObjTypeList(), Trigger.Lookahead);
            }
            else
            {
                CheckPubObjList(ParsePubObjList(), Trigger.Lookahead);
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateSubscriptionStmt. The current token is SUBSCRIPTION. The options take only the plain WITH
    /// (DP-09-26).
    /// </summary>
    private void ParseCreateSubscriptionStmt(int m)
    {
        EatToken();
        ExpectColId();
        if (_cur == SyntaxKind.ConnectionKeyword)
        {
            EatToken();
            Expect(SyntaxKind.StringLiteralToken);
        }
        else
        {
            Expect(SyntaxKind.ServerKeyword);
            ExpectColId();
        }

        Expect(SyntaxKind.PublicationKeyword);
        ParseNameList();
        ParseOptDefinition();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: AlterSubscriptionStmt, and the RenameStmt and AlterOwnerStmt of a subscription. The current token
    /// is SUBSCRIPTION (DP-09-12).
    /// </summary>
    private void ParseAlterSubscriptionStmt(int m)
    {
        EatToken();
        ExpectColId();
        switch (_cur)
        {
            case SyntaxKind.RenameKeyword:
            case SyntaxKind.OwnerKeyword:
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
                break;

            case SyntaxKind.SetKeyword:
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    ParseDefinition();
                }
                else
                {
                    Expect(SyntaxKind.PublicationKeyword);
                    ParseNameList();
                    ParseOptDefinition();
                }

                break;

            case SyntaxKind.ConnectionKeyword:
                EatToken();
                Expect(SyntaxKind.StringLiteralToken);
                break;

            case SyntaxKind.ServerKeyword:
                EatToken();
                ExpectColId();
                break;

            case SyntaxKind.RefreshKeyword:
                EatToken();
                if (_cur == SyntaxKind.SequencesKeyword)
                {
                    EatToken();
                }
                else
                {
                    Expect(SyntaxKind.PublicationKeyword);
                    ParseOptDefinition();
                }

                break;

            case SyntaxKind.AddKeyword:
            case SyntaxKind.DropKeyword:
                EatToken();
                Expect(SyntaxKind.PublicationKeyword);
                ParseNameList();
                ParseOptDefinition();
                break;

            case SyntaxKind.EnableKeyword:
            case SyntaxKind.DisableKeyword:
                EatToken();
                break;

            case SyntaxKind.SkipKeyword:
                EatToken();
                ParseDefinition();
                break;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateSchemaStmt, OptSchemaEltList, schema_stmt. The current token is SCHEMA. The name is optional
    /// before AUTHORIZATION. The elements are CREATE and GRANT statements of a few kinds, one after the other;
    /// with IF NOT EXISTS there may be none, which is checked when they end (DP-01-09, DP-01-10, CHK-01-03,
    /// CHK-01-04).
    /// </summary>
    private void ParseCreateSchemaStmt(int m)
    {
        if (!EnterRecursion())
        {
            return;
        }

        EatToken();
        bool ifNotExists = _cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.NotKeyword;
        ParseOptIfNotExists();
        Trigger empty = Trigger.Lookahead;
        if (ParserKinds.IsColId(_cur))
        {
            EatToken();
        }
        else
        {
            LrReduce(LrMark());     // opt_single_name: EMPTY
            if (_cur != SyntaxKind.AuthorizationKeyword)
            {
                SyntaxError();
            }
        }

        if (_cur == SyntaxKind.AuthorizationKeyword)
        {
            EatToken();
            ParseRoleSpec();
            empty = Trigger.LastShifted;    // after the role bison begins the list without reading on
        }

        int list = LrMark();
        LrReduce(list, empty);      // OptSchemaEltList: EMPTY
        int first = -1;
        while (_cur is SyntaxKind.CreateKeyword or SyntaxKind.GrantKeyword && !_stopped)
        {
            if (first < 0)
            {
                first = _pos;
            }

            if (_cur == SyntaxKind.GrantKeyword)
            {
                ParseGrantStmt(schemaElement: true);
            }
            else
            {
                ParseCreateStmt(CreateContext.SchemaElement);
            }

            LrReduce(list);
        }

        if (ifNotExists && first >= 0)
        {
            Check(ParseErrorCode.SchemaIfNotExistsElements, Trigger.Lookahead, first);
        }

        LrReduce(m);
        LeaveRecursion();
    }
}
