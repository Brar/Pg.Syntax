using Pg.Syntax.Diagnostics;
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
/// <param name="SecondArgument">The second one, which only one message has.</param>
/// <param name="Token">
/// The last token of what was complete when this was raised. It is the location where PostgreSQL gives no position.
/// </param>
internal readonly record struct ParseDiagnostic(
    ParseErrorCode Code, int RaiseIndex, int Sequence, int Position, int NearToken, string? Argument = null, int Token = -1, string? SecondArgument = null);

/// <summary>The texts of the parser's diagnostics.</summary>
internal static class ParseMessages
{
    private static readonly DiagnosticDescriptor[] s_descriptors = DiagnosticDescriptor.ForCodes<ParseErrorCode>(Describe);

    /// <summary>All of them, without the one for no error.</summary>
    public static ReadOnlySpan<DiagnosticDescriptor> Descriptors => s_descriptors.AsSpan(1);

    public static RenderedDiagnostic Render(LexedText lexed, ParseDiagnostic diagnostic)
    {
        DiagnosticDescriptor descriptor = s_descriptors[(int)diagnostic.Code];
        string message = descriptor.Format(diagnostic.Argument, diagnostic.SecondArgument);
        if (descriptor.NamesPlace)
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

        return new RenderedDiagnostic(
            descriptor, message, lexed.CursorPosition(diagnostic.Position), diagnostic.Position, diagnostic.Token);
    }

