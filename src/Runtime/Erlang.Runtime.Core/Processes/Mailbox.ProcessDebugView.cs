namespace Erlang;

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
                if (MessageAdmittedSnapshot != null)
                    MessageAdmittedSnapshot += (message, from, _) => DebugEvent("send", message, from);
                TraceReceived += (
                    message,
                    _,
                    _,
                    _
                ) => DebugEvent("receive", message, null);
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
