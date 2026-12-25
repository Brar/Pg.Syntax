using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Pg.Syntax;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Testing;

// Asks the library everything a program can ask, over the recorded corpus and some faulty and deep texts, and prints a digest of
// all answers. The digest has to be the same in every form in which the program is published (check.sh).

using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
var line = new StringBuilder();
int nodes = 0;
int tokens = 0;
int diagnostics = 0;
IReadOnlyList<string> texts = CorpusTexts.Natural(CorpusTexts.FindRepositoryRoot());
for (int i = 0; i < texts.Count; i++)
{
    Add(SyntaxTree.Parse(texts[i]));
    if (i % 5 == 0)
    {
        Add(SyntaxTree.Parse(texts[i][..(texts[i].Length * 2 / 3)]));       // cut off, so that recovery has something to do
    }
}

// The messages and the names of the kinds come from enumerations, whose names a trimmed program could lose.
foreach (DiagnosticDescriptor descriptor in DiagnosticCatalog.All)
{
    Say($"{descriptor} {descriptor.Severity} {descriptor.SqlState} {descriptor.Hint} {descriptor.Detail}");
}

foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
{
    Say($"{kind} {SyntaxFacts.GetText(kind)} {SyntaxFacts.GetKeywordText(kind)}");
}

// A thread with a large stack, a statement that is too deep without one, and the exception of a walker.
string deep = "SELECT " + new string('(', 9000) + "1" + new string(')', 9000);
SyntaxTree tree = SyntaxTree.Parse(deep);
Say($"{tree.HasErrors} {tree.Root.IsEquivalentTo(SyntaxTree.Parse(deep).Root, EquivalenceMode.Semantic)}");
var small = new Thread(() =>
{
    var options = new ParseOptions { LargeStackSize = 0 };
    Say(SyntaxTree.Parse(deep, options).FirstError!.Id);
    try
    {
        new CountingWalker().Visit(SyntaxTree.Parse("SELECT 1" + string.Concat(Enumerable.Repeat(" + 1", 60_000)), options).Root);
    }
    catch (InsufficientExecutionStackException exception)
    {
        Say(exception.Message);
    }
}, 512 * 1024);
small.Start();
small.Join();

Console.Error.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"{(RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "NativeAOT")}: {texts.Count} texts, {nodes} nodes, {tokens} tokens, {diagnostics} diagnostics"));
Console.WriteLine(Convert.ToHexString(digest.GetHashAndReset()));
return args.Contains("--require-aot") && RuntimeFeature.IsDynamicCodeSupported ? 1 : 0;

void Say(string text)
{
    digest.AppendData(Encoding.UTF8.GetBytes(text));
    digest.AppendData("\n"u8);
}

void Add(SyntaxTree tree)
{
    line.Clear();
    var walker = new CountingWalker();
    walker.Visit(tree.Root);
    nodes += walker.Nodes;
    foreach (SyntaxNode node in tree.Root.DescendantNodesAndSelf())
    {
        line.Append(CultureInfo.InvariantCulture, $"{node.Kind} {node.Span} {node.ContainsSkippedText};");
    }

    foreach (SyntaxToken token in tree.GetTokens(includeMissing: true))
    {
        tokens++;
        string value = token.Value switch
        {
            int number => "integer " + number.ToString(CultureInfo.InvariantCulture),
            NumericText number => "numeric " + number.Text,
            string text => "string " + text,
            BitString bits => "bits " + bits.Text,
            null => "",
        };
        line.Append(CultureInfo.InvariantCulture, $"{token.Kind} {token.LexicalKind} {token.NameCategory} {token.LeadingTrivia.Count} {token.TrailingTrivia.Count} {value};");
    }

    foreach (Diagnostic diagnostic in tree.Diagnostics)
    {
        diagnostics++;
        line.Append(CultureInfo.InvariantCulture, $"{diagnostic.Id} {diagnostic} {diagnostic.SqlState} {diagnostic.Hint} {diagnostic.Detail} {diagnostic.PostgresPosition.Position};");
    }

    Say(line.ToString());
}

internal sealed class CountingWalker : SqlSyntaxWalker
{
    public int Nodes { get; private set; }

    public override void DefaultVisit(SyntaxNode node)
    {
        Nodes++;
        base.DefaultVisit(node);
    }
}
