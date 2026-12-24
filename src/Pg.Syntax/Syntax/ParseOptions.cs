namespace Pg.Syntax;

/// <summary>What a text is parsed as: PostgreSQL's RawParseMode.</summary>
public enum SqlParseMode : byte
{
    /// <summary>SQL statements, separated by semicolons.</summary>
    Default,

    /// <summary>One type name.</summary>
    TypeName,

    /// <summary>An expression of PL/pgSQL: a SELECT without the word SELECT.</summary>
    PlpgsqlExpression,

    /// <summary>An assignment of PL/pgSQL whose target has one name.</summary>
    PlpgsqlAssignment1,

    /// <summary>An assignment whose target has two names.</summary>
    PlpgsqlAssignment2,

    /// <summary>An assignment whose target has three names.</summary>
    PlpgsqlAssignment3,
}

/// <summary>PostgreSQL's setting <c>backslash_quote</c>: whether <c>\'</c> stands for a quote in an escape string.</summary>
public enum BackslashQuoteMode : byte
{
    /// <summary>It does if the client encoding allows it safely. UTF-8 does, so for this library that is always.</summary>
    SafeEncoding,

    /// <summary>It always does.</summary>
    On,

    /// <summary>It is an error.</summary>
    Off,
}

/// <summary>What the parser does after an error.</summary>
public enum ErrorRecovery : byte
{
    /// <summary>
    /// It goes on: with the rest of the statement as well as it can, and with the next statement as if nothing had
    /// happened. The first error is PostgreSQL's all the same.
    /// </summary>
    Full,

    /// <summary>It stops there, as PostgreSQL does. The rest of the text is skipped.</summary>
    StopAtFirstError,
}

/// <summary>The settings of a parse.</summary>
/// <remarks>M2 draft. The API is not frozen before the M2 review.</remarks>
public sealed record ParseOptions
{
    /// <summary>PostgreSQL's defaults.</summary>
    public static ParseOptions Default { get; } = new();

    /// <summary>PostgreSQL's setting <c>backslash_quote</c>.</summary>
    public BackslashQuoteMode BackslashQuote { get; init; } = BackslashQuoteMode.SafeEncoding;

    /// <summary>What the parser does after an error.</summary>
    public ErrorRecovery Recovery { get; init; } = ErrorRecovery.Full;

    /// <summary>
    /// Limits the errors behind the first one: no more of them are listed once the tree has this many diagnostics, and a
    /// warning says that some are left out. What PostgreSQL reports, up to its first error, is always listed, however much
    /// it is. The warnings of this library come on top. A value below 1 counts as 1.
    /// </summary>
    /// <remarks>
    /// Where no more errors are listed, no corrections are tried any more either. So with a small number the tree has less of
    /// the faulty statements behind that.
    /// </remarks>
    public int MaxDiagnostics { get; init; } = 1000;
}
