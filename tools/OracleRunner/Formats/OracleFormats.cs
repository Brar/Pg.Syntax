using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Pg.Syntax.Oracle.Formats;

/// <summary>PostgreSQL's RawParseMode, with its numeric values.</summary>
public enum RawParseMode
{
    Default = 0,
    TypeName = 1,
    PlpgsqlExpr = 2,
    PlpgsqlAssign1 = 3,
    PlpgsqlAssign2 = 4,
    PlpgsqlAssign3 = 5,
}

/// <summary>A per-record <c>backslash_quote</c> setting; the numeric values are the batch's flag bits.</summary>
public enum BackslashQuote
{
    /// <summary>The profile of the call.</summary>
    Profile = 0,
    Off = 1,
    On = 2,
    SafeEncoding = 3,
}

/// <summary>One input for the oracle.</summary>
public readonly record struct OracleInput(string Text, RawParseMode Mode = RawParseMode.Default, BackslashQuote BackslashQuote = BackslashQuote.Profile);

/// <summary>A row of <c>pgo_parse</c> (oracle.md 2.2). <see cref="Ok"/> is null for a record the oracle cannot represent.</summary>
public sealed record ParseRow(
    int Id, int Mode, bool? Ok, string? SqlState, int? CursorPos, int? InternalPos, string? Message, string? Detail, string? Hint,
    string? ErrorSource, string? Notices, string? Statements, string? Tree, string? TreeError);

/// <summary>A row of <c>pgo_lex</c>: the canonical dumps of the core and base token streams, or their hashes.</summary>
public sealed record LexRow(int Id, int Mode, string? Core, string? Base);

/// <summary>A row of <c>pgo_parse(…, with_trace => true)</c> on the trace build (oracle.md 1.6).</summary>
public sealed record TraceRow(int Id, int Mode, bool? Ok, string? SqlState, int? CursorPos, int? InternalPos, string? Message, string? Trace);

/// <summary>The <c>PGOB1</c> batch format (oracle.md 3.3).</summary>
public static class BatchFormat
{
    /// <summary>Strict: a lone surrogate throws, because such a text cannot reach PostgreSQL.</summary>
    public static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public const int MaxRecords = 5000;
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>Whether PostgreSQL can receive the text at all: valid UTF-16 without U+0000.</summary>
    public static bool IsRepresentable(string text)
    {
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes one batch. The record ids are the positions in <paramref name="inputs"/>, starting at <paramref name="firstId"/>.</summary>
    public static void Write(Stream stream, IEnumerable<OracleInput> inputs, int firstId = 0)
    {
        Span<byte> header = stackalloc byte[12];
        stream.Write("PGOB1\0\0\0"u8);
        int id = firstId;
        foreach (OracleInput input in inputs)
        {
            byte[] utf8 = StrictUtf8.GetBytes(input.Text);
            header.Clear();
            BinaryPrimitives.WriteInt32LittleEndian(header, id++);
            header[4] = (byte)input.Mode;
            header[5] = (byte)input.BackslashQuote;
            BinaryPrimitives.WriteInt32LittleEndian(header[8..], utf8.Length);
            stream.Write(header);
            stream.Write(utf8);
        }
    }
}

/// <summary>Reads PostgreSQL's COPY text format: one row per line, TAB between fields, <c>\N</c> for NULL.</summary>
public static class CopyText
{
    /// <summary>Splits the output into rows of unescaped fields; null stands for SQL NULL.</summary>
    public static List<string?[]> Read(ReadOnlySpan<byte> output)
    {
        var rows = new List<string?[]>();
        var fields = new List<string?>();
        var field = new MemoryStream();
        while (!output.IsEmpty)
        {
            int end = output.IndexOf((byte)'\n');
            if (end < 0)
            {
                throw new InvalidDataException("COPY output does not end with a line break: the output is truncated.");
            }

            ReadOnlySpan<byte> line = output[..end];
            output = output[(end + 1)..];
            fields.Clear();
            while (true)
            {
                int tab = line.IndexOf((byte)'\t');
                fields.Add(Unescape(tab < 0 ? line : line[..tab], field));
                if (tab < 0)
                {
                    break;
                }

                line = line[(tab + 1)..];
            }

            rows.Add([.. fields]);
        }

        return rows;
    }

