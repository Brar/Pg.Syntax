using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Pg.Syntax.Oracle.Formats;

/// <summary>What the oracle said about a record.</summary>
public enum PgoOutcome
{
    /// <summary><c>raw_parser</c> accepted the input.</summary>
    Ok,

    /// <summary><c>raw_parser</c> raised an error.</summary>
    Error,

    /// <summary>There is no expectation, for the stated reason (a backend crash).</summary>
    Skip,
}

/// <summary>Ids and hashes of the golden files: the first 16 hex digits of a SHA-256 (oracle.md 5.1 and 5.2).</summary>
public static class PgoId
{
    /// <summary>The hash of a text's UTF-8 bytes, as in <c>~lex</c> and in long text fields.</summary>
    public static string Hash16(string text) => Hash16(BatchFormat.StrictUtf8.GetBytes(text));

    public static string Hash16(ReadOnlySpan<byte> bytes)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(bytes, hash);
        return Convert.ToHexStringLower(hash[..8]);
    }

    /// <summary>
    /// A record's id: the hash of a key byte and the UTF-8 text. The key byte is the mode plus 16 times the
    /// <c>backslash_quote</c> override (0 = the file's profile, 1 = off, 2 = on).
    /// </summary>
    public static string Compute(RawParseMode mode, BackslashQuote backslashQuote, ReadOnlySpan<byte> utf8)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData([KeyByte(mode, backslashQuote)]);
        hash.AppendData(utf8);
        Span<byte> result = stackalloc byte[SHA256.HashSizeInBytes];
        hash.GetHashAndReset(result);
        return Convert.ToHexStringLower(result[..8]);
    }

    public static string Compute(RawParseMode mode, BackslashQuote backslashQuote, string text) =>
        Compute(mode, backslashQuote, BatchFormat.StrictUtf8.GetBytes(text));

    public static byte KeyByte(RawParseMode mode, BackslashQuote backslashQuote) => backslashQuote switch
    {
        BackslashQuote.Profile => (byte)mode,
        BackslashQuote.Off => (byte)((int)mode + 16),
        BackslashQuote.On => (byte)((int)mode + 32),
        _ => throw new ArgumentOutOfRangeException(nameof(backslashQuote), "A record's override is off or on; safe_encoding is the profile."),
    };
}

/// <summary>
/// A message, detail, hint or notice text of a golden file. A text longer than 256 UTF-8 bytes is kept as its
/// length, its hash and its template (oracle.md 5.1, "Long text fields"); tests apply the same transform to their
/// own text and compare.
/// </summary>
public readonly record struct PgoText
{
    public const int MaxBytes = 256;

    private PgoText(string value, int bytes, string? hash)
    {
        Value = value;
        Bytes = bytes;
        Hash = hash;
    }

    /// <summary>The text, or the template of a long text.</summary>
    public string Value { get; }

    /// <summary>The UTF-8 length of the full text.</summary>
    public int Bytes { get; }

    /// <summary>The hash of the full text if it is long, else null.</summary>
    public string? Hash { get; }

    public bool IsLong => Hash is not null;

    public static PgoText From(string text)
    {
        int bytes = Encoding.UTF8.GetByteCount(text);
        return bytes <= MaxBytes ? new PgoText(text, bytes, null) : new PgoText(Template(text), bytes, PgoId.Hash16(text));
    }

    /// <summary>Whether a text produced elsewhere is the recorded one.</summary>
    public bool Matches(string actual) => From(actual).Equals(this);

    /// <summary>Every <c>"…"</c> fragment becomes <c>"%s"</c>; the result is cut to 256 bytes at a character boundary.</summary>
    public static string Template(string text)
    {
        var result = new StringBuilder();
        int position = 0;
        while (position < text.Length)
        {
            int open = text.AsSpan(position).IndexOf('"') is >= 0 and int o ? position + o : -1;
            int close = open >= 0 && text.AsSpan(open + 1).IndexOf('"') is >= 0 and int c ? open + 1 + c : -1;
            if (close < 0)
            {
                result.Append(text, position, text.Length - position);
                break;
            }

            result.Append(text, position, open - position).Append("\"%s\"");
            position = close + 1;
        }

        string template = result.ToString();
        int bytes = 0;
        for (int i = 0; i < template.Length;)
        {
            int length = char.IsHighSurrogate(template[i]) && i + 1 < template.Length && char.IsLowSurrogate(template[i + 1]) ? 2 : 1;
            int size = Encoding.UTF8.GetByteCount(template.AsSpan(i, length));
            if (bytes + size > MaxBytes)
            {
                return template[..i];
            }

            bytes += size;
            i += length;
        }

        return template;
    }

    /// <summary>The field as written: escaped, and for a long text <c>\L&lt;bytes&gt;:&lt;hash&gt; &lt;template&gt;</c>.</summary>
    public string ToField() => IsLong
        ? string.Create(CultureInfo.InvariantCulture, $"\\L{Bytes}:{Hash} {CanonicalText.Escape(Value)}")
        : CanonicalText.Escape(Value);

    public static PgoText Parse(string field)
    {
        if (!field.StartsWith("\\L", StringComparison.Ordinal))
        {
            string text = CanonicalText.Unescape(field);
            return new PgoText(text, Encoding.UTF8.GetByteCount(text), null);
        }

        int colon = field.IndexOf(':', StringComparison.Ordinal);
        int space = field.IndexOf(' ', StringComparison.Ordinal);
        if (colon < 0 || space != colon + 17)
        {
            throw new InvalidDataException($"'{field}' is no long text field.");
        }

        return new PgoText(
            CanonicalText.Unescape(field[(space + 1)..]),
            int.Parse(field.AsSpan(2, colon - 2), NumberStyles.None, CultureInfo.InvariantCulture),
            field[(colon + 1)..space]);
    }

    public override string ToString() => IsLong ? ToField() : Value;
}

