namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Only queried by the optional observer. Never wait for an actor or call into Erlang.
    public ObserverSnapshot? TryObserve()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return null;
        try
        {
            if (disposed || IsHaltRequested || !actorDispatcher.TryObserve(out int online, out int busy, out int ready))
                return null;
            int largest = 0;
            Pid? owner = null;
            long total = 0;
            foreach (var (pid, context) in processes)
            {
                int length = context.Mailbox.DebugCount;
                total += length;
                if (length <= largest) continue;
                largest = length;
                owner = pid;
            }
            var snapshot = new ObserverSnapshot(
                processes.Count,
                total,
                owner?.ToString() ?? "",
                largest,
                online,
                busy,
                ready,
                0,
                0,
                0,
                [],
                false
            );

            return etsFoundation?.Observe(snapshot) ?? snapshot;
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }
}
