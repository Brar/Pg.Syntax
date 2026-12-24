using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Whether two type names are the same node to PostgreSQL's equal(): what the one check needs that compares types
/// (makeOrderedSetArgs; docs/grammar-spec/chunk-07.md, CHK-07-02). With the tree this becomes a comparison of nodes.
/// </content>
internal sealed partial class Parser
{
    private enum TypeComparison : byte
    {
        Same,
        Different,

        /// <summary>
        /// The types agree but for modifiers that are expressions, written differently. Whether they give the same
        /// node needs the nodes: <c>(1)</c> and <c>1</c> do, <c>1 + 1</c> and <c>2</c> do not.
        /// </summary>
        Unknown,
    }

    /// <summary>The parts of PostgreSQL's TypeName node, read from the tokens of a Typename or func_type.</summary>
    private struct TypeParts
    {
        public bool IsSetof;
        public bool IsPercentType;
        public List<string> Names;

        /// <summary>The modifiers, if each is one constant or parameter; otherwise null.</summary>
        public List<(SyntaxKind Kind, string Value)>? Constants;

        /// <summary>The tokens between the parentheses of written modifiers, or an empty range.</summary>
        public int ModifiersFirst;
        public int ModifiersEnd;
        public List<int> Bounds;
    }

    /// <summary>
    /// Compares two types by the nodes gram.y makes of them. A type with a keyword of its own is a name in
    /// pg_catalog with its default modifiers: INT and INTEGER are the same, INT and INT4 are not, and CHAR is
    /// <c>pg_catalog.bpchar(1)</c>.
    /// </summary>
    private TypeComparison CompareTypes(int first, int last, int otherFirst, int otherLast)
    {
        // With a quote that is passed over between its tokens, a type is not what was meant, and that has an error already.
        if (_quoteRepairs is not null && (HasPassedOverQuote(first, last) || HasPassedOverQuote(otherFirst, otherLast)))
        {
            return TypeComparison.Same;
        }

        TypeParts a = ReadType(first, last);
        TypeParts b = ReadType(otherFirst, otherLast);
        if (a.IsSetof != b.IsSetof || a.IsPercentType != b.IsPercentType || !a.Names.SequenceEqual(b.Names) || !a.Bounds.SequenceEqual(b.Bounds))
        {
            return TypeComparison.Different;
        }

        if (a.Constants is not null && b.Constants is not null)
        {
            return a.Constants.SequenceEqual(b.Constants) ? TypeComparison.Same : TypeComparison.Different;
        }

        return SameTokens(a.ModifiersFirst, a.ModifiersEnd, b.ModifiersFirst, b.ModifiersEnd) ? TypeComparison.Same : TypeComparison.Unknown;
    }

    private bool HasPassedOverQuote(int first, int last)
    {
        while (first <= last && !IsPassedOverQuote(_tokens[first]))
        {
            first++;
        }

        return first <= last;
    }

