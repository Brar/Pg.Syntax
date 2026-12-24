using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Pg.Syntax.Tests.Architecture;

/// <summary>
/// No algorithm of the library recurses over a tree or a text without asking whether the stack still suffices (syntax-tree.md
/// §5.4, §1.11): a chain of operators can be a million levels deep. This reads the compiled methods of both product assemblies
/// and looks for calls that go round in a circle.
/// </summary>
/// <remarks>
/// A virtual call counts as one of every override, an interface call as one of every implementation, making a delegate as
/// calling its method, and calling an iterator as running it. So it finds more circles than there are, and those that cannot nest
/// are listed with the reason. What it cannot see is code outside of the two assemblies that calls back into them without a
/// delegate.
/// </remarks>
public class LibraryRecursionTests
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Assembly[] s_assemblies = [typeof(LanguageSyntaxNode).Assembly, typeof(SyntaxNode).Assembly];

    private static readonly OpCode[] s_oneByte = OpCodesBySize(1);
    private static readonly OpCode[] s_twoBytes = OpCodesBySize(2);

    /// <summary>Methods that can call themselves, but only to a depth that no text and no tree can change.</summary>
    private static readonly Dictionary<string, string> s_bounded = new(StringComparer.Ordinal)
    {
        ["Parser.ParseSetOperations"] = "calls itself for the right operand with a higher level, and there are two levels",
        ["SyntaxNodeOrToken.ToString"] = "holds a node or a token, never another one of its kind",
        ["SqlSyntaxVisitor.Visit"] = "visits one node; the walker, whose DefaultVisit goes to the children, overrides it with a method that asks",
    };

    [Fact]
    public void Every_circle_of_calls_in_the_library_asks_for_stack()
    {
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls();
        Assert.True(calls.Count > 3000, $"Only {calls.Count} methods were read.");
        MethodBase walker = typeof(SqlSyntaxWalker).GetMethod(nameof(SqlSyntaxWalker.Visit), [typeof(SyntaxNode)])!;
        Assert.True(AsksForStack(walker, calls), "The walker was not recognized as a method that asks.");

        // Without the methods that ask, and without the exceptions, no circle may be left.
        List<List<MethodBase>> circles = FindCircles(calls, method => !AsksForStack(method, calls) && !s_bounded.ContainsKey(NameOf(method)));
        Assert.True(circles.Count == 0, "These methods call each other in a circle without asking for stack:\n"
            + string.Join('\n', circles.Select(static circle => string.Join(", ", circle.Select(NameOf).Distinct().Order(StringComparer.Ordinal).Take(12)))));
    }

    /// <summary>The walker without its question would be found. So the test sees calls through overrides and generated code.</summary>
    [Fact]
    public void The_recursion_of_the_walker_would_be_found()
    {
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls();
        List<List<MethodBase>> circles = FindCircles(calls, static _ => true);

        Assert.Contains(circles, static circle => circle.Any(static method => NameOf(method) == "SqlSyntaxWalker.Visit") && circle.Any(static method => method.Name == "Accept"));
        Assert.Contains(circles, static circle => circle.Any(static method => NameOf(method) == "Parser.ParseAExpr"));
    }

    [Fact]
    public void The_exceptions_still_call_themselves()
    {
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls();
        List<List<MethodBase>> circles = FindCircles(calls, method => !AsksForStack(method, calls));
        foreach (string name in s_bounded.Keys)
        {
            Assert.Contains(circles, circle => circle.Any(method => NameOf(method) == name));
        }
    }

    /// <summary>
    /// No two types need each other while their static fields get their values. One of them would see the other half made, and
    /// which one depends on the thread that comes first. (On 2026-12-24 the options took a number from the parser, which makes
    /// options of its own: the limit of the nesting was 0.)
    /// </summary>
    [Fact]
    public void No_two_types_wait_for_each_other_to_be_initialized()
    {
        Type[] types = [.. s_assemblies.SelectMany(static assembly => assembly.GetTypes()).Where(static type => type.TypeInitializer is not null)];
        Assert.True(types.Length > 10, $"Only {types.Length} types have an initializer.");
        var needs = types.ToDictionary(static type => type, static type =>
        {
            var needed = new HashSet<Type>();
            var seen = new HashSet<MethodBase>();
            var open = new Stack<MethodBase>([type.TypeInitializer!]);
            while (open.TryPop(out MethodBase? method))
            {
                if (!seen.Add(method))
                {
                    continue;
                }

                foreach (MemberInfo member in ReadBody(method).Select(static call => call.Member))
                {
                    Type? owner = member.DeclaringType is { IsGenericType: true } generic ? generic.GetGenericTypeDefinition() : member.DeclaringType;
                    if (owner is null || !s_assemblies.Contains(owner.Assembly))
                    {
                        continue;
                    }

                    if (owner.TypeInitializer is not null && owner != type)
                    {
                        needed.Add(owner);
                    }

                    if (member is MethodBase callee)
                    {
                        open.Push(Definition(callee));
                    }
                }
            }

            return needed;
        });

        Assert.Contains(needs, static pair => pair.Value.Count > 0);
        string[] circles = [.. needs.SelectMany(pair => pair.Value.Where(other => needs[other].Contains(pair.Key)).Select(other => $"{pair.Key.Name} and {other.Name}")).Distinct()];
        Assert.True(circles.Length == 0, string.Join('\n', circles));
    }

    private static bool AsksForStack(MethodBase method, Dictionary<MethodBase, HashSet<MethodBase>> calls) =>
        calls.TryGetValue(method, out HashSet<MethodBase>? callees)
        && callees.Any(static callee => callee.Name is nameof(RuntimeHelpers.TryEnsureSufficientExecutionStack) or "EnterRecursion");

    private static string NameOf(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

    // ---- The graph ----

    private static Dictionary<MethodBase, HashSet<MethodBase>> ReadCalls()
    {
        Type[] types = [.. s_assemblies.SelectMany(static assembly => assembly.GetTypes())];
        MethodBase[] methods = [.. types.SelectMany(static type => type.GetMethods(Declared).Concat<MethodBase>(type.GetConstructors(Declared)))];

        // What a virtual call can reach, by the method that declared it first; that can be one of .NET, like ToString.
        ILookup<MethodBase, MethodBase> overrides = methods.OfType<MethodInfo>().Where(static method => method.IsVirtual)
            .ToLookup(static method => Definition(method.GetBaseDefinition()), static method => (MethodBase)method);
        ILookup<(string Name, int Parameters), MethodBase> byName = methods.Where(static method => method.IsVirtual)
            .ToLookup(static method => (method.Name.Split('.')[^1], method.GetParameters().Length));

        var calls = new Dictionary<MethodBase, HashSet<MethodBase>>();
        foreach (MethodBase method in methods)
        {
            var callees = new HashSet<MethodBase>();
            if (method.Name is "PrintMembers" or "ToString" && method.IsDefined(typeof(CompilerGeneratedAttribute)))
            {
                calls[method] = callees;        // the text of a record is made of the texts of its members, which are none that hold it
                continue;
            }

            foreach ((MemberInfo member, Type? receiver) in ReadBody(method))
            {
                if (member is not MethodBase called)
                {
                    continue;
                }

                MethodBase callee = Definition(called);
                if (receiver is not null && FindOn(receiver, callee) is { } exact)
                {
                    callees.Add(exact);         // a call on a value or on a sealed type, not on whatever is there
                    continue;
                }

                callees.Add(callee);
                if (callee.DeclaringType is { IsInterface: true } contract)
                {
                    // To go through a sequence is no call of all sequences there are: whoever made it has called it already.
                    if (contract == typeof(IDisposable) || contract == typeof(System.Collections.IEnumerator))
                    {
                        continue;
                    }

                    callees.UnionWith(byName[(callee.Name, callee.GetParameters().Length)].Where(candidate => Implements(candidate.DeclaringType!, contract)));
                }
                else if (callee is MethodInfo { IsVirtual: true } declared)
                {
                    callees.UnionWith(overrides[Definition(declared.GetBaseDefinition())]);
                }
            }

            // An iterator makes an object, and the work is in its MoveNext.
            if (method.GetCustomAttribute<StateMachineAttribute>() is { } machine)
            {
                callees.UnionWith(machine.StateMachineType.GetMethods(Declared).Where(static part => part.Name.EndsWith("MoveNext", StringComparison.Ordinal)));
            }

            calls[method] = callees;
        }

        return calls;
    }

    /// <summary>The method that a call reaches on a value type or a sealed type of the library.</summary>
    private static MethodBase? FindOn(Type receiver, MethodBase callee)
    {
        Type type = receiver is { IsGenericType: true, IsGenericTypeDefinition: false } ? receiver.GetGenericTypeDefinition() : receiver;
        return type is { IsGenericParameter: false } and ({ IsValueType: true } or { IsSealed: true })
            ? type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == callee.Name && method.GetParameters().Length == callee.GetParameters().Length) is { } found ? Definition(found) : null
            : null;
    }

    private static bool Implements(Type type, Type contract) =>
        type.GetInterfaces().Any(implemented => (implemented.IsGenericType ? implemented.GetGenericTypeDefinition() : implemented) == contract);

    /// <summary>The method as it is declared, not as it is used with certain type arguments.</summary>
    private static MethodBase Definition(MethodBase method)
    {
        if (method is MethodInfo { IsGenericMethod: true, IsGenericMethodDefinition: false } generic)
        {
            method = generic.GetGenericMethodDefinition();
        }

        return method.DeclaringType is { IsGenericType: true, IsGenericTypeDefinition: false } type
            ? type.GetGenericTypeDefinition().GetMembers(Declared).OfType<MethodBase>().First(candidate => candidate.MetadataToken == method.MetadataToken)
            : method.ReflectedType == method.DeclaringType ? method
            : method.DeclaringType!.GetMembers(Declared).OfType<MethodBase>().First(candidate => candidate.MetadataToken == method.MetadataToken);
    }

    /// <summary>
    /// The methods that a body calls or makes delegates of, with the type of the receiver where the call names it, and the static
    /// fields that it reads.
    /// </summary>
    private static IEnumerable<(MemberInfo Member, Type? Receiver)> ReadBody(MethodBase method)
    {
        byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        Type[]? typeArguments = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        Type[]? methodArguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
        Type? receiver = null;
        for (int i = 0; i < il.Length;)
        {
            OpCode code = il[i] == 0xFE ? s_twoBytes[il[i + 1]] : s_oneByte[il[i]];
            i += code.Size;
            if (code == OpCodes.Constrained)
            {
                receiver = method.Module.ResolveType(BitConverter.ToInt32(il, i), typeArguments, methodArguments);
            }
            else if (code.OperandType is OperandType.InlineMethod)
            {
                yield return (method.Module.ResolveMethod(BitConverter.ToInt32(il, i), typeArguments, methodArguments)!, receiver);
                receiver = null;
            }
            else if (code == OpCodes.Ldsfld || code == OpCodes.Ldsflda)
            {
                yield return (method.Module.ResolveField(BitConverter.ToInt32(il, i), typeArguments, methodArguments)!, null);
            }

            i += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, i)),
                _ => 4,
            };
        }
    }

    private static OpCode[] OpCodesBySize(int size)
    {
        var codes = new OpCode[256];
        foreach (OpCode code in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(static field => (OpCode)field.GetValue(null)!))
        {
            if (code.Size == size)
            {
                codes[code.Value & 0xFF] = code;
            }
        }

        return codes;
    }

    // ---- Circles ----

    /// <summary>The strongly connected components with a circle (Tarjan), among the methods that count. With a stack of its own.</summary>
    private static List<List<MethodBase>> FindCircles(Dictionary<MethodBase, HashSet<MethodBase>> calls, Func<MethodBase, bool> counts)
    {
        var circles = new List<List<MethodBase>>();
        var index = new Dictionary<MethodBase, int>();
        var low = new Dictionary<MethodBase, int>();
        var open = new Stack<MethodBase>();
        var isOpen = new HashSet<MethodBase>();
        foreach (MethodBase start in calls.Keys.Where(counts))
        {
            if (index.ContainsKey(start))
            {
                continue;
            }

            var path = new Stack<(MethodBase Method, IEnumerator<MethodBase> Callees)>();
            Enter(start);
            while (path.TryPeek(out (MethodBase Method, IEnumerator<MethodBase> Callees) top))
            {
                if (top.Callees.MoveNext())
                {
                    MethodBase callee = top.Callees.Current;
                    if (!index.TryGetValue(callee, out int seen))
                    {
                        Enter(callee);
                    }
                    else if (isOpen.Contains(callee))
                    {
                        low[top.Method] = Math.Min(low[top.Method], seen);
                    }

                    continue;
                }

                path.Pop();
                if (path.TryPeek(out (MethodBase Method, IEnumerator<MethodBase> Callees) caller))
                {
                    low[caller.Method] = Math.Min(low[caller.Method], low[top.Method]);
                }

                if (low[top.Method] == index[top.Method])
                {
                    var component = new List<MethodBase>();
                    MethodBase member;
                    do
                    {
                        member = open.Pop();
                        isOpen.Remove(member);
                        component.Add(member);
                    }
                    while (member != top.Method);

                    if (component.Count > 1 || calls[top.Method].Contains(top.Method))
                    {
                        circles.Add(component);
                    }
                }
            }

            void Enter(MethodBase method)
            {
                index[method] = low[method] = index.Count;
                open.Push(method);
                isOpen.Add(method);
                path.Push((method, calls[method].Where(callee => calls.ContainsKey(callee) && counts(callee)).GetEnumerator()));
            }
        }

        return circles;
    }
}
