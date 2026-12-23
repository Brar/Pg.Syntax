using System.Runtime.CompilerServices;

// The lexer, the parser and the token storage are internal; what is public is the tree (Syntax/) and its options. The
// tests reach the internals directly, and so does Pg.Syntax.Testing, the shared test utilities that the tests, the
// benchmarks and OracleRunner use (plan: Solution layout). No other assembly sees internals; an architecture test checks
// that.
[assembly: InternalsVisibleTo("Pg.Syntax.Tests")]
[assembly: InternalsVisibleTo("Pg.Syntax.Testing")]