    private TypeParts ReadType(int first, int last)
    {
        int i = first;
        var type = new TypeParts { Names = [], Constants = [], Bounds = [] };
        if (KindAt(i) == SyntaxKind.SetofKeyword)
        {
            type.IsSetof = true;
            i++;
        }

        switch (KindAt(i))
        {
            case SyntaxKind.IntKeyword or SyntaxKind.IntegerKeyword:
                i = System("int4", i + 1);
                break;
            case SyntaxKind.SmallintKeyword:
                i = System("int2", i + 1);
                break;
            case SyntaxKind.BigintKeyword:
                i = System("int8", i + 1);
                break;
            case SyntaxKind.RealKeyword:
                i = System("float4", i + 1);
                break;
            case SyntaxKind.BooleanKeyword:
                i = System("bool", i + 1);
                break;
            case SyntaxKind.JsonKeyword:
                i = System("json", i + 1);
                break;
            case SyntaxKind.DoubleKeyword when i < last && KindAt(i + 1) == SyntaxKind.PrecisionKeyword:
                i = System("float8", i + 2);
                break;
            case SyntaxKind.FloatKeyword:
                // FLOAT(p) is float4 up to 24 bits, else float8; the precision leaves no modifier.
                bool isFloat4 = IsAt(i + 1, SyntaxKind.OpenParenToken) && _tokens[i + 2].Aux <= 24;
                i = System(isFloat4 ? "float4" : "float8", IsAt(i + 1, SyntaxKind.OpenParenToken) ? i + 4 : i + 1);
                break;
            case SyntaxKind.DecimalKeyword or SyntaxKind.DecKeyword or SyntaxKind.NumericKeyword:
                i = Modifiers(System("numeric", i + 1));
                break;

            case SyntaxKind.BitKeyword:
                {
                    bool varying = IsAt(i + 1, SyntaxKind.VaryingKeyword);
                    i = System(varying ? "varbit" : "bit", varying ? i + 2 : i + 1);
                    if (IsAt(i, SyntaxKind.OpenParenToken))
                    {
                        i = Modifiers(i);
                    }
                    else if (!varying)
                    {
                        type.Constants.Add((SyntaxKind.IntegerLiteralToken, "1"));
                    }

                    break;
                }

            case SyntaxKind.CharacterKeyword or SyntaxKind.CharKeyword or SyntaxKind.NcharKeyword or SyntaxKind.NationalKeyword or SyntaxKind.VarcharKeyword:
                {
                    bool varying = KindAt(i) == SyntaxKind.VarcharKeyword;
                    i += KindAt(i) == SyntaxKind.NationalKeyword ? 2 : 1;
                    if (!varying && IsAt(i, SyntaxKind.VaryingKeyword))
                    {
                        varying = true;
                        i++;
                    }

                    i = System(varying ? "varchar" : "bpchar", i);
                    if (IsAt(i, SyntaxKind.OpenParenToken))
                    {
                        i = Modifiers(i);
                    }
                    else if (!varying)
                    {
                        type.Constants.Add((SyntaxKind.IntegerLiteralToken, "1"));
                    }

                    break;
                }

            case SyntaxKind.TimeKeyword or SyntaxKind.TimestampKeyword:
                {
                    string name = KindAt(i) == SyntaxKind.TimeKeyword ? "time" : "timestamp";
                    i = Modifiers(i + 1);
                    bool withZone = IsAt(i, ParserKinds.WithLa);
                    i = System(withZone ? name + "tz" : name, withZone || IsAt(i, ParserKinds.WithoutLa) ? i + 3 : i);
                    break;
                }

            case SyntaxKind.IntervalKeyword:
                i = IntervalFields(System("interval", i + 1));
                break;

            default:
                type.Names.Add(NameOf(i));
                i = Next(i);
                while (IsAt(i, SyntaxKind.DotToken))
                {
                    type.Names.Add(NameOf(i + 1));
                    i = Next(i + 1);
                }

                if (IsAt(i, SyntaxKind.PercentToken))
                {
                    type.IsPercentType = true;
                    return type;
                }

                i = Modifiers(i);
                break;
        }

        // The array bounds: ARRAY is one dimension of any size.
        if (IsAt(i, SyntaxKind.ArrayKeyword))
        {
            i++;
            if (!IsAt(i, SyntaxKind.OpenBracketToken))
            {
                type.Bounds.Add(-1);
            }
        }

        while (IsAt(i, SyntaxKind.OpenBracketToken))
        {
            bool sized = KindAt(i + 1) == SyntaxKind.IntegerLiteralToken;
            type.Bounds.Add(sized ? _tokens[i + 1].Aux : -1);
            i += sized ? 3 : 2;
        }

        return type;

        bool IsAt(int index, SyntaxKind kind) => index <= last && KindAt(index) == kind;

        // The core token after a parser token: a U& token's UESCAPE clause belongs to it.
        int Next(int index)
        {
            do
            {
                index++;
            }
            while (index <= last && (_tokens[index].Flags & Lexing.TokenFlags.UescapeClause) != 0);
            return index;
        }

        int System(string name, int next)
        {
            type.Names.Add("pg_catalog");
            type.Names.Add(name);
            return next;
        }

        // '(' expr_list ')', if it is there. The partner of the parenthesis is its end.
        int Modifiers(int index)
        {
            if (!IsAt(index, SyntaxKind.OpenParenToken))
            {
                return index;
            }

            int close = _tokens[index].Aux;
            type.ModifiersFirst = index + 1;
            type.ModifiersEnd = close;
            type.Constants = ReadConstants(index + 1, close);
            return close + 1;
        }

        // opt_interval, or a precision: a mask of the fields, and the precision after it.
        int IntervalFields(int index)
        {
            if (IsAt(index, SyntaxKind.OpenParenToken))
            {
                Integer(0x7FFF);        // INTERVAL_FULL_RANGE
                Integer(_tokens[index + 1].Aux);
                return index + 3;
            }

            int from = index <= last ? Field(KindAt(index)) : -1;
            if (from < 0)
            {
                return index;
            }

            int to = from;
            index++;
            if (IsAt(index, SyntaxKind.ToKeyword))
            {
                to = Field(KindAt(index + 1));
                index += 2;
            }

            // Every field from the first to the last, in the order YEAR MONTH and DAY HOUR MINUTE SECOND.
            int mask = 0;
            for (int field = from; field <= to; field++)
            {
                mask |= 1 << s_intervalFieldBits[field];
            }

            Integer(mask);
            if (IsAt(index, SyntaxKind.OpenParenToken))
            {
                Integer(_tokens[index + 1].Aux);
                index += 3;
            }

            return index;
        }

        void Integer(int value) => type.Constants!.Add((SyntaxKind.IntegerLiteralToken, value.ToString(global::System.Globalization.CultureInfo.InvariantCulture)));

        static int Field(SyntaxKind kind) => kind switch
        {
            SyntaxKind.YearKeyword => 0,
            SyntaxKind.MonthKeyword => 1,
            SyntaxKind.DayKeyword => 2,
            SyntaxKind.HourKeyword => 3,
            SyntaxKind.MinuteKeyword => 4,
            SyntaxKind.SecondKeyword => 5,
            _ => -1,
        };
    }

