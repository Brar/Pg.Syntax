# Vendored PostgreSQL files

Byte-exact copies of files from PostgreSQL at the pinned commit (plan: Solution layout, Reference copy). They let the
build and the tests run without a PostgreSQL checkout.

| File | Upstream path | Used for |
|---|---|---|
| `PG_COMMIT` | (the pinned REL_19_STABLE commit) | every tool and test that names the PostgreSQL version |
| `kwlist.h` | `src/include/parser/kwlist.h` | the keyword table (499 keywords with categories and bare-label flags) |
| `errcodes.txt` | `src/backend/utils/errcodes.txt` | SQLSTATE names (later: the PL/pgSQL condition table) |

`FILES.tsv` lists each file's SHA-256, upstream path and name. Two tests pin the files
(`tests/Pg.Syntax.Tests/Vendor/VendoredFilesTests.cs`): one checks the hashes and always runs; the other compares
the bytes with `git show <PG_COMMIT>:<path>` and runs when `refs/postgresql` exists.

Never edit these files. `.gitattributes` marks the folder `-text`, so git never changes their line endings.

To move the pin (plan: one deliberate commit): update `PG_COMMIT`, copy the files again with
`git -C refs/postgresql show <commit>:<upstream path> > vendor/postgresql/<name>`, update the hashes in `FILES.tsv`,
then follow the plan's re-pin procedure (rebuild the oracle, re-record, review the diffs, update the docs).

The files are covered by the PostgreSQL License; see [`../../THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md).
