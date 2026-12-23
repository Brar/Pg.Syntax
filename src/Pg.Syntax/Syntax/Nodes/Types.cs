namespace Pg.Syntax.Syntax;

// Type names (docs/grammar-spec/chunk-12.md).

/// <summary>gram.y: Typename. A type, with SETOF before it or array bounds behind it.</summary>
[SyntaxNode]
public sealed partial class TypeNameSyntax : SyntaxNode
{
    /// <summary>The <c>SETOF</c>, if it is there.</summary>
    public partial SyntaxToken? SetofKeyword { get; }

    /// <summary>The type.</summary>
    public partial SimpleTypeNameSyntax Type { get; }

    /// <summary>The <c>ARRAY</c>, if it is there.</summary>
    public partial SyntaxToken? ArrayKeyword { get; }

    /// <summary>The array bounds.</summary>
    public partial SyntaxList<ArrayBoundSyntax> ArrayBounds { get; }
}

/// <summary>gram.y: opt_array_bounds. <c>[]</c> or <c>[3]</c>.</summary>
[SyntaxNode]
public sealed partial class ArrayBoundSyntax : SyntaxNode
{
    /// <summary>The <c>[</c>.</summary>
    public partial SyntaxToken OpenBracketToken { get; }

    /// <summary>The size, if there is one.</summary>
    [TokenKinds("IntegerLiteralToken")]
    public partial SyntaxToken? Size { get; }

    /// <summary>The <c>]</c>.</summary>
    public partial SyntaxToken CloseBracketToken { get; }
}

/// <summary>gram.y: opt_type_modifiers, opt_float, and the length or precision of the types with a keyword of their own. <c>(10, 2)</c>.</summary>
[SyntaxNode]
public sealed partial class TypeModifiersSyntax : SyntaxNode
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The modifiers.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Modifiers { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: SimpleTypename, ConstTypename. A type without SETOF and array bounds.</summary>
[SyntaxCategory]
public closed partial class SimpleTypeNameSyntax : SyntaxNode;

/// <summary>gram.y: GenericType. A type by its name: <c>int4</c>, <c>pg_catalog.numeric(10)</c>.</summary>
[SyntaxNode]
public sealed partial class GenericTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The name, or its first part.</summary>
    [NameSlot("TypeFunctionName")]
    public partial SyntaxToken Identifier { get; }

    /// <summary>The other parts of the name.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }

    /// <summary>The modifiers in parentheses, if there are any.</summary>
    public partial TypeModifiersSyntax? Modifiers { get; }
}

/// <summary>gram.y: Numeric, opt_float. A numeric type or BOOLEAN by its keyword.</summary>
[SyntaxNode]
public sealed partial class NumericTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The keyword that names the type.</summary>
    [TokenKinds(
        "IntKeyword", "IntegerKeyword", "SmallintKeyword", "BigintKeyword", "RealKeyword", "FloatKeyword",
        "DoubleKeyword", "DecimalKeyword", "DecKeyword", "NumericKeyword", "BooleanKeyword")]
    public partial SyntaxToken TypeNameKeyword { get; }

    /// <summary>The <c>PRECISION</c>, if it is there.</summary>
    public partial SyntaxToken? PrecisionKeyword { get; }

    /// <summary>The modifiers in parentheses, if there are any.</summary>
    public partial TypeModifiersSyntax? Modifiers { get; }
}

/// <summary>gram.y: Bit, ConstBit, BitWithLength, BitWithoutLength. <c>BIT [VARYING] [(n)]</c>.</summary>
[SyntaxNode]
public sealed partial class BitTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The <c>BIT</c>.</summary>
    public partial SyntaxToken BitKeyword { get; }

    /// <summary>The <c>VARYING</c>, if it is there.</summary>
    public partial SyntaxToken? VaryingKeyword { get; }

    /// <summary>The modifiers in parentheses, if there are any: the length.</summary>
    public partial TypeModifiersSyntax? Modifiers { get; }
}

