using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Languages, access methods, casts, transforms and conversions, and ALTER COLLATION and ALTER TEXT SEARCH
/// (docs/grammar-spec/chunk-04.md, DP-04-18; chunk-06.md, DP-06-24; chunk-08.md, DP-08-02, DP-08-03, DP-08-05,
/// DP-08-06; chunk-10.md, DP-10-05, DP-10-06, DP-10-08).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// The statements whose rule has opt_or_replace after CREATE, which is done; the current token begins the rest:
    /// CreateFunctionStmt, DefineStmt (AGGREGATE), CreatePLangStmt, CreateTransformStmt, CreateTrigStmt and
    /// RuleStmt (DP-07-28, DP-08-05, DP-05-11).
    /// </summary>
    /// <param name="create">The CREATE token.</param>
    /// <param name="orReplace">Whether OR REPLACE is written.</param>
    private void ParseCreateAfterOptOrReplace(int m, int create, bool orReplace)
    {
        switch (_cur)
        {
            case SyntaxKind.TriggerKeyword:
            case SyntaxKind.ConstraintKeyword:
                ParseCreateTrigStmt(m, create, orReplace);
                break;

            case SyntaxKind.RuleKeyword:
                ParseRuleStmt(m);
                break;

            case SyntaxKind.AggregateKeyword:
                ParseCreateAggregate(m);
                break;

            case SyntaxKind.TransformKeyword:
                ParseCreateTransformStmt(m);
                break;

            case SyntaxKind.TrustedKeyword:
            case SyntaxKind.ProceduralKeyword:
            case SyntaxKind.LanguageKeyword:
                ParseCreatePLangStmt(m);
                break;

            default:
                ParseCreateFunctionStmt(m);
                break;
        }
    }

    /// <summary>
    /// gram.y: CreatePLangStmt, opt_trusted, opt_procedural, handler_name, opt_inline_handler, validator_clause,
    /// opt_validator. The current token is TRUSTED, PROCEDURAL or LANGUAGE. The handlers follow in a fixed order
    /// (DP-04-18).
    /// </summary>
    private void ParseCreatePLangStmt(int m)
    {
        ParseOptKeyword(SyntaxKind.TrustedKeyword);
        ParseOptKeyword(SyntaxKind.ProceduralKeyword);
        Expect(SyntaxKind.LanguageKeyword);
        ExpectColId();
        if (_cur == SyntaxKind.HandlerKeyword)
        {
            EatToken();
            ParseAnyName();         // handler_name has the shape of any_name
            int q = LrMark();
            if (_cur == SyntaxKind.InlineKeyword)
            {
                EatToken();
                ParseAnyName();
            }

            LrReduce(q);            // opt_inline_handler, also when empty
            q = LrMark();
            if (_cur == SyntaxKind.ValidatorKeyword)
            {
                EatToken();
                ParseAnyName();
            }
            else if (_cur == SyntaxKind.NoKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ValidatorKeyword);
            }

            LrReduce(q);            // opt_validator, also when empty
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: CreateTransformStmt, transform_element_list. The current token is TRANSFORM. One or both of the
    /// directions FROM SQL and TO SQL, each once (DP-08-06).
    /// </summary>
    private void ParseCreateTransformStmt(int m)
    {
        EatToken();
        Expect(SyntaxKind.ForKeyword);
        ParseTypename(out _);
        Expect(SyntaxKind.LanguageKeyword);
        ExpectColId();
        Expect(SyntaxKind.OpenParenToken);
        int list = LrMark();
        SyntaxKind direction = _cur;
        if (direction is not (SyntaxKind.FromKeyword or SyntaxKind.ToKeyword))
        {
            SyntaxError();
            return;
        }

        ParseTransformElement();
        if (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            Expect(direction == SyntaxKind.FromKeyword ? SyntaxKind.ToKeyword : SyntaxKind.FromKeyword);
            if (!_stopped)
            {
                ParseTransformElementRest();
            }
        }

        LrReduce(list);
        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    private void ParseTransformElement()
    {
        EatToken();
        ParseTransformElementRest();
    }

    /// <summary>The rest of a transform's element after FROM or TO: <c>SQL WITH FUNCTION signature</c>.</summary>
    private void ParseTransformElementRest()
    {
        Expect(SyntaxKind.SqlKeyword);
        Expect(SyntaxKind.WithKeyword);
        Expect(SyntaxKind.FunctionKeyword);
        ParseFunctionWithArgtypes();
    }

    /// <summary>
    /// gram.y: CreateAmStmt, am_type, CreateCastStmt, cast_context, CreateConversionStmt. The current token is
    /// ACCESS, CAST, DEFAULT or CONVERSION. After a cast's types, WITH and WITHOUT must be the plain tokens
    /// (DP-08-02, DP-08-03, DP-10-08).
    /// </summary>
    private void ParseCreateCastOrConversion(int m)
    {
        switch (_cur)
        {
            case SyntaxKind.AccessKeyword:
                EatToken();
                Expect(SyntaxKind.MethodKeyword);
                ExpectColId();
                Expect(SyntaxKind.TypeKeyword);
                if (_cur is SyntaxKind.IndexKeyword or SyntaxKind.TableKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                Expect(SyntaxKind.HandlerKeyword);
                ParseAnyName();
                break;

            case SyntaxKind.CastKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.OpenParenToken);
                    ParseTypename(out _);
                    Expect(SyntaxKind.AsKeyword);
                    ParseTypename(out _);
                    Expect(SyntaxKind.CloseParenToken);
                    if (_cur == SyntaxKind.WithKeyword)
                    {
                        EatToken();
                        if (_cur == SyntaxKind.FunctionKeyword)
                        {
                            EatToken();
                            ParseFunctionWithArgtypes();
                        }
                        else
                        {
                            Expect(SyntaxKind.InoutKeyword);
                        }
                    }
                    else
                    {
                        Expect(SyntaxKind.WithoutKeyword);
                        Expect(SyntaxKind.FunctionKeyword);
                    }

                    int context = LrMark();
                    if (_cur == SyntaxKind.AsKeyword)
                    {
                        EatToken();
                        if (_cur is SyntaxKind.ImplicitKeyword or SyntaxKind.AssignmentKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }
                    }

                    LrReduce(context);      // cast_context, also when empty
                    break;
                }

            default:
                // CREATE opt_default CONVERSION any_name FOR 'encoding' TO 'encoding' FROM any_name
                ParseOptKeyword(SyntaxKind.DefaultKeyword);
                Expect(SyntaxKind.ConversionKeyword);
                ParseAnyName();
                Expect(SyntaxKind.ForKeyword);
                Expect(SyntaxKind.StringLiteralToken);
                Expect(SyntaxKind.ToKeyword);
                Expect(SyntaxKind.StringLiteralToken);
                Expect(SyntaxKind.FromKeyword);
                ParseAnyName();
                break;
        }

        LrReduce(m);
    }

    /// <summary>gram.y: any_name_list.</summary>
    private void ParseAnyNameList()
    {
        int list = LrMark();
        ParseAnyName();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseAnyName();
            LrReduce(list);
        }
    }

    /// <summary>gram.y: any_with. WITH, whichever token the filter made of it.</summary>
    private void ExpectAnyWith()
    {
        if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: AlterCollationStmt, AlterTSDictionaryStmt, AlterTSConfigurationStmt. The current token is COLLATION
    /// or TEXT. Other statements share the beginning up to the name (DP-10-05, DP-10-06).
    /// </summary>
    private void ParseAlterCollationOrTextSearch(int m)
    {
        if (_cur == SyntaxKind.CollationKeyword)
        {
            EatToken();
            ParseAnyName();
            if (_stopped)
            {
                return;
            }

            if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.SetKeyword or SyntaxKind.OwnerKeyword)
            {
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
                LrReduce(m);
                return;
            }

            Expect(SyntaxKind.RefreshKeyword);
            Expect(SyntaxKind.VersionKeyword);
            LrReduce(m);
            return;
        }

        EatToken();
        Expect(SyntaxKind.SearchKeyword);
        SyntaxKind kind = _cur;
        if (kind is not (SyntaxKind.ParserKeyword or SyntaxKind.DictionaryKeyword or SyntaxKind.TemplateKeyword or SyntaxKind.ConfigurationKeyword))
        {
            SyntaxError();
            return;
        }

        EatToken();
        ParseAnyName();
        if (_stopped)
        {
            return;
        }

        if (_cur is SyntaxKind.RenameKeyword or SyntaxKind.SetKeyword or SyntaxKind.OwnerKeyword)
        {
            // A parser and a template have no owner.
            ParseRenameOwnerOrSchema(
                rename: true, owner: kind is SyntaxKind.DictionaryKeyword or SyntaxKind.ConfigurationKeyword, schema: true);
            LrReduce(m);
            return;
        }

        if (kind == SyntaxKind.DictionaryKeyword)
        {
            ParseDefinition();
            LrReduce(m);
            return;
        }

        if (kind != SyntaxKind.ConfigurationKeyword)
        {
            SyntaxError();
            return;
        }

        switch (_cur)
        {
            case SyntaxKind.AddKeyword:
                EatToken();
                Expect(SyntaxKind.MappingKeyword);
                Expect(SyntaxKind.ForKeyword);
                ParseNameList();
                ExpectAnyWith();
                ParseAnyNameList();
                break;

            case SyntaxKind.AlterKeyword:
                EatToken();
                Expect(SyntaxKind.MappingKeyword);
                if (_cur != SyntaxKind.ReplaceKeyword)
                {
                    Expect(SyntaxKind.ForKeyword);
                    ParseNameList();
                }

                if (_cur == SyntaxKind.ReplaceKeyword)
                {
                    EatToken();
                    ParseAnyName();
                    ExpectAnyWith();
                    ParseAnyName();
                }
                else
                {
                    ExpectAnyWith();
                    ParseAnyNameList();
                }

                break;

            case SyntaxKind.DropKeyword:
                EatToken();
                Expect(SyntaxKind.MappingKeyword);
                if (_cur == SyntaxKind.IfKeyword)
                {
                    EatToken();
                    Expect(SyntaxKind.ExistsKeyword);
                }

                Expect(SyntaxKind.ForKeyword);
                ParseNameList();
                break;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }
}
