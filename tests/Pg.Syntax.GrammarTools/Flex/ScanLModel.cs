using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Flex;

/// <summary>PostgreSQL's <c>backslash_quote</c> setting.</summary>
public enum ModelBackslashQuote
{
    Off,
    On,
    SafeEncoding,
}

/// <summary>
/// A reference model of PostgreSQL's core lexer (plan: Verification, fuzzing; lexer.md §10.2): flex's matching, run
/// on the patterns of the real <c>scan.l</c>, and the action of each rule translated from C statement by
/// statement. It shares nothing with the product's lexer, which is derived by hand from the same file, so the two
/// can be compared on random inputs without an oracle.
/// </summary>
/// <remarks>
/// It is a model, not ground truth: where it and the product differ, PostgreSQL decides (the differential fuzzing
/// asks it). It does not model the size limit of the literal buffer (A-01), which fuzzing inputs never reach.
/// </remarks>
public sealed class ScanLModel
{
    private const int NameDataLength = 64;

    /// <summary>Every rule of scan.l, in order. The actions below are written against exactly these.</summary>
    private static readonly string[] s_rules =
    [
        "{whitespace}", "{xcstart}", "<xc>{xcstart}", "<xc>{xcstop}", "<xc>{xcinside}", "<xc>{op_chars}", @"<xc>\*+", "<xc><<EOF>>",
        "{xbstart}", "<xh>{xhinside}", "<xb>{xbinside}", "<xb><<EOF>>", "{xhstart}", "<xh><<EOF>>", "{xnstart}", "{xqstart}", "{xestart}",
        "{xusstart}", "<xb,xh,xq,xe,xus>{quote}", "<xqs>{quotecontinue}", "<xqs>{quotecontinuefail}", "<xqs>{other}", "<xqs><<EOF>>",
        "<xq,xe,xus>{xqdouble}", "<xq,xus>{xqinside}", "<xe>{xeinside}", "<xe>{xeunicode}", "<xeu>{xeunicode}", "<xeu>.", @"<xeu>\n",
        "<xeu><<EOF>>", "<xe,xeu>{xeunicodefail}", "<xe>{xeescape}", "<xe>{xeoctesc}", "<xe>{xehexesc}", "<xe>.", "<xq,xe,xus><<EOF>>",
        "{dolqdelim}", "{dolqfailed}", "<xdolq>{dolqdelim}", "<xdolq>{dolqinside}", "<xdolq>{dolqfailed}", "<xdolq>.", "<xdolq><<EOF>>",
        "{xdstart}", "{xuistart}", "<xd>{xdstop}", "<xui>{dquote}", "<xd,xui>{xddouble}", "<xd,xui>{xdinside}", "<xd,xui><<EOF>>",
        "{xufailed}", "{typecast}", "{dot_dot}", "{colon_equals}", "{equals_greater}", "{less_equals}", "{greater_equals}", "{less_greater}",
        "{not_equals}", "{self}", "{operator}", "{param}", "{param_junk}", "{decinteger}", "{hexinteger}", "{octinteger}", "{bininteger}",
        "{hexfail}", "{octfail}", "{binfail}", "{numeric}", "{numericfail}", "{real}", "{realfail}", "{integer_junk}", "{numeric_junk}",
        "{real_junk}", "{identifier}", "{other}", "<<EOF>>",
    ];

    private readonly FlexAutomaton _automaton;
    private readonly Dictionary<string, string> _keywordTokens;
    private readonly int _maxKeywordLength;

    /// <param name="spec">scan.l, as read by <see cref="FlexSpec.Parse"/>.</param>
    /// <param name="keywords">The keywords in lower case with the names of their tokens (kwlist.h).</param>
    /// <exception cref="InvalidDataException">scan.l has other rules or options than the ones this model translates.</exception>
    public ScanLModel(FlexSpec spec, IEnumerable<KeyValuePair<string, string>> keywords)
    {
        string[] actual = [.. spec.Rules.Select(static rule => rule.Key)];
        if (!actual.SequenceEqual(s_rules))
        {
            string difference = string.Join(", ", actual.Except(s_rules).Select(static key => "new: " + key).Concat(s_rules.Except(actual).Select(static key => "gone: " + key)));
            throw new InvalidDataException(
                "scan.l has other rules than the reference model translates (" + (difference.Length > 0 ? difference : "another order") +
                "). Read the changed actions and update ScanLModel.");
        }

        if (spec.Options.Any(static option => option.Contains("case-insensitive", StringComparison.Ordinal) || option == "caseless"))
        {
            throw new InvalidDataException("scan.l asks for case-insensitive matching, which the reference model does not do.");
        }

        _automaton = new FlexAutomaton(spec);
        _keywordTokens = new Dictionary<string, string>(keywords, StringComparer.Ordinal);
        _maxKeywordLength = _keywordTokens.Keys.Max(static keyword => keyword.Length);
    }