/// <summary>gram.y: Character, ConstCharacter, CharacterWithLength, CharacterWithoutLength, character, opt_varying.</summary>
[SyntaxNode]
public sealed partial class CharacterTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The <c>NATIONAL</c>, if it is there.</summary>
    public partial SyntaxToken? NationalKeyword { get; }

    /// <summary><c>CHARACTER</c>, <c>CHAR</c>, <c>VARCHAR</c> or <c>NCHAR</c>.</summary>
    [TokenKinds("CharacterKeyword", "CharKeyword", "VarcharKeyword", "NcharKeyword")]
    public partial SyntaxToken TypeNameKeyword { get; }

    /// <summary>The <c>VARYING</c>, if it is there.</summary>
    public partial SyntaxToken? VaryingKeyword { get; }

    /// <summary>The length in parentheses, if there is one.</summary>
    public partial TypeModifiersSyntax? Modifiers { get; }
}

/// <summary>gram.y: ConstDatetime, opt_timezone. <c>TIME</c> or <c>TIMESTAMP</c> with an optional precision and time zone.</summary>
[SyntaxNode]
public sealed partial class DateTimeTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary><c>TIME</c> or <c>TIMESTAMP</c>.</summary>
    [TokenKinds("TimeKeyword", "TimestampKeyword")]
    public partial SyntaxToken TypeNameKeyword { get; }

    /// <summary>The precision in parentheses, if there is one.</summary>
    public partial TypeModifiersSyntax? Precision { get; }

    /// <summary><c>WITH</c> or <c>WITHOUT</c>, if it is there.</summary>
    [TokenKinds("WithKeyword", "WithoutKeyword")]
    public partial SyntaxToken? WithOrWithoutKeyword { get; }

    /// <summary>The <c>TIME</c>, if it is there.</summary>
    public partial SyntaxToken? TimeKeyword { get; }

    /// <summary>The <c>ZONE</c>, if it is there.</summary>
    public partial SyntaxToken? ZoneKeyword { get; }
}

/// <summary>gram.y: ConstInterval, and SimpleTypename with it. <c>INTERVAL [(n)]</c> or <c>INTERVAL DAY TO SECOND</c>.</summary>
[SyntaxNode]
public sealed partial class IntervalTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The <c>INTERVAL</c>.</summary>
    public partial SyntaxToken IntervalKeyword { get; }

    /// <summary>The precision in parentheses, if there is one. Then there are no fields.</summary>
    public partial TypeModifiersSyntax? Precision { get; }

    /// <summary>The fields, if they are named.</summary>
    public partial IntervalQualifierSyntax? IntervalQualifier { get; }
}

/// <summary>gram.y: opt_interval, interval_second. The fields of an interval: <c>YEAR</c>, <c>DAY TO SECOND(3)</c>.</summary>
[SyntaxNode]
public sealed partial class IntervalQualifierSyntax : SyntaxNode
{
    /// <summary>The first field.</summary>
    [TokenKinds("YearKeyword", "MonthKeyword", "DayKeyword", "HourKeyword", "MinuteKeyword", "SecondKeyword")]
    public partial SyntaxToken FirstField { get; }

    /// <summary>The <c>TO</c>, if it is there.</summary>
    public partial SyntaxToken? ToKeyword { get; }

    /// <summary>The last field, if there is one.</summary>
    [TokenKinds("MonthKeyword", "HourKeyword", "MinuteKeyword", "SecondKeyword")]
    public partial SyntaxToken? LastField { get; }

    /// <summary>The precision of the seconds in parentheses, if there is one.</summary>
    public partial TypeModifiersSyntax? Precision { get; }
}

/// <summary>gram.y: JsonType. <c>JSON</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTypeNameSyntax : SimpleTypeNameSyntax
{
    /// <summary>The <c>JSON</c>.</summary>
    public partial SyntaxToken JsonKeyword { get; }
}
