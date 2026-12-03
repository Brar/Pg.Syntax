using System.Runtime.CompilerServices;

// The lexer and the token storage are internal: the public tree API arrives with M2. The tests reach them directly,
// and so does Pg.Syntax.Testing, the shared test utilities that the tests, the benchmarks and OracleRunner use
// (plan: Solution layout). No other assembly sees internals; an architecture test checks that.
[assembly: InternalsVisibleTo("Pg.Syntax.Tests")]
[assembly: InternalsVisibleTo("Pg.Syntax.Testing")]
