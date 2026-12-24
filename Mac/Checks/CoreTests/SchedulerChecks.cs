using System.Diagnostics;

namespace Avatar;

internal static partial class Checks
{
    // Deterministically pump the actual AppKit dispatcher shim. No WPF app, live
    // credential, desktop window or network is used by the shared schedule checks.
    static void CheckScheduler()
    {
        var previous = SynchronizationContext.Current;
        try
        {
            var queue = new UIQueue();
            SynchronizationContext.SetSynchronizationContext(queue);
            var test = AllScheduleScenarios();
            var elapsed = Stopwatch.StartNew();
            while (!test.IsCompleted)
            {
                if (elapsed.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("scheduler dispatcher");
                queue.Pump();
                Thread.Yield();
            }
            test.GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
