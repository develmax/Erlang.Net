namespace Erlang;

public sealed partial class Mailbox
{
    internal (int Count, long AttachedWords) ProcessMemory()
    {
        lock (gate)
        {
            int count = 0;
            long attached = 0;
            foreach (Entry message in messages)
            {
                if (message.Control)
                    continue;
                count++;
                // An on-heap fragment is already charged to the process arena.
                // Off-heap sends allocate isolated immutable message fragments.
                if (MessageQueuePlacementMode == ProcessMessageQueueDataMode.OffHeap
                    && message.Custody593?.RecipientFragment is { OwnsHeap: true } fragment)
                    attached += fragment.HeapOwner.UncollectedFragmentWords;
            }

            return (count, attached);
        }
    }
}
