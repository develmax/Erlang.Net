using System.Runtime.ExceptionServices;

namespace Erlang;

// Only atom binaries, the error helper map and the empty spawn argument
// tail can enter this pool.
// Every value lives in real sealed native literal storage owned by this VM.
internal sealed class VmConstantPool(ProcessRuntime runtime)
{
    private readonly object gate = new();
    private readonly Dictionary<string, VmConstantEntry> atoms = new(StringComparer.Ordinal);
    private VmConstantEntry? errorInfo;
    private VmConstantEntry? spawnTail;
    private bool closed;

    internal Term AtomBinary(ProcessContext context, Atom atom, BitString template)
        => Read(context, atom.Name, template);

    internal MapTerm ErrorInfo(ProcessContext context)
        => (MapTerm)Read(context, null, ErlangErrorHelperMetadata.Info);

    internal Term SpawnTail(ProcessContext context, int slot)
        => Read(
            context,
            null,
            Term.List(Nil.Value),
            slot
        );

    internal ProcessRuntime Runtime357 => runtime;

    private Term Read(
        ProcessContext context,
        string? atomName,
        Term template,
        int? spawnSlot = null
    )
    {
        VmConstantEntry? entry = null;
        VmConstantEntry? candidate = null;
        ModuleLiteralRoots? roots = null;
        Term? result = null;
        var failures = new List<Exception>(3);
        try
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closed, this);
                entry = spawnSlot.HasValue ? spawnTail : atomName is null ? errorInfo : atoms.GetValueOrDefault(atomName);
                roots = entry?.Roots.Retain801();
            }
            if (entry is null)
            {
                // Native construction/registration never runs under the pool gate.
                candidate = VmConstantEntry.Create(this, template);
                lock (gate)
                {
                    ObjectDisposedException.ThrowIf(closed, this);
                    entry = spawnSlot.HasValue ? spawnTail : atomName is null ? errorInfo : atoms.GetValueOrDefault(atomName);
                    if (entry is null)
                    {
                        // Transfer ownership only AFTER the potentially failing add.
                        if (spawnSlot.HasValue) spawnTail = candidate;
                        else if (atomName is null) errorInfo = candidate;
                        else atoms.Add(atomName, candidate);
                        entry = candidate;
                        candidate = null;
                    }
                    roots = entry.Roots.Retain801();
                }
            }
            OwnedTermInvocation invocation = context.CurrentOwned506!;
            int slot = spawnSlot ?? invocation.ResultSlot507;
            invocation.Frame.SetPreparedWithLiteral801(slot, entry.Value, roots);
            result = invocation.Frame.Read(slot);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            // Every admitted temporary holder is released even if a losing
            // candidate's independent cleanup fails. Preserve the primary error.
            try
            {
                roots?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                candidate?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        }
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(failures);

        return result!;
    }

    internal Task[] Close()
    {
        VmConstantEntry[] entries;
        Exception?[] failures;
        lock (gate)
        {
            if (closed) return [];
            // Allocate the complete snapshot/cleanup buffer BEFORE committing
            // closure. A failed snapshot leaves the owning pool retryable.
            entries = atoms.Values.ToArray();
            if (errorInfo is { } info) entries = [.. entries, info];
            if (spawnTail is { } tail) entries = [.. entries, tail];
            failures = new Exception?[entries.Length];
            closed = true;
            atoms.Clear();
            errorInfo = null;
            spawnTail = null;
        }
        for (int index = 0; index < entries.Length; index++)
            try
            {
                entries[index].Dispose();
            }
            catch (Exception error)
            {
                failures[index] = error;
            }

        // Diagnostic allocation occurs only after every real owner was released.
        return failures.Where(error => error is not null).Select(error => Task.FromException(error!)).ToArray();
    }
}
