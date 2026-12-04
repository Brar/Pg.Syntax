namespace Pg.Syntax.GrammarTools.Flex;

/// <summary>
/// Matches as a flex scanner does: in a start condition, the rule with the longest match wins, and among rules
/// with matches of that length the one that comes first in the file. Built from the patterns alone, as a
/// nondeterministic automaton whose deterministic states are made when they are first reached.
/// </summary>
public sealed class FlexAutomaton
{
    private readonly FlexSpec _spec;
    private readonly List<List<int>> _epsilon = [];
    private readonly List<(bool[] Set, int Target)?> _byteEdge = [];
    private readonly List<int> _acceptRule = [];
    private readonly Dictionary<string, Condition> _conditions = new(StringComparer.Ordinal);

    public FlexAutomaton(FlexSpec spec)
    {
        _spec = spec;
        var parser = new FlexPatternParser(spec.Definitions);
        var starts = new Dictionary<string, List<int>>(StringComparer.Ordinal) { [Initial] = [] };
        foreach (string condition in spec.ExclusiveStartConditions)
        {
            starts.Add(condition, []);
        }

        foreach (FlexRule rule in spec.Rules)
        {
            // Every start condition of scan.l is exclusive, so a rule without one applies in INITIAL only.
            IReadOnlyList<string> conditions = rule.StartConditions.Count == 0 ? [Initial] : rule.StartConditions;
            foreach (string condition in conditions)
            {
                if (!starts.ContainsKey(condition))
                {
                    throw new InvalidDataException($"Line {rule.Line}: the start condition {condition} is not declared.");
                }
            }

            if (rule.IsEndOfFile)
            {
                continue;
            }

            (int start, int end) = Build(parser.Parse(rule.Pattern));
            _acceptRule[end] = rule.Index;
            foreach (string condition in conditions)
            {
                starts[condition].Add(start);
            }
        }

        foreach ((string name, List<int> ruleStarts) in starts)
        {
            FlexRule? endOfFile = spec.Rules.FirstOrDefault(rule => rule.IsEndOfFile && (rule.StartConditions.Count == 0 ? name == Initial : rule.StartConditions.Contains(name)));
            _conditions.Add(name, new Condition(this, ruleStarts, endOfFile));
        }
    }

    /// <summary>The name of the start condition a scanner begins in.</summary>
    public const string Initial = "INITIAL";

    /// <summary>
    /// The rule that matches at a position, and the length of its match. At the end of the input it is the
    /// condition's <c>&lt;&lt;EOF&gt;&gt;</c> rule, with length 0.
    /// </summary>
    /// <exception cref="InvalidOperationException">No rule matches: flex's "scanner jammed" (scan.l sets <c>nodefault</c>).</exception>
    public (FlexRule Rule, int Length) Match(string condition, ReadOnlySpan<byte> input, int position)
    {
        Condition c = _conditions[condition];
        if (position >= input.Length)
        {
            return (c.EndOfFile ?? throw new InvalidOperationException($"The start condition {condition} has no <<EOF>> rule."), 0);
        }

        int bestRule = -1;
        int bestLength = 0;
        lock (c)        // the deterministic states are made while matching
        {
            int state = 0;
            for (int i = position; i < input.Length; i++)
            {
                state = c.Next(state, input[i]);
                if (state < 0)
                {
                    break;
                }

                int rule = c.Accepts(state);
                if (rule >= 0)
                {
                    (bestRule, bestLength) = (rule, i + 1 - position);
                }
            }
        }

        return bestRule >= 0
            ? (_spec.Rules[bestRule], bestLength)
            : throw new InvalidOperationException($"No rule of the start condition {condition} matches at byte {position} (0x{input[position]:X2}).");
    }

    private int NewState()
    {
        _epsilon.Add([]);
        _byteEdge.Add(null);
        _acceptRule.Add(-1);
        return _epsilon.Count - 1;
    }

