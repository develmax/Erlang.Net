namespace Erlang;

// This capability can only create a NEW private heap. It cannot bless an
// existing process/module heap for unadmitted native descriptor publication.
internal sealed class ReadonlyTraceArena
{
    internal ReadonlyTraceSource Source { get; }
    internal ProcessTermHeap Heap { get; }
    private ProcessTermFrame? frame;
    internal ProcessTermFrame Frame => frame ?? throw new InvalidOperationException(ReadonlyTraceNames.Invalid);
    internal List<OrdinaryBinaryLease> Leases { get; } = new();

    private ReadonlyTraceArena(ReadonlyTraceSource source)
    {
        Source = source;
        Heap = new(source.Runtime);
    }

    internal static async ValueTask<ReadonlyTraceArena> CreateAsync(ReadonlyTraceSource source)
    {
        source.Runtime.AssertSequenceTracePreparation();
        source.RequireValidated();
        var arena = new ReadonlyTraceArena(source);
        try
        {
            arena.frame = arena.Heap.Enter();

            return arena;
        }
        catch (Exception original)
        {
            try
            {
                await arena.Heap.RetireAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }
}
