using System.Runtime.ExceptionServices;

namespace Pg.Syntax.Infrastructure;

/// <summary>Runs work on a thread with a large stack, for what the caller's stack cannot hold (syntax-tree.md §5.1).</summary>
internal static class LargeStack
{
    private const int Bytes = 256 * 1024 * 1024;

    /// <summary>Runs the work and waits for it. An exception of the work comes out here.</summary>
    public static void Run(Action work)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    work();
                }
                catch (Exception e)
                {
                    failure = ExceptionDispatchInfo.Capture(e);
                }
            },
            Bytes)
        {
            IsBackground = true,
            Name = "Pg.Syntax large stack",
        };
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
