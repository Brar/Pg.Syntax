using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pg.Syntax.Generators;

/// <summary>
/// Generates the boilerplate of syntax nodes from their partial-property declarations (syntax-tree.md §2).
/// </summary>
/// <remarks>
/// <para>
/// This is the M0 step 3 stage (plan: M0): a miniature of the designed generator that proves the toolchain. It
/// implements the partial properties of <c>[SyntaxNode]</c> classes, completes <c>[SyntaxCategory]</c> classes with
/// their constructor and <c>Missing{Category}Syntax</c> node, and emits one facts class per language. The generated
/// code uses the C# 15 features the design relies on: a custom union, closed hierarchies, collection arguments, an
/// extension indexer and labeled break/continue. M0 step 4 replaces the emission with the real skeleton (the kind
/// manifest, visitors, <c>[SyntaxLanguage]</c>).
/// </para>
/// <para>
/// The generator finds a language through the node's base chain: the root node type declares
/// <c>abstract TUnion GetSlot(int)</c> and <c>T Adopt&lt;T&gt;(T)</c>, and the union's value-type case is the token.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class SyntaxGenerator : IIncrementalGenerator
{
    private const string NodeAttribute = AttributeSource.Namespace + ".SyntaxNodeAttribute";
    private const string CategoryAttribute = AttributeSource.Namespace + ".SyntaxCategoryAttribute";

    private static readonly SymbolDisplayFormat s_typeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(
            static ctx => ctx.AddSource("SyntaxAttributes.g.cs", AttributeSource.Text));

        IncrementalValuesProvider<NodeModel> nodes = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                NodeAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, ct) => BuildNode(ctx, ct))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName("Nodes");

        IncrementalValuesProvider<CategoryModel> categories = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                CategoryAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, ct) => BuildCategory(ctx, ct))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName("Categories");

        IncrementalValuesProvider<NodeHead> heads = nodes
            .Select(static (node, _) => node.Head)
            .WithTrackingName("Heads");

        context.RegisterSourceOutput(nodes, static (ctx, node) =>
            ctx.AddSource(node.Name + ".g.cs", Emit.Node(node)));
        context.RegisterSourceOutput(categories, static (ctx, category) =>
            ctx.AddSource(category.Name + ".Category.g.cs", Emit.Category(category)));
        context.RegisterSourceOutput(heads.Collect().Combine(categories.Collect()), static (ctx, input) =>
        {
            foreach ((string hintName, string source) in Emit.Facts(input.Left, input.Right))
            {
                ctx.AddSource(hintName, source);
            }
        });
    }

    private static NodeModel? BuildNode(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type || FindLanguage(type) is not { } language)
        {
            return null;
        }

        // Slots are the partial property declarations of the attributed part, in declaration order (= child order).
        var slots = new List<SlotModel>();
        foreach (MemberDeclarationSyntax member in ((ClassDeclarationSyntax)context.TargetNode).Members)
        {
            if (member is PropertyDeclarationSyntax property
                && property.Modifiers.Any(SyntaxKind.PartialKeyword)
                && context.SemanticModel.GetDeclaredSymbol(property, cancellationToken)
                    is IPropertySymbol { IsPartialDefinition: true } symbol
                && BuildSlot(symbol, language) is { } slot)
            {
                slots.Add(slot);
            }
        }

        return new NodeModel(NamespaceOf(type), type.Name, language, new EquatableArray<SlotModel>([.. slots]));
    }

    private static SlotModel? BuildSlot(IPropertySymbol property, LanguageModel language)
    {
        ITypeSymbol type = property.Type;
        string accessibility = SyntaxFacts.GetText(property.DeclaredAccessibility);

        // SyntaxToken? is a value-type nullable; a node is optional when its reference type is annotated.
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            && nullable.TypeArguments[0].ToDisplayString(s_typeFormat) == language.Token)
        {
            return new SlotModel(property.Name, accessibility, SlotShape.Token, language.Token, Optional: true);
        }

        if (type.ToDisplayString(s_typeFormat) == language.Token)
        {
            return new SlotModel(property.Name, accessibility, SlotShape.Token, language.Token, Optional: false);
        }

        if (type.IsReferenceType)
        {
            bool optional = property.NullableAnnotation == NullableAnnotation.Annotated;
            string typeName = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(s_typeFormat);
            return new SlotModel(property.Name, accessibility, SlotShape.Node, typeName, optional);
        }

        return null;
    }

    private static CategoryModel? BuildCategory(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type || FindLanguage(type) is not { } language)
        {
            return null;
        }

        // Roslyn 4.12 has no API for C# 15's `closed`, so the modifier is detected by its token text
        // (syntax-tree.md §2.4). Any part of a partial class may carry it.
        bool isClosed = false;
        foreach (SyntaxReference reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is ClassDeclarationSyntax declaration)
            {
                foreach (SyntaxToken modifier in declaration.Modifiers)
                {
                    isClosed |= modifier.Text == "closed";
                }
            }
        }

        return new CategoryModel(
            NamespaceOf(type), type.Name, SyntaxFacts.GetText(type.DeclaredAccessibility), isClosed, language);
    }

    private static LanguageModel? FindLanguage(INamedTypeSymbol type)
    {
        INamedTypeSymbol root = type;
        while (root.BaseType is { SpecialType: not SpecialType.System_Object } baseType)
        {
            root = baseType;
        }

        foreach (ISymbol member in root.GetMembers("GetSlot"))
        {
            if (member is IMethodSymbol { Parameters.Length: 1, ReturnType: INamedTypeSymbol union })
            {
                foreach (IMethodSymbol constructor in union.InstanceConstructors)
                {
                    // The union's case types are its one-parameter constructors; the value-type case is the token.
                    if (constructor.Parameters.Length == 1 && constructor.Parameters[0].Type.IsValueType)
                    {
                        return new LanguageModel(
                            NamespaceOf(root),
                            root.Name,
                            root.ToDisplayString(s_typeFormat),
                            constructor.Parameters[0].Type.ToDisplayString(s_typeFormat),
                            union.ToDisplayString(s_typeFormat));
                    }
                }
            }
        }

        return null;
    }

    private static string NamespaceOf(INamedTypeSymbol type) =>
        type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString();
}
