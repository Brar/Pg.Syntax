using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// DROP of the objects that are named by a plain name, a qualified name or a type (docs/grammar-spec/chunk-06.md,
/// DP-06-08 to DP-06-11; chunk-04.md, DP-04-02; chunk-09.md, DP-09-13; chunk-10.md, DP-10-03).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: DropStmt, object_type_any_name, drop_type_name, object_type_name_on_any_name, opt_procedural,
    /// DropdbStmt, drop_option_list, drop_option, opt_with, DropTableSpaceStmt, DropSubscriptionStmt. The object's
    /// kind decides how it is named (DP-06-09, DP-06-10).
    /// </summary>
    private void ParseDropStmt()
    {
        int m = LrMark();
        EatToken();
        int kind = LrMark();
        SyntaxKind next = Peek();
        switch (_cur)
        {
            // The kinds that take a list of qualified names.
            case SyntaxKind.TableKeyword:
            case SyntaxKind.SequenceKeyword:
            case SyntaxKind.ViewKeyword:
            case SyntaxKind.CollationKeyword:
            case SyntaxKind.ConversionKeyword:
            case SyntaxKind.StatisticsKeyword:
                EatToken();
                ParseDropAnyNames();
                break;

            case SyntaxKind.MaterializedKeyword:
                EatToken();
                Expect(SyntaxKind.ViewKeyword);
                LrReduce(kind);
                ParseDropAnyNames();
                break;

            case SyntaxKind.ForeignKeyword when next == SyntaxKind.TableKeyword:
                EatToken();
                EatToken();
                LrReduce(kind);
                ParseDropAnyNames();
                break;

            case SyntaxKind.TextKeyword:
                EatToken();
                Expect(SyntaxKind.SearchKeyword);
                if (_cur is SyntaxKind.ParserKeyword or SyntaxKind.DictionaryKeyword or SyntaxKind.TemplateKeyword or SyntaxKind.ConfigurationKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                LrReduce(kind);
                ParseDropAnyNames();
                break;

            case SyntaxKind.IndexKeyword:
                // CONCURRENTLY is never a name, so it is the keyword.
                EatToken();
                TryEat(SyntaxKind.ConcurrentlyKeyword);
                ParseDropAnyNames();
                break;

            // The kinds that take a list of plain names.
            case SyntaxKind.ExtensionKeyword:
            case SyntaxKind.PublicationKeyword:
            case SyntaxKind.SchemaKeyword:
            case SyntaxKind.ServerKeyword:
                EatToken();
                ParseDropNames();
                break;

            case SyntaxKind.AccessKeyword:
                EatToken();
                Expect(SyntaxKind.MethodKeyword);
                LrReduce(kind);
                ParseDropNames();
                break;

            case SyntaxKind.EventKeyword:
                EatToken();
                Expect(SyntaxKind.TriggerKeyword);
                LrReduce(kind);
                ParseDropNames();
                break;

            case SyntaxKind.ForeignKeyword:
                EatToken();
                Expect(SyntaxKind.DataKeyword);
                Expect(SyntaxKind.WrapperKeyword);
                LrReduce(kind);
                ParseDropNames();
                break;

            case SyntaxKind.ProceduralKeyword:
            case SyntaxKind.LanguageKeyword:
                // drop_type_name: opt_procedural LANGUAGE
                TryEat(SyntaxKind.ProceduralKeyword);
                LrReduce(kind);
                Expect(SyntaxKind.LanguageKeyword);
                LrReduce(kind);
                ParseDropNames();
                break;

            // name ON qualified name
            case SyntaxKind.PolicyKeyword:
            case SyntaxKind.RuleKeyword:
            case SyntaxKind.TriggerKeyword:
                EatToken();
                ParseOptIfExists();
                ExpectColId();
                Expect(SyntaxKind.OnKeyword);
                ParseAnyName();
                ParseOptDropBehavior();
                break;

            case SyntaxKind.TypeKeyword:
            case SyntaxKind.DomainKeyword:
                {
                    EatToken();
                    ParseOptIfExists();
                    int list = LrMark();
                    ParseTypename(out _);
                    LrReduce(list);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        ParseTypename(out _);
                        LrReduce(list);
                    }

                    ParseOptDropBehavior();
                    break;
                }

            case SyntaxKind.DatabaseKeyword:
                EatToken();
                ParseOptIfExists();
                ExpectColId();
                if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa or SyntaxKind.OpenParenToken)
                {
                    // opt_with '(' drop_option_list ')': the only option is FORCE.
                    int with = LrMark();
                    if (_cur != SyntaxKind.OpenParenToken)
                    {
                        EatToken();
                    }

                    LrReduce(with);
                    Expect(SyntaxKind.OpenParenToken);
                    int list = LrMark();
                    Expect(SyntaxKind.ForceKeyword);
                    LrReduce(list);
                    while (_cur == SyntaxKind.CommaToken)
                    {
                        EatToken();
                        Expect(SyntaxKind.ForceKeyword);
                        LrReduce(list);
                    }

                    Expect(SyntaxKind.CloseParenToken);
                }

                break;

            case SyntaxKind.TablespaceKeyword:
                EatToken();
                ParseOptIfExists();
                ExpectColId();
                break;

            case SyntaxKind.SubscriptionKeyword:
                EatToken();
                ParseOptIfExists();
                ExpectColId();
                ParseOptDropBehavior();
                break;

            case SyntaxKind.OperatorKeyword:
            case SyntaxKind.FunctionKeyword:
            case SyntaxKind.ProcedureKeyword:
            case SyntaxKind.RoutineKeyword:
            case SyntaxKind.AggregateKeyword:
            case SyntaxKind.CastKeyword:
            case SyntaxKind.TransformKeyword:
                ParseDropBySignature();
                break;

            case SyntaxKind.OwnedKeyword:
            case SyntaxKind.UserKeyword:
            case SyntaxKind.RoleKeyword:
            case SyntaxKind.GroupKeyword:
                ParseDropRoles();
                break;

            default:
                SyntaxErrorAfterEmptyRule();        // opt_procedural
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// IF EXISTS, where the tokens are part of the statement's own rule. IF is that only before EXISTS; otherwise it
    /// is the object's name (DP-06-08).
    /// </summary>
    private void ParseOptIfExists()
    {
        if (_cur == SyntaxKind.IfKeyword && Peek() == SyntaxKind.ExistsKeyword)
        {
            EatToken();
            EatToken();
        }
    }

    /// <summary>gram.y: any_name_list, with IF EXISTS before it and opt_drop_behavior after it.</summary>
    private void ParseDropAnyNames()
    {
        ParseOptIfExists();
        int list = LrMark();
        ParseAnyName();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseAnyName();
            LrReduce(list);
        }

        ParseOptDropBehavior();
    }

    /// <summary>gram.y: name_list, with IF EXISTS before it and opt_drop_behavior after it.</summary>
    private void ParseDropNames()
    {
        ParseOptIfExists();
        ParseNameList();
        ParseOptDropBehavior();
    }
}