    /// <summary>
    /// The token stream of <c>core_yylex</c> in the oracle's canonical form (oracle.md §5.2): what
    /// <c>pgo_lex_stream</c> writes for <c>base = false</c>.
    /// </summary>
    /// <param name="utf8">The text as PostgreSQL receives it: valid UTF-8 without a NUL.</param>
    public string CoreDump(ReadOnlySpan<byte> utf8, ModelBackslashQuote backslashQuote = ModelBackslashQuote.SafeEncoding) =>
        new Run(this, utf8.ToArray(), backslashQuote).Dump();

    /// <summary>What <c>ereport(ERROR)</c> does to the scanner: it ends.</summary>
    private sealed class ScanError(string sqlState, byte[] message, int cursorPosition) : Exception
    {
        public string SqlState { get; } = sqlState;

        public byte[] MessageBytes { get; } = message;

        public int CursorPosition { get; } = cursorPosition;
    }

    private readonly record struct Token(string Name, byte[]? Text = null, int? Number = null);

    /// <summary>One scan: the fields of <c>core_yy_extra_type</c> and flex's own state.</summary>
    private sealed class Run(ScanLModel model, byte[] scanbuf, ModelBackslashQuote backslashQuote)
    {
        private readonly StringBuilder _out = new();
        private readonly List<byte> _literalbuf = [];
        private string _state = FlexAutomaton.Initial;      // YYSTATE
        private int _yytext;                                // offset of the current match
        private int _yyleng;
        private int _yylloc;
        private int _saveYylloc;
        private int _xcdepth;
        private byte[] _dolqstart = [];
        private string _stateBeforeStrStop = "";
        private uint _utf16FirstPart;
        private bool _sawNonAscii;
        private int _mapByte;
        private int _mapCharacters;

        private ReadOnlySpan<byte> Yytext => scanbuf.AsSpan(_yytext, _yyleng);

        /// <summary>The loop of <c>pgo_lex_stream</c> around <c>core_yylex</c>.</summary>
        public string Dump()
        {
            try
            {
                while (true)
                {
                    Token token = Yylex();

                    // strlen(scanbuf + lloc): flex keeps a NUL after the text it matched last.
                    int end = _yytext + _yyleng;
                    _out.Append(token.Name).Append(' ').Append(CodePoints(_yylloc).ToString(CultureInfo.InvariantCulture))
                        .Append(' ').Append(CodePoints(end).ToString(CultureInfo.InvariantCulture));
                    if (token.Text is not null)
                    {
                        _out.Append(" s:");
                        AppendEscaped(token.Text);
                    }
                    else if (token.Number is int number)
                    {
                        _out.Append(" i:").Append(number.ToString(CultureInfo.InvariantCulture));
                    }

                    _out.Append('\n');
                    if (token.Name == "$end")
                    {
                        break;
                    }
                }
            }
            catch (ScanError error)
            {
                _out.Append("!ERROR ").Append(error.SqlState).Append(' ').Append(error.CursorPosition.ToString(CultureInfo.InvariantCulture)).Append(' ');
                AppendEscaped(Sanitize(error.MessageBytes));
                _out.Append('\n');
            }

            return _out.ToString();
        }

        private Token Yylex()
        {
            while (true)
            {
                (FlexRule rule, int length) = model._automaton.Match(_state, scanbuf, _yytext + _yyleng);
                _yytext += _yyleng;
                _yyleng = length;
                if (Action(rule.Key) is Token token)
                {
                    return token;
                }
            }
        }

        // ---- flex's and scan.l's macros ----

        private void Begin(string state) => _state = state;

        private void Yyless(int n) => _yyleng = n;

