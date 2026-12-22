using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <summary>
/// The token whose reading orders a parser diagnostic in PostgreSQL's time (syntax-tree.md §3.8, "Trigger"): the
/// lookahead, or the last token shifted where bison reduces without reading a lookahead.
/// </summary>
internal enum Trigger : byte
{
    /// <summary>Bison has read the next token when it raises this.</summary>
    Lookahead,

    /// <summary>Bison raises this in a state that needs no lookahead: before the next token is read.</summary>
    LastShifted,
}

/// <summary>The errors of gram.y, by their place in docs/grammar-spec.</summary>
internal enum ParseErrorCode : byte
{
    None,

    /// <summary>base_yyerror: <c>syntax error at or near "…"</c>.</summary>
    SyntaxError,

    /// <summary>Bison's stack limit (YYMAXDEPTH): <c>memory exhausted at or near "…"</c>.</summary>
    MemoryExhausted,

    /// <summary>check_indirection and makeColumnRef: <c>improper use of "*" at or near "…"</c>.</summary>
    ImproperUseOfStar,

    /// <summary>CHK-13-01.</summary>
    OverlapsLeftParameters,

    /// <summary>CHK-13-02.</summary>
    OverlapsRightParameters,

    /// <summary>CHK-13-03.</summary>
    UniquePredicateNotImplemented,

    /// <summary>CHK-14-08.</summary>
    TypeModifierParameterName,

    /// <summary>CHK-14-09.</summary>
    TypeModifierOrderBy,

    /// <summary>CHK-12-07.</summary>
    FloatPrecisionTooSmall,

    /// <summary>CHK-12-08.</summary>
    FloatPrecisionTooLarge,
}

/// <summary>
/// A diagnostic of the parser, without its text (syntax-tree.md §4.2): what it says, where it points, and the key
/// that orders it among the lexer's and the filter's diagnostics.
/// </summary>
/// <param name="RaiseIndex">The index of the core token PostgreSQL was reading when it raised this.</param>
/// <param name="Sequence">The order of raising among the parser's diagnostics.</param>
/// <param name="Position">The UTF-16 offset of the cursor position, or -1 for none.</param>
/// <param name="NearToken">For the messages that end in "at or near": the token they name.</param>
internal readonly record struct ParseDiagnostic(ParseErrorCode Code, int RaiseIndex, int Sequence, int Position, int NearToken);

/// <summary>The texts of the parser's diagnostics.</summary>
internal static class ParseMessages
{
    public static RenderedDiagnostic Render(LexedText lexed, ParseDiagnostic diagnostic)
    {
        (string message, string sqlState, bool near) = diagnostic.Code switch
        {
            ParseErrorCode.SyntaxError => ("syntax error", "42601", true),
            ParseErrorCode.MemoryExhausted => ("memory exhausted", "42601", true),
            ParseErrorCode.ImproperUseOfStar => ("improper use of \"*\"", "42601", true),
            ParseErrorCode.OverlapsLeftParameters => ("wrong number of parameters on left side of OVERLAPS expression", "42601", false),
            ParseErrorCode.OverlapsRightParameters => ("wrong number of parameters on right side of OVERLAPS expression", "42601", false),
            ParseErrorCode.UniquePredicateNotImplemented => ("UNIQUE predicate is not yet implemented", "0A000", false),
            ParseErrorCode.TypeModifierParameterName => ("type modifier cannot have parameter name", "42601", false),
            ParseErrorCode.TypeModifierOrderBy => ("type modifier cannot have ORDER BY", "42601", false),
            ParseErrorCode.FloatPrecisionTooSmall => ("precision for type float must be at least 1 bit", "22023", false),
            ParseErrorCode.FloatPrecisionTooLarge => ("precision for type float must be less than 54 bits", "22023", false),
            _ => throw new ArgumentOutOfRangeException(nameof(diagnostic)),
        };

        if (near)
        {
            // scanner_yyerror: the text of the token PostgreSQL read last, or "at end of input".
            TokenData[] tokens = lexed.Tokens;
            ref readonly TokenData token = ref tokens[diagnostic.NearToken];
            if (token.Kind == SyntaxKind.EndOfFileToken)
            {
                message += " at end of input";
            }
            else
            {
                // A U& token with a UESCAPE clause runs through the escape string (lexer.md §7.5).
                int end = (tokens[diagnostic.NearToken + 1].Flags & TokenFlags.UescapeClause) != 0 ? tokens[diagnostic.NearToken + 2].End : token.End;
                message = string.Concat(message, " at or near \"", lexed.Text.AsSpan(token.Start, end - token.Start), "\"");
                if (lexed.HasLoneSurrogate)
                {
                    message = LexedText.ReplaceLoneSurrogates(message);
                }
            }
        }

        return new RenderedDiagnostic("ERROR", sqlState, message, null, lexed.CursorPosition(diagnostic.Position));
    }
}
