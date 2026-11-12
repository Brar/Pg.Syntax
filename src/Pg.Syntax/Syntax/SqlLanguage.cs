using Pg.Syntax.Syntax;

// Configures the syntax generator for this assembly (syntax-tree.md §2, pl-plugins.md §5). From SyntaxKinds.manifest and
// the vendored kwlist.h it generates SyntaxKind, SyntaxFacts and SyntaxLanguageFacts. The node base arrives with the
// tree API (M2); until then only kinds and facts are generated.
[assembly: SyntaxLanguage("sql", KindEnum = "SyntaxKind", Namespace = "Pg.Syntax.Syntax")]
