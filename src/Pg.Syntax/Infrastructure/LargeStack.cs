using System.Runtime.ExceptionServices;

namespace Pg.Syntax.Infrastructure;

/// <summary>Runs work on a thread with a large stack, for what the caller's stack cannot hold (syntax-tree.md §5.1).</summary>
internal static class LargeStack
{
    /// <summary>
    /// Holds bison's stack limit several times (<c>StackBoundTests</c>). It is address space: memory is only used for what the
    /// parse really needs.
    /// </summary>
    public static int DefaultBytes { get; } = IntPtr.Size == 4 ? 64 << 20 : 256 << 20;

    /// <summary>
    /// What a smaller size counts as. Linux takes one of 16 KB literally, and there .NET cannot even run the method that would
    /// find out that it is too small.
    /// </summary>
    private const int LeastBytes = 1 << 20;

    /// <summary>
    /// The nesting that no text reaches: each level has at least one symbol on bison's stack, whose limit comes first. It is for
    /// a runtime that does not know how much stack is left. In a browser the stack has a few megabytes, and a level can need ten
    /// kilobytes.
    /// </summary>
    /// <remarks>
    /// This is here because the options take it from here: the parser has options of its own, so the two would wait for each other
    /// to be initialized.
    /// </remarks>
    internal static int DefaultMaxDepth { get; } = OperatingSystem.IsBrowser() || OperatingSystem.IsWasi() ? 400 : Parsing.Parser.MaxLrDepth + 64;

    /// <summary>
    /// How many parses can have a large stack at the same time. In a process of 32 bits the address space is what is scarce.
    /// </summary>
    internal static int PermitCount { get; } = IntPtr.Size == 4 ? Math.Min(Environment.ProcessorCount, 4) : Environment.ProcessorCount;

    private static readonly SemaphoreSlim s_permits = new(PermitCount, PermitCount);

    [ThreadStatic]
    private static bool s_hasPermit;        // this thread, or the one that waits for it, holds one

    /// <summary>For the tests: starts the thread in place of <see cref="Thread.Start()"/>, or fails to.</summary>
    [ThreadStatic]
    internal static Action<Thread>? s_start;

    internal static int FreePermits => s_permits.CurrentCount;

    /// <summary>
    /// Runs a part of a parse and waits for it. Such work never calls code of the user, so whoever holds a permit gets done, and
    /// waiting for one cannot last forever.
    /// </summary>
    /// <returns>False if there is no thread to be had. Then nothing has run.</returns>
    /// <exception cref="OperationCanceledException">Cancelled while waiting for a permit, or by the work itself.</exception>
    public static bool TryRunParse(Action work, int bytes, CancellationToken cancellationToken)
    {
        if (!HasThreads(bytes))
        {
            return false;
        }

        // A parse in a parse: waiting for a permit while holding one could last forever.
        if (s_hasPermit)
        {
            return TryStart(work, bytes, hasPermit: true);
        }

        Wait(() => s_permits.Wait(cancellationToken));
        try
        {
            return TryStart(work, bytes, hasPermit: true);
        }
        finally
        {
            s_permits.Release();
        }
    }

    /// <summary>
    /// The same for work that calls code of the user, as a walker does. It takes no permit, because that code can wait for other
    /// threads that would need one.
    /// </summary>
    public static bool TryRun(Action work, int bytes) => HasThreads(bytes) && TryStart(work, bytes, s_hasPermit);

    /// <summary>In a browser there is one thread, or the one that draws the page, which must not wait.</summary>
    private static bool HasThreads(int bytes) => bytes > 0 && !OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi();

    private static bool TryStart(Action work, int bytes, bool hasPermit)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread;
        try
        {
            thread = new Thread(
                () =>
                {
                    s_hasPermit = hasPermit;
                    try
                    {
                        work();
                    }
                    catch (Exception e)
                    {
                        failure = ExceptionDispatchInfo.Capture(e);     // on a thread of its own it would end the process
                    }
                },
                Math.Max(bytes, LeastBytes))
            {
                IsBackground = true,
                Name = "Pg.Syntax large stack",
            };
            if (s_start is { } start)
            {
                start(thread);
            }
            else
            {
                thread.Start();
            }
        }
        catch (Exception e) when (e is OutOfMemoryException or ThreadStartException or PlatformNotSupportedException)
        {
            return false;       // no address space for the stack, too many threads, or none at all
        }

        Wait(thread.Join);      // whatever happens: it works on what belongs to the caller
        failure?.Throw();
        return true;
    }

    /// <summary>
    /// Waits to the end also if somebody interrupts the caller (<see cref="Thread.Interrupt"/>). That takes effect the next time
    /// it waits for something of its own.
    /// </summary>
    private static void Wait(Action wait)
    {
        bool isInterrupted = false;
        while (true)
        {
            try
            {
                wait();
                break;
            }
            catch (ThreadInterruptedException)
            {
                isInterrupted = true;
            }
        }

        if (isInterrupted)
        {
            Thread.CurrentThread.Interrupt();
        }
    }
}