        private void SetYylloc() => _yylloc = _yytext;

        private void PushYylloc() => _saveYylloc = _yylloc;

        private void PopYylloc() => _yylloc = _saveYylloc;

        private void Startlit() => _literalbuf.Clear();

        private void Addlit(ReadOnlySpan<byte> text) => _literalbuf.AddRange(text);

        private void Addlitchar(byte c) => _literalbuf.Add(c);

        private byte[] Litbufdup() => [.. _literalbuf];

        /// <summary><c>scanner_errposition</c>: the characters before a byte offset, plus one.</summary>
        private int LexerErrposition() => CodePoints(_yylloc) + 1;

        /// <summary>
        /// <c>pg_mbstrlen_with_len(scanbuf, limit)</c>, counted on from the last offset asked for, as the oracle's
        /// <c>pgo_cp</c> does.
        /// </summary>
        private int CodePoints(int limit)
        {
            if (limit < _mapByte)
            {
                (_mapByte, _mapCharacters) = (0, 0);
            }

            while (_mapByte < limit)
            {
                int l = Utf8.Mblen(scanbuf[_mapByte]);
                if (l > limit - _mapByte)
                {
                    throw new InvalidOperationException($"The byte offset {limit} is inside a character.");
                }

                _mapByte += l;
                _mapCharacters++;
            }

            return _mapCharacters;
        }

        /// <summary><c>scanner_yyerror</c>.</summary>
        private Exception Yyerror(string message)
        {
            // loc is printed as a C string, and flex has put a NUL after the current match.
            int end = _yytext + _yyleng;
            byte[] text = _yylloc >= end
                ? Encoding.ASCII.GetBytes(message + " at end of input")
                : [.. Encoding.ASCII.GetBytes(message + " at or near \""), .. scanbuf.AsSpan(_yylloc, end - _yylloc), (byte)'"'];
            return new ScanError("42601", text, LexerErrposition());
        }

        // ---- the rules ----

