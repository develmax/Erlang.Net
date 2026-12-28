namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly record struct Move(ProcessTermSequence Block, int Index, int Start);

    // Collection is synchronous. Detach before use so nested collections
    // cannot share state. Never retain actor references between collections.
    private sealed class CollectionScratch : IDisposable
    {
        private const int EstimateLimit = 16384;
        private const int RetainedLimit = 20000;

        [ThreadStatic]
        private static CollectionScratch? spare;

        internal HashSet<Term> Seen { get; } = new(ReferenceEqualityComparer.Instance);
        internal HashSet<long> Marked { get; } = new();
        internal List<Move> Moves { get; } = new();

        internal static CollectionScratch Rent(int count)
        {
            var scratch = spare ?? new CollectionScratch();
            spare = null;
            int estimate = Math.Min(count, EstimateLimit);
            scratch.Seen.EnsureCapacity(estimate);
            scratch.Marked.EnsureCapacity(estimate);

            return scratch;
        }

        public void Dispose()
        {
            if (Seen.EnsureCapacity(0) > RetainedLimit ||
                Marked.EnsureCapacity(0) > RetainedLimit ||
                Moves.Capacity > RetainedLimit)
                return;

            Seen.Clear();
            Marked.Clear();
            Moves.Clear();
            spare = this;
        }
    }
}
