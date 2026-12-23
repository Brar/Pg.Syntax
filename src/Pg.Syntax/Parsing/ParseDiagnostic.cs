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

    /// <summary>CHK-11-02.</summary>
    MultipleOrderBy,

    /// <summary>CHK-11-03.</summary>
    MultipleOffset,

    /// <summary>CHK-11-04.</summary>
    MultipleLimit,

    /// <summary>CHK-11-05.</summary>
    WithTiesWithoutOrderBy,

    /// <summary>CHK-11-06.</summary>
    SkipLockedWithTies,

    /// <summary>CHK-11-07.</summary>
    MultipleWith,

    /// <summary>CHK-11-08.</summary>
    LimitCommaSyntax,

    /// <summary>CHK-14-12: makeRangeVarFromQualifiedName. The message names the names.</summary>
    ImproperQualifiedName,

    /// <summary>CHK-13-07.</summary>
    WithinGroupMultipleOrderBy,

    /// <summary>CHK-13-08.</summary>
    WithinGroupDistinct,

    /// <summary>CHK-13-09.</summary>
    WithinGroupVariadic,

    /// <summary>CHK-14-01, CHK-14-03.</summary>
    FrameStartUnboundedFollowing,

    /// <summary>CHK-14-02.</summary>
    FrameFollowingEndsWithCurrentRow,

    /// <summary>CHK-14-04.</summary>
    FrameEndUnboundedPreceding,

    /// <summary>CHK-14-05.</summary>
    FrameCurrentRowWithPreceding,

    /// <summary>CHK-14-06.</summary>
    FrameFollowingWithPreceding,

    /// <summary>CHK-14-07. The message names the encoding.</summary>
    UnrecognizedJsonEncoding,

    /// <summary>NW-11-01, NW-11-02 and the two in CREATE TABLE: a WARNING.</summary>
    GlobalIsDeprecated,

    /// <summary>CHK-12-01.</summary>
    XmlTableOnlyOneDefault,

    /// <summary>CHK-12-02.</summary>
    XmlTableOnlyOnePath,

    /// <summary>CHK-12-03. The message names the column.</summary>
    XmlTableConflictingNull,

    /// <summary>CHK-12-04. The message names the option.</summary>
    XmlTableUnrecognizedOption,

    /// <summary>CHK-12-05. The message names the option.</summary>
    XmlTableOptionNameNotAllowed,

    /// <summary>CHK-12-06.</summary>
    JsonTablePathNotString,

    /// <summary>CHK-01-05.</summary>
    CatalogCannotBeChanged,

    /// <summary>CHK-01-06.</summary>
    TimeZoneInterval,

    /// <summary>CHK-07-01.</summary>
    AggregateOutputArgument,

    /// <summary>CHK-07-02.</summary>
    OrderedSetVariadic,

    /// <summary>CHK-07-05.</summary>
    OperatorMissingArgument,

    /// <summary>CHK-15-01, CHK-15-05. The message names the role.</summary>
    RoleNameReserved,

    /// <summary>CHK-03-02, CHK-03-04.</summary>
    CopyProgramStdio,

    /// <summary>CHK-03-03.</summary>
    CopyWhereWithTo,

    /// <summary>CHK-03-05, CHK-03-06.</summary>
    MultipleCollate,

    /// <summary>CHK-03-07.</summary>
    GeneratedAlwaysRequired,

    /// <summary>gram.y 6331, in ConstraintAttributeSpec.</summary>
    InitiallyDeferredNotDeferrable,

    /// <summary>gram.y 6339, in ConstraintAttributeSpec.</summary>
    ConflictingConstraintProperties,

    /// <summary>CHK-03-08 to CHK-03-13: processCASbits. The argument is the whole message.</summary>
    ConstraintCannotBeMarked,

    /// <summary>CHK-04-01.</summary>
    MatchPartialNotImplemented,

    /// <summary>CHK-04-02. The argument is SET NULL or SET DEFAULT.</summary>
    KeyActionColumnList,

    /// <summary>CHK-04-03. The argument is the strategy.</summary>
    UnrecognizedPartitionStrategy,

    /// <summary>CHK-02-05.</summary>
    HashBoundModulusTwice,

    /// <summary>CHK-02-06.</summary>
    HashBoundRemainderTwice,

    /// <summary>CHK-02-07. The argument is the word.</summary>
    HashBoundUnrecognized,

    /// <summary>CHK-02-08.</summary>
    HashBoundModulusMissing,

    /// <summary>CHK-02-09.</summary>
    HashBoundRemainderMissing,

    /// <summary>CHK-09-15, CHK-09-16.</summary>
    RecursiveViewCheckOption,

    /// <summary>CHK-02-01.</summary>
    ColumnNumberOutOfRange,

    /// <summary>CHK-02-02.</summary>
    ConstraintNotValidAlter,

    /// <summary>CHK-02-04. The argument is the option.</summary>
    SequenceOptionNotSupported,

    /// <summary>CHK-07-03.</summary>
    TableFunctionOutArguments,

    /// <summary>CHK-05-12.</summary>
    EnumDropValue,

    /// <summary>CHK-15-02 to CHK-15-04. The argument is the keyword.</summary>
    RoleKeywordNotAllowed,

    /// <summary>CHK-01-01.</summary>
    UnencryptedPassword,

    /// <summary>CHK-01-02. The argument is the option.</summary>
    UnrecognizedRoleOption,

    /// <summary>CHK-04-04.</summary>
    ExtensionFromNotSupported,

    /// <summary>CHK-05-07: a parser_yyerror, which names the token bison read last.</summary>
    DuplicateTriggerEvents,

    /// <summary>CHK-05-02 to CHK-05-04. The argument is the mark.</summary>
    ConstraintTriggerMarked,

    /// <summary>CHK-05-05.</summary>
    OrReplaceConstraintTrigger,

    /// <summary>CHK-05-10.</summary>
    AssertionNotImplemented,

    /// <summary>CHK-05-01. The argument is the option.</summary>
    UnrecognizedRowSecurityOption,

    /// <summary>CHK-09-03. It has a detail.</summary>
    PublicationListNoPrefix,

    /// <summary>CHK-09-01. It has a detail.</summary>
    PublicationAllTablesTwice,

    /// <summary>CHK-09-02. It has a detail.</summary>
    PublicationAllSequencesTwice,

    /// <summary>CHK-09-04.</summary>
    PublicationInvalidTableName,

    /// <summary>CHK-09-05.</summary>
    PublicationWhereForSchema,

    /// <summary>CHK-09-06.</summary>
    PublicationColumnsForSchema,

    /// <summary>CHK-09-07.</summary>
    PublicationInvalidSchemaName,

    /// <summary>CHK-01-03, CHK-01-04.</summary>
    SchemaIfNotExistsElements,
}

