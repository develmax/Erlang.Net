namespace Erlang;

/// <summary>Point-in-time debugger data. No process messages or live mailbox handles escape.</summary>
public sealed record ProcessDebugInfo(
    Pid Pid,
    string? Name,
    string State,
    int QueueLength
);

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

public sealed partial class ProcessDictionary
{
    internal string[] DebugAncestors()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return ["<busy>"];
        try
        {
            foreach (var pair in data.Take(128))
            {
                if (pair.Key is not Atom { Name: "$ancestors" }) continue;
                var names = new List<string>();
                for (Term node = pair.Value; node is Cons c && names.Count < 32; node = c.Tail)
                    names.Add(c.Head is Pid or Atom ? c.Head.ToString()! : "?");

                return names.ToArray();
            }

            return [];
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }
}

public sealed partial class Mailbox
{
    private Queue<string>? debugTraffic;
    internal int DebugCount => Volatile.Read(ref admittedCount);

    // Reading this section opts this mailbox into a small rolling history.
    internal string[] DebugTraffic()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return ["<busy>"];
        try
        {
            if (debugTraffic == null)
            {
                debugTraffic = new Queue<string>(32);
                MessageAdmitted += (message, from) => DebugEvent("send", message, from);
                // Keep the existing fallback to MessageAdmitted when no snapshot subscriber exists.
                if (MessageAdmittedSnapshot593 != null)
                    MessageAdmittedSnapshot593 += (message, from, _) => DebugEvent("send", message, from);
                TraceReceived += (message, _, _) => DebugEvent("receive", message, null);
            }
            lock (debugTraffic) return debugTraffic.ToArray();
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }
    }

    private void DebugEvent(string direction, Term value, Term? from)
    {
        var queue = Volatile.Read(ref debugTraffic);
        if (queue == null || !System.Threading.Monitor.TryEnter(queue)) return;
        try
        {
            if (queue.Count == 32) queue.Dequeue();
            queue.Enqueue(direction + (from is Pid ? " from " + from : "") + " " + DebugSummary(value));
        }
        catch (Exception) { }
        finally
        {
            System.Threading.Monitor.Exit(queue);
        }
    }

    internal string[] DebugMessages()
    {
        if (!System.Threading.Monitor.TryEnter(gate)) return ["<busy>"];
        MailboxSnapshot captured;
        try
        {
            captured = new MailboxSnapshot(Math.Min(messages.Count, 32));
            try
            {
                foreach (var entry in messages.Take(128))
                {
                    if (captured.Count >= 32) break;
                    if (!entry.Control && !entry.Deferred) captured.Add(entry.Value, entry.Custody593?.Graph);
                }
            }
            catch (Exception error)
            {
                captured.Failure = error;
            }
        }
        finally
        {
            System.Threading.Monitor.Exit(gate);
        }

        return captured.With(() => captured.Values.Select(v => DebugSummary(v)).ToArray());
    }

    private static string DebugSummary(Term item, int depth = 0)
    {
        if (depth >= 2) return "…";

        return item switch
        {
            Atom atom => atom.Name.Length <= 80 ? atom.Name : atom.Name[..80] + "…",
            Integer n => n.Value.GetBitLength() < 256 ? n.ToString() : "<integer>",
            Pid or FloatTerm or Nil => item.ToString()!,
            TupleTerm tuple => "{" + string.Join(",", tuple.Items.Take(4).Select(x => DebugSummary(x, depth + 1))) +
                (tuple.Items.Count > 4 ? ",…" : "") + "}",
            Cons c => "[" + DebugSummary(c.Head, depth + 1) + "|…]",
            MapTerm map => $"#{{{map.Entries.Count} fields}}",
            BitString binary => $"<<{binary.BitLength} bits>>",
            _ => "<" + item.GetType().Name + ">"
        };
    }
}
