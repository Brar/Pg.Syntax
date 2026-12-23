using Pg.Syntax.Syntax;

// Configures the syntax generator for this assembly (syntax-tree.md §2, pl-plugins.md §5). From SyntaxKinds.manifest and
// the vendored kwlist.h it generates SyntaxKind, SyntaxFacts and SyntaxLanguageFacts, and from the node declarations in
// Nodes/ the rest of the node classes and the visitors.
[assembly: SyntaxLanguage("sql", KindEnum = "SyntaxKind", NodeBase = typeof(SyntaxNode), NodeOrToken = typeof(SyntaxNodeOrToken))]
