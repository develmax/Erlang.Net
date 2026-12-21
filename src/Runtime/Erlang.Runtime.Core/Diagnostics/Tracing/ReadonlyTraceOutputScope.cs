namespace Erlang;

// Synchronous exact-output seam only. Never store this scope in a queue or
// carry it across await. Existing ProcessTracing selection/matchers run first.
internal sealed class ReadonlyTraceOutputScope : IDisposable
{
    [ThreadStatic]
    private static ReadonlyTraceOutputScope? current;
    private readonly ReadonlyTraceOutputScope? previous;
    private readonly ProcessTracing owner;
    private readonly ReadonlyTraceOutput output;
    private bool consumed;
    private bool disposed;

    internal ReadonlyTraceOutputScope(ProcessTracing owner, ReadonlyTraceOutput output)
    {
        this.owner = owner;
        this.output = output;
        previous = current;
        current = this;
    }

    internal bool Consumed817 => consumed;
    internal static bool HasActiveScope817 => current is { disposed: false };

    internal static bool TryPublish(
        ProcessTracing owner,
        Pid tracee,
        ProcessTraceSettings settings,
        IReadOnlyList<Term> details,
        Term? matchValue
    )
    {
        ReadonlyTraceOutputScope? scope = current;
        if (scope is null || scope.disposed || scope.consumed || !ReferenceEquals(scope.owner, owner)
            || !scope.output.MatchesSelected817(
                tracee,
                settings,
                details,
                matchValue
            )) return false;
        scope.consumed = true;
        _ = scope.output.PublishSelected();

        return true;
    }

    public void Dispose()
    {
        if (disposed) return;
        if (!ReferenceEquals(current, this)) throw new InvalidOperationException(ReadonlyTraceNames.Invalid);
        current = previous;
        disposed = true;
    }
}
