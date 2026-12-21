namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private ModuleLiteralRoots? pendingLiteralRoots801;

    internal ModuleLiteralRoots[] SnapshotLiteralAuthorities801(ModuleLiteralRoots? carried = null)
    {
        lock (Gate)
        {
            var result = new HashSet<ModuleLiteralRoots>(ReferenceEqualityComparer.Instance);
            if (carried is not null) result.Add(carried);
            if (pendingLiteralRoots801 is not null) result.Add(pendingLiteralRoots801);
            foreach (ModuleLiteralRoots roots in literalBlockRoots801.Values) result.Add(roots);
            foreach (ProcessTermFrame frame in frames)
                foreach (ModuleLiteralRoots roots in frame.ModuleLiteralAuthorities801)
                    result.Add(roots);
            var retained = new List<ModuleLiteralRoots>(result.Count);
            try
            {
                foreach (ModuleLiteralRoots roots in result) retained.Add(roots.Retain801());

                return retained.ToArray();
            }
            catch
            {
                foreach (ModuleLiteralRoots roots in retained) roots.Dispose();
                throw;
            }
        }
    }

    // Narrow preferred lookup for Capture801: independently retain the exact
    // carried/current admission owners while H prevents admission replacement.
    // No domain metadata alone grants authority and no arena lease is acquired.
    internal ModuleLiteralRoots[] SnapshotPreferredLiteralAuthorities127(ModuleLiteralRoots? carried)
    {
        lock (Gate)
        {
            ModuleLiteralRoots? first = null;
            ModuleLiteralRoots? second = null;
            try
            {
                first = carried?.Retain801();
                if (pendingLiteralRoots801 is not null && !ReferenceEquals(pendingLiteralRoots801, carried))
                    second = pendingLiteralRoots801.Retain801();

                return first is null ? second is null ? [] : [second]
                    : second is null ? [first] : [first, second];
            }
            catch (Exception primary)
            {
                Exception failure = primary;
                foreach (ModuleLiteralRoots? retained in new[] { first, second })
                    try
                    {
                        retained?.Dispose();
                    }
                    catch (Exception cleanup)
                    {
                        failure = new AggregateException(failure, cleanup);
                    }
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                throw;
            }
        }
    }

    internal ModuleLiteralRoots? RetainMatchingLiteralAuthority129(ProcessTermSequence block)
        => RetainMatchingAuthority129(block, null);

    internal ModuleLiteralRoots? RetainMatchingIntrinsicAuthority129(RuntimeEmptyTupleStorage empty)
        => RetainMatchingAuthority129(null, empty);

    private ModuleLiteralRoots? RetainMatchingAuthority129(ProcessTermSequence? block, RuntimeEmptyTupleStorage? empty)
    {
        lock (Gate)
        {
            // H stabilizes each actual holder and its immutable parent bundle
            // until the exact matching leaf has its own independent retain.
            ModuleLiteralRoots? found = pendingLiteralRoots801?.RetainMatchingLeaf129(block, empty);
            if (found is not null) return found;
            foreach (ModuleLiteralRoots roots in literalBlockRoots801.Values)
            {
                found = roots.RetainMatchingLeaf129(block, empty);
                if (found is not null) return found;
            }
            foreach (ProcessTermFrame frame in frames)
                foreach (ModuleLiteralRoots roots in frame.ModuleLiteralAuthorities801)
                {
                    found = roots.RetainMatchingLeaf129(block, empty);
                    if (found is not null) return found;
                }

            return null;
        }
    }

    internal ModuleLiteralAdmission EnterLiteralAdmission801(ModuleLiteralRoots? roots)
    {
        if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException(ModuleLiteralNames.Invalid);
        ModuleLiteralRoots? previous = pendingLiteralRoots801;
        var scope = new ModuleLiteralAdmission(() =>
        {
            if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            pendingLiteralRoots801 = previous;
        });
        pendingLiteralRoots801 = roots;

        return scope;
    }

    internal bool IsAuthenticatedLiteral801(Term value)
    {
        if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException(ModuleLiteralNames.Invalid);
        if (IsAuthenticatedEmptyTuple803(value)) return true;
        if (Storage(value) is not ProcessTermSequence block
            || block.Owner is not ProcessTermHeap heap
            || heap.LiteralDomain800 is not { IsSealed800: true } domain)
            return false;
        if (!ReferenceEquals(domain.Runtime800, runtime))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        if (pendingLiteralRoots801?.Owns801(block) == true) return true;
        foreach (ModuleLiteralRoots roots in literalBlockRoots801.Values)
            if (roots.Owns801(block)) return true;
        foreach (ProcessTermFrame frame in frames)
            foreach (ModuleLiteralRoots roots in frame.ModuleLiteralAuthorities801)
                if (roots.Owns801(block)) return true;
        throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
    }

    internal ModuleLiteralRoots? PendingLiteralRoots801
        => Monitor.IsEntered(Gate) ? pendingLiteralRoots801 : throw new InvalidOperationException(ModuleLiteralNames.Invalid);
}
