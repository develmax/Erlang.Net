using System.Runtime.InteropServices;

namespace Erlang;

// Opt-in immediate/boxed-numeric/tuple/cons fragment component. No default producer uses this type.
// Its authoritative terms are actual tagged native words, not GCHandle cells.
internal sealed unsafe class MatchSavedFragment
{
    private readonly object gate = new();
    private readonly ProcessRuntime runtime;
    private nint memory;
    private readonly int words;
    private readonly ulong root;
    private int readers;
    private bool closing;
    private readonly TaskCompletionSource retired = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private MatchSavedFragment(ProcessRuntime runtime, MatchFragmentPlan plan)
    {
        this.runtime = runtime;
        words = plan.Words;
        nuint extent = checked((nuint)MatchFragmentNames.PrefixBytes + (nuint)words * MatchFragmentNames.WordBytes);
        void* allocation = NativeMemory.AllocZeroed(extent);
        if (allocation == null) throw new OutOfMemoryException();
        try
        {
            var header = (MatchFragmentHeader*)allocation;
            header->AllocatedWords = checked((nuint)words);
            header->UsedWords = checked((nuint)words);
            ulong* data = (ulong*)((byte*)allocation + MatchFragmentNames.PrefixBytes);

            static ulong Encode(MatchFragmentPlan plan, ulong* data, int index)
            {
                MatchFragmentPlan.Node node = plan.Nodes[index];

                return node.IsImmediate ? node.Immediate
                    : checked((ulong)(nuint)(data + node.Offset)) | (node.Value is Cons ? MatchFragmentNames.ListTag : MatchFragmentNames.BoxedTag);
            }
            for (int index = 0; index < plan.Nodes.Count; index++)
            {
                MatchFragmentPlan.Node node = plan.Nodes[index];
                if (node.IsImmediate) continue;
                int offset = node.Offset;
                if (node.Raw is { } raw)
                {
                    foreach (ulong word in raw) data[offset++] = word;
                    continue;
                }
                if (node.Value is TupleTerm)
                    data[offset++] = checked((ulong)node.Children.Length << MatchFragmentNames.ArityShift);
                foreach (Term child in node.Children)
                    data[offset++] = Encode(plan, data, plan.Indices[child]);
            }
            root = Encode(plan, data, plan.Root);
            memory = (nint)allocation;
        }
        catch
        {
            NativeMemory.Free(allocation);
            throw;
        }
    }

    internal static bool TryCapture604(
        ProcessRuntime runtime,
        Term value,
        CancellationToken cancellation,
        out MatchSavedFragment? result
    )
    {
        result = null;
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || !BitConverter.IsLittleEndian
            || IntPtr.Size != MatchFragmentNames.WordBytes || sizeof(MatchFragmentHeader) != MatchFragmentNames.PrefixBytes)
            throw new PlatformNotSupportedException(MatchFragmentNames.Invalid);
        if (!MatchFragmentPlan.TryCreate(
            runtime,
            value,
            cancellation,
            out MatchFragmentPlan? plan
        )) return false;
        cancellation.ThrowIfCancellationRequested();
        result = new(runtime, plan!);

        return true;
    }

    // The returned allocation has exactly one new physical owner. This wrapper
    // is permanently closed after transfer; completion here is transfer, not free.
    internal MatchFragmentTransfer Transfer634(ProcessRuntime expected)
    {
        lock (gate)
        {
            if (!ReferenceEquals(runtime, expected))
                throw new ArgumentException(MatchSavedNames.Foreign, nameof(expected));
            ObjectDisposedException.ThrowIf(closing || memory == 0, MatchFragmentNames.Closed);
            if (readers != 0)
                throw new InvalidOperationException(MatchSavedNames.ActiveFragmentReader);
            var result = new MatchFragmentTransfer(memory, words, root);
            closing = true;
            memory = 0;
            retired.TrySetResult();

            return result;
        }
    }

    internal MatchFragmentReader Acquire604()
    {
        var reader = new MatchFragmentReader(this);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing || memory == 0, MatchFragmentNames.Closed);
            readers = checked(readers + 1);
        }

        return reader;
    }

    internal nint Address604 => memory;
    internal int WordCount604 => words;

    internal Term Materialize604(MatchFragmentReader reader, CancellationToken cancellation)
    {
        if (!reader.Owns604(this)) throw new ObjectDisposedException(MatchFragmentNames.Closed);
        var header = (MatchFragmentHeader*)memory;
        if (header->Next != 0 || header->OffHeapFirst != 0 || header->OffHeapOverhead != 0
            || header->AllocatedWords != (nuint)words || header->UsedWords != (nuint)words)
            throw new InvalidOperationException(MatchFragmentNames.Invalid);

        return MatchFragmentReader.Decode604(
            runtime,
            memory,
            words,
            root,
            cancellation
        );
    }

    internal Task Close604()
    {
        nint release;
        lock (gate)
        {
            closing = true;
            release = Detach604();
        }
        Release604(release);

        return retired.Task;
    }

    internal void ReleaseReader604()
    {
        nint release;
        lock (gate)
        {
            if (readers <= 0) throw new InvalidOperationException(MatchFragmentNames.Invalid);
            readers--;
            release = Detach604();
        }
        Release604(release);
    }

    private nint Detach604()
    {
        if (!closing || readers != 0 || memory == 0) return 0;
        nint old = memory;
        memory = 0;

        return old;
    }

    private void Release604(nint release)
    {
        if (release == 0) return;
        // This admitted domain has no offheap objects or arbitrary destructors.
        NativeMemory.Free((void*)release);
        retired.TrySetResult();
    }
}