    /// <summary>datetime.h's YEAR, MONTH, DAY, HOUR, MINUTE and SECOND: the bits of INTERVAL_MASK.</summary>
    private static readonly int[] s_intervalFieldBits = [2, 1, 3, 10, 11, 12];

    /// <summary>
    /// The modifiers between two parentheses if each is one constant or parameter, a number also with a minus
    /// sign (gram.y's doNegate); otherwise null.
    /// </summary>
    private List<(SyntaxKind Kind, string Value)>? ReadConstants(int first, int end)
    {
        var constants = new List<(SyntaxKind, string)>();
        int i = first;
        while (true)
        {
            bool negative = KindAt(i) == SyntaxKind.MinusToken;
            int token = negative ? i + 1 : i;
            SyntaxKind kind = KindAt(token);
            switch (kind)
            {
                case SyntaxKind.IntegerLiteralToken:
                    int value = negative ? -_tokens[token].Aux : _tokens[token].Aux;
                    constants.Add((kind, value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                case SyntaxKind.NumericLiteralToken:
                    constants.Add((kind, (negative ? "-" : "") + _lexed.FilteredValueOf(token)));
                    break;
                case SyntaxKind.StringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken when !negative:
                    constants.Add((kind, _lexed.FilteredValueOf(token) ?? ""));
                    break;
                case SyntaxKind.ParameterToken when !negative:
                    constants.Add((kind, _tokens[token].Aux.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                case SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.NullKeyword when !negative:
                    constants.Add((kind, ""));
                    break;
                default:
                    return null;
            }

            i = token + 1;
            while (i < end && (_tokens[i].Flags & Lexing.TokenFlags.UescapeClause) != 0)
            {
                i++;
            }

            if (i == end)
            {
                return constants;
            }

            if (KindAt(i) != SyntaxKind.CommaToken)
            {
                return null;
            }

            i++;
        }
    }

    /// <summary>
    /// Whether two ranges of tokens are the same tokens to the grammar: the same kinds, names and values. The same
    /// tokens give the same nodes.
    /// </summary>
    private bool SameTokens(int first, int end, int otherFirst, int otherEnd)
    {
        int a = first;
        int b = otherFirst;
        while (a < end && b < otherEnd)
        {
            if (KindAt(a) != KindAt(b) || !string.Equals(_lexed.FilteredValueOf(a), _lexed.FilteredValueOf(b), StringComparison.Ordinal)
                || (_tokens[a].Kind is SyntaxKind.IntegerLiteralToken or SyntaxKind.ParameterToken && _tokens[a].Aux != _tokens[b].Aux))
            {
                return false;
            }

            a = Next(a, end);
            b = Next(b, otherEnd);
        }

        return a == end && b == otherEnd;

        int Next(int index, int stop)
        {
            do
            {
                index++;
            }
            while (index < stop && (_tokens[index].Flags & Lexing.TokenFlags.UescapeClause) != 0);
            return index;
        }
    }
}
