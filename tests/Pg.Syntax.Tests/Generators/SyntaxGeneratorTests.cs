using Microsoft.CodeAnalysis;

namespace Pg.Syntax.Tests.Generators;

/// <summary>The generator skeleton (syntax-tree.md §2.3–§2.4): configuration, the kind manifest, rules, caching.</summary>
public class SyntaxGeneratorTests
{
    private const string KindsOnly = """
        using Pg.Syntax.Syntax;
        [assembly: SyntaxLanguage("toy", KindEnum = "ToyKind", Namespace = "Toy")]
        """;

    private const string ToyTypes = """
        using Pg.Syntax.Syntax;
        [assembly: SyntaxLanguage("toy", KindEnum = "ToyKind", NodeBase = typeof(Toy.ToyNode), NodeOrToken = typeof(Toy.ToyNodeOrToken))]
        namespace Toy;
        public sealed class ToyTree { }
        public readonly struct ToyToken { }
        public readonly struct ToyNodeOrToken { public ToyNodeOrToken(ToyNode node) { } public ToyNodeOrToken(ToyToken token) { } }
        public abstract class ToyNode { protected ToyNode(ToyTree tree, ToyKind kind) { } }

        """;

    private const string TwoNodes = ToyTypes + """
        [SyntaxNode] public sealed partial class ASyntax : ToyNode { public partial ToyToken First { get; } public partial BSyntax? Child { get; } }
        [SyntaxNode] public sealed partial class BSyntax : ToyNode { public partial ToyToken Only { get; } }
        """;

    private const string Manifest = "# toy kinds\n0 None\n1 WordToken A word.\n1000 SelectKeyword\n3000 A\n3001 B\n";

    [Fact]
    public void Does_nothing_without_the_language_attribute()
    {
        GeneratorRun run = GeneratorHarness.Run("namespace Toy; public class C { }", ("ToyKinds.manifest", Manifest));

        Assert.Empty(run.DiagnosticIds);
        Assert.Empty(run.FileNames);
    }