/// <summary>A NOTICE or WARNING that PostgreSQL emitted before the outcome.</summary>
/// <param name="Position">1-based code points; 0 means none.</param>
public readonly record struct PgoNotice(string Level, string SqlState, int Position, PgoText Message);

/// <summary>One record of a golden file (oracle.md 5.1): an input and what real PostgreSQL said about it.</summary>
public sealed record PgoRecord
{
    public required string Id { get; init; }

    public required RawParseMode Mode { get; init; }

    /// <summary><c>Off</c> or <c>On</c> if the record's <c>backslash_quote</c> differs from the file's profile.</summary>
    public BackslashQuote BackslashQuote { get; init; }

    /// <summary>The input; null for a generated input that the file only names (<see cref="Origin"/> is its spec).</summary>
    public string? Text { get; init; }

    /// <summary>
    /// Where the input comes from: <c>file:line</c>, <c>top:n</c> or <c>nested:n</c> for the capture, or a generator spec.
    /// </summary>
    public required string Origin { get; init; }

    public required PgoOutcome Outcome { get; init; }

    public string? SqlState { get; init; }

    /// <summary>PostgreSQL's cursor position of the error: 1-based code points; 0 means none.</summary>
    public int Position { get; init; }

    public PgoText? Message { get; init; }

    public PgoText? Detail { get; init; }

    public PgoText? Hint { get; init; }

    public string? SkipReason { get; init; }

    public IReadOnlyList<PgoNotice> Notices { get; init; } = [];

    /// <summary>Who produced the expectation. Committed files hold only <c>pg</c>: the real oracle.</summary>
    public string By { get; init; } = "pg";

    /// <summary><c>TAG|start|end;…</c> with 0-based code points, for an accepted input.</summary>
    public string? Statements { get; init; }

    /// <summary>The hashes of the canonical dumps of the core and the base token stream.</summary>
    public string? CoreHash { get; init; }

    public string? BaseHash { get; init; }

    /// <summary>The function that raised the error, and <c> r&lt;rule&gt;</c> if a gram.y action was running.</summary>
    public string? Source { get; init; }

    /// <summary>The full dumps; only <c>lexer.pgo</c> has them.</summary>
    public string? CoreDump { get; init; }

    public string? BaseDump { get; init; }

    /// <summary>The rule (bison's table index) whose action raised the error, or 0.</summary>
    public int SourceRule
    {
        get
        {
            int space = Source?.IndexOf(" r", StringComparison.Ordinal) ?? -1;
            return space < 0 ? 0 : int.Parse(Source.AsSpan(space + 2), NumberStyles.None, CultureInfo.InvariantCulture);
        }
    }

