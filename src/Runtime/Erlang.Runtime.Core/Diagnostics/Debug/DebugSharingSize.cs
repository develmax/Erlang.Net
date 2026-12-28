namespace Erlang;

internal static class DebugSharingSize
{
    internal static ulong Flat(ProcessRuntime runtime, Term source)
    {
        using var graph = new DebugSharingSizeGraph(runtime);
        // Memoize each subtree's flat cost; add that cost on every incoming
        // edge. An exponential DAG does not require exponential CLR work.
        var known = new Dictionary<Term, ulong>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<DebugSharingSizeFrame>();
        pending.Push(new(graph, source));
        while (true)
        {
            DebugSharingSizeFrame frame = pending.Peek();
            if (frame.Index < frame.Children.Length)
            {
                Term child = frame.Children[frame.Index];
                if (known.TryGetValue(child, out ulong size))
                {
                    frame.Size = unchecked(frame.Size + size);
                    frame.Index++;
                }
                else pending.Push(new(graph, child));
                continue;
            }
            known.Add(frame.Value, frame.Size);
            pending.Pop();
            if (pending.Count == 0) return frame.Size;
        }
    }

    internal static ulong Shared(ProcessRuntime runtime, Term source)
        => Shared(runtime, source, ulong.MaxValue);

    // Stop visiting the graph as soon as a placement cannot fit. Exact
    // erts_debug:size callers still traverse every reachable shared node.
    internal static bool Exceeds(ProcessRuntime runtime, Term source, ulong available)
        => Shared(runtime, source, available) > available;

    private static ulong Shared(ProcessRuntime runtime, Term source, ulong available)
    {
        using var graph = new DebugSharingSizeGraph(runtime);
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Term>();
        pending.Push(source);
        ulong size = 0;
        while (pending.TryPop(out Term? value))
        {
            if (!seen.Add(value) || runtime.IsSharingLiteral425(value)) continue;
            size = unchecked(size + graph.OwnWords(value, shared: true));
            if (size > available) return size;
            foreach (Term child in graph.Children(value)) pending.Push(child);
        }

        return size;
    }
}
