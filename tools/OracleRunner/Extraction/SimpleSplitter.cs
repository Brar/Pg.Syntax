using System.Text;

namespace Pg.Syntax.Oracle.Extraction;

/// <summary>
/// The simple splitter of M0 (oracle.md 4.2, rules 1 to 4): cuts a script into the strings psql would send, without
/// variables, conditionals or COPY data. It is good enough for the docs, the tutorial and scripts that do not
/// parse as a whole; any split is a valid oracle input, so its fidelity only affects what the corpus covers. The
/// product's psql emulator replaces it in M9.
/// </summary>
public static class SimpleSplitter
{
    private enum State
    {
        Normal,
        Quote,              // '…' with '' as the only escape
        ExtendedQuote,      // E'…' with backslash escapes
        Identifier,         // "…"
        Dollar,             // $tag$…$tag$
        Comment,            // /* … */, nested
    }

    /// <summary>The statements in order, each with the 1-based line on which it starts.</summary>
    public static List<(string Text, int Line)> Split(string script)
    {
        var statements = new List<(string, int)>();
        var buffer = new StringBuilder();
        var words = new List<string>();     // the first identifiers outside parentheses, lower-cased
        State state = State.Normal;
        string dollarTag = "";
        int commentDepth = 0, parenDepth = 0, beginDepth = 0, startLine = 0, lineNumber = 0;

        void Emit()
        {
            if (buffer.Length > 0)
            {
                statements.Add((buffer.ToString(), startLine));
            }

            buffer.Clear();
            words.Clear();
            parenDepth = beginDepth = 0;
        }

        foreach (string rawLine in script.Split('\n'))
        {
            lineNumber++;
            string line = lineNumber == 1 && rawLine.Length > 0 && rawLine[0] == (char)0xFEFF ? rawLine[1..] : rawLine;   // a byte-order mark
            if (line.Length == 0 && state == State.Normal)
            {
                continue;       // psql drops an empty line unless it is inside a quote or a comment
            }

            if (buffer.Length > 0)
            {
                buffer.Append('\n');
            }

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                char next = i + 1 < line.Length ? line[i + 1] : '\0';
                switch (state)
                {
                    case State.Quote or State.ExtendedQuote:
                        buffer.Append(c);
                        if (c == '\\' && state == State.ExtendedQuote && next != '\0')
                        {
                            buffer.Append(next);
                            i++;
                        }
                        else if (c == '\'' && next == '\'')
                        {
                            buffer.Append(next);
                            i++;
                        }
                        else if (c == '\'')
                        {
                            state = State.Normal;
                        }

                        continue;
                    case State.Identifier:
                        buffer.Append(c);
                        if (c == '"' && next == '"')
                        {
                            buffer.Append(next);
                            i++;
                        }
                        else if (c == '"')
                        {
                            state = State.Normal;
                        }

                        continue;
                    case State.Dollar:
                        if (c == '$' && string.CompareOrdinal(line, i, dollarTag, 0, dollarTag.Length) == 0)
                        {
                            buffer.Append(dollarTag);
                            i += dollarTag.Length - 1;
                            state = State.Normal;
                        }
                        else
                        {
                            buffer.Append(c);
                        }

                        continue;
                    case State.Comment:
                        buffer.Append(c);
                        if ((c == '/' && next == '*') || (c == '*' && next == '/'))
                        {
                            buffer.Append(next);
                            i++;
                            commentDepth += c == '/' ? 1 : -1;
                            if (commentDepth == 0)
                            {
                                state = State.Normal;
                            }
                        }

                        continue;
                }

                // Normal state.
                if (c is ' ' or '\t' or '\r' or '\f' or '\v')
                {
                    if (buffer.Length > 0)
                    {
                        buffer.Append(c);
                    }

                    continue;
                }

                if (c == '-' && next == '-')
                {
                    // Not echoed while nothing is buffered, so leading comments are no part of a statement.
                    if (buffer.Length > 0)
                    {
                        buffer.Append(line, i, line.Length - i);
                    }

                    break;
                }

                if (c == '\\')
                {
                    // A meta-command: this splitter does not run it. What is buffered is sent, as \g would do,
                    // and the rest of the line is the command's.
                    Emit();
                    break;
                }

                if (buffer.Length == 0)
                {
                    startLine = lineNumber;
                }

                if (c == '/' && next == '*')
                {
                    buffer.Append("/*");
                    i++;
                    state = State.Comment;
                    commentDepth = 1;
                }
                else if (c == '\'')
                {
                    // E'…' has backslash escapes; '…', B'…', X'…', N'…' and U&'…' do not.
                    bool extended = i > 0 && line[i - 1] is 'E' or 'e' && (i == 1 || !IsIdentifierPart(line[i - 2]));
                    buffer.Append(c);
                    state = extended ? State.ExtendedQuote : State.Quote;
                }
                else if (c == '"')
                {
                    buffer.Append(c);
                    state = State.Identifier;
                }
                else if (c == '$' && (i == 0 || !IsIdentifierPart(line[i - 1])) && DollarTag(line, i) is string tag)
                {
                    buffer.Append(tag);
                    i += tag.Length - 1;
                    dollarTag = tag;
                    state = State.Dollar;
                }
                else if (c == '(')
                {
                    buffer.Append(c);
                    parenDepth++;
                }
                else if (c == ')')
                {
                    buffer.Append(c);
                    parenDepth = Math.Max(0, parenDepth - 1);
                }
                else if (c == ';')
                {
                    buffer.Append(c);
                    if (parenDepth == 0 && beginDepth == 0)
                    {
                        Emit();
                    }
                }
                else if (IsIdentifierStart(c))
                {
                    int end = i + 1;
                    while (end < line.Length && IsIdentifierPart(line[end]))
                    {
                        end++;
                    }

                    string word = line[i..end];
                    buffer.Append(word);
                    i = end - 1;
                    if (parenDepth == 0)
                    {
                        Track(word.ToLowerInvariant(), words, ref beginDepth);
                    }
                }
                else
                {
                    buffer.Append(c);
                }
            }
        }