        private Token? Action(string rule)
        {
            switch (rule)
            {
                case "{whitespace}":
                    return null;

                case "{xcstart}":
                    SetYylloc();
                    _xcdepth = 0;
                    Begin("xc");
                    Yyless(2);
                    return null;

                case "<xc>{xcstart}":
                    _xcdepth++;
                    Yyless(2);
                    return null;

                case "<xc>{xcstop}":
                    if (_xcdepth <= 0)
                    {
                        Begin(FlexAutomaton.Initial);
                    }
                    else
                    {
                        _xcdepth--;
                    }

                    return null;

                case "<xc>{xcinside}" or "<xc>{op_chars}" or @"<xc>\*+":
                    return null;

                case "<xc><<EOF>>":
                    throw Yyerror("unterminated /* comment");

                case "{xbstart}":
                    SetYylloc();
                    Begin("xb");
                    Startlit();
                    Addlitchar((byte)'b');
                    return null;

                case "<xh>{xhinside}" or "<xb>{xbinside}":
                    Addlit(Yytext);
                    return null;

                case "<xb><<EOF>>":
                    throw Yyerror("unterminated bit string literal");

                case "{xhstart}":
                    SetYylloc();
                    Begin("xh");
                    Startlit();
                    Addlitchar((byte)'x');
                    return null;

                case "<xh><<EOF>>":
                    throw Yyerror("unterminated hexadecimal string literal");

                case "{xnstart}":
                    SetYylloc();
                    Yyless(1);
                    return model.ScanKeywordLookup("nchar"u8) is string nchar ? new Token(nchar) : new Token("IDENT", "n"u8.ToArray());

                case "{xqstart}":
                    _sawNonAscii = false;
                    SetYylloc();
                    Begin("xq");
                    Startlit();
                    return null;

                case "{xestart}":
                    _sawNonAscii = false;
                    SetYylloc();
                    Begin("xe");
                    Startlit();
                    return null;

                case "{xusstart}":
                    SetYylloc();
                    Begin("xus");
                    Startlit();
                    return null;

                case "<xb,xh,xq,xe,xus>{quote}":
                    _stateBeforeStrStop = _state;
                    Begin("xqs");
                    return null;

                case "<xqs>{quotecontinue}":
                    Begin(_stateBeforeStrStop);
                    return null;

                case "<xqs>{quotecontinuefail}" or "<xqs>{other}" or "<xqs><<EOF>>":
                    Yyless(0);
                    Begin(FlexAutomaton.Initial);
                    switch (_stateBeforeStrStop)
                    {
                        case "xb":
                            return new Token("BCONST", Litbufdup());
                        case "xh":
                            return new Token("XCONST", Litbufdup());
                        case "xq" or "xe":
                            if (_sawNonAscii)
                            {
                                Utf8.Verifymbstr(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_literalbuf));
                            }

                            return new Token("SCONST", Litbufdup());
                        case "xus":
                            return new Token("USCONST", Litbufdup());
                        default:
                            throw Yyerror("unhandled previous state in xqs");
                    }

                case "<xq,xe,xus>{xqdouble}":
                    Addlitchar((byte)'\'');
                    return null;

                case "<xq,xus>{xqinside}" or "<xe>{xeinside}":
                    Addlit(Yytext);
                    return null;

                case "<xe>{xeunicode}":
                    {
                        uint c = Strtoul(Yytext[2..], 16);
                        PushYylloc();
                        SetYylloc();
                        if (IsUtf16SurrogateFirst(c))
                        {
                            _utf16FirstPart = c;
                            Begin("xeu");
                        }
                        else if (IsUtf16SurrogateSecond(c))
                        {
                            throw Yyerror("invalid Unicode surrogate pair");
                        }
                        else
                        {
                            Addunicode(c);
                        }

                        PopYylloc();
                        return null;
                    }

                case "<xeu>{xeunicode}":
                    {
                        uint c = Strtoul(Yytext[2..], 16);
                        PushYylloc();
                        SetYylloc();
                        if (!IsUtf16SurrogateSecond(c))
                        {
                            throw Yyerror("invalid Unicode surrogate pair");
                        }

                        c = ((_utf16FirstPart & 0x3FF) << 10) + 0x10000 + (c & 0x3FF);     // surrogate_pair_to_codepoint
                        Addunicode(c);
                        PopYylloc();
                        Begin("xe");
                        return null;
                    }

                case "<xeu>." or @"<xeu>\n" or "<xeu><<EOF>>":
                    SetYylloc();
                    throw Yyerror("invalid Unicode surrogate pair");

                case "<xe,xeu>{xeunicodefail}":
                    SetYylloc();
                    throw new ScanError("22025", "invalid Unicode escape"u8.ToArray(), LexerErrposition());

                case "<xe>{xeescape}":
                    if (Yytext[1] == '\'' && backslashQuote == ModelBackslashQuote.Off)
                    {
                        // With safe_encoding the error needs a client-only client encoding; UTF8 is none.
                        throw new ScanError("22P06", @"unsafe use of \' in a string literal"u8.ToArray(), LexerErrposition());
                    }

                    Addlitchar(UnescapeSingleChar(Yytext[1]));
                    return null;

                case "<xe>{xeoctesc}":
                    {
                        byte c = (byte)Strtoul(Yytext[1..], 8);
                        Addlitchar(c);
                        if (c == 0 || c >= 0x80)
                        {
                            _sawNonAscii = true;
                        }

                        return null;
                    }

                case "<xe>{xehexesc}":
                    {
                        byte c = (byte)Strtoul(Yytext[2..], 16);
                        Addlitchar(c);
                        if (c == 0 || c >= 0x80)
                        {
                            _sawNonAscii = true;
                        }

                        return null;
                    }

                case "<xe>.":
                    Addlitchar(Yytext[0]);
                    return null;

                case "<xq,xe,xus><<EOF>>":
                    throw Yyerror("unterminated quoted string");

                case "{dolqdelim}":
                    SetYylloc();
                    _dolqstart = Yytext.ToArray();
                    Begin("xdolq");
                    Startlit();
                    return null;

                case "{dolqfailed}":
                    SetYylloc();
                    Yyless(1);
                    return Character(Yytext[0]);

                case "<xdolq>{dolqdelim}":
                    if (Yytext.SequenceEqual(_dolqstart))
                    {
                        Begin(FlexAutomaton.Initial);
                        return new Token("SCONST", Litbufdup());
                    }

                    Addlit(Yytext[..^1]);
                    Yyless(_yyleng - 1);
                    return null;

                case "<xdolq>{dolqinside}" or "<xdolq>{dolqfailed}":
                    Addlit(Yytext);
                    return null;

                case "<xdolq>.":
                    Addlitchar(Yytext[0]);
                    return null;

                case "<xdolq><<EOF>>":
                    throw Yyerror("unterminated dollar-quoted string");

                case "{xdstart}":
                    SetYylloc();
                    Begin("xd");
                    Startlit();
                    return null;

                case "{xuistart}":
                    SetYylloc();
                    Begin("xui");
                    Startlit();
                    return null;

                case "<xd>{xdstop}":
                    {
                        Begin(FlexAutomaton.Initial);
                        if (_literalbuf.Count == 0)
                        {
                            throw Yyerror("zero-length delimited identifier");
                        }

                        byte[] ident = Litbufdup();
                        if (_literalbuf.Count >= NameDataLength)
                        {
                            ident = TruncateIdentifier(ident);
                        }

                        return new Token("IDENT", ident);
                    }

                case "<xui>{dquote}":
                    Begin(FlexAutomaton.Initial);
                    if (_literalbuf.Count == 0)
                    {
                        throw Yyerror("zero-length delimited identifier");
                    }

                    return new Token("UIDENT", Litbufdup());

                case "<xd,xui>{xddouble}":
                    Addlitchar((byte)'"');
                    return null;

                case "<xd,xui>{xdinside}":
                    Addlit(Yytext);
                    return null;

                case "<xd,xui><<EOF>>":
                    throw Yyerror("unterminated quoted identifier");

                case "{xufailed}":
                    SetYylloc();
                    Yyless(1);
                    return new Token("IDENT", DowncaseTruncateIdentifier(Yytext));

                case "{typecast}":
                    SetYylloc();
                    return new Token("TYPECAST");

                case "{dot_dot}":
                    SetYylloc();
                    return new Token("DOT_DOT");

                case "{colon_equals}":
                    SetYylloc();
                    return new Token("COLON_EQUALS");

                case "{equals_greater}":
                    SetYylloc();
                    return new Token("EQUALS_GREATER");

                case "{less_equals}":
                    SetYylloc();
                    return new Token("LESS_EQUALS");

                case "{greater_equals}":
                    SetYylloc();
                    return new Token("GREATER_EQUALS");

                case "{less_greater}" or "{not_equals}":
                    SetYylloc();
                    return new Token("NOT_EQUALS");

                case "{self}":
                    SetYylloc();
                    return Character(Yytext[0]);

                case "{operator}":
                    return Operator();

                case "{param}":
                    SetYylloc();
                    return StrToInt32Safe(Yytext[1..]) is int parameter
                        ? new Token("PARAM", Number: parameter)
                        : throw Yyerror("parameter number too large");

                case "{param_junk}":
                    SetYylloc();
                    throw Yyerror("trailing junk after parameter");

                case "{decinteger}" or "{hexinteger}" or "{octinteger}" or "{bininteger}":
                    SetYylloc();
                    return ProcessIntegerLiteral();

                case "{hexfail}":
                    SetYylloc();
                    throw Yyerror("invalid hexadecimal integer");

                case "{octfail}":
                    SetYylloc();
                    throw Yyerror("invalid octal integer");

                case "{binfail}":
                    SetYylloc();
                    throw Yyerror("invalid binary integer");

                case "{numeric}" or "{real}":
                    SetYylloc();
                    return new Token("FCONST", Yytext.ToArray());

                case "{numericfail}":
                    Yyless(_yyleng - 2);
                    SetYylloc();
                    return ProcessIntegerLiteral();

                case "{realfail}" or "{integer_junk}" or "{numeric_junk}" or "{real_junk}":
                    SetYylloc();
                    throw Yyerror("trailing junk after numeric literal");

                case "{identifier}":
                    SetYylloc();
                    return model.ScanKeywordLookup(Yytext) is string keyword
                        ? new Token(keyword)
                        : new Token("IDENT", DowncaseTruncateIdentifier(Yytext));

                case "{other}":
                    SetYylloc();
                    return Character(Yytext[0]);

                case "<<EOF>>":
                    SetYylloc();
                    return new Token("$end");

                default:
                    throw new InvalidOperationException("No action for the rule " + rule);
            }
        }

