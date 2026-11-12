namespace Pg.Syntax.Syntax;

/// <summary>The category of a PostgreSQL keyword (<c>kwlist.h</c>). It decides where the keyword can be used as a name.</summary>
public enum KeywordCategory : byte
{
    /// <summary>Not a keyword.</summary>
    None,

    /// <summary>An unreserved keyword: usable as any kind of name.</summary>
    Unreserved,

    /// <summary>A column-name keyword: usable as a column name, but not as a function or type name.</summary>
    ColumnName,

    /// <summary>A type-or-function-name keyword: usable as a function or type name, but not as a column name.</summary>
    TypeFunctionName,

    /// <summary>A reserved keyword: usable as a name only where a column label is allowed.</summary>
    Reserved,
}
