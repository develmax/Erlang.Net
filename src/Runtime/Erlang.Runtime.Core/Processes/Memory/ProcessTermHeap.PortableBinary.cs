using System.Runtime.CompilerServices;

namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // A detached host read must survive process teardown. Its independent
    // bytes can come back to this actor while the original BinRef is still
    // live. Neither this index nor a portable host copy owns the old view.
    private ConditionalWeakTable<BinaryBacking, WeakReference<ProcessTermSequence>>? portableExports;

    internal void RememberBinaryExport(BinaryBacking portable, ProcessTermSequence origin)
    {
        if (BeamStack is null || LiteralDomain800 is not null) return;
        var table = LazyInitializer.EnsureInitialized(ref portableExports);
        table.Add(portable, new(origin));
    }

    internal (ResourceBinaryDescriptor View, OrdinaryBinaryLease Lease)? RetainBinaryReturn(BinaryBacking portable)
    {
        if (!portable.CanCaptureImmutableOrdinary || Volatile.Read(ref portableExports) is not { } table
            || !table.TryGetValue(portable, out var weak) || !weak.TryGetTarget(out var block)) return null;
        lock (Gate)
        {
            if (closing || !blocks.TryGetValue(block.Identity, out var active) || !ReferenceEquals(active, block))
                return null;

            var descriptor = RequireResourceBitsDescriptor577(block);
            if (!descriptor.Published || !descriptor.BinRef.Published ||
                descriptor.BinRef.OrdinaryBinary is not { IsWritable: false, WritableBinding: null } owner
                || !portable.ReadSpan524.SequenceEqual(descriptor.Backing.ReadSpan524))
                return null;
            _ = ReadResourceBits577(block);

            return (descriptor, owner.Retain());
        }
    }

    private bool CanShareBinaryReturn(NativeOffheapHeader original, OrdinaryBinaryBacking owner)
        => original.Published && ReferenceEquals(original.OrdinaryBinary, owner)
            && magicReferences576.TryGetValue(original.Block.Identity, out var active)
            && ReferenceEquals(active, original);
}
