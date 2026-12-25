using System.Runtime.ExceptionServices;

namespace Pg.Syntax.Infrastructure;

/// <summary>Runs work on a thread with a large stack, for what the caller's stack cannot hold (syntax-tree.md §5.1).</summary>
internal static class LargeStack
{
    /// <summary>
    /// Holds bison's stack limit several times (<c>StackSafetyTests</c>). It is address space: memory is only used for what the
    /// parse really needs.
    /// </summary>
    public static int DefaultBytes { get; } = IntPtr.Size == 4 ? 64 << 20 : 256 << 20;

    /// <summary>
    /// What a smaller size counts as. Linux takes one of 16 KB literally, and there .NET cannot even run the method that would
    /// find out that it is too small.
    /// </summary>
    private const int LeastBytes = 1 << 20;

    /// <summary>
    /// The nesting that no text reaches. Up to one and a half levels have one symbol on bison's stack, whose limit comes first: in
    /// <c>NOT (NOT (</c> three procedures ask for stack where there are two symbols. It is for a runtime that does not know how much
    /// stack is left. In a browser the stack has a few megabytes, and a level can need ten kilobytes.
    /// </summary>
    /// <remarks>
    /// This is here because the options take it from here: the parser has options of its own, so the two would wait for each other
    /// to be initialized.
    /// </remarks>
    internal static int DefaultMaxDepth { get; } = OperatingSystem.IsBrowser() || OperatingSystem.IsWasi() ? 400 : 2 * Parsing.Parser.MaxLrDepth;

    /// <summary>
    /// How many parses can have a large stack at the same time. In a process of 32 bits the address space is what is scarce.
    /// </summary>
    internal static int PermitCount { get; } = IntPtr.Size == 4 ? Math.Min(Environment.ProcessorCount, 4) : Environment.ProcessorCount;

    [ThreadStatic]
    private static bool s_hasPermit;        // this thread, or the one that waits for it, holds one

    /// <summary>For the tests: starts the thread in place of the library, or fails to. Each thread has its own.</summary>
    [ThreadStatic]
    internal static Action<Thread>? s_start;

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

        bool isInterrupted = false;
        bool isMine = false;
        try
        {
            // A parse in a parse on a large stack: waiting for a permit while holding one could last forever.
            if (!s_hasPermit)
            {
                Permits.Wait(cancellationToken, ref isInterrupted);
                isMine = true;
            }

            return TryStart(work, bytes, isParse: true, ref isInterrupted);
        }
        finally
        {
            if (isMine)
            {
                Permits.Release();
            }

            GiveBack(isInterrupted);
        }
    }

    /// <summary>
    /// The same for work that calls code of the user, as a walker does. It takes no permit, because that code can wait for other
    /// threads that would need one.
    /// </summary>
    public static bool TryRun(Action work, int bytes)
    {
        bool isInterrupted = false;
        try
        {
            return HasThreads(bytes) && TryStart(work, bytes, isParse: false, ref isInterrupted);
        }
        finally
        {
            GiveBack(isInterrupted);
        }
    }

    /// <summary>In a browser there is one thread, or the one that draws the page, which must not wait.</summary>
    private static bool HasThreads(int bytes) => bytes > 0 && !OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi();

    private static bool TryStart(Action work, int bytes, bool isParse, ref bool isInterrupted)
    {
        bool hasPermit = isParse || s_hasPermit;
        Exception? failure = null;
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
                        // On a thread of its own an exception would end the process, so nothing is allocated here either: the
                        // exception can be that there is no memory left.
                        failure = e;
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
            else if (isParse)
            {
                thread.UnsafeStart();       // without the caller's AsyncLocal values: their handlers are code of the user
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

        // To the end, whatever happens: it works on what belongs to the caller.
        while (true)
        {
            try
            {
                thread.Join();
                break;
            }
            catch (ThreadInterruptedException)
            {
                isInterrupted = true;
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }

        return true;
    }

    /// <summary>
    /// If somebody interrupted the caller (<see cref="Thread.Interrupt"/>) while it waited here, that takes effect the next time it
    /// waits for something of its own. Not before everything is given back, because that could be a wait too.
    /// </summary>
    private static void GiveBack(bool isInterrupted)
    {
        if (isInterrupted)
        {
            Thread.CurrentThread.Interrupt();
        }
    }

    /// <summary>
    /// The permits of the parses. A semaphore of the system: a <see cref="SemaphoreSlim"/> waits for a lock of its own, also when a
    /// permit is given back, and an interrupt at that moment loses the permit. In a class of its own, so that it is only made
    /// where there are threads.
    /// </summary>
    private static class Permits
    {
        private static readonly Semaphore s_permits = new(PermitCount, PermitCount);

        public static void Release() => s_permits.Release();

        public static void Wait(CancellationToken cancellationToken, ref bool isInterrupted)
        {
            WaitHandle[]? handles = null;
            while (true)
            {
                try
                {
                    if (s_permits.WaitOne(0))
                    {
                        return;     // nearly always
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    handles ??= HandleOf(cancellationToken) is { } cancelled ? [cancelled, s_permits] : [s_permits];
                    if (WaitHandle.WaitAny(handles) == handles.Length - 1)
                    {
                        return;
                    }
                }
                catch (ThreadInterruptedException)
                {
                    isInterrupted = true;
                }
            }
        }

        private static WaitHandle? HandleOf(CancellationToken cancellationToken)
        {
            try
            {
                return cancellationToken.CanBeCanceled ? cancellationToken.WaitHandle : null;
            }
            catch (ObjectDisposedException)
            {
                return null;        // its source is gone, so nobody can cancel it any more
            }
        }
    }
}
