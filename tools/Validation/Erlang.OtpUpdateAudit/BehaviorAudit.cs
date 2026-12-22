using Erlang;
using System.Text.Json;

internal static class BehaviorAudit
{
    internal static async Task<bool> Run(ProcessRuntime runtime, string path, string output)
    {
        var input = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(path));
        var rows = Cons.Items(input.Items[1]).Select(row => Cons.Items(row).ToArray()).ToArray();
        var results = new List<object>();
        int matched = 0;
        var process = runtime.Spawn(async caller =>
        {
            // Import feature configuration from the reference VM for this unbooted selection.
            foreach (var (key, value) in new[] { ("keywords", input.Items[0]), ("init_done", Term.A("true")) })
                await runtime.Modules.Call(
                    caller,
                    "persistent_term",
                    "put",
                    Term.Tuple(Term.A("erl_features"), Term.A(key)),
                    value
                );

            foreach (var row in rows)
            {
                var module = ((Atom)row[0]).Name;
                var function = ((Atom)row[1]).Name;
                var arguments = Cons.Items(row[2]).ToArray();
                Term actual;
                try
                {
                    var value = await runtime.Modules.Call(
                        caller,
                        module,
                        function,
                        arguments
                    );
                    actual = Term.Tuple(Term.A("ok"), value);
                }
                catch (ErlangException error)
                {
                    actual = Term.Tuple(Term.A(error.ExceptionClass), error.Reason);
                    if (!row[3].Equals(actual))
                        Console.Error.WriteLine(error.StackTraceTerm);
                }

                bool equal = TermOrder.Compare(row[3], actual, true) == 0;
                if (equal)
                    matched++;
                results.Add(new { module, function, arity = arguments.Length, equal, expected = row[3].ToString(), observed = actual.ToString() });
            }

            return Term.A("ok");
        });
        var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(90));
        await File.WriteAllTextAsync(
            output,
            JsonSerializer.Serialize(new { matched, total = rows.Length, results, exit = reason.ToString() }, new JsonSerializerOptions { WriteIndented = true })
        );

        return rows.Length == 16 && matched == rows.Length && reason is Atom { Name: "normal" };
    }
}