    // No arm for all other codes: the compiler then names a code without a text (CS8509). It would also like one for numbers that
    // are no code at all (CS8524).
#pragma warning disable CS8524
    private static DiagnosticDescriptor Describe(ParseErrorCode code, string id)
    {
        return code switch
        {
            ParseErrorCode.None => Error("", ""),
            ParseErrorCode.SyntaxError => Error(SqlStates.SyntaxError, "syntax error", namesPlace: true),
            ParseErrorCode.MemoryExhausted => Error(SqlStates.SyntaxError, "memory exhausted", namesPlace: true),
            ParseErrorCode.ImproperUseOfStar => Error(SqlStates.SyntaxError, "improper use of \"*\"", namesPlace: true),
            ParseErrorCode.OverlapsLeftParameters => Error(SqlStates.SyntaxError, "wrong number of parameters on left side of OVERLAPS expression"),
            ParseErrorCode.OverlapsRightParameters => Error(SqlStates.SyntaxError, "wrong number of parameters on right side of OVERLAPS expression"),
            ParseErrorCode.UniquePredicateNotImplemented => Error(SqlStates.FeatureNotSupported, "UNIQUE predicate is not yet implemented"),
            ParseErrorCode.TypeModifierParameterName => Error(SqlStates.SyntaxError, "type modifier cannot have parameter name"),
            ParseErrorCode.TypeModifierOrderBy => Error(SqlStates.SyntaxError, "type modifier cannot have ORDER BY"),
            ParseErrorCode.FloatPrecisionTooSmall => Error(SqlStates.InvalidParameterValue, "precision for type float must be at least 1 bit"),
            ParseErrorCode.FloatPrecisionTooLarge => Error(SqlStates.InvalidParameterValue, "precision for type float must be less than 54 bits"),
            ParseErrorCode.MultipleOrderBy => Error(SqlStates.SyntaxError, "multiple ORDER BY clauses not allowed"),
            ParseErrorCode.MultipleOffset => Error(SqlStates.SyntaxError, "multiple OFFSET clauses not allowed"),
            ParseErrorCode.MultipleLimit => Error(SqlStates.SyntaxError, "multiple LIMIT clauses not allowed"),
            ParseErrorCode.WithTiesWithoutOrderBy => Error(SqlStates.SyntaxError, "WITH TIES cannot be specified without ORDER BY clause"),
            ParseErrorCode.SkipLockedWithTies => Error(SqlStates.SyntaxError, "SKIP LOCKED and WITH TIES options cannot be used together"),
            ParseErrorCode.MultipleWith => Error(SqlStates.SyntaxError, "multiple WITH clauses not allowed"),
            ParseErrorCode.LimitCommaSyntax => Error(SqlStates.SyntaxError, "LIMIT #,# syntax is not supported", hint: "Use separate LIMIT and OFFSET clauses."),
            ParseErrorCode.ImproperQualifiedName => Error(SqlStates.SyntaxError, "improper qualified name (too many dotted names): {0}"),
            ParseErrorCode.WithinGroupMultipleOrderBy => Error(SqlStates.SyntaxError, "cannot use multiple ORDER BY clauses with WITHIN GROUP"),
            ParseErrorCode.WithinGroupDistinct => Error(SqlStates.SyntaxError, "cannot use DISTINCT with WITHIN GROUP"),
            ParseErrorCode.WithinGroupVariadic => Error(SqlStates.SyntaxError, "cannot use VARIADIC with WITHIN GROUP"),
            ParseErrorCode.FrameStartUnboundedFollowing => Error(SqlStates.WindowingError, "frame start cannot be UNBOUNDED FOLLOWING"),
            ParseErrorCode.FrameFollowingEndsWithCurrentRow => Error(SqlStates.WindowingError, "frame starting from following row cannot end with current row"),
            ParseErrorCode.FrameEndUnboundedPreceding => Error(SqlStates.WindowingError, "frame end cannot be UNBOUNDED PRECEDING"),
            ParseErrorCode.FrameCurrentRowWithPreceding => Error(SqlStates.WindowingError, "frame starting from current row cannot have preceding rows"),
            ParseErrorCode.FrameFollowingWithPreceding => Error(SqlStates.WindowingError, "frame starting from following row cannot have preceding rows"),
            ParseErrorCode.UnrecognizedJsonEncoding => Error(SqlStates.InvalidParameterValue, "unrecognized JSON encoding: {0}"),
            ParseErrorCode.GlobalIsDeprecated => new(id, DiagnosticSeverity.Warning, SqlStates.Warning, "GLOBAL is deprecated in temporary table creation"),
            ParseErrorCode.XmlTableOnlyOneDefault => Error(SqlStates.SyntaxError, "only one DEFAULT value is allowed"),
            ParseErrorCode.XmlTableOnlyOnePath => Error(SqlStates.SyntaxError, "only one PATH value per column is allowed"),
            ParseErrorCode.XmlTableConflictingNull => Error(SqlStates.SyntaxError, "conflicting or redundant NULL / NOT NULL declarations for column \"{0}\""),
            ParseErrorCode.XmlTableUnrecognizedOption => Error(SqlStates.SyntaxError, "unrecognized column option \"{0}\""),
            ParseErrorCode.XmlTableOptionNameNotAllowed => Error(SqlStates.SyntaxError, "option name \"{0}\" cannot be used in XMLTABLE"),
            ParseErrorCode.JsonTablePathNotString => Error(SqlStates.FeatureNotSupported, "only string constants are supported in JSON_TABLE path specification"),
            ParseErrorCode.CatalogCannotBeChanged => Error(SqlStates.FeatureNotSupported, "current database cannot be changed"),
            ParseErrorCode.TimeZoneInterval => Error(SqlStates.SyntaxError, "time zone interval must be HOUR or HOUR TO MINUTE"),
            ParseErrorCode.AggregateOutputArgument => Error(SqlStates.FeatureNotSupported, "aggregates cannot have output arguments"),
            ParseErrorCode.OrderedSetVariadic => Error(
                SqlStates.FeatureNotSupported, "an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type"),
            ParseErrorCode.OperatorMissingArgument => Error(
                SqlStates.SyntaxError, "missing argument", hint: "Use NONE to denote the missing argument of a unary operator."),
            ParseErrorCode.RoleNameReserved => Error(SqlStates.ReservedName, "role name \"{0}\" is reserved"),
            ParseErrorCode.CopyProgramStdio => Error(SqlStates.SyntaxError, "STDIN/STDOUT not allowed with PROGRAM"),
            ParseErrorCode.CopyWhereWithTo => Error(
                SqlStates.SyntaxError, "WHERE clause not allowed with COPY TO", hint: "Try the COPY (SELECT ... WHERE ...) TO variant."),
            ParseErrorCode.MultipleCollate => Error(SqlStates.SyntaxError, "multiple COLLATE clauses not allowed"),
            ParseErrorCode.GeneratedAlwaysRequired => Error(SqlStates.SyntaxError, "for a generated column, GENERATED ALWAYS must be specified"),
            ParseErrorCode.InitiallyDeferredNotDeferrable => Error(SqlStates.SyntaxError, "constraint declared INITIALLY DEFERRED must be DEFERRABLE"),
            ParseErrorCode.ConflictingConstraintProperties => Error(SqlStates.SyntaxError, "conflicting constraint properties"),
            ParseErrorCode.ConstraintCannotBeMarked => Error(SqlStates.FeatureNotSupported, "{0} constraints cannot be marked {1}"),
            ParseErrorCode.MatchPartialNotImplemented => Error(SqlStates.FeatureNotSupported, "MATCH PARTIAL not yet implemented"),
            ParseErrorCode.KeyActionColumnList => Error(SqlStates.FeatureNotSupported, "a column list with {0} is only supported for ON DELETE actions"),
            ParseErrorCode.UnrecognizedPartitionStrategy => Error(SqlStates.InvalidParameterValue, "unrecognized partitioning strategy \"{0}\""),
            ParseErrorCode.HashBoundModulusTwice => Error(SqlStates.DuplicateObject, "modulus for hash partition provided more than once"),
            ParseErrorCode.HashBoundRemainderTwice => Error(SqlStates.DuplicateObject, "remainder for hash partition provided more than once"),
            ParseErrorCode.HashBoundUnrecognized => Error(SqlStates.SyntaxError, "unrecognized hash partition bound specification \"{0}\""),
            ParseErrorCode.HashBoundModulusMissing => Error(SqlStates.SyntaxError, "modulus for hash partition must be specified"),
            ParseErrorCode.HashBoundRemainderMissing => Error(SqlStates.SyntaxError, "remainder for hash partition must be specified"),
            ParseErrorCode.RecursiveViewCheckOption => Error(SqlStates.FeatureNotSupported, "WITH CHECK OPTION not supported on recursive views"),
            ParseErrorCode.ColumnNumberOutOfRange => Error(SqlStates.InvalidParameterValue, "column number must be in range from 1 to 32767"),
            ParseErrorCode.ConstraintNotValidAlter => Error(SqlStates.FeatureNotSupported, "constraints cannot be altered to be NOT VALID"),
            ParseErrorCode.SequenceOptionNotSupported => Error(SqlStates.SyntaxError, "sequence option \"{0}\" not supported here"),
            ParseErrorCode.TableFunctionOutArguments => Error(SqlStates.SyntaxError, "OUT and INOUT arguments aren't allowed in TABLE functions"),
            ParseErrorCode.EnumDropValue => Error(SqlStates.FeatureNotSupported, "dropping an enum value is not implemented"),
            ParseErrorCode.RoleKeywordNotAllowed => Error(SqlStates.ReservedName, "{0} cannot be used as a role name here"),
            ParseErrorCode.UnencryptedPassword => Error(
                SqlStates.FeatureNotSupported, "UNENCRYPTED PASSWORD is no longer supported", hint: "Remove UNENCRYPTED to store the password in encrypted form instead."),
            ParseErrorCode.UnrecognizedRoleOption => Error(SqlStates.SyntaxError, "unrecognized role option \"{0}\""),
            ParseErrorCode.ExtensionFromNotSupported => Error(SqlStates.FeatureNotSupported, "CREATE EXTENSION ... FROM is no longer supported"),
            ParseErrorCode.DuplicateTriggerEvents => Error(SqlStates.SyntaxError, "duplicate trigger events specified", namesPlace: true),
            ParseErrorCode.ConstraintTriggerMarked => Error(SqlStates.FeatureNotSupported, "constraint triggers cannot be marked {0}"),
            ParseErrorCode.OrReplaceConstraintTrigger => Error(SqlStates.FeatureNotSupported, "CREATE OR REPLACE CONSTRAINT TRIGGER is not supported"),
            ParseErrorCode.AssertionNotImplemented => Error(SqlStates.FeatureNotSupported, "CREATE ASSERTION is not yet implemented"),
            ParseErrorCode.UnrecognizedRowSecurityOption => Error(
                SqlStates.SyntaxError, "unrecognized row security option \"{0}\"", hint: "Only PERMISSIVE or RESTRICTIVE policies are supported currently."),
            ParseErrorCode.PublicationListNoPrefix => Error(
                SqlStates.SyntaxError, "invalid publication object list", detail: "One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name."),
            ParseErrorCode.PublicationAllTablesTwice => Error(
                SqlStates.SyntaxError, "invalid publication object list", detail: "ALL TABLES can be specified only once."),
            ParseErrorCode.PublicationAllSequencesTwice => Error(
                SqlStates.SyntaxError, "invalid publication object list", detail: "ALL SEQUENCES can be specified only once."),
            ParseErrorCode.PublicationInvalidTableName => Error(SqlStates.SyntaxError, "invalid table name"),
            ParseErrorCode.PublicationWhereForSchema => Error(SqlStates.SyntaxError, "WHERE clause not allowed for schema"),
            ParseErrorCode.PublicationColumnsForSchema => Error(SqlStates.SyntaxError, "column specification not allowed for schema"),
            ParseErrorCode.PublicationInvalidSchemaName => Error(SqlStates.SyntaxError, "invalid schema name"),
            ParseErrorCode.SchemaIfNotExistsElements => Error(SqlStates.FeatureNotSupported, "CREATE SCHEMA IF NOT EXISTS cannot include schema elements"),
        };

        DiagnosticDescriptor Error(string sqlState, string messageFormat, bool namesPlace = false, string? hint = null, string? detail = null) =>
            new(id, DiagnosticSeverity.Error, sqlState, messageFormat, namesPlace, hint, detail);
    }
#pragma warning restore CS8524
}
