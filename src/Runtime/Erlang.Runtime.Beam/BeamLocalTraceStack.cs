namespace Erlang;

// Only return_trace and exception_trace retain a continuation. A tail call
// reuses the BEAM depth and may add another trace at that same depth. None
// of these records retain a live register, frame or prepared module image.
internal sealed class BeamLocalTraceStack
{
    private readonly Stack<(int Depth, ProcessTraceInvocation Invocation)> entries = new();

    internal void Push(int depth, ProcessTraceInvocation invocation)
        => entries.Push((depth, invocation));

    internal void Returned(ProcessContext context, int depth, BeamRegisterState registers)
    {
        while (entries.TryPeek(out var entry) && entry.Depth == depth)
        {
            entries.Pop();
            context.Runtime.ProcessTracing.Returned(context, entry.Invocation, registers.Read(0));
        }
    }

    internal void Failed(ProcessContext context, int retained, ErlangException error)
    {
        while (entries.TryPeek(out var entry) && entry.Depth > retained)
        {
            entries.Pop();
            context.Runtime.ProcessTracing.Failed(context, entry.Invocation, error);
        }
    }
}
