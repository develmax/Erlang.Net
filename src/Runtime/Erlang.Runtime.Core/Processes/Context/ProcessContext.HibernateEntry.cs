namespace Erlang;

public sealed partial class ProcessContext
{
    internal volatile bool WaitingForHibernateInstruction;

    // Only the actor's owning execution turn may install or consume these
    // short-lived register roots. The incoming list spine is already dead.
    private ErlangFunction? hibernateEntry;
    private ProcessTermFrame? hibernateRoots;
    private IReadOnlyList<Term>? hibernatePortable;
    private Term[]? hibernateRegisters;
    internal bool HasHibernateArguments => hibernateEntry is not null;

    internal void KeepHibernateArguments(ErlangFunction entry, Term arguments, IReadOnlyList<Term> portable)
    {
        if (hibernateRoots is not null)
            throw new InvalidOperationException(nameof(KeepHibernateArguments));
        int live = entry.Target is IManagedHibernateEntry allocation ? allocation.LiveArguments : portable.Count;
        var frame = TermHeap506.Enter();
        try
        {
            Term[] registers = portable.ToArray();
            int index = 0;
            foreach (var argument in Cons.Items(arguments).Take(live))
                registers[index++] = frame.RetainLocalGraph507(argument);
            hibernateEntry = entry;
            hibernateRoots = frame;
            hibernatePortable = portable;
            hibernateRegisters = registers;
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    // The resumed VM path would otherwise import its own suspended terms a
    // second time. Reuse existing graph identities only for this owned entry.
    // The regular invocation creates its own frame and portable callback view.
    internal Term[] ResumeHibernateArguments(string module, string function, Term[] incoming)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(this) || CurrentOwned506 is not null ||
            hibernateEntry is not { Target: IManagedHibernateEntry } body || hibernateRoots is null || hibernateRegisters is null ||
            hibernatePortable is not { } portable || incoming.Length != portable.Count ||
            !ReferenceEquals(body, Runtime.Modules.HibernateEntry(module, function, incoming.Length)))
            return incoming;
        for (int i = 0; i < incoming.Length; i++)
            if (!ReferenceEquals(portable[i], incoming[i])) return incoming;

        return hibernateRegisters;
    }

    // A prepared image must use the same selected body and the exact
    // arguments returned by its own sleep. A change of binding, another
    // execution turn or an intervening call cannot borrow these terms.
    internal Term[]? ResumeBeamHibernateArguments(ErlangFunction body, IReadOnlyList<Term> incoming)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(this) || CurrentOwned506 is not null ||
            hibernateRoots is null || hibernateRegisters is null || body.Target is IManagedHibernateEntry ||
            !ReferenceEquals(body, hibernateEntry) || !ReferenceEquals(hibernatePortable, incoming))
            return null;

        return hibernateRegisters;
    }

    internal void ReleaseHibernateArguments(IManagedHibernateEntry? entry = null)
    {
        if (hibernateRoots is not { } frame || entry is not null && !ReferenceEquals(entry, hibernateEntry?.Target)) return;
        hibernateEntry = null;
        hibernateRoots = null;
        hibernatePortable = null;
        hibernateRegisters = null;
        frame.Dispose();
    }
}
