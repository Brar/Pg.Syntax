using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>The transaction statements (docs/grammar-spec/chunk-09.md, DP-09-18 to DP-09-21).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: TransactionStmt, TransactionStmtLegacy, opt_transaction, opt_transaction_chain. The current token is
    /// the statement's first keyword. BEGIN and END are statements at the top level only.
    /// </summary>
    private void ParseTransactionStmt()
    {
        int m = LrMark();
        SyntaxKind keyword = _cur;
        EatToken();
        switch (keyword)
        {
            case SyntaxKind.BeginKeyword:
                ParseOptTransaction();
                ParseTransactionModes();
                break;

            case SyntaxKind.StartKeyword:
                Expect(SyntaxKind.TransactionKeyword);
                ParseTransactionModes();
                break;

            case SyntaxKind.SavepointKeyword:
                ExpectColId();
                break;

            case SyntaxKind.ReleaseKeyword:
                ParseSavepointName();
                break;

            case SyntaxKind.PrepareKeyword:
                // PREPARE TRANSACTION Sconst; the caller has seen all three tokens.
                EatToken();
                EatToken();
                break;

            case SyntaxKind.CommitKeyword when _cur == SyntaxKind.PreparedKeyword:
            case SyntaxKind.RollbackKeyword when _cur == SyntaxKind.PreparedKeyword:
                EatToken();
                Expect(SyntaxKind.StringLiteralToken);
                break;

            default:
                // ABORT, COMMIT, END, ROLLBACK: opt_transaction, then the chain, or for ROLLBACK a savepoint.
                ParseOptTransaction();
                if (keyword == SyntaxKind.RollbackKeyword && _cur == SyntaxKind.ToKeyword)
                {
                    EatToken();
                    ParseSavepointName();
                    break;
                }

                int chain = LrMark();
                if (_cur == SyntaxKind.AndKeyword)
                {
                    EatToken();
                    TryEat(SyntaxKind.NoKeyword);
                    Expect(SyntaxKind.ChainKeyword);
                }

                LrReduce(chain);
                break;
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_transaction. WORK, TRANSACTION, or nothing.</summary>
    private void ParseOptTransaction()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.WorkKeyword or SyntaxKind.TransactionKeyword)
        {
            EatToken();
        }

        LrReduce(m);
    }

    /// <summary>
    /// <c>[SAVEPOINT] name</c> after RELEASE and ROLLBACK TO: SAVEPOINT is the keyword only before a name, otherwise
    /// it is the name (DP-09-18).
    /// </summary>
    private void ParseSavepointName()
    {
        if (_cur == SyntaxKind.SavepointKeyword && ParserKinds.IsColId(Peek()))
        {
            EatToken();
        }

        ExpectColId();
    }

    /// <summary>
    /// gram.y: transaction_mode_list_or_empty, transaction_mode_list, transaction_mode_item, iso_level. The items
    /// may be separated by commas or by nothing (DP-09-20).
    /// </summary>
    /// <param name="required">Whether the list may not be empty: gram.y's transaction_mode_list itself.</param>
    private void ParseTransactionModes(bool required = false)
    {
        int m = LrMark();
        if (required && !BeginsTransactionMode(_cur))
        {
            SyntaxError();
            return;
        }

        if (BeginsTransactionMode(_cur))
        {
            ParseTransactionMode();
            LrReduce(m);
            while (true)
            {
                if (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    ParseTransactionMode();
                }
                else if (BeginsTransactionMode(_cur))
                {
                    ParseTransactionMode();
                }
                else
                {
                    break;
                }

                LrReduce(m);
            }
        }

        LrReduce(m);            // transaction_mode_list_or_empty, also when empty
    }

    private static bool BeginsTransactionMode(SyntaxKind kind) =>
        kind is SyntaxKind.IsolationKeyword or SyntaxKind.ReadKeyword or SyntaxKind.DeferrableKeyword or SyntaxKind.NotKeyword;

    private void ParseTransactionMode()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.IsolationKeyword:
                {
                    EatToken();
                    Expect(SyntaxKind.LevelKeyword);
                    int level = LrMark();
                    if (_cur == SyntaxKind.ReadKeyword)
                    {
                        EatToken();
                        if (_cur is SyntaxKind.UncommittedKeyword or SyntaxKind.CommittedKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }
                    }
                    else if (_cur == SyntaxKind.RepeatableKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.ReadKeyword);
                    }
                    else
                    {
                        Expect(SyntaxKind.SerializableKeyword);
                    }

                    LrReduce(level);
                    break;
                }

            case SyntaxKind.ReadKeyword:
                EatToken();
                if (_cur is SyntaxKind.OnlyKeyword or SyntaxKind.WriteKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                break;

            case SyntaxKind.DeferrableKeyword:
                EatToken();
                break;

            case SyntaxKind.NotKeyword:
                EatToken();
                Expect(SyntaxKind.DeferrableKeyword);
                break;

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }
}