        // At the end of the input, what is buffered is sent too, without the line break added for a next line.
        while (buffer.Length > 0 && buffer[^1] == '\n')
        {
            buffer.Length--;
        }

        Emit();
        return statements;
    }

    /// <summary>
    /// psql's <c>psqlscan_track_identifier</c>: inside <c>CREATE [OR REPLACE] FUNCTION|PROCEDURE</c>, a semicolon
    /// between BEGIN and END belongs to the SQL-standard body.
    /// </summary>
    private static void Track(string word, List<string> words, ref int beginDepth)
    {
        if (words.Count < 8)
        {
            words.Add(word);
        }

        bool createRoutine = words is ["create", "function" or "procedure", ..] or ["create", "or", "replace", "function" or "procedure", ..];
        if (!createRoutine)
        {
            return;
        }

        if (word == "begin" || (word == "case" && beginDepth >= 1))
        {
            beginDepth++;
        }
        else if (word == "end" && beginDepth > 0)
        {
            beginDepth--;
        }
    }

    private static bool IsIdentifierStart(char c) => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_' or >= '\u0080';

    private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || c is (>= '0' and <= '9') or '$';

    /// <summary>The opening delimiter of a dollar-quoted string at <paramref name="start"/>, or null.</summary>
    private static string? DollarTag(string line, int start)
    {
        int end = start + 1;
        if (end < line.Length && IsIdentifierStart(line[end]))
        {
            while (end < line.Length && IsIdentifierPart(line[end]) && line[end] != '$')
            {
                end++;
            }
        }

        return end < line.Length && line[end] == '$' ? line[start..(end + 1)] : null;
    }
}