    [Fact]
    public void Emits_the_kind_enum_and_facts_from_the_manifest()
    {
        GeneratorRun run = GeneratorHarness.Run(KindsOnly, ("dir/ToyKinds.manifest", Manifest));

        Assert.Empty(run.DiagnosticIds);
        Assert.Equal(["ToyFacts.g.cs", "ToyKind.g.cs"], run.FileNames);
        string kinds = run.Source("ToyKind.g.cs");
        Assert.Contains("namespace Toy;", kinds, StringComparison.Ordinal);
        Assert.Contains("public enum ToyKind : ushort", kinds, StringComparison.Ordinal);
        Assert.Contains("/// <summary>A word.</summary>\n    WordToken = 1,", kinds, StringComparison.Ordinal);
        Assert.Contains("    B = 3001,", kinds, StringComparison.Ordinal);
        Assert.Contains("public override string LanguageName => \"toy\";", run.Source("ToyFacts.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Emits_nodes_whose_kinds_are_in_the_manifest()
    {
        GeneratorRun run = GeneratorHarness.Run(TwoNodes, ("ToyKinds.manifest", Manifest));

        Assert.Empty(run.DiagnosticIds);
        Assert.Equal(["ASyntax.g.cs", "BSyntax.g.cs", "ToyFacts.g.cs", "ToyKind.g.cs", "ToyNodeFacts.g.cs"], run.FileNames);
        string node = run.Source("ASyntax.g.cs");
        Assert.Contains("internal ASyntax(global::Toy.ToyTree tree, global::Toy.ToyToken first, global::Toy.BSyntax? child)", node, StringComparison.Ordinal);
        Assert.Contains(": base(tree, global::Toy.ToyKind.A)", node, StringComparison.Ordinal);
        Assert.Contains("public partial global::Toy.BSyntax? Child => _child;", node, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_missing_manifest()
    {
        GeneratorRun run = GeneratorHarness.Run(KindsOnly, ("OtherKinds.manifest", Manifest));

        Assert.Equal(["PGSG020"], run.DiagnosticIds);
        Assert.Empty(run.FileNames);
    }

    [Fact]
    public void Reports_invalid_manifest_lines()
    {
        const string Broken = "0 None\n1 WordToken\n1 OtherToken\n2 WordToken\n3 SelectKeyword\nnot a line\n70000 TooBigToken\n3000 A\n3001 B\n";

        GeneratorRun run = GeneratorHarness.Run(KindsOnly, ("ToyKinds.manifest", Broken));

        Assert.Equal(["PGSG021", "PGSG021", "PGSG021", "PGSG021", "PGSG021"], run.DiagnosticIds);
        Assert.Contains("line 3: the number 1 is used by 'WordToken' and by 'OtherToken'", run.Messages, StringComparison.Ordinal);
        Assert.Contains("line 4: the kind 'WordToken' appears twice", run.Messages, StringComparison.Ordinal);
        Assert.Contains("line 5: 'SelectKeyword' must have a number from 1000 to 2999", run.Messages, StringComparison.Ordinal);
        Assert.Contains("line 6: expected '<number> <Name> [description]'", run.Messages, StringComparison.Ordinal);
        Assert.Contains("line 7: expected", run.Messages, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_node_kind_without_a_manifest_entry()
    {
        GeneratorRun run = GeneratorHarness.Run(TwoNodes, ("ToyKinds.manifest", "0 None\n3000 A\n"));

        Assert.Equal(["PGSG022"], run.DiagnosticIds);
        Assert.Contains("Kind 'B' has no entry in 'ToyKinds.manifest'", run.Messages, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_keyword_without_a_manifest_entry()
    {
        const string Kwlist = "PG_KEYWORD(\"select\", SELECT, RESERVED_KEYWORD, BARE_LABEL)\nPG_KEYWORD(\"current_date\", CURRENT_DATE, RESERVED_KEYWORD, BARE_LABEL)\n";

        GeneratorRun run = GeneratorHarness.Run(KindsOnly, ("ToyKinds.manifest", Manifest), ("vendor/kwlist.h", Kwlist));

        Assert.Equal(["PGSG022"], run.DiagnosticIds);
        Assert.Contains("Kind 'CurrentDateKeyword' has no entry", run.Messages, StringComparison.Ordinal);
        Assert.Contains("ToyKind.SelectKeyword => \"select\",", run.Source("ToyFacts.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_shipped_kind_that_was_removed_or_renumbered()
    {
        GeneratorRun run = GeneratorHarness.Run(
            KindsOnly, ("ToyKinds.manifest", Manifest), ("ToyKinds.Shipped.txt", "0 None\n1 WordToken\n3000 B\n3002 Gone\n"));

        Assert.Equal(["PGSG023", "PGSG023"], run.DiagnosticIds);
        Assert.Contains("Kind 'B' shipped with the value 3000", run.Messages, StringComparison.Ordinal);
        Assert.Contains("Kind 'Gone' shipped with the value 3002", run.Messages, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_declarations_that_break_the_rules()
    {
        const string Source = ToyTypes + """
            [SyntaxNode] public partial class ASyntax : ToyNode { public partial int Count { get; } }
            [SyntaxCategory] public abstract partial class BSyntax : ToyNode { }
            """;

        GeneratorRun run = GeneratorHarness.Run(Source, ("ToyKinds.manifest", Manifest + "3002 MissingB\n"));

        // PGSG001: not sealed. PGSG002: a category that is not closed. PGSG003: an int slot.
        Assert.Equal(["PGSG001", "PGSG002", "PGSG003"], run.DiagnosticIds);
        Assert.DoesNotContain("ASyntax.g.cs", run.FileNames);
        Assert.All(run.Result.Diagnostics, static diagnostic => Assert.Equal("Test.cs", diagnostic.Location.GetLineSpan().Path));
    }

    [Fact]
    public void Reports_nodes_when_no_node_base_is_configured()
    {
        const string Source = KindsOnly + "\nnamespace Toy; [SyntaxNode] public sealed partial class ASyntax { }";

        GeneratorRun run = GeneratorHarness.Run(Source, ("ToyKinds.manifest", Manifest));

        Assert.Equal(["PGSG004"], run.DiagnosticIds);
    }

    [Fact]
    public void Editing_a_slot_regenerates_only_that_node()
    {
        GeneratorRun first = GeneratorHarness.Run(TwoNodes, ("ToyKinds.manifest", Manifest));
        string aggregateBefore = first.Source("ToyNodeFacts.g.cs");

        GeneratorRun second = first.Edit(TwoNodes.Replace("public partial ToyToken First { get; }", "public partial ToyToken? First { get; }", StringComparison.Ordinal));

        Assert.Empty(second.DiagnosticIds);
        Assert.Contains("global::Toy.ToyToken? first", second.Source("ASyntax.g.cs"), StringComparison.Ordinal);

        // The aggregate sees only the node heads (syntax-tree.md §2.4), and those did not change.
        IncrementalStepRunReason[] heads = [.. second.Result.TrackedSteps["Heads"].SelectMany(static step => step.Outputs).Select(static output => output.Reason)];
        Assert.Equal(2, heads.Length);
        Assert.All(heads, static reason => Assert.True(reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, reason.ToString()));
        Assert.Equal(aggregateBefore, second.Source("ToyNodeFacts.g.cs"));

        // Of the two node models, exactly one changed.
        IncrementalStepRunReason[] nodes = [.. second.Result.TrackedSteps["Nodes"].SelectMany(static step => step.Outputs).Select(static output => output.Reason)];
        Assert.Single(nodes, static reason => reason == IncrementalStepRunReason.Modified);
        Assert.Single(nodes, static reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged);
    }

    [Fact]
    public void A_second_run_on_the_same_compilation_is_fully_cached()
    {
        GeneratorRun first = GeneratorHarness.Run(TwoNodes, ("ToyKinds.manifest", Manifest));

        GeneratorRun second = first.Edit(TwoNodes);

        Assert.All(
            second.Result.TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs),
            static output => Assert.True(output.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, output.Reason.ToString()));
    }
}