    public bool Equals(PgoRecord? other) =>
        other is not null && Id == other.Id && Mode == other.Mode && BackslashQuote == other.BackslashQuote && Text == other.Text
        && Origin == other.Origin && Outcome == other.Outcome && SqlState == other.SqlState && Position == other.Position
        && Message == other.Message && Detail == other.Detail && Hint == other.Hint && SkipReason == other.SkipReason
        && Notices.SequenceEqual(other.Notices) && By == other.By && Statements == other.Statements && CoreHash == other.CoreHash
        && BaseHash == other.BaseHash && Source == other.Source && CoreDump == other.CoreDump && BaseDump == other.BaseDump;

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);
}

/// <summary>The build that recorded a file: the same two lines head every golden file and the manifest.</summary>
/// <param name="Pg">For example <c>REL_19_STABLE 5c839a2a… (19.0)</c>.</param>
/// <param name="Oracle">For example <c>pg_parse_oracle 1.0 bison 3.8.2 flex 2.6.4</c>.</param>
public sealed record PgoStamp(string Pg, string Oracle)
{
    /// <summary>The PostgreSQL commit.</summary>
    public string Commit => Pg.Split(' ') is [_, string commit, ..] ? commit : throw new InvalidDataException($"'{Pg}' names no commit.");
}

/// <summary>A golden file: the header and the records (oracle.md 5.1).</summary>
public sealed class PgoFile
{
    public const string DefaultProfile = "backslash_quote=safe_encoding client_encoding=UTF8 lc_messages=C";

    private static readonly string[] s_modeNames = ["sql", "type", "expr", "assign1", "assign2", "assign3"];

    /// <summary>The source, for example <c>capture:pg_regress/select</c> or <c>generated:coverage</c>.</summary>
    public required string Source { get; init; }

    public required PgoStamp Stamp { get; init; }

    public string Profile { get; init; } = DefaultProfile;

    public List<PgoRecord> Records { get; init; } = [];

    public static string ModeName(RawParseMode mode) => s_modeNames[(int)mode];

    public static RawParseMode ParseMode(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < s_modeNames.Length; i++)
        {
            if (name.SequenceEqual(s_modeNames[i]))
            {
                return (RawParseMode)i;
            }
        }

