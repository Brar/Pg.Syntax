using System.Buffers.Binary;
using System.Formats.Tar;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Extraction;

/// <summary>One <c>raw_parser</c> call that the capture build recorded (oracle.md 1.5 and 4.7).</summary>
/// <param name="Application">The session's <c>application_name</c>; pg_regress sets <c>pg_regress/&lt;test&gt;</c>.</param>
/// <param name="TopLevel">Whether the string came from the client, and not from SPI or the server itself.</param>
/// <param name="BackslashQuote">The effective setting, as an override of the profile <c>safe_encoding</c>.</param>
public sealed record CapturedCall(string Application, bool TopLevel, RawParseMode Mode, BackslashQuote BackslashQuote, string Text);

/// <summary>What the capture directory holds: the calls in the order of their sessions, and the other files.</summary>
public sealed class CaptureData
{
    /// <summary>The first client-only encoding (<c>PG_SJIS</c>); scan.l rejects <c>\'</c> under them with safe_encoding.</summary>
    private const int FirstClientOnlyEncoding = 35;

    /// <summary>The calls: sessions by start time and process id, each in the order of its calls.</summary>
    public List<CapturedCall> Calls { get; } = [];

    /// <summary><c>deparse.tsv</c>: kind, identity and definition of every deparsed object, in COPY text format.</summary>
    public List<(string Kind, string Identity, string Definition)> Deparsed { get; } = [];

    /// <summary><c>SUITES</c>: what capture.sh ran, with the results.</summary>
    public string Suites { get; private set; } = "";

    /// <summary><c>ENVIRONMENT</c>: the recording machine's <c>user</c> and <c>base</c> directory, which the texts contain.</summary>
    public Dictionary<string, string> Environment { get; } = new(StringComparer.Ordinal);

    /// <summary>How many texts <see cref="Neutralize"/> changed.</summary>
    public int Neutralized { get; private set; }

    /// <summary>
    /// Replaces what the texts contain of the recording machine (oracle.md 4.7): the build's source directory
    /// becomes <c>/pg</c>, the rest of its base directory <c>/pgo</c>, and the superuser's name, which is the OS
    /// user's, becomes <c>postgres</c>. The corpus is then the same whoever records it.
    /// </summary>
    public void Neutralize()
    {
        string user = Environment.GetValueOrDefault("user", "");
        string directory = Environment.GetValueOrDefault("base", "");
        if (user.Length == 0 || directory.Length == 0)
        {
            throw new InvalidDataException("The capture has no ENVIRONMENT file with user and base; record it again with `OracleRunner oracle capture`.");
        }

        // The name as a whole word: "brar" must not change "library".
        Regex? name = user == "postgres" ? null : new Regex(@"(?<![\w$])" + Regex.Escape(user) + @"(?![\w$])", RegexOptions.CultureInvariant);
        string Apply(string text)
        {
            string result = text.Replace(directory + "/src/postgresql", "/pg", StringComparison.Ordinal).Replace(directory, "/pgo", StringComparison.Ordinal);
            result = name?.Replace(result, "postgres") ?? result;
            Neutralized += ReferenceEquals(result, text) || result == text ? 0 : 1;
            return result;
        }

        for (int i = 0; i < Calls.Count; i++)
        {
            Calls[i] = Calls[i] with { Text = Apply(Calls[i].Text) };
        }

        for (int i = 0; i < Deparsed.Count; i++)
        {
            Deparsed[i] = (Deparsed[i].Kind, Apply(Deparsed[i].Identity), Apply(Deparsed[i].Definition));
        }
    }

    public int SessionFiles { get; private set; }

    /// <summary>Calls whose text is not valid UTF-8 or contains U+0000: they cannot be replayed (oracle.md 2.6).</summary>
    public int Unrepresentable { get; private set; }

    /// <summary>Session files whose last record was cut off, because the backend died while writing it.</summary>
    public int TruncatedFiles { get; private set; }

