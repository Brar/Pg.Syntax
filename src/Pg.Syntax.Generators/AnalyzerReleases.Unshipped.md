; Unshipped analyzer release
; https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PGSG001 | Pg.Syntax.Generators | Error | A syntax node must be a sealed partial class
PGSG002 | Pg.Syntax.Generators | Error | A syntax category must be a closed partial class
PGSG003 | Pg.Syntax.Generators | Error | Unsupported slot type
PGSG004 | Pg.Syntax.Generators | Error | Nodes need a configured node base
PGSG020 | Pg.Syntax.Generators | Error | The kind manifest is missing
PGSG021 | Pg.Syntax.Generators | Error | Invalid kind manifest
PGSG022 | Pg.Syntax.Generators | Error | A kind has no manifest entry
PGSG023 | Pg.Syntax.Generators | Error | A shipped kind was removed or renumbered
