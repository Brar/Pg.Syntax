using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// COPY (docs/grammar-spec/chunk-03.md, DP-03-20 to DP-03-23, CHK-03-02 to CHK-03-04).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: CopyStmt, opt_binary, opt_column_list, copy_from, opt_program, copy_file_name, copy_delimiter,
    /// opt_using. A table with a direction, or a query in parentheses that is always copied TO (DP-03-20,
    /// DP-03-21). The checks run when the statement is complete.
    /// </summary>
    private void ParseCopyStmt()
    {
        int m = LrMark();
        EatToken();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            // COPY ( PreparableStmt ) TO [PROGRAM] file [WITH] options
            EatToken();
            if (IsDataModification(_cur))
            {
                int statement = LrMark();
                LrReduce(statement);    // opt_with_clause: EMPTY
                ParseDataModification(statement);
            }
            else
            {
                ParseSelectStmt(dataModificationAllowed: true);
            }

            Expect(SyntaxKind.CloseParenToken);
            int to = _pos;
            Expect(SyntaxKind.ToKeyword);
            bool queryProgram = ParseOptProgram();
            bool queryStdio = ParseCopyFileName();
            ParseOptWith();
            bool inParentheses = ParseCopyOptions();
            if (queryProgram && queryStdio)
            {
                // After the parenthesis of the options bison completes the statement without reading on.
                Check(ParseErrorCode.CopyProgramStdio, inParentheses ? Trigger.LastShifted : Trigger.Lookahead, to);
            }

            LrReduce(m);
            return;
        }

        ParseOptKeyword(SyntaxKind.BinaryKeyword);
        ParseQualifiedName();
        int columns = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();        // columnList has the shape of name_list
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(columns);          // opt_column_list, also when empty
        bool from = _cur == SyntaxKind.FromKeyword;
        if (_cur is SyntaxKind.FromKeyword or SyntaxKind.ToKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        bool program = ParseOptProgram();
        bool stdio = ParseCopyFileName();

        // copy_delimiter: [USING] DELIMITERS 'string'. Its position is its first token.
        int delimiter = LrMark();
        int delimiterToken = -1;
        if (_cur is SyntaxKind.UsingKeyword or SyntaxKind.DelimitersKeyword)
        {
            delimiterToken = _pos;
            ParseOptKeyword(SyntaxKind.UsingKeyword);
            Expect(SyntaxKind.DelimitersKeyword);
            Expect(SyntaxKind.StringLiteralToken);
        }

        LrReduce(delimiter);
        ParseOptWith();
        ParseCopyOptions();
        int where = _cur == SyntaxKind.WhereKeyword ? _pos : -1;
        ParseWhereClause();
        if (program && stdio)
        {
            Check(ParseErrorCode.CopyProgramStdio, Trigger.Lookahead, delimiterToken);
        }
        else if (!from && where >= 0)
        {
            Check(ParseErrorCode.CopyWhereWithTo, Trigger.Lookahead, where);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_program. Returns whether PROGRAM is there.</summary>
    private bool ParseOptProgram()
    {
        int m = LrMark();
        bool program = TryEat(SyntaxKind.ProgramKeyword);
        LrReduce(m);
        return program;
    }

    /// <summary>gram.y: copy_file_name. A string, STDIN or STDOUT. Returns whether it is one of the two.</summary>
    private bool ParseCopyFileName()
    {
        if (_cur is SyntaxKind.StdinKeyword or SyntaxKind.StdoutKeyword)
        {
            EatToken();
            return true;
        }

        Expect(SyntaxKind.StringLiteralToken);
        return false;
    }

    /// <summary>gram.y: opt_with. WITH, whichever token the filter made of it, or nothing.</summary>
    private bool ParseOptWith()
    {
        int m = LrMark();
        bool written = _cur is SyntaxKind.WithKeyword or ParserKinds.WithLa;
        if (written)
        {
            EatToken();
        }

        LrReduce(m);
        return written;
    }

    /// <summary>
    /// gram.y: copy_options, copy_opt_list, copy_opt_item, opt_as, copy_generic_opt_list, copy_generic_opt_elem.
    /// The options in parentheses, or the old ones without separators; the two cannot be mixed (DP-03-21,
    /// DP-03-22). Returns whether they are in parentheses.
    /// </summary>
    private bool ParseCopyOptions()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            int generic = LrMark();
            while (true)
            {
                int element = LrMark();
                if (_cur == ParserKinds.FormatLa || ParserKinds.IsColLabel(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                ParseCopyGenericOptArg();
                LrReduce(element);
                LrReduce(generic);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
            return true;
        }

        int list = LrMark();
        LrReduce(list);             // copy_opt_list: EMPTY
        while (true)
        {
            int item = LrMark();
            switch (_cur)
            {
                case SyntaxKind.BinaryKeyword:
                case SyntaxKind.FreezeKeyword:
                case SyntaxKind.CsvKeyword:
                case SyntaxKind.JsonKeyword:
                case SyntaxKind.HeaderKeyword:
                    EatToken();
                    break;

                case SyntaxKind.DelimiterKeyword:
                case SyntaxKind.NullKeyword:
                case SyntaxKind.QuoteKeyword:
                case SyntaxKind.EscapeKeyword:
                    EatToken();
                    ParseOptKeyword(SyntaxKind.AsKeyword);
                    Expect(SyntaxKind.StringLiteralToken);
                    break;

                case SyntaxKind.EncodingKeyword:
                    EatToken();
                    Expect(SyntaxKind.StringLiteralToken);
                    break;

                case SyntaxKind.ForceKeyword:
                    // FORCE QUOTE | FORCE NOT NULL | FORCE NULL, then the columns or all of them.
                    EatToken();
                    if (_cur == SyntaxKind.NotKeyword)
                    {
                        EatToken();
                        Expect(SyntaxKind.NullKeyword);
                    }
                    else if (_cur is SyntaxKind.QuoteKeyword or SyntaxKind.NullKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        SyntaxError();
                    }

                    if (_cur == SyntaxKind.AsteriskToken)
                    {
                        EatToken();
                    }
                    else
                    {
                        ParseNameList();
                    }

                    break;

                default:
                    LrReduce(m);
                    return false;
            }

            LrReduce(item);
            LrReduce(list);
        }
    }

    /// <summary>
    /// gram.y: copy_generic_opt_arg, copy_generic_opt_arg_list, copy_generic_opt_arg_list_item. An option's value:
    /// a word, a string, a number, <c>*</c>, DEFAULT, a list of words in parentheses, or nothing (DP-03-23).
    /// </summary>
    private void ParseCopyGenericOptArg()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.AsteriskToken or SyntaxKind.DefaultKeyword)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            int list = LrMark();
            ParseBooleanOrString();
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseBooleanOrString();
                LrReduce(list);
            }

            Expect(SyntaxKind.CloseParenToken);
        }
        else if (BeginsVarValue(_cur))
        {
            ParseVarValue();
        }

        LrReduce(m);                // also when empty
    }

    /// <summary>gram.y: opt_boolean_or_string, where one is required. TRUE, FALSE, ON, a word or a string.</summary>
    private void ParseBooleanOrString()
    {
        if (_cur is SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.OnKeyword or SyntaxKind.StringLiteralToken
            || ParserKinds.IsNonReservedWord(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }
    }
}
