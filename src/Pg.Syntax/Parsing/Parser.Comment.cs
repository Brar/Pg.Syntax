using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// COMMENT and SECURITY LABEL (docs/grammar-spec/chunk-06.md, DP-06-04, DP-06-14, DP-06-15).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: CommentStmt, comment_text, SecLabelStmt, opt_provider, security_label. The kind of object decides
    /// how it is named; SECURITY LABEL has fewer kinds than COMMENT. DOMAIN after CONSTRAINT name ON is the
    /// keyword only before a name (DP-06-14, DP-06-15).
    /// </summary>
    private void ParseCommentOrSecLabelStmt()
    {
        int m = LrMark();
        bool comment = _cur == SyntaxKind.CommentKeyword;
        EatToken();
        if (!comment)
        {
            Expect(SyntaxKind.LabelKeyword);
            int provider = LrMark();
            if (_cur == SyntaxKind.ForKeyword)
            {
                EatToken();
                if (_cur == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }
            }

            LrReduce(provider);     // opt_provider, also when empty
        }

        Expect(SyntaxKind.OnKeyword);
        if (TryParseObjectTypeAnyName())
        {
            ParseAnyName();
        }
        else if (_cur == SyntaxKind.ColumnKeyword)
        {
            EatToken();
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

                case SyntaxKind.LargeKeyword:
                    EatToken();
                    Expect(SyntaxKind.ObjectKeyword);
                    ParseNumericOnly();
                    break;

                case SyntaxKind.OperatorKeyword when comment:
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

                case SyntaxKind.ConstraintKeyword when comment:
                    EatToken();
                    ExpectColId();
                    Expect(SyntaxKind.OnKeyword);
                    if (_cur == SyntaxKind.DomainKeyword && ParserKinds.IsColId(Peek()))
                    {
                        EatToken();
                    }

                    ParseAnyName();
                    break;

                case SyntaxKind.PolicyKeyword or SyntaxKind.RuleKeyword or SyntaxKind.TriggerKeyword when comment:
                    EatToken();
                    ExpectColId();
                    Expect(SyntaxKind.OnKeyword);
                    ParseAnyName();
                    break;

                case SyntaxKind.TransformKeyword when comment:
                    EatToken();
                    Expect(SyntaxKind.ForKeyword);
                    ParseTypename(out _);
                    Expect(SyntaxKind.LanguageKeyword);
                    ExpectColId();
                    break;

                case SyntaxKind.CastKeyword when comment:
                    EatToken();
                    Expect(SyntaxKind.OpenParenToken);
                    ParseTypename(out _);
                    Expect(SyntaxKind.AsKeyword);
                    ParseTypename(out _);
                    Expect(SyntaxKind.CloseParenToken);
                    break;

                default:
                    SyntaxErrorAfterEmptyRule();    // opt_procedural
                    return;
            }
        }

        Expect(SyntaxKind.IsKeyword);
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

    /// <summary>
    /// gram.y: object_type_any_name. A kind of object that is named by a qualified name. Returns false, with
    /// nothing shifted, if the current token begins none.
    /// </summary>
    private bool TryParseObjectTypeAnyName()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.TableKeyword:
            case SyntaxKind.SequenceKeyword:
            case SyntaxKind.ViewKeyword:
            case SyntaxKind.IndexKeyword:
            case SyntaxKind.CollationKeyword:
            case SyntaxKind.ConversionKeyword:
            case SyntaxKind.StatisticsKeyword:
                EatToken();
                return true;

            case SyntaxKind.MaterializedKeyword:
                EatToken();
                Expect(SyntaxKind.ViewKeyword);
                break;

            case SyntaxKind.ForeignKeyword when Peek() == SyntaxKind.TableKeyword:
                EatToken();
                EatToken();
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

                break;

            default:
                return false;
        }

        LrReduce(m);
        return true;
    }

    /// <summary>
    /// gram.y: object_type_name, drop_type_name. A kind of object that is named by one name. Returns false, with
    /// nothing shifted, if the current token begins none.
    /// </summary>
    private bool TryParseObjectTypeName()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.ExtensionKeyword:
            case SyntaxKind.PublicationKeyword:
            case SyntaxKind.SchemaKeyword:
            case SyntaxKind.ServerKeyword:
            case SyntaxKind.DatabaseKeyword:
            case SyntaxKind.RoleKeyword:
            case SyntaxKind.SubscriptionKeyword:
            case SyntaxKind.TablespaceKeyword:
                EatToken();
                return true;

            case SyntaxKind.AccessKeyword:
                EatToken();
                Expect(SyntaxKind.MethodKeyword);
                break;

            case SyntaxKind.EventKeyword:
                EatToken();
                Expect(SyntaxKind.TriggerKeyword);
                break;

            case SyntaxKind.ForeignKeyword:
                EatToken();
                Expect(SyntaxKind.DataKeyword);
                Expect(SyntaxKind.WrapperKeyword);
                break;

            case SyntaxKind.ProceduralKeyword:
            case SyntaxKind.LanguageKeyword:
                ParseOptKeyword(SyntaxKind.ProceduralKeyword);
                Expect(SyntaxKind.LanguageKeyword);
                break;

            default:
                return false;
        }

        LrReduce(m);
        return true;
    }
}
