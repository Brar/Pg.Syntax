using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pg.Syntax.Generators;

/// <summary>Turns symbols and syntax into the generator's equatable models.</summary>
internal static class ModelBuilder
{
    private static readonly SymbolDisplayFormat s_typeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>Reads <c>[assembly: SyntaxLanguage]</c>; null when the assembly has none.</summary>
    public static LanguageModel? GetLanguage(Compilation compilation)
    {
        foreach (AttributeData attribute in compilation.Assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeSource.LanguageAttribute
                || attribute.ConstructorArguments.Length != 1
                || attribute.ConstructorArguments[0].Value is not string name)
            {
                continue;
            }

            string? kindEnum = null;
            string? @namespace = null;
            INamedTypeSymbol? nodeBase = null;
            INamedTypeSymbol? union = null;
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                switch (argument.Key)
                {
                    case "KindEnum":
                        kindEnum = argument.Value.Value as string;
                        break;
                    case "Namespace":
                        @namespace = argument.Value.Value as string;
                        break;
                    case "NodeBase":
                        nodeBase = argument.Value.Value as INamedTypeSymbol;
                        break;
                    case "NodeOrToken":
                        union = argument.Value.Value as INamedTypeSymbol;
                        break;
                }
            }

            @namespace ??= nodeBase is null ? "" : NamespaceOf(nodeBase);
            return new LanguageModel(name, @namespace, kindEnum ?? "SyntaxKind", GetNodeTypes(nodeBase, union));
        }

        return null;
    }

    public static NodeModel? BuildNode(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        var declaration = (ClassDeclarationSyntax)context.TargetNode;
        var diagnostics = new List<DiagnosticInfo>();
        LocationInfo? location = LocationInfo.From(declaration.Identifier.GetLocation());
        if (!type.IsSealed || !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.NodeMustBeSealedPartial, location, type.Name));
        }

        NodeTypes? nodeTypes = GetLanguage(context.SemanticModel.Compilation)?.Nodes;
        if (nodeTypes is null)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.NodeBaseNotConfigured, location, type.Name));
        }

        // Slots are the partial property declarations of the attributed part, in declaration order (= child order).
        var slots = new List<SlotModel>();
        foreach (MemberDeclarationSyntax member in declaration.Members)
        {
            if (nodeTypes is not null
                && member is PropertyDeclarationSyntax property
                && property.Modifiers.Any(SyntaxKind.PartialKeyword)
                && context.SemanticModel.GetDeclaredSymbol(property, cancellationToken)
                    is IPropertySymbol { IsPartialDefinition: true } symbol)
            {
                if (BuildSlot(symbol, nodeTypes) is { } slot)
                {
                    slots.Add(slot);
                }
                else
                {
                    diagnostics.Add(new DiagnosticInfo(
                        Diagnostics.UnsupportedSlotType,
                        LocationInfo.From(property.Type.GetLocation()),
                        symbol.Name,
                        symbol.Type.ToDisplayString()));
                }
            }
        }

        return new NodeModel(
            NamespaceOf(type), type.Name, new EquatableArray<SlotModel>([.. slots]), new EquatableArray<DiagnosticInfo>([.. diagnostics]));
    }

    public static CategoryModel? BuildCategory(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        var declaration = (ClassDeclarationSyntax)context.TargetNode;
        var diagnostics = new List<DiagnosticInfo>();
        LocationInfo? location = LocationInfo.From(declaration.Identifier.GetLocation());

        // Roslyn 4.12 has no API for C# 15's `closed`, so the modifier is detected by its token text
        // (syntax-tree.md §2.4). Any part of a partial class may carry it.
        bool isClosed = false;
        foreach (SyntaxReference reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is ClassDeclarationSyntax part)
            {
                foreach (SyntaxToken modifier in part.Modifiers)
                {
                    isClosed |= modifier.Text == "closed";
                }
            }
        }

        if (!isClosed || !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.CategoryMustBeClosedPartial, location, type.Name));
        }

        if (GetLanguage(context.SemanticModel.Compilation)?.Nodes is null)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.NodeBaseNotConfigured, location, type.Name));
        }

        return new CategoryModel(
            NamespaceOf(type),
            type.Name,
            SyntaxFacts.GetText(type.DeclaredAccessibility),
            HasMissingNode(context.Attributes),
            new EquatableArray<DiagnosticInfo>([.. diagnostics]));
    }

    private static bool HasMissingNode(System.Collections.Immutable.ImmutableArray<AttributeData> attributes)
    {
        foreach (AttributeData attribute in attributes)
        {
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                if (argument.Key == "GenerateMissingNode" && argument.Value.Value is false)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static NodeTypes? GetNodeTypes(INamedTypeSymbol? nodeBase, INamedTypeSymbol? union)
    {
        if (nodeBase is null || union is null)
        {
            return null;
        }

        // The tree is the first parameter of the node base's constructor; the token is the union's value-type case
        // (the case types of a union are its one-parameter constructors).
        ITypeSymbol? tree = null;
        foreach (IMethodSymbol constructor in nodeBase.InstanceConstructors)
        {
            if (constructor.Parameters.Length >= 1 && constructor.Parameters[0].Type.IsReferenceType)
            {
                tree = constructor.Parameters[0].Type;
                break;
            }
        }

        ITypeSymbol? token = null;
        foreach (IMethodSymbol constructor in union.InstanceConstructors)
        {
            if (constructor.Parameters.Length == 1 && constructor.Parameters[0].Type.IsValueType)
            {
                token = constructor.Parameters[0].Type;
                break;
            }
        }

        return tree is null || token is null
            ? null
            : new NodeTypes(
                NamespaceOf(nodeBase),
                nodeBase.Name,
                nodeBase.ToDisplayString(s_typeFormat),
                tree.ToDisplayString(s_typeFormat),
                token.ToDisplayString(s_typeFormat),
                union.ToDisplayString(s_typeFormat));
    }

    private static SlotModel? BuildSlot(IPropertySymbol property, NodeTypes nodeTypes)
    {
        ITypeSymbol type = property.Type;
        string accessibility = SyntaxFacts.GetText(property.DeclaredAccessibility);

        // SyntaxToken? is a value-type nullable; a node is optional when its reference type is annotated.
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            && nullable.TypeArguments[0].ToDisplayString(s_typeFormat) == nodeTypes.Token)
        {
            return Token(optional: true);
        }

        if (type.ToDisplayString(s_typeFormat) == nodeTypes.Token)
        {
            return Token(optional: false);
        }

        // The lists of the language's own namespace.
        if (type is INamedTypeSymbol { IsValueType: true } list && NamespaceOf(list) == nodeTypes.Namespace)
        {
            SlotShape? shape = (list.Name, list.TypeArguments.Length) switch
            {
                ("SyntaxList", 1) => SlotShape.NodeList,
                ("SeparatedSyntaxList", 1) => SlotShape.SeparatedList,
                ("SyntaxTokenList", 0) => SlotShape.TokenList,
                _ => null,
            };
            if (shape is { } known)
            {
                string element = list.TypeArguments.Length == 1 ? list.TypeArguments[0].ToDisplayString(s_typeFormat) : "";
                return new SlotModel(property.Name, accessibility, known, type.ToDisplayString(s_typeFormat), Optional: false, element, TokenKinds(), NameCategory());
            }
        }

        if (type.IsReferenceType && type.SpecialType == SpecialType.None && type.TypeKind == TypeKind.Class)
        {
            bool optional = property.NullableAnnotation == NullableAnnotation.Annotated;
            string typeName = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(s_typeFormat);
            return new SlotModel(property.Name, accessibility, SlotShape.Node, typeName, optional, "", default, "");
        }

        return null;

        SlotModel Token(bool optional)
        {
            // A slot for a name holds an identifier, and a slot named after a kind holds that kind, unless an
            // attribute says otherwise.
            EquatableArray<string> kinds = TokenKinds();
            string name = NameCategory();
            if (kinds.Count == 0 && name.Length > 0)
            {
                kinds = new EquatableArray<string>(["IdentifierToken"]);
            }
            else if (kinds.Count == 0
                && (property.Name.EndsWith("Keyword", StringComparison.Ordinal) || property.Name.EndsWith("Token", StringComparison.Ordinal)))
            {
                kinds = new EquatableArray<string>([property.Name]);
            }

            return new SlotModel(property.Name, accessibility, SlotShape.Token, nodeTypes.Token, optional, "", kinds, name);
        }

        EquatableArray<string> TokenKinds()
        {
            foreach (AttributeData attribute in property.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == AttributeSource.TokenKindsAttribute && attribute.ConstructorArguments.Length == 1)
                {
                    var kinds = new List<string>();
                    foreach (TypedConstant kind in attribute.ConstructorArguments[0].Values)
                    {
                        kinds.Add(kind.Value as string ?? "");
                    }

                    return new EquatableArray<string>([.. kinds]);
                }
            }

            return default;
        }

        string NameCategory()
        {
            foreach (AttributeData attribute in property.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == AttributeSource.NameSlotAttribute && attribute.ConstructorArguments.Length == 1)
                {
                    return attribute.ConstructorArguments[0].Value as string ?? "";
                }
            }

            return "";
        }
    }

    private static string NamespaceOf(INamedTypeSymbol type) =>
        type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString();
}
