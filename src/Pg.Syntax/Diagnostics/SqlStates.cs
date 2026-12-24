namespace Pg.Syntax.Diagnostics;

/// <summary>
/// The error codes that PostgreSQL's raw parser reports, by their names in <c>errcodes.txt</c>
/// (<see cref="Diagnostic.SqlState"/>).
/// </summary>
public static class SqlStates
{
    /// <summary>01000 warning.</summary>
    public const string Warning = "01000";

    /// <summary>0A000 feature_not_supported.</summary>
    public const string FeatureNotSupported = "0A000";

    /// <summary>22021 character_not_in_repertoire.</summary>
    public const string CharacterNotInRepertoire = "22021";

    /// <summary>22023 invalid_parameter_value.</summary>
    public const string InvalidParameterValue = "22023";

    /// <summary>22025 invalid_escape_sequence.</summary>
    public const string InvalidEscapeSequence = "22025";

    /// <summary>22P06 nonstandard_use_of_escape_character.</summary>
    public const string NonstandardUseOfEscapeCharacter = "22P06";

    /// <summary>42601 syntax_error.</summary>
    public const string SyntaxError = "42601";

    /// <summary>42622 name_too_long.</summary>
    public const string NameTooLong = "42622";

    /// <summary>42710 duplicate_object.</summary>
    public const string DuplicateObject = "42710";

    /// <summary>42939 reserved_name.</summary>
    public const string ReservedName = "42939";

    /// <summary>42P20 windowing_error.</summary>
    public const string WindowingError = "42P20";

    /// <summary>XX000 internal_error.</summary>
    public const string InternalError = "XX000";
}