    /// <summary>Thompson's construction: a fragment with one start state and one end state.</summary>
    private (int Start, int End) Build(FlexNode node)
    {
        switch (node)
        {
            case FlexNode.Bytes bytes:
                {
                    int start = NewState();
                    int end = NewState();
                    _byteEdge[start] = (bytes.Set, end);
                    return (start, end);
                }

            case FlexNode.Sequence sequence:
                {
                    int start = NewState();
                    int end = start;
                    foreach (FlexNode part in sequence.Parts)
                    {
                        (int partStart, int partEnd) = Build(part);
                        _epsilon[end].Add(partStart);
                        end = partEnd;
                    }

                    return (start, end);
                }

            case FlexNode.Choice choice:
                {
                    int start = NewState();
                    int end = NewState();
                    foreach (FlexNode alternative in choice.Alternatives)
                    {
                        (int alternativeStart, int alternativeEnd) = Build(alternative);
                        _epsilon[start].Add(alternativeStart);
                        _epsilon[alternativeEnd].Add(end);
                    }

                    return (start, end);
                }

            case FlexNode.Repeat repeat:
                {
                    // The required copies, then either a loop or the optional copies.
                    int start = NewState();
                    int end = start;
                    for (int n = 0; n < repeat.Min; n++)
                    {
                        (int copyStart, int copyEnd) = Build(repeat.Inner);
                        _epsilon[end].Add(copyStart);
                        end = copyEnd;
                    }

                    if (repeat.Max < 0)
                    {
                        (int loopStart, int loopEnd) = Build(repeat.Inner);
                        int after = NewState();
                        _epsilon[end].Add(loopStart);
                        _epsilon[end].Add(after);
                        _epsilon[loopEnd].Add(loopStart);
                        _epsilon[loopEnd].Add(after);
                        return (start, after);
                    }

                    int last = NewState();
                    _epsilon[end].Add(last);
                    for (int n = repeat.Min; n < repeat.Max; n++)
                    {
                        (int copyStart, int copyEnd) = Build(repeat.Inner);
                        _epsilon[end].Add(copyStart);
                        _epsilon[copyEnd].Add(last);
                        end = copyEnd;
                    }

                    return (start, last);
                }

            default:
                throw new InvalidOperationException("An unknown pattern node.");
        }
    }

    /// <summary>The deterministic states of one start condition, made on demand.</summary>
    private sealed class Condition
    {
        private const int Unknown = -2;
        private readonly FlexAutomaton _owner;
        private readonly List<int[]> _sets = [];
        private readonly List<int[]> _next = [];
        private readonly List<int> _accepts = [];
        private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);

        public Condition(FlexAutomaton owner, List<int> ruleStarts, FlexRule? endOfFile)
        {
            _owner = owner;
            EndOfFile = endOfFile;
            Intern(Closure(ruleStarts));
        }

        public FlexRule? EndOfFile { get; }

        public int Accepts(int state) => _accepts[state];

        public int Next(int state, byte value)
        {
            int next = _next[state][value];
            if (next != Unknown)
            {
                return next;
            }

            var targets = new List<int>();
            foreach (int nfaState in _sets[state])
            {
                if (_owner._byteEdge[nfaState] is var (set, target) && set[value])
                {
                    targets.Add(target);
                }
            }

            next = targets.Count == 0 ? -1 : Intern(Closure(targets));
            _next[state][value] = next;
            return next;
        }

        private int[] Closure(List<int> states)
        {
            var seen = new SortedSet<int>(states);
            var work = new Stack<int>(states);
            while (work.Count > 0)
            {
                foreach (int target in _owner._epsilon[work.Pop()])
                {
                    if (seen.Add(target))
                    {
                        work.Push(target);
                    }
                }
            }

            return [.. seen];
        }

        private int Intern(int[] set)
        {
            string key = string.Join(',', set);
            if (_ids.TryGetValue(key, out int id))
            {
                return id;
            }

            // On a tie the rule that comes first wins.
            int accept = -1;
            foreach (int nfaState in set)
            {
                int rule = _owner._acceptRule[nfaState];
                if (rule >= 0 && (accept < 0 || rule < accept))
                {
                    accept = rule;
                }
            }

            int[] next = new int[256];
            Array.Fill(next, Unknown);
            _sets.Add(set);
            _next.Add(next);
            _accepts.Add(accept);
            _ids.Add(key, _sets.Count - 1);
            return _sets.Count - 1;
        }
    }
}
