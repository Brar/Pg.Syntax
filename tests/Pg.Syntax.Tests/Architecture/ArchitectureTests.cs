using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Architecture;

/// <summary>
/// The architecture rules of the plan and of pl-plugins.md §3.1 and §5, checked on the product assemblies:
/// no storage in the public API (the v2-readiness rule), InternalsVisibleTo only for tests, and the dependency rules.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly s_abstractions = typeof(LanguageSyntaxNode).Assembly;
    private static readonly Assembly s_core = typeof(SyntaxKind).Assembly;

    /// <summary>Types that hold or address token storage. They may exist, but never in the public API.</summary>
    private static readonly string[] s_storageTypeNames =
        ["TokenData", "TokenTable", "TokenHandle", "TokenFlags", "TokenStore", "Slot", "PositionTables"];

    public static TheoryData<string> ProductAssemblies => new(s_abstractions.GetName().Name!, s_core.GetName().Name!);

    [Fact]
    public void The_two_product_assemblies_are_the_expected_ones()
    {
        Assert.Equal("Pg.Syntax.Abstractions", s_abstractions.GetName().Name);
        Assert.Equal("Pg.Syntax", s_core.GetName().Name);
    }

    [Theory]
    [MemberData(nameof(ProductAssemblies))]
    public void Internals_are_visible_only_to_test_assemblies(string assemblyName)
    {
        foreach (InternalsVisibleToAttribute friend in Load(assemblyName).GetCustomAttributes<InternalsVisibleToAttribute>())
        {
            // The test assemblies, and the shared test utilities that the tests, the benchmarks and OracleRunner use.
            string name = friend.AssemblyName.Split(',')[0];
            Assert.True(
                name.EndsWith(".Tests", StringComparison.Ordinal) || name == "Pg.Syntax.Testing",
                $"{assemblyName} grants InternalsVisibleTo to '{name}', which is no test assembly.");
        }
    }

    [Theory]
    [MemberData(nameof(ProductAssemblies))]
    public void Public_api_has_no_storage_types(string assemblyName)
    {
        foreach (Type type in Load(assemblyName).GetExportedTypes())
        {
            Assert.DoesNotContain(type.Name, s_storageTypeNames);
        }
    }

    /// <summary>
    /// The public API never exposes how tokens are stored: no member mentions a storage type, a token index or a
    /// handle. The opaque handles of the kernel appear only in the implementer tier, which is [Experimental].
    /// </summary>
    [Theory]
    [MemberData(nameof(ProductAssemblies))]
    public void Stable_public_members_expose_no_storage(string assemblyName)
    {
        var violations = new List<string>();
        foreach ((Type type, MethodBase method) in StablePublicMethods(Load(assemblyName)))
        {
            string member = $"{type.Name}.{method.Name}";
            if (IsStorageName(method.Name))
            {
                violations.Add($"{member}: the member name mentions storage");
            }

            foreach (ParameterInfo parameter in method.GetParameters())
            {
                if (IsStorageName(parameter.Name ?? ""))
                {
                    violations.Add($"{member}: parameter '{parameter.Name}'");
                }
            }

            foreach (Type used in SignatureTypes(method))
            {
                if (s_storageTypeNames.Contains(used.Name))
                {
                    violations.Add($"{member}: uses {used.Name}");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }

    /// <summary>No stable member exposes an implementer-tier type (pl-plugins.md §3.1).</summary>
    [Theory]
    [MemberData(nameof(ProductAssemblies))]
    public void Stable_members_do_not_expose_experimental_types(string assemblyName)
    {
        var violations = new List<string>();
        foreach ((Type type, MethodBase method) in StablePublicMethods(Load(assemblyName)))
        {
            foreach (Type used in SignatureTypes(method))
            {
                if (IsExperimental(used))
                {
                    violations.Add($"{type.Name}.{method.Name} uses the experimental type {used.Name}");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }

    [Fact]
    public void The_kernel_keeps_its_handles_in_the_implementer_tier()
    {
        // The rule above is not vacuous: the kernel does have handle-taking members, and all are [Experimental].
        MethodInfo[] handleMembers =
        [
            .. typeof(LanguageSyntaxTree)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(static method => method.GetParameters().Any(static parameter => parameter.Name == "handle")),
        ];

        Assert.NotEmpty(handleMembers);
        Assert.All(handleMembers, static method => Assert.True(IsExperimental(method), method.Name));
        Assert.DoesNotContain(typeof(LanguageSyntaxToken).GetProperties(), static property => IsStorageName(property.Name));
    }

    [Fact]
    public void Assemblies_depend_only_on_what_the_design_allows()
    {
        // Abstractions depends on nothing of ours; the core only on Abstractions (pl-plugins.md §3.1).
        Assert.DoesNotContain(References(s_abstractions), static name => name.StartsWith("Pg.", StringComparison.Ordinal));
        Assert.Equal(["Pg.Syntax.Abstractions"], References(s_core).Where(static name => name.StartsWith("Pg.", StringComparison.Ordinal)));
        Assert.All(
            References(s_abstractions).Concat(References(s_core)),
            static name => Assert.True(name.StartsWith("Pg.", StringComparison.Ordinal) || name.StartsWith("System.", StringComparison.Ordinal), name));

        static IEnumerable<string> References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(static name => name.Name!);
    }

    private static Assembly Load(string name) => name == s_core.GetName().Name ? s_core : s_abstractions;

    private static bool IsStorageName(string name) =>
        name.Contains("handle", StringComparison.OrdinalIgnoreCase) || name.Contains("tokenIndex", StringComparison.OrdinalIgnoreCase);

    private static bool IsExperimental(MemberInfo member) => member.IsDefined(typeof(ExperimentalAttribute), inherit: false);

    /// <summary>
    /// The methods, accessors and constructors that code outside the assembly can call or override (public or
    /// protected), without those of the implementer tier.
    /// </summary>
    private static IEnumerable<(Type Type, MethodBase Method)> StablePublicMethods(Assembly assembly)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (Type type in assembly.GetExportedTypes())
        {
            if (IsExperimental(type))
            {
                continue;
            }

            foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                // Nothing outside can reach a protected member of a sealed type.
                bool visible = method.IsPublic || ((method.IsFamily || method.IsFamilyOrAssembly) && !type.IsSealed);
                PropertyInfo? property = type.GetProperties(All).FirstOrDefault(candidate => candidate.GetMethod == method || candidate.SetMethod == method);
                if (visible && !IsExperimental(method) && (property is null || !IsExperimental(property)))
                {
                    yield return (type, method);
                }
            }
        }
    }

    /// <summary>The return and parameter types of a method, with their element types and generic arguments.</summary>
    private static IEnumerable<Type> SignatureTypes(MethodBase method)
    {
        var pending = new Stack<Type>(method.GetParameters().Select(static parameter => parameter.ParameterType));
        if (method is MethodInfo { ReturnType: var returnType })
        {
            pending.Push(returnType);
        }

        while (pending.TryPop(out Type? type))
        {
            if (type.HasElementType)
            {
                pending.Push(type.GetElementType()!);
                continue;
            }

            yield return type;
            foreach (Type argument in type.GetGenericArguments())
            {
                pending.Push(argument);
            }
        }
    }
}
