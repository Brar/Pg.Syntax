// Polyfills for netstandard2.0 (syntax-tree.md §2.4).

namespace System.Runtime.CompilerServices;

/// <summary>Lets the compiler emit init-only setters and records on netstandard2.0.</summary>
internal static class IsExternalInit
{
}
