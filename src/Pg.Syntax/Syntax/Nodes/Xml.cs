namespace Pg.Syntax.Syntax;

// The XML functions (docs/grammar-spec/chunk-13.md, chunk-14.md).

/// <summary><c>XMLELEMENT(NAME name [, XMLATTRIBUTES(...)] [, content, ...])</c></summary>
[SyntaxNode]
public sealed partial class XmlElementExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLELEMENT</c>.</summary>
    public partial SyntaxToken XmlelementKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The <c>NAME</c>.</summary>
    public partial SyntaxToken NameKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken Name { get; }

    /// <summary>The comma before the attributes, if there are any.</summary>
    [TokenKinds("CommaToken")]
    public partial SyntaxToken? AttributesCommaToken { get; }

    /// <summary>The attributes, if there are any.</summary>
    public partial XmlAttributesSyntax? Attributes { get; }

    /// <summary>The comma before the content, if there is any.</summary>
    [TokenKinds("CommaToken")]
    public partial SyntaxToken? ContentCommaToken { get; }

    /// <summary>The content.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Content { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: xml_attributes. <c>XMLATTRIBUTES(value AS name, ...)</c>.</summary>
[SyntaxNode]
public sealed partial class XmlAttributesSyntax : SyntaxNode
{
    /// <summary>The <c>XMLATTRIBUTES</c>.</summary>
    public partial SyntaxToken XmlattributesKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The attributes.</summary>
    public partial SeparatedSyntaxList<LabeledExpressionSyntax> Attributes { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: labeled_expr. <c>expression [AS label]</c>.</summary>
[SyntaxNode]
public sealed partial class LabeledExpressionSyntax : SyntaxNode
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The label, if there is one.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken? Label { get; }
}

/// <summary>gram.y: labeled_expr_list. <c>XMLFOREST(value AS name, ...)</c>.</summary>
[SyntaxNode]
public sealed partial class XmlForestExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLFOREST</c>.</summary>
    public partial SyntaxToken XmlforestKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The elements.</summary>
    public partial SeparatedSyntaxList<LabeledExpressionSyntax> Elements { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>XMLEXISTS(path PASSING document)</c></summary>
[SyntaxNode]
public sealed partial class XmlExistsExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLEXISTS</c>.</summary>
    public partial SyntaxToken XmlexistsKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The path.</summary>
    public partial ExpressionSyntax Path { get; }

    /// <summary>The PASSING clause.</summary>
    public partial XmlPassingClauseSyntax Passing { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: xmlexists_argument. <c>PASSING [BY REF] document [BY REF]</c>.</summary>
[SyntaxNode]
public sealed partial class XmlPassingClauseSyntax : SyntaxNode
{
    /// <summary>The <c>PASSING</c>.</summary>
    public partial SyntaxToken PassingKeyword { get; }

    /// <summary>BY REF or BY VALUE before the document, if it is there.</summary>
    public partial XmlPassingMechanismSyntax? MechanismBefore { get; }

    /// <summary>The document.</summary>
    public partial ExpressionSyntax Document { get; }

    /// <summary>BY REF or BY VALUE behind the document, if it is there.</summary>
    public partial XmlPassingMechanismSyntax? MechanismAfter { get; }
}

/// <summary>gram.y: xml_passing_mech. <c>BY REF</c> or <c>BY VALUE</c>, which PostgreSQL ignores.</summary>
[SyntaxNode]
public sealed partial class XmlPassingMechanismSyntax : SyntaxNode
{
    /// <summary>The <c>BY</c>.</summary>
    public partial SyntaxToken ByKeyword { get; }

    /// <summary><c>REF</c> or <c>VALUE</c>.</summary>
    [TokenKinds("RefKeyword", "ValueKeyword")]
    public partial SyntaxToken MechanismKeyword { get; }
}

/// <summary>gram.y: document_or_content, xml_whitespace_option. <c>XMLPARSE(DOCUMENT text [PRESERVE WHITESPACE])</c>.</summary>
[SyntaxNode]
public sealed partial class XmlParseExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLPARSE</c>.</summary>
    public partial SyntaxToken XmlparseKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary><c>DOCUMENT</c> or <c>CONTENT</c>.</summary>
    [TokenKinds("DocumentKeyword", "ContentKeyword")]
    public partial SyntaxToken DocumentOrContentKeyword { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary><c>PRESERVE</c> or <c>STRIP</c>, if it is there.</summary>
    [TokenKinds("PreserveKeyword", "StripKeyword")]
    public partial SyntaxToken? WhitespaceOptionKeyword { get; }

    /// <summary>The <c>WHITESPACE</c>, if it is there.</summary>
    public partial SyntaxToken? WhitespaceKeyword { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>XMLPI(NAME name [, content])</c></summary>
[SyntaxNode]
public sealed partial class XmlPiExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLPI</c>.</summary>
    public partial SyntaxToken XmlpiKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The <c>NAME</c>.</summary>
    public partial SyntaxToken NameKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken Name { get; }

    /// <summary>The <c>,</c>, if it is there.</summary>
    public partial SyntaxToken? CommaToken { get; }

    /// <summary>The content, if there is one.</summary>
    public partial ExpressionSyntax? Content { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>
/// gram.y: xml_root_version, opt_xml_root_standalone. <c>XMLROOT(xml, VERSION version | NO VALUE [, STANDALONE YES |
/// NO | NO VALUE])</c>.
/// </summary>
[SyntaxNode]
public sealed partial class XmlRootExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLROOT</c>.</summary>
    public partial SyntaxToken XmlrootKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>,</c>.</summary>
    public partial SyntaxToken CommaToken { get; }

    /// <summary>The <c>VERSION</c>.</summary>
    public partial SyntaxToken VersionKeyword { get; }

    /// <summary>The version; null for NO VALUE.</summary>
    public partial ExpressionSyntax? Version { get; }

    /// <summary>The <c>NO</c> of NO VALUE, if it is there.</summary>
    [TokenKinds("NoKeyword")]
    public partial SyntaxToken? VersionNoKeyword { get; }

    /// <summary>The <c>VALUE</c> of NO VALUE, if it is there.</summary>
    [TokenKinds("ValueKeyword")]
    public partial SyntaxToken? VersionValueKeyword { get; }

    /// <summary>The STANDALONE part, if there is one.</summary>
    public partial XmlRootStandaloneSyntax? Standalone { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: opt_xml_root_standalone. <c>, STANDALONE YES | NO | NO VALUE</c>.</summary>
[SyntaxNode]
public sealed partial class XmlRootStandaloneSyntax : SyntaxNode
{
    /// <summary>The <c>,</c>.</summary>
    public partial SyntaxToken CommaToken { get; }

    /// <summary>The <c>STANDALONE</c>.</summary>
    public partial SyntaxToken StandaloneKeyword { get; }

    /// <summary><c>YES</c> or <c>NO</c>.</summary>
    [TokenKinds("YesKeyword", "NoKeyword")]
    public partial SyntaxToken AnswerKeyword { get; }

    /// <summary>The <c>VALUE</c>, if it is there.</summary>
    public partial SyntaxToken? ValueKeyword { get; }
}

/// <summary>gram.y: xml_indent_option. <c>XMLSERIALIZE(CONTENT xml AS type [[NO] INDENT])</c>.</summary>
[SyntaxNode]
public sealed partial class XmlSerializeExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>XMLSERIALIZE</c>.</summary>
    public partial SyntaxToken XmlserializeKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary><c>DOCUMENT</c> or <c>CONTENT</c>.</summary>
    [TokenKinds("DocumentKeyword", "ContentKeyword")]
    public partial SyntaxToken DocumentOrContentKeyword { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The type.</summary>
    public partial SimpleTypeNameSyntax Type { get; }

    /// <summary>The <c>NO</c>, if it is there.</summary>
    public partial SyntaxToken? NoKeyword { get; }

    /// <summary>The <c>INDENT</c>, if it is there.</summary>
    public partial SyntaxToken? IndentKeyword { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}
