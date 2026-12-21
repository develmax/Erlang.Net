namespace Erlang;

internal static class ProcessMessageQueueData
{
    // Fixed current VM startup policy; +hmqd/custom startup modes are not implemented.
    internal const ProcessMessageQueueDataMode Default = ProcessMessageQueueDataMode.OnHeap;

    internal static ProcessMessageQueueDataMode Parse(Term value) => value switch
    {
        Atom { Name: ProcessMessageQueueDataNames.OnHeap } => ProcessMessageQueueDataMode.OnHeap,
        Atom { Name: ProcessMessageQueueDataNames.OffHeap } => ProcessMessageQueueDataMode.OffHeap,
        _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
    };

    internal static Atom Atom(ProcessMessageQueueDataMode mode) => Term.A(mode switch
    {
        ProcessMessageQueueDataMode.OnHeap => ProcessMessageQueueDataNames.OnHeap,
        ProcessMessageQueueDataMode.OffHeap => ProcessMessageQueueDataNames.OffHeap,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    });

    internal static Term ChangeSelf(ProcessContext context, Term value)
    {
        ProcessMessageQueueDataMode mode = Parse(value);
        context.Cancellation.ThrowIfCancellationRequested();

        return Atom(context.Runtime.ChangeMessageQueuePolicy(context, mode));
    }
}
