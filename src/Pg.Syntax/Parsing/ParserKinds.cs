using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <summary>
/// The token kinds as the parser sees them (syntax-tree.md §3.2, §3.3): the kinds of the core lexer, plus the five
/// kinds PostgreSQL's filter makes of NOT, NULLS, WITH, WITHOUT and FORMAT before certain tokens (lexer.md §7.1).
/// Those five are no entries of the kind manifest: no token of a tree has them.
/// </summary>
internal static class ParserKinds
{
    /// <summary>gram.y's NOT_LA: NOT before BETWEEN, IN, LIKE, ILIKE or SIMILAR.</summary>
    public const SyntaxKind NotLa = (SyntaxKind)2990;

    /// <summary>gram.y's NULLS_LA: NULLS before FIRST or LAST.</summary>
    public const SyntaxKind NullsLa = (SyntaxKind)2991;

    /// <summary>gram.y's WITH_LA: WITH before TIME or ORDINALITY.</summary>
    public const SyntaxKind WithLa = (SyntaxKind)2992;

    /// <summary>gram.y's WITHOUT_LA: WITHOUT before TIME.</summary>
    public const SyntaxKind WithoutLa = (SyntaxKind)2993;

    /// <summary>gram.y's FORMAT_LA: FORMAT before JSON.</summary>
    public const SyntaxKind FormatLa = (SyntaxKind)2994;

    private const int TableSize = 3000;

    private const byte Identifier = 1;
    private const byte Unreserved = 2;
    private const byte ColumnName = 4;
    private const byte TypeFunctionName = 8;
    private const byte Reserved = 16;
    private const byte BareLabel = 32;

    /// <summary>Per kind, where it can be a name. The filtered kinds are in no class, so they are never names.</summary>
    private static readonly byte[] s_classes = CreateClasses();

    private static byte[] CreateClasses()
    {
        byte[] classes = new byte[TableSize];
        classes[(int)SyntaxKind.IdentifierToken] = Identifier | BareLabel;
        foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
        {
            byte category = SyntaxFacts.GetKeywordCategory(kind) switch
            {
                KeywordCategory.Unreserved => Unreserved,
                KeywordCategory.ColumnName => ColumnName,
                KeywordCategory.TypeFunctionName => TypeFunctionName,
                KeywordCategory.Reserved => Reserved,
                _ => 0,
            };
            if (category != 0)
            {
                classes[(int)kind] = (byte)(category | (SyntaxFacts.IsBareLabelKeyword(kind) ? BareLabel : 0));
            }
        }

        return classes;
    }

    private static byte ClassOf(SyntaxKind kind) => (uint)kind < TableSize ? s_classes[(int)kind] : (byte)0;

    /// <summary>gram.y: ColId. IDENT, an unreserved keyword or a column-name keyword.</summary>
    public static bool IsColId(SyntaxKind kind) => (ClassOf(kind) & (Identifier | Unreserved | ColumnName)) != 0;

    /// <summary>gram.y: type_function_name. IDENT, an unreserved keyword or a type-or-function-name keyword.</summary>
    public static bool IsTypeFunctionName(SyntaxKind kind) => (ClassOf(kind) & (Identifier | Unreserved | TypeFunctionName)) != 0;

    /// <summary>gram.y: NonReservedWord. IDENT or any keyword that is not reserved.</summary>
    public static bool IsNonReservedWord(SyntaxKind kind) => (ClassOf(kind) & (Identifier | Unreserved | ColumnName | TypeFunctionName)) != 0;

    /// <summary>gram.y: ColLabel. IDENT or any keyword.</summary>
    public static bool IsColLabel(SyntaxKind kind) => (ClassOf(kind) & (Identifier | Unreserved | ColumnName | TypeFunctionName | Reserved)) != 0;

    /// <summary>gram.y: BareColLabel. IDENT or a keyword that kwlist.h marks BARE_LABEL.</summary>
    public static bool IsBareColLabel(SyntaxKind kind) => (ClassOf(kind) & BareLabel) != 0;

    /// <summary>A column-name keyword (gram.y: col_name_keyword).</summary>
    public static bool IsColumnNameKeyword(SyntaxKind kind) => (ClassOf(kind) & ColumnName) != 0;

    /// <summary>A type-or-function-name keyword (gram.y: type_func_name_keyword).</summary>
    public static bool IsTypeFunctionNameKeyword(SyntaxKind kind) => (ClassOf(kind) & TypeFunctionName) != 0;

    /// <summary>An unreserved keyword (gram.y: unreserved_keyword).</summary>
    public static bool IsUnreservedKeyword(SyntaxKind kind) => (ClassOf(kind) & Unreserved) != 0;

    /// <summary>A reserved keyword (gram.y: reserved_keyword).</summary>
    public static bool IsReservedKeyword(SyntaxKind kind) => (ClassOf(kind) & Reserved) != 0;
}

/// <summary>A set of token kinds with a test in constant time, for FIRST sets and follow sets (syntax-tree.md §3.3).</summary>
internal sealed class KindSet
{
    private readonly ulong[] _bits = new ulong[3000 / 64 + 1];

    public KindSet(params ReadOnlySpan<SyntaxKind> kinds)
    {
        foreach (SyntaxKind kind in kinds)
        {
            _bits[(int)kind >> 6] |= 1UL << ((int)kind & 63);
        }
    }

    public bool Contains(SyntaxKind kind) => (uint)kind < 3000 && (_bits[(int)kind >> 6] & (1UL << ((int)kind & 63))) != 0;
}
