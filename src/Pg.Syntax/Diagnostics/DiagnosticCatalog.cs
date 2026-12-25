using System.Collections.Frozen;
using System.Collections.Immutable;
using Pg.Syntax.Lexing;
using Pg.Syntax.Parsing;

namespace Pg.Syntax.Diagnostics;

/// <summary>
/// Every diagnostic that a parse can have. The parser takes its messages from here, so this list is complete.
/// </summary>
public static class DiagnosticCatalog
{
    private static readonly FrozenDictionary<string, DiagnosticDescriptor> s_byId;

    // Messages of this library that belong to no code of the lexer or the parser: warnings, and two errors.

    internal static readonly DiagnosticDescriptor MissingClosingQuote = DiagnosticDescriptor.OfLibrary(
        "MissingClosingQuote", "the closing quote is probably missing: what begins here is read {0}");

    internal static readonly DiagnosticDescriptor MissingOpeningQuote = DiagnosticDescriptor.OfLibrary(
        "MissingOpeningQuote", "an opening quote is probably missing before this one: there is nothing that it ends");

    internal static readonly DiagnosticDescriptor TooManyErrors = DiagnosticDescriptor.OfLibrary(
        "TooManyErrors", "the text has more errors than are listed here");

    internal static readonly DiagnosticDescriptor NotImplemented = DiagnosticDescriptor.OfLibrary(
        "NotImplemented", "the text is only parsed up to here: this library does not implement {0}");

    internal static readonly DiagnosticDescriptor NotDecided = DiagnosticDescriptor.OfLibrary(
        "NotDecided", "PostgreSQL may reject this: this library does not implement {0}");

    internal static readonly DiagnosticDescriptor StatementTooDeep = DiagnosticDescriptor.OfLibrary(
        "StatementTooDeep", "the statement is only parsed up to here: its nesting is too deep for the stack that there is", DiagnosticSeverity.Error);

    internal static readonly DiagnosticDescriptor InternalError = DiagnosticDescriptor.OfLibrary(
        "InternalError", "the text could not be parsed because of an error in this library", DiagnosticSeverity.Error);

    static DiagnosticCatalog()
    {
        All =
        [
            .. LexMessages.Descriptors,
            .. ParseMessages.Descriptors,
            MissingClosingQuote,
            MissingOpeningQuote,
            TooManyErrors,
            NotImplemented,
            NotDecided,
            StatementTooDeep,
            InternalError,
        ];
        s_byId = All.ToFrozenDictionary(static descriptor => descriptor.Id, StringComparer.Ordinal);
    }

    /// <summary>All of them: those of the lexer, those of the grammar, and those of this library.</summary>
    public static ImmutableArray<DiagnosticDescriptor> All { get; }

    /// <summary>The one with an id; null if there is none.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    public static DiagnosticDescriptor? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return s_byId.GetValueOrDefault(id);
    }
}
