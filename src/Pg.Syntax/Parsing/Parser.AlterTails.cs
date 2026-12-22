using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// The statements that rename an object, move it to another schema, give it an owner or bind it to an extension
/// (docs/grammar-spec/chunk-08.md, DP-08-09, DP-08-10; chunk-02.md, DP-02-20). Each shares its beginning, up to
/// the object's name, with the other ALTER statements of the kind, so these are tails.
/// </content>
internal sealed partial class Parser
{
    /// <summary>gram.y: RenameStmt (<c>RENAME TO name</c>). The current token is RENAME.</summary>
    private void ParseRenameTo()
    {
        EatToken();
        Expect(SyntaxKind.ToKeyword);
        ExpectColId();
    }

    /// <summary>gram.y: AlterOwnerStmt (<c>OWNER TO role</c>). The current token is OWNER.</summary>
    private void ParseOwnerTo()
    {
        EatToken();
        Expect(SyntaxKind.ToKeyword);
        ParseRoleSpec();
    }

    /// <summary>gram.y: AlterObjectSchemaStmt (<c>SET SCHEMA name</c>). The current token is SET.</summary>
    private void ParseSetSchema()
    {
        EatToken();
        Expect(SyntaxKind.SchemaKeyword);
        ExpectColId();
    }

    /// <summary>gram.y: AlterObjectDependsStmt (<c>[NO] DEPENDS ON EXTENSION name</c>), opt_no.</summary>
    private void ParseDependsOnExtension()
    {
        ParseOptKeyword(SyntaxKind.NoKeyword);
        Expect(SyntaxKind.DependsKeyword);
        Expect(SyntaxKind.OnKeyword);
        Expect(SyntaxKind.ExtensionKeyword);
        ExpectColId();
    }

    /// <summary>
    /// One of the tails RENAME TO, OWNER TO and SET SCHEMA, as far as the kind of object has them; the first token
    /// commits. Any other token is a syntax error at it.
    /// </summary>
    private void ParseRenameOwnerOrSchema(bool rename, bool owner, bool schema)
    {
        if (rename && _cur == SyntaxKind.RenameKeyword)
        {
            ParseRenameTo();
        }
        else if (owner && _cur == SyntaxKind.OwnerKeyword)
        {
            ParseOwnerTo();
        }
        else if (schema && _cur == SyntaxKind.SetKeyword)
        {
            ParseSetSchema();
        }
        else
        {
            SyntaxError();
        }
    }

    /// <summary>
    /// gram.y: RenameStmt, AlterOwnerStmt and AlterObjectSchemaStmt of the kinds that have no other ALTER
    /// statement: AGGREGATE, CONVERSION, LANGUAGE, LARGE OBJECT and SCHEMA. The current token is the kind.
    /// </summary>
    private void ParseAlterSimpleObject(int m)
    {
        switch (_cur)
        {
            case SyntaxKind.AggregateKeyword:
                EatToken();
                ParseAggregateWithArgtypes();
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
                break;

            case SyntaxKind.ConversionKeyword:
                EatToken();
                ParseAnyName();
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: true);
                break;

            case SyntaxKind.LargeKeyword:
                EatToken();
                Expect(SyntaxKind.ObjectKeyword);
                ParseNumericOnly();
                ParseRenameOwnerOrSchema(rename: false, owner: true, schema: false);
                break;

            case SyntaxKind.SchemaKeyword:
                EatToken();
                ExpectColId();
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
                break;

            default:
                // ALTER opt_procedural LANGUAGE name
                ParseOptKeyword(SyntaxKind.ProceduralKeyword);
                Expect(SyntaxKind.LanguageKeyword);
                ExpectColId();
                ParseRenameOwnerOrSchema(rename: true, owner: true, schema: false);
                break;
        }

        LrReduce(m);
    }
}
