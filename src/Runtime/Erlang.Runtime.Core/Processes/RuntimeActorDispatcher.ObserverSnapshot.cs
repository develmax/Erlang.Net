namespace Erlang;

internal sealed partial class RuntimeActorDispatcher
{
    internal bool TryObserve(out int online, out int busy, out int ready)
    {
        online = busy = ready = 0;
        if (!System.Threading.Monitor.TryEnter(gate)) return false;
        try
        {
            foreach (var lane in lanes)
            {
                if (lane.Online)
                {
                    online++;
                    if (lane.HasRunningWork420) busy++;
                }
                ready += lane.Maximum.Count + lane.High.Count + lane.Ordinary.Count + lane.Cleanup.Count + lane.Auxiliary420.Count;
            }

            return true;
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }
}
