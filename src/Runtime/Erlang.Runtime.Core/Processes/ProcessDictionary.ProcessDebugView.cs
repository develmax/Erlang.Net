namespace Erlang;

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
