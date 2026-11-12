using Microsoft.CodeAnalysis;

namespace Pg.Syntax.Generators;

/// <summary>The generator's diagnostics: PGSG001–PGSG010 for declarations, PGSG020–PGSG029 for kind manifests.</summary>
internal static class Diagnostics
{
    private const string Category = "Pg.Syntax.Generators";

    public static readonly DiagnosticDescriptor NodeMustBeSealedPartial = Error(
        "PGSG001", "A syntax node must be a sealed partial class", "Syntax node '{0}' must be a sealed partial class");

    public static readonly DiagnosticDescriptor CategoryMustBeClosedPartial = Error(
        "PGSG002", "A syntax category must be a closed partial class", "Syntax category '{0}' must be a closed partial class");

    public static readonly DiagnosticDescriptor UnsupportedSlotType = Error(
        "PGSG003", "Unsupported slot type", "Slot '{0}' has the unsupported type '{1}': a slot is a token, an optional token, a node or an optional node");

    public static readonly DiagnosticDescriptor NodeBaseNotConfigured = Error(
        "PGSG004", "Nodes need a configured node base", "'{0}' is a syntax node or category, but [assembly: SyntaxLanguage] names no usable NodeBase and NodeOrToken");

    public static readonly DiagnosticDescriptor ManifestMissing = Error(
        "PGSG020", "The kind manifest is missing", "The kind manifest '{0}' is not among the project's AdditionalFiles");

    public static readonly DiagnosticDescriptor ManifestInvalid = Error(
        "PGSG021", "Invalid kind manifest", "{0}");

    public static readonly DiagnosticDescriptor KindNotInManifest = Error(
        "PGSG022", "A kind has no manifest entry", "Kind '{0}' has no entry in '{1}': add one with a new, never used number");

    public static readonly DiagnosticDescriptor ShippedKindChanged = Error(
        "PGSG023", "A shipped kind was removed or renumbered", "Kind '{0}' shipped with the value {1}: it can be neither removed nor renumbered");

    private static readonly DiagnosticDescriptor[] s_all =
    [
        NodeMustBeSealedPartial, CategoryMustBeClosedPartial, UnsupportedSlotType, NodeBaseNotConfigured,
        ManifestMissing, ManifestInvalid, KindNotInManifest, ShippedKindChanged,
    ];

    public static Diagnostic Create(DiagnosticInfo info)
    {
        foreach (DiagnosticDescriptor descriptor in s_all)
        {
            if (descriptor.Id == info.Id)
            {
                object[] arguments = new object[info.Arguments.Count];
                for (int i = 0; i < arguments.Length; i++)
                {
                    arguments[i] = info.Arguments[i];
                }

                return Diagnostic.Create(descriptor, info.Location?.ToLocation() ?? Location.None, arguments);
            }
        }

        throw new InvalidOperationException("Unknown diagnostic " + info.Id);
    }

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