    /// <summary>Reads the tar stream of <c>oracle.sh capture-export</c>.</summary>
    public static CaptureData Read(Stream tar)
    {
        var capture = new CaptureData();
        var sessions = new List<(long Start, int Pid, byte[] Content)>();
        using var reader = new TarReader(tar);
        while (reader.GetNextEntry() is TarEntry entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null)
            {
                continue;
            }

            using var content = new MemoryStream();
            entry.DataStream.CopyTo(content);
            string name = entry.Name[(entry.Name.AsSpan().LastIndexOf('/') + 1)..];
            if (name == "SUITES")
            {
                capture.Suites = Encoding.UTF8.GetString(content.ToArray());
            }
            else if (name == "ENVIRONMENT")
            {
                foreach (string line in Encoding.UTF8.GetString(content.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] pair = line.Split('=', 2);
                    capture.Environment[pair[0]] = pair.Length == 2 ? pair[1] : "";
                }
            }
            else if (name == "deparse.tsv")
            {
                foreach (string?[] row in CopyText.Read(content.ToArray()))
                {
                    if (row is not [string kind, string identity, string definition])
                    {
                        throw new InvalidDataException("deparse.tsv has a row without kind, identity and definition.");
                    }

                    capture.Deparsed.Add((kind, identity, definition));
                }
            }
            else if (name.StartsWith("cap-", StringComparison.Ordinal) && name.EndsWith(".pgoc", StringComparison.Ordinal))
            {
                // cap-<pid>-<start>.pgoc
                string[] parts = name[4..^5].Split('-');
                sessions.Add((long.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[0], CultureInfo.InvariantCulture), content.ToArray()));
            }
        }

        capture.SessionFiles = sessions.Count;
        foreach ((_, _, byte[] content) in sessions.OrderBy(static session => session.Start).ThenBy(static session => session.Pid))
        {
            capture.ReadSession(content);
        }

        return capture;
    }

    private void ReadSession(ReadOnlySpan<byte> content)
    {
        if (!content.StartsWith("PGOC1\0\0\0"u8))
        {
            throw new InvalidDataException("A capture file does not start with PGOC1.");
        }

        int position = 8;
        while (position < content.Length)
        {
            // u32 seq | u8 mode | u8 toplevel | u8 backslash_quote | u8 client encoding | u8 applen | u8 0 | u16 0 | u32 len | app | text
            if (content.Length - position < 16)
            {
                TruncatedFiles++;
                return;
            }

            ReadOnlySpan<byte> header = content.Slice(position, 16);
            int applicationLength = header[8];
            long length = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
            if (content.Length - position - 16 < applicationLength + length)
            {
                TruncatedFiles++;
                return;
            }

            ReadOnlySpan<byte> application = content.Slice(position + 16, applicationLength);
            ReadOnlySpan<byte> text = content.Slice(position + 16 + applicationLength, (int)length);
            position += 16 + applicationLength + (int)length;

            if (header[4] > (byte)RawParseMode.PlpgsqlAssign3 || header[6] > 2)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"A capture record has mode {header[4]} and backslash_quote {header[6]}."));
            }

            // GUC values: 0 = off, 1 = on, 2 = safe_encoding. safe_encoding acts like off when the client encoding
            // is client-only, which is all the client encoding does to raw parsing.
            BackslashQuote backslashQuote = header[6] switch
            {
                0 => BackslashQuote.Off,
                1 => BackslashQuote.On,
                _ => header[7] >= FirstClientOnlyEncoding ? BackslashQuote.Off : BackslashQuote.Profile,
            };
            string decoded;
            try
            {
                decoded = BatchFormat.StrictUtf8.GetString(text);
            }
            catch (DecoderFallbackException)
            {
                Unrepresentable++;
                continue;
            }

            if (decoded.Contains('\0', StringComparison.Ordinal))
            {
                Unrepresentable++;
                continue;
            }

            Calls.Add(new CapturedCall(Encoding.UTF8.GetString(application), header[5] != 0, (RawParseMode)header[4], backslashQuote, decoded));
        }
    }
}