        /// <summary>The action of <c>{operator}</c>.</summary>
        private Token Operator()
        {
            ReadOnlySpan<byte> yytext = Yytext;
            int nchars = _yyleng;
            int slashstar = yytext.IndexOf("/*"u8);
            int dashdash = yytext.IndexOf("--"u8);
            if (slashstar >= 0 && dashdash >= 0)
            {
                if (slashstar > dashdash)
                {
                    slashstar = dashdash;
                }
            }
            else if (slashstar < 0)
            {
                slashstar = dashdash;
            }

            if (slashstar >= 0)
            {
                nchars = slashstar;
            }

            if (nchars > 1 && yytext[nchars - 1] is (byte)'+' or (byte)'-')
            {
                int ic;
                for (ic = nchars - 2; ic >= 0; ic--)
                {
                    byte c = yytext[ic];
                    if (c is (byte)'~' or (byte)'!' or (byte)'@' or (byte)'#' or (byte)'^' or (byte)'&' or (byte)'|' or (byte)'`' or (byte)'?' or (byte)'%')
                    {
                        break;
                    }
                }

                if (ic < 0)
                {
                    do
                    {
                        nchars--;
                    }
                    while (nchars > 1 && yytext[nchars - 1] is (byte)'+' or (byte)'-');
                }
            }

            SetYylloc();
            if (nchars < _yyleng)
            {
                Yyless(nchars);
                if (nchars == 1 && ",()[].;:+-*/%^<>="u8.Contains(yytext[0]))
                {
                    return Character(yytext[0]);
                }

                if (nchars == 2)
                {
                    switch ((char)yytext[0], (char)yytext[1])
                    {
                        case ('=', '>'):
                            return new Token("EQUALS_GREATER");
                        case ('>', '='):
                            return new Token("GREATER_EQUALS");
                        case ('<', '='):
                            return new Token("LESS_EQUALS");
                        case ('<', '>') or ('!', '='):
                            return new Token("NOT_EQUALS");
                    }
                }
            }

            if (nchars >= NameDataLength)
            {
                throw Yyerror("operator too long");
            }

            return new Token("Op", Yytext.ToArray());
        }

