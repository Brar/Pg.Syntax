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
/// calling its method, calling a delegate as calling every method of which the library makes a delegate of that type, and calling
/// an iterator as running it. So it finds more circles than there are, and calls that cannot nest are listed with the reason. What
/// it does not see: code outside of the two assemblies that calls back into them without a delegate (the comparison of two values
/// by <c>EqualityComparer</c>, <c>Lazy</c>), sequences that are wrapped into each other in a loop, and a method that asks for stack
/// and does not listen to the answer.
/// </remarks>
public class LibraryRecursionTests
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Assembly[] s_assemblies = [typeof(LanguageSyntaxNode).Assembly, typeof(SyntaxNode).Assembly];

    private static readonly OpCode[] s_oneByte = OpCodesBySize(1);
    private static readonly OpCode[] s_twoBytes = OpCodesBySize(2);

    /// <summary>
    /// Calls that seem to go round in a circle, but cannot nest to a depth that a text or a tree has. The calls, not the methods: a
    /// visitor that goes to the children itself is a circle through the same <c>Visit</c>.
    /// </summary>
    private static readonly Dictionary<(string Caller, string Callee), string> s_harmless = new()
    {
        [("Parser.ParseSetOperations", "Parser.ParseSetOperations")] = "for the right operand with a higher level, and there are two levels",
        [("SyntaxNodeOrToken.ToString", "SyntaxNodeOrToken.ToString")] = "holds a node or a token, never another one of its kind",
        [("SqlSyntaxWalker.DefaultVisit", "SqlSyntaxVisitor.Visit")] = "the walker overrides it with a method that asks",
    };

    [Fact]
    public void Every_circle_of_calls_in_the_library_asks_for_stack()
    {
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls();
        Assert.True(calls.Count > 3000, $"Only {calls.Count} methods were read.");
        MethodBase walker = typeof(SqlSyntaxWalker).GetMethod(nameof(SqlSyntaxWalker.Visit), [typeof(SyntaxNode)])!;
        Assert.True(AsksForStack(walker, calls), "The walker was not recognized as a method that asks.");

        // Without the methods that ask, and without the exceptions, no circle may be left.
        foreach ((MethodBase caller, HashSet<MethodBase> callees) in calls)
        {
            callees.RemoveWhere(callee => s_harmless.ContainsKey((NameOf(caller), NameOf(callee))));
        }

        List<List<MethodBase>> circles = FindCircles(calls, method => !AsksForStack(method, calls));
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
    public void The_harmless_calls_are_still_there()
    {
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls();
        List<List<MethodBase>> circles = FindCircles(calls, method => !AsksForStack(method, calls));
        foreach ((string caller, string callee) in s_harmless.Keys)
        {
            Assert.Contains(circles, circle => circle.Any(method => NameOf(method) == caller && calls[method].Any(called => NameOf(called) == callee && circle.Contains(called))));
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
        Dictionary<MethodBase, HashSet<MethodBase>> calls = ReadCalls(widensDelegates: false);
        var needs = types.ToDictionary(static type => type, type =>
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

                }

                foreach (MethodBase callee in calls.GetValueOrDefault(method) ?? [])
                {
                    open.Push(callee);
                }
            }

            return needed;
        });

        // What a type needs has an initializer too, which needs others.
        bool hasGrown = true;
        while (hasGrown)
        {
            hasGrown = false;
            foreach (HashSet<Type> needed in needs.Values)
            {
                int before = needed.Count;
                needed.UnionWith([.. needed.SelectMany(type => needs[type])]);
                hasGrown |= needed.Count > before;
            }
        }

        Assert.Contains(needs, static pair => pair.Value.Count > 0);
        string[] circles = [.. needs.SelectMany(pair => pair.Value.Where(other => other != pair.Key && needs[other].Contains(pair.Key)).Select(other => $"{pair.Key.Name} and {other.Name}")).Distinct()];
        Assert.True(circles.Length == 0, string.Join('\n', circles));
    }

    private static bool AsksForStack(MethodBase method, Dictionary<MethodBase, HashSet<MethodBase>> calls) =>
        calls.TryGetValue(method, out HashSet<MethodBase>? callees)
        && callees.Any(static callee => callee.Name is nameof(RuntimeHelpers.TryEnsureSufficientExecutionStack) or "EnterRecursion");

    private static string NameOf(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

    // ---- The graph ----

    /// <param name="widensDelegates">Whether calling a delegate counts as calling all methods that the library makes such a delegate of.</param>
    private static Dictionary<MethodBase, HashSet<MethodBase>> ReadCalls(bool widensDelegates = true)
    {
        Type[] types = [.. s_assemblies.SelectMany(static assembly => assembly.GetTypes())];
        MethodBase[] methods = [.. types.SelectMany(static type => type.GetMethods(Declared).Concat<MethodBase>(type.GetConstructors(Declared)))];

        // What a virtual call can reach, by the method that declared it first; that can be one of .NET, like ToString.
        ILookup<MethodBase, MethodBase> overrides = methods.OfType<MethodInfo>().Where(static method => method.IsVirtual)
            .ToLookup(static method => Definition(method.GetBaseDefinition()), static method => (MethodBase)method);
        ILookup<(string Name, int Parameters), MethodBase> byName = methods.Where(static method => method.IsVirtual)
            .ToLookup(static method => (method.Name.Split('.')[^1], method.GetParameters().Length));

        // An override with a more special return type is a new method to .NET, and an attribute says what it stands for.
        ILookup<MethodBase, MethodBase> special = methods.OfType<MethodInfo>().Where(static method => method.IsDefined(typeof(PreserveBaseOverridesAttribute)))
            .SelectMany(static method => Bases(method.DeclaringType!).SelectMany(static type => type.GetMethods(Declared))
                .Where(based => based.Name == method.Name && based.GetParameters().Length == method.GetParameters().Length).Select(based => (Base: Definition(based), Method: (MethodBase)method)))
            .ToLookup(static pair => pair.Base, static pair => pair.Method);
        ILookup<MethodBase, MethodBase> implementations = types.Where(static type => type is { IsInterface: false, ContainsGenericParameters: false })
            .SelectMany(static type => type.GetInterfaces().Where(static contract => s_assemblies.Contains(contract.Assembly)).Select(contract => type.GetInterfaceMap(contract)))
            .SelectMany(static map => map.InterfaceMethods.Zip(map.TargetMethods, static (contract, target) => (Contract: Definition(contract), Target: Definition(target))))
            .ToLookup(static pair => pair.Contract, static pair => pair.Target);
        ILookup<Type, MethodBase> delegates = methods.SelectMany(static method => ReadDelegates(method)).ToLookup(static made => made.Type, static made => made.Method);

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
                callees.UnionWith(special[callee]);
                callees.UnionWith(implementations[callee]);
                if (widensDelegates && callee is { Name: "Invoke", DeclaringType: { } type } && type.IsSubclassOf(typeof(Delegate)))
                {
                    callees.UnionWith(delegates[type]);
                }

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

    private static IEnumerable<Type> Bases(Type type)
    {
        for (Type? based = type.BaseType; based is not null; based = based.BaseType)
        {
            yield return based;
        }
    }

    /// <summary>The delegates that a body makes: the method whose address it takes, and the type of the object made of that.</summary>
    private static IEnumerable<(Type Type, MethodBase Method)> ReadDelegates(MethodBase method)
    {
        MethodBase? target = null;
        foreach ((MemberInfo member, _) in ReadBody(method))
        {
            if (member is ConstructorInfo { DeclaringType: { } type } && type.IsSubclassOf(typeof(Delegate)) && target is not null)
            {
                yield return (type.IsGenericType ? type.GetGenericTypeDefinition() : type, Definition(target));
            }

            target = member as MethodBase;
        }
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
