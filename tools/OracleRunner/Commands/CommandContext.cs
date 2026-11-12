using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>The command line was wrong.</summary>
public sealed class UsageException(string message) : Exception(message);

/// <summary>The command line after the command name: options (<c>--name [value]</c>) and positional arguments.</summary>
public sealed class Arguments(string[] args)
{
    private readonly List<string> _rest = [.. args];

    /// <summary>Takes the next positional argument, or null.</summary>
    public string? Next()
    {
        for (int i = 0; i < _rest.Count; i++)
        {
            if (!_rest[i].StartsWith("--", StringComparison.Ordinal))
            {
                string value = _rest[i];
                _rest.RemoveAt(i);
                return value;
            }
        }

        return null;
    }

    /// <summary>Takes <c>--name</c> if present.</summary>
    public bool Flag(string name)
    {
        int index = _rest.IndexOf("--" + name);
        if (index < 0)
        {
            return false;
        }

        _rest.RemoveAt(index);
        return true;
    }

    /// <summary>Takes <c>--name value</c> if present.</summary>
    public string? Option(string name)
    {
        int index = _rest.IndexOf("--" + name);
        if (index < 0)
        {
            return null;
        }

        if (index + 1 == _rest.Count)
        {
            throw new UsageException($"--{name} needs a value.");
        }

        string value = _rest[index + 1];
        _rest.RemoveRange(index, 2);
        return value;
    }

    /// <summary>Takes every remaining argument.</summary>
    public IReadOnlyList<string> Remaining()
    {
        string[] remaining = [.. _rest];
        _rest.Clear();
        return remaining;
    }

    /// <summary>Fails if anything was not understood.</summary>
    public void End()
    {
        if (_rest.Count > 0)
        {
            throw new UsageException("Unexpected argument: " + _rest[0]);
        }
    }
}

/// <summary>What every command needs.</summary>
public sealed record CommandContext(string RepoRoot, IOracleHost Host, Arguments Arguments, CancellationToken CancellationToken)
{
    public OracleVariant Variant(OracleVariant fallback = OracleVariant.Oracle) => Arguments.Option("variant") switch
    {
        null => fallback,
        "oracle" => OracleVariant.Oracle,
        "capture" => OracleVariant.Capture,
        "trace" => OracleVariant.Trace,
        string other => throw new UsageException($"Unknown variant '{other}'."),
    };
}