        /// <summary>A token that is its character: bison names it <c>'c'</c>, the oracle a non-printing one <c>'\xHH'</c>.</summary>
        private static Token Character(byte c) => new(
            c is > (byte)' ' and < 0x7F and not (byte)'\'' and not (byte)'\\'
                ? "'" + (char)c + "'"
                : "'\\x" + c.ToString("X2", CultureInfo.InvariantCulture) + "'");

        private Token ProcessIntegerLiteral() =>
            StrToInt32Safe(Yytext) is int value ? new Token("ICONST", Number: value) : new Token("FCONST", Yytext.ToArray());

        /// <summary><c>pg_strtoint32_safe</c> for a text without sign or blanks; null where it reports an error.</summary>
        private static int? StrToInt32Safe(ReadOnlySpan<byte> s)
        {
            uint tmp = 0;
            int ptr = 0;

            // The base by the prefix, and the value above which another digit is out of range:
            // -(PG_INT32_MIN / base).
            int radix = 10;
            uint limit = 214748364;
            if (s.Length >= 2 && s[0] == '0')
            {
                (radix, limit) = (char)(s[1] | 0x20) switch
                {
                    'x' => (16, 134217728u),
                    'o' => (8, 268435456u),
                    'b' => (2, 1073741824u),
                    _ => (10, 214748364u),
                };
                if (radix != 10)
                {
                    ptr += 2;
                }
            }

            int firstdigit = ptr;
            while (ptr < s.Length)
            {
                int digit = Digit(s[ptr], radix);
                if (digit >= 0)
                {
                    if (tmp > limit)
                    {
                        return null;        // out of range
                    }

                    tmp = (tmp * (uint)radix) + (uint)digit;
                    ptr++;
                }
                else if (s[ptr] == '_')
                {
                    // an underscore must be followed by more digits
                    ptr++;
                    if (ptr >= s.Length || Digit(s[ptr], radix) < 0)
                    {
                        return null;
                    }
                }
                else
                {
                    break;
                }
            }

            if (ptr == firstdigit || ptr != s.Length || tmp > int.MaxValue)
            {
                return null;
            }

            return (int)tmp;

            // isxdigit and its like: any hexadecimal digit counts for base 16 only; the others take decimal digits
            // below their base.
            static int Digit(byte c, int radix)
            {
                int value = c switch
                {
                    >= (byte)'0' and <= (byte)'9' => c - '0',
                    >= (byte)'a' and <= (byte)'f' => c - 'a' + 10,
                    >= (byte)'A' and <= (byte)'F' => c - 'A' + 10,
                    _ => -1,
                };
                return value < radix ? value : -1;
            }
        }