    private static string? Unescape(ReadOnlySpan<byte> raw, MemoryStream buffer)
    {
        if (raw.SequenceEqual("\\N"u8))
        {
            return null;
        }

        if (raw.IndexOf((byte)'\\') < 0)
        {
            return BatchFormat.StrictUtf8.GetString(raw);
        }

        buffer.SetLength(0);
        for (int i = 0; i < raw.Length; i++)
        {
            byte b = raw[i];
            if (b == '\\' && i + 1 < raw.Length)
            {
                b = raw[++i] switch
                {
                    (byte)'b' => (byte)'\b',
                    (byte)'f' => (byte)'\f',
                    (byte)'n' => (byte)'\n',
                    (byte)'r' => (byte)'\r',
                    (byte)'t' => (byte)'\t',
                    (byte)'v' => (byte)'\v',
                    byte other => other,    // \\ and anything COPY escaped by itself
                };
            }

            buffer.WriteByte(b);
        }

        return BatchFormat.StrictUtf8.GetString(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    public static int Int(string? field) => int.Parse(field ?? throw new InvalidDataException("An integer column is NULL."), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    public static int? NullableInt(string? field) => field is null ? null : Int(field);

    public static bool? NullableBool(string? field) => field switch
    {
        null => null,
        "t" => true,
        "f" => false,
        _ => throw new InvalidDataException($"'{field}' is no boolean of COPY text format."),
    };
}

/// <summary>The escaping of the canonical dumps and traces (oracle.md 5.2): <c>\\ \n \r \t \xHH</c>.</summary>
public static class CanonicalText
{
    public static string Unescape(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c != '\\' || i + 1 == text.Length)
            {
                result.Append(c);
                continue;
            }

            char escape = text[++i];
            switch (escape)
            {
                case 'n':
                    result.Append('\n');
                    break;
                case 'r':
                    result.Append('\r');
                    break;
                case 't':
                    result.Append('\t');
                    break;
                case 'x' when i + 2 < text.Length:
                    result.Append((char)int.Parse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                    i += 2;
                    break;
                default:
                    result.Append(escape);
                    break;
            }
        }

        return result.ToString();
    }
}

/// <summary>A token line of the canonical lexer dump (oracle.md 5.2).</summary>
/// <param name="Name">The bison token name, <c>$end</c>, or a quoted character.</param>
/// <param name="Start">0-based code-point offset.</param>
/// <param name="End">Exclusive.</param>
/// <param name="Value">The lexer value after <c>s:</c> or <c>i:</c>, still escaped; null if the token has none.</param>
public readonly record struct DumpToken(string Name, int Start, int End, string? Value);

/// <summary>A NOTICE, WARNING or ERROR line of a canonical dump.</summary>
public readonly record struct DumpEvent(string Level, string SqlState, int CursorPos, string Message);

/// <summary>A parsed canonical lexer dump.</summary>
public sealed class LexerDump
{
    public List<DumpToken> Tokens { get; } = [];

    /// <summary>The events with the number of tokens that precede each.</summary>
    public List<(int TokensBefore, DumpEvent Event)> Events { get; } = [];

    /// <summary>The ERROR that ended the stream, or null if it ended with <c>$end</c>.</summary>
    public DumpEvent? Error => Events.Count > 0 && Events[^1].Event.Level == "ERROR" ? Events[^1].Event : null;

    public static LexerDump Parse(string dump)
    {
        var result = new LexerDump();
        foreach (ReadOnlySpan<char> line in dump.AsSpan().EnumerateLines())
        {
            if (line.IsEmpty)
            {
                continue;
            }

            if (line[0] == '!')
            {
                // !LEVEL sqlstate cursorpos message
                int a = line.IndexOf(' ');
                int b = a + 1 + line[(a + 1)..].IndexOf(' ');
                int c = b + 1 + line[(b + 1)..].IndexOf(' ');
                result.Events.Add((result.Tokens.Count, new DumpEvent(
                    line[1..a].ToString(), line[(a + 1)..b].ToString(),
                    int.Parse(line[(b + 1)..c], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture),
                    CanonicalText.Unescape(line[(c + 1)..].ToString()))));
                continue;
            }

            // NAME start end [s:… | i:…]; the name of a quoted character may itself be a space: ' '
            int nameEnd = line[0] == '\'' ? line[1..].IndexOf('\'') + 2 : line.IndexOf(' ');
            ReadOnlySpan<char> rest = line[(nameEnd + 1)..];
            int startEnd = rest.IndexOf(' ');
            int start = int.Parse(rest[..startEnd], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            rest = rest[(startEnd + 1)..];
            int endEnd = rest.IndexOf(' ');
            int end = int.Parse(endEnd < 0 ? rest : rest[..endEnd], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            string? value = endEnd < 0 ? null : rest[(endEnd + 3)..].ToString();
            result.Tokens.Add(new DumpToken(line[..nameEnd].ToString(), start, end, value));
        }

        return result;
    }
}