        throw new InvalidDataException($"'{name}' is no parse mode.");
    }

    /// <summary>The file's bytes. The same content always gives the same bytes: there is no date and no machine in it.</summary>
    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        Line(stream, "#pgo v1 source=" + Source);
        Line(stream, "#pg " + Stamp.Pg);
        Line(stream, "#oracle " + Stamp.Oracle);
        Line(stream, "#profile " + Profile);
        foreach (PgoRecord record in Records)
        {
            string mode = ModeName(record.Mode) + record.BackslashQuote switch
            {
                BackslashQuote.Profile => "",
                BackslashQuote.Off => "/off",
                BackslashQuote.On => "/on",
                _ => throw new InvalidDataException($"Record {record.Id}: the override is off or on."),
            };
            byte[]? text = record.Text is null ? null : BatchFormat.StrictUtf8.GetBytes(record.Text);
            string size = text is null ? "-" : text.Length.ToString(CultureInfo.InvariantCulture);
            Line(stream, $"@{record.Id} {mode} {size} {CanonicalText.Escape(record.Origin)}");
            if (text is not null)
            {
                stream.Write(text);
                stream.WriteByte((byte)'\n');
            }

            switch (record.Outcome)
            {
                case PgoOutcome.Ok:
                    Line(stream, "=ok");
                    break;
                case PgoOutcome.Error:
                    Line(stream, string.Create(CultureInfo.InvariantCulture, $"=err {record.SqlState} {record.Position} {record.Message!.Value.ToField()}"));
                    break;
                default:
                    Line(stream, "=skip " + CanonicalText.Escape(record.SkipReason ?? ""));
                    break;
            }

            if (record.Detail is { } detail)
            {
                Line(stream, "=detail " + detail.ToField());
            }

            if (record.Hint is { } hint)
            {
                Line(stream, "=hint " + hint.ToField());
            }

            foreach (PgoNotice notice in record.Notices)
            {
                Line(stream, string.Create(CultureInfo.InvariantCulture, $"=notice {notice.Level} {notice.SqlState} {notice.Position} {notice.Message.ToField()}"));
            }

            Line(stream, "~by " + record.By);
            if (record.Statements is not null)
            {
                Line(stream, "~stmts " + record.Statements);
            }

            if (record.CoreHash is not null)
            {
                // One hash if the lookahead filter changed nothing, which is the usual case.
                Line(stream, record.CoreHash == record.BaseHash ? "~lex " + record.CoreHash : $"~lex {record.CoreHash} {record.BaseHash}");
            }

            if (record.Source is not null)
            {
                Line(stream, "~src " + record.Source);
            }

            Dump(stream, "~core", record.CoreDump);
            Dump(stream, "~base", record.BaseDump);
        }

        return stream.ToArray();

        static void Line(Stream stream, string text)
        {
            stream.Write(BatchFormat.StrictUtf8.GetBytes(text));
            stream.WriteByte((byte)'\n');
        }

        static void Dump(Stream stream, string name, string? dump)
        {
            if (dump is not null)
            {
                byte[] bytes = BatchFormat.StrictUtf8.GetBytes(dump);
                Line(stream, name + " " + bytes.Length.ToString(CultureInfo.InvariantCulture));
                stream.Write(bytes);
                stream.WriteByte((byte)'\n');
            }
        }
    }

    /// <summary>Reads a golden file. Anything unexpected throws <see cref="InvalidDataException"/> naming the file.</summary>
    public static PgoFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        var reader = new Reader(bytes, name);
        string source = reader.Header("#pgo v1 source=");
        string pg = reader.Header("#pg ");
        string oracle = reader.Header("#oracle ");
        string profile = reader.Header("#profile ");
        var file = new PgoFile { Source = source, Stamp = new PgoStamp(pg, oracle), Profile = profile };
        while (!reader.AtEnd)
        {
            file.Records.Add(reader.Record());
        }

        return file;
    }

    private ref struct Reader(ReadOnlySpan<byte> bytes, string name)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _position;

        public readonly bool AtEnd => _position == _bytes.Length;

        private readonly InvalidDataException Bad(string what) =>
            new(string.Create(CultureInfo.InvariantCulture, $"{name}: {what} at byte {_position}."));

        private string Line()
        {
            int end = _bytes[_position..].IndexOf((byte)'\n');
            if (end < 0)
            {
                throw Bad("a line without its line break");
            }

            string line = BatchFormat.StrictUtf8.GetString(_bytes.Slice(_position, end));
            _position += end + 1;
            return line;
        }

        private string Block(string size)
        {
            if (!int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out int length)
                || length > _bytes.Length - _position - 1 || _bytes[_position + length] != '\n')
            {
                throw Bad($"a block of '{size}' bytes that does not end with a line break");
            }

            string text = BatchFormat.StrictUtf8.GetString(_bytes.Slice(_position, length));
            _position += length + 1;
            return text;
        }

        public string Header(string prefix)
        {
            string line = AtEnd ? "" : Line();
            return line.StartsWith(prefix, StringComparison.Ordinal) ? line[prefix.Length..] : throw Bad($"no '{prefix.TrimEnd()}' line");
        }

        public PgoRecord Record()
        {
            string[] header = Line().Split(' ', 4);
            if (header.Length != 4 || header[0].Length != 17 || header[0][0] != '@')
            {
                throw Bad("no record header");
            }

            int slash = header[1].IndexOf('/', StringComparison.Ordinal);
            BackslashQuote backslashQuote = (slash < 0 ? "" : header[1][slash..]) switch
            {
                "" => BackslashQuote.Profile,
                "/off" => BackslashQuote.Off,
                "/on" => BackslashQuote.On,
                _ => throw Bad("an unknown backslash_quote override"),
            };
            RawParseMode mode = ParseMode(slash < 0 ? header[1] : header[1].AsSpan(0, slash));
            string? text = header[2] == "-" ? null : Block(header[2]);

            PgoOutcome? outcome = null;
            string? sqlState = null, skipReason = null, by = null, statements = null, coreHash = null, baseHash = null, errorSource = null;
            string? coreDump = null, baseDump = null;
            int position = 0;
            PgoText? message = null, detail = null, hint = null;
            List<PgoNotice>? notices = null;
            while (!AtEnd && _bytes[_position] != '@')
            {
                string line = Line();
                int space = line.IndexOf(' ', StringComparison.Ordinal);
                string key = space < 0 ? line : line[..space];
                string value = space < 0 ? "" : line[(space + 1)..];
                switch (key)
                {
                    case "=ok":
                        outcome = PgoOutcome.Ok;
                        break;
                    case "=err":
                        string[] error = value.Split(' ', 3);
                        if (error.Length != 3)
                        {
                            throw Bad("an incomplete =err line");
                        }

                        outcome = PgoOutcome.Error;
                        sqlState = error[0];
                        position = int.Parse(error[1], NumberStyles.None, CultureInfo.InvariantCulture);
                        message = PgoText.Parse(error[2]);
                        break;
                    case "=skip":
                        outcome = PgoOutcome.Skip;
                        skipReason = CanonicalText.Unescape(value);
                        break;
                    case "=detail":
                        detail = PgoText.Parse(value);
                        break;
                    case "=hint":
                        hint = PgoText.Parse(value);
                        break;
                    case "=notice":
                        string[] notice = value.Split(' ', 4);
                        if (notice.Length != 4)
                        {
                            throw Bad("an incomplete =notice line");
                        }

                        (notices ??= []).Add(new PgoNotice(
                            notice[0], notice[1], int.Parse(notice[2], NumberStyles.None, CultureInfo.InvariantCulture), PgoText.Parse(notice[3])));
                        break;
                    case "~by":
                        by = value;
                        break;
                    case "~stmts":
                        statements = value;
                        break;
                    case "~lex":
                        if (value.Length != 16 && (value.Length != 33 || value[16] != ' '))
                        {
                            throw Bad("a ~lex line without one or two hashes");
                        }

                        coreHash = value[..16];
                        baseHash = value.Length == 16 ? coreHash : value[17..];
                        break;
                    case "~src":
                        errorSource = value;
                        break;
                    case "~core":
                        coreDump = Block(value);
                        break;
                    case "~base":
                        baseDump = Block(value);
                        break;
                    default:
                        throw Bad($"an unknown annotation '{key}'");
                }
            }

            if (outcome is null || by is null)
            {
                throw Bad($"record {header[0]} without an outcome or without ~by");
            }

            return new PgoRecord
            {
                Id = header[0][1..],
                Mode = mode,
                BackslashQuote = backslashQuote,
                Text = text,
                Origin = CanonicalText.Unescape(header[3]),
                Outcome = outcome.Value,
                SqlState = sqlState,
                Position = position,
                Message = message,
                Detail = detail,
                Hint = hint,
                SkipReason = skipReason,
                Notices = notices is null ? [] : notices,
                By = by,
                Statements = statements,
                CoreHash = coreHash,
                BaseHash = baseHash,
                Source = errorSource,
                CoreDump = coreDump,
                BaseDump = baseDump,
            };
        }
    }
}

