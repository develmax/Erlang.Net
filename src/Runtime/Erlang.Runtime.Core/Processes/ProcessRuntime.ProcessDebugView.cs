namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Index only on explicit inspection. Never perform a process_info request on a stopped scheduler.
    public ProcessDebugInfo[] DebugProcesses()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return [];
        try
        {
            var registered = new Dictionary<Pid, string>();
            foreach (var (name, target) in names)
                if (target is Pid pid) registered[pid] = name;
            var rows = new ProcessDebugInfo[processes.Count];
            int i = 0;
            foreach (var (pid, context) in processes)
                rows[i++] = new(
                    pid,
                    registered.GetValueOrDefault(pid),
                    context.SuspensionRequested ? "suspended" : context.WaitingForMessage ? "receive" :
                    context.Yielding ? "yielding" : context.ExecutionStarted ? "active" : "starting",
                    context.Mailbox.DebugCount
                );

            return rows;
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }

    public string[] DebugProcessDetails(Pid pid, string section)
    {
        ProcessContext context;
        if (!System.Threading.Monitor.TryEnter(gate)) return ["<busy>"];
        try
        {
            if (!processes.TryGetValue(pid, out var current)) return ["<exited>"];
            context = current;
            if (section == "links")
                return context.Links.Select(p => p.ToString()).Concat(context.PortLinks.Select(p => p.ToString())).Take(128).ToArray();
            if (section == "monitors")
            {
                var result = new List<string>();
                int visited = 0;
                foreach (var entry in monitors.Values)
                {
                    if (++visited > 8192 || result.Count >= 128)
                    {
                        result.Add("…");
                        break;
                    }
                    if (entry.Observer.Equals(pid)) result.Add("watching " + (entry.Target?.ToString() ?? entry.PortTarget?.ToString() ?? "remote"));
                    if (entry.Target?.Equals(pid) == true) result.Add("watched by " + entry.Observer);
                }

                return result.ToArray();
            }
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }

        return section switch
        {
            "mailbox" => context.Mailbox.DebugMessages(),
            "ancestors" => context.Dictionary.DebugAncestors(),
            "traffic" => context.Mailbox.DebugTraffic(),
            _ => []
        };
    }
}
