namespace Pg.Syntax.Diagnostics;

/// <summary>What kind of position PostgreSQL reports.</summary>
public enum PostgresPositionKind : byte
{
    /// <summary>None.</summary>
    None,

    /// <summary>A cursor position in the statement (<c>errposition</c>, field P of the protocol).</summary>
    Cursor,

    /// <summary>A position in an internal query (<c>internalerrposition</c>, field p).</summary>
    Internal,
}

/// <summary>The text a position counts in.</summary>
public enum PostgresPositionBase : byte
{
    /// <summary>The statement text.</summary>
    Statement,

    /// <summary>The body of a function.</summary>
    Body,

    /// <summary>A piece of SQL that a procedural language runs.</summary>
    Fragment,
}

/// <summary>A position as PostgreSQL reports it: 1 for the first character, counting characters and not UTF-16 units.</summary>
/// <param name="Kind">The kind; <see cref="PostgresPositionKind.None"/> if PostgreSQL reports no position.</param>
/// <param name="Position">The position, from 1; 0 if there is none.</param>
/// <param name="Base">The text it counts in.</param>
public readonly record struct PostgresPosition(PostgresPositionKind Kind, int Position, PostgresPositionBase Base)
{
    /// <summary>For a fragment: its text, as the server reports it.</summary>
    public string? InternalQuery { get; init; }
}