/// <summary>
/// <c>Oracle/manifest.tsv</c>: the stamp, and per file its SHA-256 and its number of records. The tests verify it
/// when they load the corpus, so a golden file changed by hand fails them (oracle.md 5.1).
/// </summary>
public sealed class PgoManifest
{
    public const string FileName = "manifest.tsv";

    public required PgoStamp Stamp { get; init; }

    /// <summary>Path relative to the Oracle folder, with forward slashes; then the hash and the record count.</summary>
    public SortedDictionary<string, (string Sha256, int Records)> Files { get; init; } = new(StringComparer.Ordinal);

    public static string Sha256Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public byte[] ToBytes()
    {
        var text = new StringBuilder();
        text.Append("#manifest v1\n#pg ").Append(Stamp.Pg).Append("\n#oracle ").Append(Stamp.Oracle).Append('\n');
        foreach ((string path, (string sha256, int records)) in Files)
        {
            text.Append(path).Append('\t').Append(sha256).Append('\t').Append(records.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        return BatchFormat.StrictUtf8.GetBytes(text.ToString());
    }

    public static PgoManifest Parse(ReadOnlySpan<byte> bytes)
    {
        string[] lines = BatchFormat.StrictUtf8.GetString(bytes).Split('\n');
        if (lines.Length < 4 || lines[0] != "#manifest v1" || !lines[1].StartsWith("#pg ", StringComparison.Ordinal)
            || !lines[2].StartsWith("#oracle ", StringComparison.Ordinal) || lines[^1].Length != 0)
        {
            throw new InvalidDataException("manifest.tsv does not start with its three header lines, or does not end with a line break.");
        }

        var manifest = new PgoManifest { Stamp = new PgoStamp(lines[1][4..], lines[2][8..]) };
        foreach (string line in lines.AsSpan(3, lines.Length - 4))
        {
            string[] fields = line.Split('\t');
            if (fields.Length != 3 || fields[1].Length != 64 || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int records))
            {
                throw new InvalidDataException($"manifest.tsv: '{line}' is no file line.");
            }

            manifest.Files.Add(fields[0], (fields[1], records));
        }

        return manifest;
    }
}
