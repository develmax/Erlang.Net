namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Caller holds the process table lock and has admitted earlier signals.
    // The heap capacity was read before entering this critical section.
    private long ProcessMemoryBytes(ProcessContext process, long totalWords, ProcessInfoSnapshot snapshot)
    {
        long words = ProcessMemoryLayout.HeaderWords + totalWords + process.Dictionary.StorageWords;
        words += ((long)process.Links.Count + process.PortLinks.Count) * ProcessMemoryLayout.LinkWords;
        foreach (ProcessMonitorEntry monitor in monitors.Values)
        {
            if (!monitor.Observer.Equals(process.Self) && !process.Self.Equals(monitor.Target))
                continue;
            words += monitor.ReportedTarget is TupleTerm
                ? ProcessMemoryLayout.NamedMonitorShare
                : ProcessMemoryLayout.LocalMonitorShare;
        }
        foreach (var (reference, alias) in aliases)
        {
            if (alias.Owner.Equals(process.Self) && !monitors.ContainsKey(reference))
                words += ProcessMemoryLayout.AliasWords;
        }

        var saved = process.SavedCalls.Storage;
        if (saved.SpecificData || process.HasSpecificData)
            words += ProcessMemoryLayout.SpecificDataWords;
        if (saved.Capacity > 0)
            words += ProcessMemoryLayout.SavedCallHeaderWords + saved.Capacity;

        var queue = process.Mailbox.ProcessMemory();
        words += (long)queue.Count * ProcessMemoryLayout.MessageWords + queue.AttachedWords;
        snapshot.InspectionReductions += queue.Count / ProcessMemoryLayout.MessagesPerReduction;

        return checked(words * IntPtr.Size);
    }

    private static Term SequenceTokenInfo(ProcessContext process, ProcessInfoSnapshot snapshot)
    {
        var token = process.SequentialTrace.Token;
        if (token is null)
            return Nil.Value;
        using var borrow = process.SequentialTrace.BorrowPhysical();
        var tuple = token.ToTerm();
        if (!MailboxValueEscape.RequiresDetach(tuple))
            return tuple;

        return OwnedTermDetachedCopy.CopyAtomics586(
            process.Runtime,
            tuple,
            exportHostAtomics586: true,
            hostCopies591: snapshot.CreateDictionaryHostCopies611()
        );
    }
}
