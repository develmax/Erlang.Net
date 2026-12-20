namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal async Task TerminateApplicationGroupAsync(ProcessContext master)
    {
        // A member can spawn before it processes the exit. Repeat after every
        // batch has terminated so those children cannot survive the master.
        while (true)
        {
            ProcessContext[] members;
            lock (gate)
                members = processes.Values.Where(process => !ReferenceEquals(master, process)
                    && process.GroupLeader.Equals(master.Self)).ToArray();
            if (members.Length == 0) return;
            foreach (var member in members)
                Exit(master, member.Self, Term.A(ProcessExitSignals.Kill));
            await Task.WhenAll(members.Select(process => process.Done.Task)).ConfigureAwait(false);
        }
    }
}
