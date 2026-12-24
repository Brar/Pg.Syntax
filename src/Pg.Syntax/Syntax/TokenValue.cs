using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Pg.Syntax.Syntax;

/// <summary>
/// The value of a number that is no 32-bit integer: it is larger, or has a point or an exponent. PostgreSQL's parser keeps the
/// text, and so does this: what the number means is decided later, by the type it gets.
/// </summary>
public readonly struct NumericText : IEquatable<NumericText>
{
    private readonly string? _text;

    /// <summary>Wraps the text of a number.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public NumericText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
    }

    /// <summary>
    /// The number as written. It can have underscores (<c>1_000.5</c>), a prefix (<c>0xFFFFFFFFFF</c>, <c>0o</c>, <c>0b</c>), and
    /// an exponent that no type of .NET can hold, so the <c>Parse</c> methods of .NET do not take every one.
    /// </summary>
    public string Text => _text ?? "";

    /// <summary>Whether two numbers have the same text.</summary>
    public static bool operator ==(NumericText left, NumericText right) => left.Equals(right);

    /// <summary>Whether the texts differ. The numbers can be equal all the same.</summary>
    public static bool operator !=(NumericText left, NumericText right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(NumericText other) => Text == other.Text;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is NumericText other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    /// <summary>The text.</summary>
    public override string ToString() => Text;
}

/// <summary>The value of a bit string, <c>B'01'</c> or <c>X'1F'</c>.</summary>
public readonly struct BitString : IEquatable<BitString>
{
    private readonly string? _text;

    /// <summary>Wraps the text of a bit string.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public BitString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
    }

    /// <summary>
    /// What PostgreSQL's lexer makes of it: a <c>b</c> or an <c>x</c>, and behind it the characters between the quotes. The
    /// parser does not check that they are digits.
    /// </summary>
    public string Text => _text ?? "";

    /// <summary>Whether two bit strings have the same text.</summary>
    public static bool operator ==(BitString left, BitString right) => left.Equals(right);

    /// <summary>Whether the texts differ.</summary>
    public static bool operator !=(BitString left, BitString right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(BitString other) => Text == other.Text;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is BitString other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    /// <summary>The text.</summary>
    public override string ToString() => Text;
}

/// <summary>
/// What a literal or a parameter stands for: a union of a 32-bit integer (also the number of a parameter), a number that
/// PostgreSQL keeps as text, a string, and a bit string. Its patterns do not box.
/// </summary>
/// <example>
/// <code>
/// token.Value switch { int i => …, NumericText n => …, string s => …, BitString b => …, null => … }
/// </code>
/// </example>
/// <remarks><c>default</c> has no value; <see cref="SyntaxToken.Value"/> never returns that, but null.</remarks>
[Union]
public readonly struct TokenValue : IUnion, IEquatable<TokenValue>
{
    private readonly string? _text;
    private readonly int _number;
    private readonly Case _case;

    private enum Case : byte
    {
        None,
        Integer,
        Numeric,
        String,
        BitString,
    }

    // The public one-parameter constructors are the union's case types. There must be no others.

    /// <summary>The value of an integer that fits in 32 bits, or the number of a parameter.</summary>
    public TokenValue(int value)
    {
        _number = value;
        _case = Case.Integer;
    }

    /// <summary>The value of any other number.</summary>
    public TokenValue(NumericText value)
    {
        _text = value.Text;
        _case = Case.Numeric;
    }

    /// <summary>The value of a string. Null gives no value.</summary>
    public TokenValue(string value)
    {
        _text = value;
        _case = value is null ? Case.None : Case.String;
    }

    /// <summary>The value of a bit string.</summary>
    public TokenValue(BitString value)
    {
        _text = value.Text;
        _case = Case.BitString;
    }

    /// <summary>Whether there is a value. Only <c>default</c> has none.</summary>
    public bool HasValue => _case != Case.None;

    /// <summary>The value as an object. It boxes; patterns use <c>TryGetValue</c> instead.</summary>
    public object? Value => _case switch
    {
        Case.Integer => _number,
        Case.Numeric => new NumericText(_text!),
        Case.String => _text,
        Case.BitString => new BitString(_text!),
        _ => null,
    };

    /// <summary>Whether two values are of the same kind and equal.</summary>
    public static bool operator ==(TokenValue left, TokenValue right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(TokenValue left, TokenValue right) => !left.Equals(right);

    /// <summary>Gets the integer, if this is one.</summary>
    public bool TryGetValue(out int value)
    {
        value = _number;
        return _case == Case.Integer;
    }

    /// <summary>Gets the number, if this is one that PostgreSQL keeps as text.</summary>
    public bool TryGetValue(out NumericText value)
    {
        value = _case == Case.Numeric ? new NumericText(_text!) : default;
        return _case == Case.Numeric;
    }

    /// <summary>Gets the string, if this is one.</summary>
    public bool TryGetValue([MaybeNullWhen(false)] out string value)
    {
        value = _case == Case.String ? _text : null;
        return value is not null;
    }

    /// <summary>Gets the bit string, if this is one.</summary>
    public bool TryGetValue(out BitString value)
    {
        value = _case == Case.BitString ? new BitString(_text!) : default;
        return _case == Case.BitString;
    }

    /// <inheritdoc/>
    public bool Equals(TokenValue other) => _case == other._case && _number == other._number && _text == other._text;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TokenValue other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_case, _number, _text);

    /// <summary>The value as text; empty for no value.</summary>
    public override string ToString() => _case == Case.Integer ? _number.ToString(CultureInfo.InvariantCulture) : _text ?? "";
}
