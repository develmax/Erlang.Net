namespace Erlang;

public sealed partial class ProcessContext
{
    // Annotate only the active managed wrapper. A tail call relinquishes
    // this continuation before the callee captures its exception stack.
    internal IDisposable? EnterSourceCallSite(string module, Term? location)
    {
        var current = executionFrame.Value;
        if (current is not { SourceWrapper: true } || current.Module != module)
            return null;

        var next = location is null ? current.Parent : current with { SourceLocation = location };
        executionFrame.Value = next;
        Volatile.Write(ref visibleExecutionFrame, next);

        return new ExecutionFrameScope(this, current);
    }
}
