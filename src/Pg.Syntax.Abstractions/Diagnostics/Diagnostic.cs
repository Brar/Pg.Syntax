using System.Collections.Immutable;

namespace Pg.Syntax.Diagnostics;

/// <summary>How severe a diagnostic is.</summary>
public enum DiagnosticSeverity : byte
{
    /// <summary>PostgreSQL rejects the input, or would.</summary>
    Error,

    /// <summary>PostgreSQL's WARNING, or a warning of this library.</summary>
    Warning,

    /// <summary>PostgreSQL's NOTICE.</summary>
    Notice,
}

/// <summary>Which part of PostgreSQL, or of this library, a diagnostic comes from.</summary>
public enum DiagnosticLayer : byte
{
    /// <summary>PostgreSQL's raw parser: the lexer, the grammar and the checks of its actions.</summary>
    RawParser,

    /// <summary>What PostgreSQL checks when it runs a statement that holds code, before the code itself.</summary>
    Utility,

    /// <summary>The parser of an embedded language.</summary>
    Embedded,

    /// <summary>Advice of a tool; PostgreSQL says nothing of the kind.</summary>
    Advisory,

    /// <summary>A failure of a language provider.</summary>
    Provider,
}

/// <summary>When PostgreSQL finds a problem in embedded code.</summary>
public enum EmbeddedPhase : byte
{
    /// <summary>When the function is created, by the language's validator.</summary>
    Validation,

    /// <summary>When a DO block is compiled.</summary>
    InlineCompilation,

    /// <summary>When the function is called for the first time.</summary>
    FirstCall,

    /// <summary>When the statement in question runs.</summary>
    Execution,
}

/// <summary>A message about a text: what PostgreSQL reports for it, or what this library adds.</summary>
/// <remarks>M2 draft (pl-plugins.md §4). The API is not frozen before the M2 review.</remarks>
public sealed class Diagnostic
{
    /// <summary>The stable name of the message template, for example <c>SyntaxError</c>.</summary>
    public required string Id { get; init; }

    /// <summary>How severe it is.</summary>
    public required DiagnosticSeverity Severity { get; init; }

    /// <summary>Where it comes from.</summary>
    public required DiagnosticLayer Layer { get; init; }

    /// <summary>For embedded code: when PostgreSQL finds it. Null while the host statement itself is parsed or run.</summary>
    public EmbeddedPhase? Phase { get; init; }

    /// <summary>The component that raises it, for example <c>raw_parser</c>.</summary>
    public string Component { get; init; } = "";

    /// <summary>PostgreSQL's five-character error code, or null for a diagnostic of this library.</summary>
    public string? SqlState { get; init; }

    /// <summary>The message, in PostgreSQL's words.</summary>
    public required string Message { get; init; }

    /// <summary>PostgreSQL's DETAIL, or null.</summary>
    public string? Detail { get; init; }

    /// <summary>PostgreSQL's HINT, or null.</summary>
    public string? Hint { get; init; }

    /// <summary>PostgreSQL's CONTEXT lines.</summary>
    public ImmutableArray<string> Context { get; init; } = [];

    /// <summary>The exact place in the text that the diagnostic is about.</summary>
    public required Location Location { get; init; }

    /// <summary>The position PostgreSQL reports, which can be another one than <see cref="Location"/>, or none.</summary>
    public PostgresPosition PostgresPosition { get; init; }

    /// <summary>
    /// Whether the message is one of PostgreSQL's. False for what only this library says. PostgreSQL itself stops at the
    /// first error of a text; what comes behind it was found by going on.
    /// </summary>
    public bool IsPostgresCompatible { get; init; } = true;

    /// <summary>For a syntax error, what could have stood there; an addition of this library.</summary>
    public ImmutableArray<string> Expected { get; init; } = [];

    /// <inheritdoc/>
    public override string ToString() => $"{Severity.ToString().ToUpperInvariant()}: {Message}";
}
