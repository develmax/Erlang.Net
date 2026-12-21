namespace Erlang;

// The runtime owns this portable system payload, independently of any source
// process frame. Backing retention alone would leave stale source wrappers.
internal sealed class RuntimePendingPayload : IAsyncDisposable
{
    internal TupleTerm Value { get; }
    internal MailboxGraphSnapshot? Graph { get; }

    private RuntimePendingPayload(TupleTerm value, MailboxGraphSnapshot? graph)
    {
        Value = value;
        Graph = graph;
    }

    // Must run before R/M. Caller keeps its actual source invocation or borrow
    // alive throughout validation, graph retain and complete detached copying.
    internal static RuntimePendingPayload Prepare(ProcessRuntime runtime, TupleTerm source)
        => PrepareWithLiteral814(runtime, source, null);

    internal static RuntimePendingPayload PrepareWithLiteral814(
        ProcessRuntime runtime, TupleTerm source, ModuleLiteralRoots? carriedLiteral801)
    {
        using var atoms = new AtomNameScope(runtime.AtomNames);
        MailboxGraphSnapshot? graph = runtime.MailboxRoots593.PrepareGraphWithLiteral814(runtime, source, carriedLiteral801);
        try
        {
            var stable = (TupleTerm)OwnedTermDetachedCopy.CopyGuestLiteral801(
                runtime,
                source,
                graph?.LiteralRoots801
            );

            return new(stable, graph);
        }
        catch (Exception original)
        {
            try
            {
                graph?.DisposeAsync().GetAwaiter().GetResult();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }

    // Only an outside-monitor owner or detached retirement worker may settle.
    public ValueTask DisposeAsync() => Graph?.DisposeAsync() ?? ValueTask.CompletedTask;
}
