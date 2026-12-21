namespace Erlang;

internal sealed class ProcessSystemTaskOwner
{
    internal LinkedList<SystemTaskRequest> Pending { get; } = new();
    internal LinkedList<SystemTaskRequest>[] Ready { get; } = [new(), new(), new(), new()];
    internal List<Exception> Failures { get; } = new();
    internal TaskCompletionSource Retired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal SystemTaskRequest? Active { get; set; }
    internal bool PumpQueued { get; set; }
    internal bool Closing { get; set; }
    internal bool RetirementStarted { get; set; }

    internal int HighestPriority
    {
        get
        {
            int highest = Active is null ? -1 : (int)Active.Priority;
            for (int i = Ready.Length - 1; i >= 0; i--) if (Ready[i].Count != 0) return Math.Max(i, highest);

            return highest;
        }
    }
}
