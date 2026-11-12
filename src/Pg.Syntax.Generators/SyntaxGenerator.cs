using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pg.Syntax.Generators;

/// <summary>
/// Generates a language's syntax kinds, facts and node boilerplate (syntax-tree.md §2, pl-plugins.md §5).
/// </summary>
/// <remarks>
/// <para>
/// The generator does nothing unless the assembly carries <c>[assembly: SyntaxLanguage]</c>. From the append-only
/// manifest <c>{KindEnum}s.manifest</c> (an AdditionalFile) it emits the kind enum with explicit numbers and the
/// facts classes; from <c>kwlist.h</c>, when present, the keyword facts. For <c>[SyntaxNode]</c> classes it
/// implements the partial properties, and for <c>[SyntaxCategory]</c> classes it adds the constructor and the
/// <c>Missing{Category}Syntax</c> node.
/// </para>
/// <para>
/// M0 step 4 skeleton. The node base must provide <c>(TTree tree, TKind kind)</c> as its constructor,
/// <c>Adopt</c>, <c>AdoptToken</c>, <c>GetTypedSlot</c> and <c>TypedSlotCount</c>. Token storage, lists, visitors
/// and the walker arrive with the tree API (M1, M2).
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class SyntaxGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(
            static ctx => ctx.AddSource("SyntaxAttributes.g.cs", AttributeSource.Text));

        IncrementalValueProvider<LanguageModel?> language = context.CompilationProvider
            .Select(static (compilation, _) => ModelBuilder.GetLanguage(compilation))
            .WithTrackingName("Language");

        IncrementalValuesProvider<NodeModel> nodes = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeSource.NodeAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, ct) => ModelBuilder.BuildNode(ctx, ct))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName("Nodes");

        IncrementalValuesProvider<CategoryModel> categories = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeSource.CategoryAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, ct) => ModelBuilder.BuildCategory(ctx, ct))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName("Categories");

        IncrementalValuesProvider<KindFile> kindFiles = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".manifest", StringComparison.Ordinal)
                || file.Path.EndsWith(".Shipped.txt", StringComparison.Ordinal))
            .Select(static (file, ct) => KindFileParser.Parse(file.Path, file.GetText(ct)?.ToString() ?? ""))
            .WithTrackingName("KindFiles");

        IncrementalValuesProvider<EquatableArray<KeywordModel>> keywords = context.AdditionalTextsProvider
            .Where(static file => KindFileParser.FileName(file.Path) == "kwlist.h")
            .Select(static (file, ct) => KeywordListParser.Parse(file.GetText(ct)?.ToString() ?? ""))
            .WithTrackingName("Keywords");

        // The aggregate sees only the heads of the nodes, so editing a slot regenerates that node's file alone.
        IncrementalValuesProvider<NodeHead> heads = nodes
            .Select(static (node, _) => node.Head)
            .WithTrackingName("Heads");

        context.RegisterSourceOutput(nodes.Combine(language), static (ctx, input) =>
        {
            (NodeModel node, LanguageModel? model) = input;
            Report(ctx, node.Diagnostics);
            if (node.Diagnostics.Count == 0 && model?.Nodes is not null)
            {
                ctx.AddSource(node.Name + ".g.cs", Emit.Node(node, model));
            }
        });

        context.RegisterSourceOutput(categories.Combine(language), static (ctx, input) =>
        {
            (CategoryModel category, LanguageModel? model) = input;
            Report(ctx, category.Diagnostics);
            if (category.Diagnostics.Count == 0 && model?.Nodes is not null)
            {
                ctx.AddSource(category.Name + ".Category.g.cs", Emit.Category(category, model));
            }
        });

        context.RegisterSourceOutput(
            language.Combine(heads.Collect()).Combine(categories.Collect()).Combine(kindFiles.Collect()).Combine(keywords.Collect()),
            static (ctx, input) =>
            {
                ((((LanguageModel? model, var nodeHeads), var categoryModels), var files), var keywordLists) = input;
                if (model is not null)
                {
                    Emit.Aggregates(ctx, model, nodeHeads, categoryModels, files, keywordLists);
                }
            });
    }

    private static void Report(SourceProductionContext context, EquatableArray<DiagnosticInfo> diagnostics)
    {
        foreach (DiagnosticInfo diagnostic in diagnostics)
        {
            context.ReportDiagnostic(Diagnostics.Create(diagnostic));
        }
    }
}