        /// <summary><c>strtoul</c> on the digits of an escape, which the pattern has checked.</summary>
        private static uint Strtoul(ReadOnlySpan<byte> digits, int radix)
        {
            ulong value = 0;
            foreach (byte c in digits)
            {
                value = (value * (uint)radix) + (uint)(c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10);
            }

            return (uint)value;
        }

        private static bool IsUtf16SurrogateFirst(uint c) => c is >= 0xD800 and <= 0xDBFF;

        private static bool IsUtf16SurrogateSecond(uint c) => c is >= 0xDC00 and <= 0xDFFF;

        private void Addunicode(uint c)
        {
            if (c == 0 || c > 0x10FFFF)     // is_valid_unicode_codepoint
            {
                throw Yyerror("invalid Unicode escape value");
            }

            // pg_unicode_to_server: the server encoding is UTF8.
            Span<byte> buf = stackalloc byte[4];
            Addlit(buf[..new Rune(c).EncodeToUtf8(buf)]);
        }

        private byte UnescapeSingleChar(byte c)
        {
            switch (c)
            {
                case (byte)'b':
                    return (byte)'\b';
                case (byte)'f':
                    return (byte)'\f';
                case (byte)'n':
                    return (byte)'\n';
                case (byte)'r':
                    return (byte)'\r';
                case (byte)'t':
                    return (byte)'\t';
                case (byte)'v':
                    return (byte)'\v';
                default:
                    if (c == 0 || c >= 0x80)
                    {
                        _sawNonAscii = true;
                    }

                    return c;
            }
        }

