namespace Erlang;

internal sealed class RuntimeProcessPayload : IAsyncDisposable
{
    private readonly RuntimeProcessPayloadWork work;
    private RuntimePendingPayload? prepared;
    private MailboxGraphSnapshot? graph;
    private IMailboxRootInterest? borrowed;
    private IDisposable? rollback;
    private MailboxPublicationScope? publication;
    private Term? value;
    private bool ownsCompositeGraph;
    internal ProcessRuntime Runtime641 => work.Owner641.Runtime641;
    internal Term Value641 => value ?? throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
    internal MailboxGraphSnapshot? Graph641 => graph;
    internal MailboxPublicationScope Publication641 => publication
        ?? throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
    internal Task Completion641 => work.Completion641;

    internal bool OwnsProcess683(ProcessContext context) => ReferenceEquals(work.Context641, context);

    private RuntimeProcessPayload(RuntimeProcessPayloadWork work) => this.work = work;

    private static RuntimeProcessPayload New641(RuntimeProcessPayloadOwner owner, ProcessContext? context, bool derived)
    {
        RuntimeProcessPayloadWork work = owner.Reserve641(context, derived);
        try
        {
            var result = new RuntimeProcessPayload(work);
            work.Attach641(result); // BEFORE any physical/graph capture

            return result;
        }
        catch
        {
            work.End641();
            throw;
        }
    }

    internal static RuntimeProcessPayload Prepare641(ProcessRuntime runtime, ProcessContext? context, Term completeSourceGraph)
        => PrepareWithLiteral814(
            runtime,
            context,
            completeSourceGraph,
            null
        );

    internal static RuntimeProcessPayload PrepareWithLiteral814(
        ProcessRuntime runtime,
        ProcessContext? context,
        Term completeSourceGraph,
        ModuleLiteralRoots? carriedLiteral801
    )
    {
        RuntimeProcessPayload result = Reserve641(runtime, context);
        try
        {
            result.CaptureWithLiteral814(completeSourceGraph, carriedLiteral801);

            return result;
        }
        catch
        {
            result.Close641();
            throw;
        }
    }

    internal static RuntimeProcessPayload Reserve641(ProcessRuntime runtime, ProcessContext? context)
        => New641(runtime.ProcessPayloads641, context, false);

    internal void Capture641(Term completeSourceGraph) => CaptureWithLiteral814(completeSourceGraph, null);

    private void CaptureWithLiteral814(Term completeSourceGraph, ModuleLiteralRoots? carriedLiteral801)
    {
        if (value is not null || prepared is not null)
            throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        prepared = RuntimePendingPayload.PrepareWithLiteral814(Runtime641, Term.Tuple(completeSourceGraph), carriedLiteral801);
        value = prepared.Value.Items[0];
        graph = prepared.Graph;
    }

    internal RuntimeProcessPayload Borrow641(ProcessContext? context)
    {
        RuntimeProcessPayload result = New641(work.Owner641, context, true);
        try
        {
            result.value = Value641;
            result.graph = Graph641;
            result.borrowed = (IMailboxRootInterest?)graph?.Retain();

            return result;
        }
        catch
        {
            result.Close641();
            throw;
        }
    }

    internal static RuntimeProcessPayload CombinePublication641(
        ProcessRuntime runtime,
        ProcessContext? context,
        Term completeStableMessage,
        RuntimeProcessPayload? first,
        RuntimeProcessPayload? second
    )
    {
        if (first is not null && !ReferenceEquals(first.Runtime641, runtime)
            || second is not null && !ReferenceEquals(second.Runtime641, runtime))
            throw new InvalidOperationException(RuntimeProcessPayloadNames.Foreign);
        RuntimeProcessPayloadOwner owner = first?.work.Owner641 ?? second?.work.Owner641 ?? runtime.ProcessPayloads641;
        RuntimeProcessPayload result = New641(owner, context, true);
        try
        {
            if (first?.Graph641 is not null || second?.Graph641 is not null)
            {
                var group = new RuntimeProcessPayloadGroup();
                result.rollback = group; // BEFORE partial interest acquisition
                group.Capture641(first?.Graph641, second?.Graph641);
                result.graph = runtime.MailboxRoots593.PrepareProcessPayloadInterestGraph641(runtime, group);
                result.ownsCompositeGraph = true;
                result.rollback = null; // graph now owns the actual group
            }
            result.value = completeStableMessage;
            result.publication = MailboxPublicationScope.Forward(runtime, result.graph);

            return result;
        }
        catch
        {
            result.Close641();
            throw;
        }
    }

    internal void Close641() => work.End641(); // Metadata only, allowed R/M.

    internal void CloseAfter641(Task actualOperation) => work.EndAfter641(actualOperation);

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        Exception? scopeFailure = null, rootFailure = null, fallbackFailure = null;
        try
        {
            Interlocked.Exchange(ref publication, null)?.Dispose();
        }
        catch (Exception error)
        {
            scopeFailure = error;
        }
        try
        {
            if (prepared is not null) await prepared.DisposeAsync().ConfigureAwait(false);
            else if (borrowed is not null)
                await MailboxRootSettlement.SettleAsync(Interlocked.Exchange(ref borrowed, null)?.ReleaseLast()).ConfigureAwait(false);
            else if (ownsCompositeGraph && graph is not null) await graph.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            rootFailure = error;
        }
        try
        {
            Interlocked.Exchange(ref rollback, null)?.Dispose();
        }
        catch (Exception error)
        {
            fallbackFailure = error;
        }
        Exception[] failures = new[] { scopeFailure, rootFailure, fallbackFailure }.OfType<Exception>().ToArray();
        if (failures.Length != 0) throw new AggregateException(failures);
    }
}
