namespace Pg.Syntax.Syntax;

/// <summary>
/// How nodes refer to tokens (syntax-tree.md §1.3): 0 is no token, a positive handle a token of the text, a negative
/// one a token that recovery inserted.
/// </summary>
internal static class TokenHandle
{
    public const int None = 0;

    /// <summary>The handle of the token with this index in the token table.</summary>
    public static int FromRaw(int index) => index + 1;

    /// <summary>The handle of the missing token with this index.</summary>
    public static int FromMissing(int index) => ~index;

    public static int RawIndex(int handle) => handle - 1;

    public static int MissingIndex(int handle) => ~handle;
}

/// <summary>
/// Tokens of the text that follow each other: the handles of the first and the last. Both are 0 if there are none. The
/// tokens of a UESCAPE clause in between do not count. A list of any length costs nothing.
/// </summary>
internal readonly record struct TokenRange(int First, int Last);

/// <summary>A token that the grammar requires and the text does not have.</summary>
internal struct MissingToken
{
    /// <summary>The kind that was expected.</summary>
    public SyntaxKind Kind;

    /// <summary>The index of the token that stood there instead. The missing token lies before it.</summary>
    public int Before;

    /// <summary>The node that has it.</summary>
    public SyntaxNode? Parent;
}
