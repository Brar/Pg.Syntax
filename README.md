# Pg.Syntax

A hand-written, recursive-descent parser for PostgreSQL 19's SQL syntax in C# 15 / .NET 11, with a full-fidelity,
typed, immutable syntax tree.

**Status: work in progress. Nothing is released, and there is no parser yet.** The infrastructure (milestone M0)
and the lexer (M1) exist: on 180,000 recorded inputs the lexer's token streams are exactly PostgreSQL's. The parser
starts with M2.

## Goals

- **The same syntax as PostgreSQL 19.0**: the same accept/reject decision as PostgreSQL's `raw_parser()`, and the same
  first error (message, SQLSTATE, position, detail, hint).
- **Idiomatic C#**: a hand-written lexer and recursive-descent parser. No generated LALR tables, no flex/bison
  emulation.
- **A tree for tools**: every character of the source round-trips; no per-token heap allocations; linear time; no
  stack overflow on deep input.

## How compatibility is checked

A real PostgreSQL 19.0, built from source with a small test module, is the ground truth. What it says about 170,000
inputs is recorded in [`tests/Pg.Syntax.Tests/Oracle`](tests/Pg.Syntax.Tests/Oracle): the statements of PostgreSQL's
own test suites, its documentation and extension scripts, and generated suites that cover every rule and every
parser state of `gram.y`. The tests compare this library with those recordings and need no PostgreSQL installation.

## Where to read more

- [`docs/plan.md`](docs/plan.md): the plan and its milestones.
- [`docs/design/`](docs/design/README.md): the designs of the lexer, the syntax tree, the test oracle and the
  procedural-language plugins.
- [`docs/grammar-spec/`](docs/grammar-spec/README.md): `gram.y` as recursive-descent procedures, nonterminal by
  nonterminal.

## Building

.NET SDK 11.0.100 or later:

```
dotnet build
dotnet test
```

## License

The [PostgreSQL License](LICENSE). The lexer, the parser and their messages are ported from PostgreSQL, and the
recorded test inputs come from PostgreSQL's sources; see [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

"Pg.Syntax" is not affiliated with or endorsed by the PostgreSQL Global Development Group.
