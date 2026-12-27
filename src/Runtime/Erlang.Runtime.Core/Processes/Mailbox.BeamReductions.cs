namespace Erlang;

public sealed partial class Mailbox
{
    // ERTS distinguishes messages already visible to the receive cursor
    // from the incoming signal prefix. Track only counts, never extra roots.
    private bool maybeSelfSignals;
    private int fetchedMessages;
    private int inspectedMessages;
    private const int FetchCost = 4;

    internal bool FlushBeamSelfSignals()
    {
        lock (gate)
        {
            bool flush = maybeSelfSignals;
            maybeSelfSignals = false;
            fetchedMessages = admittedCount;

            return flush;
        }
    }

    internal int BeginBeamReceive()
    {
        lock (gate)
        {
            inspectedMessages = 0;
            if (fetchedMessages > 0) return 0;
            fetchedMessages = admittedCount;

            return FetchCost;
        }
    }

    internal int SkipBeamMessage()
    {
        lock (gate)
        {
            // A receive that blocked with an empty prefix may now have a
            // whole batch. loop_rec_end advances once per committed skip.
            if (inspectedMessages >= fetchedMessages) fetchedMessages = admittedCount;
            if (++inspectedMessages < fetchedMessages) return 1;
            fetchedMessages = admittedCount;

            return 1 + FetchCost;
        }
    }

    internal int AdmittedMessages
    {
        get
        {
            lock (gate) return admittedCount;
        }
    }
}