        /// <summary>scansup.c's <c>downcase_truncate_identifier</c>: only A to Z change, since UTF8 is no single-byte encoding.</summary>
        private byte[] DowncaseTruncateIdentifier(ReadOnlySpan<byte> ident)
        {
            byte[] result = ident.ToArray();
            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] is >= (byte)'A' and <= (byte)'Z')
                {
                    result[i] += 'a' - 'A';
                }
            }

            return result.Length >= NameDataLength ? TruncateIdentifier(result) : result;
        }

        /// <summary>scansup.c's <c>truncate_identifier</c> with <c>warn</c>, for an identifier of 64 bytes or more.</summary>
        private byte[] TruncateIdentifier(byte[] ident)
        {
            // pg_mbcliplen(ident, len, NAMEDATALEN - 1)
            int clen = 0;
            for (int i = 0; i < ident.Length;)
            {
                int l = Utf8.Mblen(ident[i]);
                if (clen + l > NameDataLength - 1)
                {
                    break;
                }

                clen += l;
                if (clen == NameDataLength - 1)
                {
                    break;
                }

                i += l;
            }

            _out.Append("!NOTICE 42622 0 ");
            AppendEscaped(Sanitize([.. "identifier \""u8, .. ident, .. "\" will be truncated to \""u8, .. ident.AsSpan(0, clen), (byte)'"']));
            _out.Append('\n');
            return ident[..clen];
        }

        // ---- the oracle's own text handling (pgo_main.c) ----

        /// <summary><c>pgo_text_datum</c>: every byte that does not start a valid UTF-8 sequence becomes U+FFFD.</summary>
        private static byte[] Sanitize(byte[] s)
        {
            var result = new List<byte>(s.Length);
            for (int i = 0; i < s.Length;)
            {
                int l = Utf8.Mblen(s[i]);
                if (l <= s.Length - i && Utf8.IsLegal(s.AsSpan(i, l)))
                {
                    result.AddRange(s.AsSpan(i, l));
                    i += l;
                }
                else
                {
                    result.AddRange("\uFFFD"u8);
                    i++;
                }
            }

            return [.. result];
        }

        /// <summary><c>pgo_append_escaped</c>.</summary>
        private void AppendEscaped(byte[] s)
        {
            foreach (char c in Encoding.UTF8.GetString(s))
            {
                switch (c)
                {
                    case '\\':
                        _out.Append(@"\\");
                        break;
                    case '\n':
                        _out.Append(@"\n");
                        break;
                    case '\r':
                        _out.Append(@"\r");
                        break;
                    case '\t':
                        _out.Append(@"\t");
                        break;
                    case < ' ' or '\x7F':
                        _out.Append(@"\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                        break;
                    default:
                        _out.Append(c);
                        break;
                }
            }
        }
    }

    /// <summary><c>ScanKeywordLookup</c>: the token of a keyword, compared with A to Z folded, or null.</summary>
    private string? ScanKeywordLookup(ReadOnlySpan<byte> text)
    {
        if (text.Length > _maxKeywordLength)
        {
            return null;
        }

        Span<char> lower = stackalloc char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            byte ch = text[i];
            if (ch >= 0x80)
            {
                return null;
            }

            lower[i] = (char)(ch is >= (byte)'A' and <= (byte)'Z' ? ch + ('a' - 'A') : ch);
        }

        return _keywordTokens.GetValueOrDefault(lower.ToString());
    }

    /// <summary>PostgreSQL's UTF-8 routines (wchar.c, mbutils.c).</summary>
    private static class Utf8
    {
        /// <summary><c>pg_utf_mblen</c>.</summary>
        public static int Mblen(byte s) => (s & 0x80) == 0 ? 1 : (s & 0xE0) == 0xC0 ? 2 : (s & 0xF0) == 0xE0 ? 3 : (s & 0xF8) == 0xF0 ? 4 : 1;

        /// <summary><c>pg_utf8_islegal</c>.</summary>
        public static bool IsLegal(ReadOnlySpan<byte> source)
        {
            byte a;
            switch (source.Length)
            {
                case 4:
                    a = source[3];
                    if (a is < 0x80 or > 0xBF)
                    {
                        return false;
                    }

                    goto case 3;
                case 3:
                    a = source[2];
                    if (a is < 0x80 or > 0xBF)
                    {
                        return false;
                    }

                    goto case 2;
                case 2:
                    a = source[1];
                    bool second = source[0] switch
                    {
                        0xE0 => a is >= 0xA0 and <= 0xBF,
                        0xED => a is >= 0x80 and <= 0x9F,
                        0xF0 => a is >= 0x90 and <= 0xBF,
                        0xF4 => a is >= 0x80 and <= 0x8F,
                        _ => a is >= 0x80 and <= 0xBF,
                    };
                    if (!second)
                    {
                        return false;
                    }

                    goto case 1;
                case 1:
                    a = source[0];
                    return a is not ((>= 0x80 and < 0xC2) or > 0xF4);
                default:
                    return false;
            }
        }

        /// <summary><c>pg_verifymbstr(buf, len, false)</c>: raises PostgreSQL's error for the first invalid character.</summary>
        public static void Verifymbstr(ReadOnlySpan<byte> mbstr)
        {
            // pg_utf8_verifystr: the length of the valid prefix.
            int s = 0;
            while (s < mbstr.Length)
            {
                int l;
                if (mbstr[s] < 0x80)
                {
                    if (mbstr[s] == 0)
                    {
                        break;
                    }

                    l = 1;
                }
                else
                {
                    // pg_utf8_verifychar
                    l = Mblen(mbstr[s]);
                    if (l > mbstr.Length - s || !IsLegal(mbstr.Slice(s, l)))
                    {
                        break;
                    }
                }

                s += l;
            }

            if (s == mbstr.Length)
            {
                return;
            }

            // report_invalid_encoding
            int jlimit = Math.Min(Math.Min(Mblen(mbstr[s]), mbstr.Length - s), 8);
            var message = new StringBuilder("invalid byte sequence for encoding \"UTF8\": ");
            for (int j = 0; j < jlimit; j++)
            {
                message.Append("0x").Append(mbstr[s + j].ToString("x2", CultureInfo.InvariantCulture));
                if (j < jlimit - 1)
                {
                    message.Append(' ');
                }
            }

            throw new ScanError("22021", Encoding.ASCII.GetBytes(message.ToString()), 0);
        }
    }
}
