namespace Erlang;

internal static class SystemTaskFlow
{
    internal static Task Start(Func<Task> body)
    {
        if (ExecutionContext.IsFlowSuppressed()) return Task.Run(body);
        using (ExecutionContext.SuppressFlow()) return Task.Run(body);
    }
}