/// <summary>
/// A diagnostic of the parser, without its text (syntax-tree.md §4.2): what it says, where it points, and the key
/// that orders it among the lexer's and the filter's diagnostics.
/// </summary>
/// <param name="RaiseIndex">The index of the core token PostgreSQL was reading when it raised this.</param>
/// <param name="Sequence">The order of raising among the parser's diagnostics.</param>
/// <param name="Position">The UTF-16 offset of the cursor position, or -1 for none.</param>
/// <param name="NearToken">For the messages that end in "at or near": the token they name.</param>
/// <param name="Argument">For a message with a part taken from the text: that part.</param>
/// <param name="Token">
/// The last token of what was complete when this was raised. It is the location where PostgreSQL gives no position.
/// </param>
internal readonly record struct ParseDiagnostic(
    ParseErrorCode Code, int RaiseIndex, int Sequence, int Position, int NearToken, string? Argument = null, int Token = -1);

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
            ParseErrorCode.MultipleOrderBy => ("multiple ORDER BY clauses not allowed", "42601", false),
            ParseErrorCode.MultipleOffset => ("multiple OFFSET clauses not allowed", "42601", false),
            ParseErrorCode.MultipleLimit => ("multiple LIMIT clauses not allowed", "42601", false),
            ParseErrorCode.WithTiesWithoutOrderBy => ("WITH TIES cannot be specified without ORDER BY clause", "42601", false),
            ParseErrorCode.SkipLockedWithTies => ("SKIP LOCKED and WITH TIES options cannot be used together", "42601", false),
            ParseErrorCode.MultipleWith => ("multiple WITH clauses not allowed", "42601", false),
            ParseErrorCode.LimitCommaSyntax => ("LIMIT #,# syntax is not supported", "42601", false),
            ParseErrorCode.ImproperQualifiedName => ("improper qualified name (too many dotted names): " + diagnostic.Argument, "42601", false),
            ParseErrorCode.WithinGroupMultipleOrderBy => ("cannot use multiple ORDER BY clauses with WITHIN GROUP", "42601", false),
            ParseErrorCode.WithinGroupDistinct => ("cannot use DISTINCT with WITHIN GROUP", "42601", false),
            ParseErrorCode.WithinGroupVariadic => ("cannot use VARIADIC with WITHIN GROUP", "42601", false),
            ParseErrorCode.FrameStartUnboundedFollowing => ("frame start cannot be UNBOUNDED FOLLOWING", "42P20", false),
            ParseErrorCode.FrameFollowingEndsWithCurrentRow => ("frame starting from following row cannot end with current row", "42P20", false),
            ParseErrorCode.FrameEndUnboundedPreceding => ("frame end cannot be UNBOUNDED PRECEDING", "42P20", false),
            ParseErrorCode.FrameCurrentRowWithPreceding => ("frame starting from current row cannot have preceding rows", "42P20", false),
            ParseErrorCode.FrameFollowingWithPreceding => ("frame starting from following row cannot have preceding rows", "42P20", false),
            ParseErrorCode.UnrecognizedJsonEncoding => ("unrecognized JSON encoding: " + diagnostic.Argument, "22023", false),
            ParseErrorCode.GlobalIsDeprecated => ("GLOBAL is deprecated in temporary table creation", "01000", false),
            ParseErrorCode.XmlTableOnlyOneDefault => ("only one DEFAULT value is allowed", "42601", false),
            ParseErrorCode.XmlTableOnlyOnePath => ("only one PATH value per column is allowed", "42601", false),
            ParseErrorCode.XmlTableConflictingNull => ($"conflicting or redundant NULL / NOT NULL declarations for column \"{diagnostic.Argument}\"", "42601", false),
            ParseErrorCode.XmlTableUnrecognizedOption => ($"unrecognized column option \"{diagnostic.Argument}\"", "42601", false),
            ParseErrorCode.XmlTableOptionNameNotAllowed => ($"option name \"{diagnostic.Argument}\" cannot be used in XMLTABLE", "42601", false),
            ParseErrorCode.JsonTablePathNotString => ("only string constants are supported in JSON_TABLE path specification", "0A000", false),
            ParseErrorCode.CatalogCannotBeChanged => ("current database cannot be changed", "0A000", false),
            ParseErrorCode.TimeZoneInterval => ("time zone interval must be HOUR or HOUR TO MINUTE", "42601", false),
            ParseErrorCode.AggregateOutputArgument => ("aggregates cannot have output arguments", "0A000", false),
            ParseErrorCode.OrderedSetVariadic =>
                ("an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type", "0A000", false),
            ParseErrorCode.OperatorMissingArgument => ("missing argument", "42601", false),
            ParseErrorCode.RoleNameReserved => ($"role name \"{diagnostic.Argument}\" is reserved", "42939", false),
            ParseErrorCode.CopyProgramStdio => ("STDIN/STDOUT not allowed with PROGRAM", "42601", false),
            ParseErrorCode.CopyWhereWithTo => ("WHERE clause not allowed with COPY TO", "42601", false),
            ParseErrorCode.MultipleCollate => ("multiple COLLATE clauses not allowed", "42601", false),
            ParseErrorCode.GeneratedAlwaysRequired => ("for a generated column, GENERATED ALWAYS must be specified", "42601", false),
            ParseErrorCode.InitiallyDeferredNotDeferrable => ("constraint declared INITIALLY DEFERRED must be DEFERRABLE", "42601", false),
            ParseErrorCode.ConflictingConstraintProperties => ("conflicting constraint properties", "42601", false),
            ParseErrorCode.ConstraintCannotBeMarked => (diagnostic.Argument ?? "", "0A000", false),
            ParseErrorCode.MatchPartialNotImplemented => ("MATCH PARTIAL not yet implemented", "0A000", false),
            ParseErrorCode.KeyActionColumnList =>
                ($"a column list with {diagnostic.Argument} is only supported for ON DELETE actions", "0A000", false),
            ParseErrorCode.UnrecognizedPartitionStrategy => ($"unrecognized partitioning strategy \"{diagnostic.Argument}\"", "22023", false),
            ParseErrorCode.HashBoundModulusTwice => ("modulus for hash partition provided more than once", "42710", false),
            ParseErrorCode.HashBoundRemainderTwice => ("remainder for hash partition provided more than once", "42710", false),
            ParseErrorCode.HashBoundUnrecognized =>
                ($"unrecognized hash partition bound specification \"{diagnostic.Argument}\"", "42601", false),
            ParseErrorCode.HashBoundModulusMissing => ("modulus for hash partition must be specified", "42601", false),
            ParseErrorCode.HashBoundRemainderMissing => ("remainder for hash partition must be specified", "42601", false),
            ParseErrorCode.RecursiveViewCheckOption => ("WITH CHECK OPTION not supported on recursive views", "0A000", false),
            ParseErrorCode.ColumnNumberOutOfRange => ("column number must be in range from 1 to 32767", "22023", false),
            ParseErrorCode.ConstraintNotValidAlter => ("constraints cannot be altered to be NOT VALID", "0A000", false),
            ParseErrorCode.RoleKeywordNotAllowed => ($"{diagnostic.Argument} cannot be used as a role name here", "42939", false),
            ParseErrorCode.UnencryptedPassword => ("UNENCRYPTED PASSWORD is no longer supported", "0A000", false),
            ParseErrorCode.UnrecognizedRoleOption => ($"unrecognized role option \"{diagnostic.Argument}\"", "42601", false),
            ParseErrorCode.ExtensionFromNotSupported => ("CREATE EXTENSION ... FROM is no longer supported", "0A000", false),
            ParseErrorCode.DuplicateTriggerEvents => ("duplicate trigger events specified", "42601", true),
            ParseErrorCode.ConstraintTriggerMarked => ($"constraint triggers cannot be marked {diagnostic.Argument}", "0A000", false),
            ParseErrorCode.OrReplaceConstraintTrigger => ("CREATE OR REPLACE CONSTRAINT TRIGGER is not supported", "0A000", false),
            ParseErrorCode.AssertionNotImplemented => ("CREATE ASSERTION is not yet implemented", "0A000", false),
            ParseErrorCode.UnrecognizedRowSecurityOption => ($"unrecognized row security option \"{diagnostic.Argument}\"", "42601", false),
            ParseErrorCode.PublicationListNoPrefix or ParseErrorCode.PublicationAllTablesTwice or ParseErrorCode.PublicationAllSequencesTwice =>
                ("invalid publication object list", "42601", false),
            ParseErrorCode.PublicationInvalidTableName => ("invalid table name", "42601", false),
            ParseErrorCode.PublicationWhereForSchema => ("WHERE clause not allowed for schema", "42601", false),
            ParseErrorCode.PublicationColumnsForSchema => ("column specification not allowed for schema", "42601", false),
            ParseErrorCode.PublicationInvalidSchemaName => ("invalid schema name", "42601", false),
            ParseErrorCode.SchemaIfNotExistsElements => ("CREATE SCHEMA IF NOT EXISTS cannot include schema elements", "0A000", false),
            ParseErrorCode.EnumDropValue => ("dropping an enum value is not implemented", "0A000", false),
            ParseErrorCode.TableFunctionOutArguments => ("OUT and INOUT arguments aren't allowed in TABLE functions", "42601", false),
            ParseErrorCode.SequenceOptionNotSupported => ($"sequence option \"{diagnostic.Argument}\" not supported here", "42601", false),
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
                int last = diagnostic.NearToken;
                while ((tokens[last + 1].Flags & TokenFlags.UescapeClause) != 0)
                {
                    last++;
                }

                int end = tokens[last].End;
                message = string.Concat(message, " at or near \"", lexed.Text.AsSpan(token.Start, end - token.Start), "\"");
                if (lexed.HasLoneSurrogate)
                {
                    message = LexedText.ReplaceLoneSurrogates(message);
                }
            }
        }

        string? hint = diagnostic.Code switch
        {
            ParseErrorCode.LimitCommaSyntax => "Use separate LIMIT and OFFSET clauses.",
            ParseErrorCode.OperatorMissingArgument => "Use NONE to denote the missing argument of a unary operator.",
            ParseErrorCode.CopyWhereWithTo => "Try the COPY (SELECT ... WHERE ...) TO variant.",
            ParseErrorCode.UnencryptedPassword => "Remove UNENCRYPTED to store the password in encrypted form instead.",
            ParseErrorCode.UnrecognizedRowSecurityOption => "Only PERMISSIVE or RESTRICTIVE policies are supported currently.",
            _ => null,
        };
        string? detail = diagnostic.Code switch
        {
            ParseErrorCode.PublicationListNoPrefix =>
                "One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.",
            ParseErrorCode.PublicationAllTablesTwice => "ALL TABLES can be specified only once.",
            ParseErrorCode.PublicationAllSequencesTwice => "ALL SEQUENCES can be specified only once.",
            _ => null,
        };
        string severity = diagnostic.Code == ParseErrorCode.GlobalIsDeprecated ? "WARNING" : "ERROR";
        return new RenderedDiagnostic(
            severity, sqlState, message, hint, lexed.CursorPosition(diagnostic.Position), detail, diagnostic.Code.ToString(), diagnostic.Position, diagnostic.Token);
    }
}
