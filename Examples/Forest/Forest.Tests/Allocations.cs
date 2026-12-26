namespace Forest.Tests;

/// <summary>Measures what frames allocate, as the engine's own gates do.</summary>
internal static class Allocations
{
    /// <summary>
    /// The fewest bytes that one of up to three runs allocated on this thread. The runtime allocates now and then for itself, once: a lock that two threads want, code that is compiled
    /// again. What every frame allocates is in each run.
    /// </summary>
    public static long SmallestWindow(Action window)
    {
        var smallest = long.MaxValue;
        for (var attempt = 0; attempt < 3 && smallest != 0; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            window();
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return smallest;
    }
}
