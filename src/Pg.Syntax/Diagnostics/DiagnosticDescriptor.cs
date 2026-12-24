using System.Globalization;

namespace Pg.Syntax.Diagnostics;

/// <summary>What all diagnostics with the same <see cref="Diagnostic.Id"/> have in common.</summary>
public sealed class DiagnosticDescriptor
{
    internal DiagnosticDescriptor(
        string id, DiagnosticSeverity severity, string? sqlState, string messageFormat, bool namesPlace = false, string? hint = null, string? detail = null)
    {
        Id = id;
        Severity = severity;
        SqlState = sqlState;
        MessageFormat = messageFormat;
        NamesPlace = namesPlace;
        Hint = hint;
        Detail = detail;
    }

    // Here and not in the catalog, which is made of what these make: each would wait for the other to be initialized.

    /// <summary>A message that PostgreSQL does not have.</summary>
    internal static DiagnosticDescriptor OfLibrary(string id, string messageFormat, DiagnosticSeverity severity = DiagnosticSeverity.Warning) =>
        new(id, severity, null, messageFormat);

    /// <summary>The descriptors of an enumeration of codes, by their number. Its first code stands for none.</summary>
    internal static DiagnosticDescriptor[] ForCodes<TCode>(Func<TCode, string, DiagnosticDescriptor> describe)
        where TCode : struct, Enum => [.. Enum.GetValues<TCode>().Select(code => describe(code, code.ToString()))];

    /// <summary>The name of the message, which does not change: <c>SyntaxError</c>.</summary>
    public string Id { get; }

    /// <summary>How severe it is.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>PostgreSQL's error code; null for a message of this library.</summary>
    public string? SqlState { get; }

    /// <summary>
    /// The message. <c>{0}</c> and <c>{1}</c> stand for what comes from the text, as in <see cref="string.Format(string, object?[])"/>.
    /// </summary>
    public string MessageFormat { get; }

    /// <summary>
    /// Whether PostgreSQL adds the place to the message: <c> at or near "…"</c> with the token there, or
    /// <c> at end of input</c>. That is not in <see cref="MessageFormat"/>.
    /// </summary>
    public bool NamesPlace { get; }

    /// <summary>PostgreSQL's HINT, or null.</summary>
    public string? Hint { get; }

    /// <summary>PostgreSQL's DETAIL, or null.</summary>
    public string? Detail { get; }

    /// <summary>Whether the message is one of PostgreSQL's (<see cref="Diagnostic.IsPostgresCompatible"/>).</summary>
    public bool IsPostgresCompatible => SqlState is not null;

    /// <summary>The message without the place.</summary>
    internal string Format(string? first, string? second = null) =>
        MessageFormat.Contains('{', StringComparison.Ordinal) ? string.Format(CultureInfo.InvariantCulture, MessageFormat, first, second) : MessageFormat;

    /// <inheritdoc/>
    public override string ToString() => $"{Id}: {MessageFormat}";
}
