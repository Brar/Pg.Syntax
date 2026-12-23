using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>The tree of every text of the corpus, also of those that PostgreSQL rejects.</summary>
public class SyntaxTreeCorpusTests
{
    [Fact]
    public void Every_tree_is_complete_and_consistent()
    {
        var problems = new ConcurrentBag<string>();
        int trees = 0;
        Parallel.ForEach(Partitioner.Create(CorpusInputs.Batches(), EnumerablePartitionerOptions.NoBuffering), batch =>
        {
            for (int i = batch.Start; i < batch.End && problems.Count < 50; i++)
            {
                PgoRecord record = batch.Input.File.Records[i];
                string text = batch.Input.Texts[i];
                SyntaxTree tree = SyntaxTree.Parse(text, (SqlParseMode)(int)record.Mode, new ParseOptions
                {
                    BackslashQuote = record.BackslashQuote switch
                    {
                        BackslashQuote.Off => BackslashQuoteMode.Off,
                        BackslashQuote.On => BackslashQuoteMode.On,
                        _ => BackslashQuoteMode.SafeEncoding,
                    },
                });
                if (TreeValidator.Check(tree, text) is { } problem)
                {
                    problems.Add($"{batch.Path} {record.Id}: {problem}\n    {(text.Length > 300 ? text[..300] : text)}");
                }

                Interlocked.Increment(ref trees);
            }
        });

        Assert.True(problems.IsEmpty, string.Join("\n", problems.Take(20)));
        Assert.Equal(CorpusInputs.Files.Values.Sum(static file => file.Texts.Length), trees);
    }
}
