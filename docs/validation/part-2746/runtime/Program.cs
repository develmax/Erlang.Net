using Erlang;
using System.Runtime.ExceptionServices;
using System.Text.Json;

var selection = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.Managed("ets")]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly = true }, CancellationToken.None);

var tables = ExternalTermFormat.Decode(File.ReadAllBytes(args[0]));
var dates = ExternalTermFormat.Decode(File.ReadAllBytes(args[1]));
var observations = new List<object>();
int created = 0;
Exception? failure = null;
var worker = runtime.Spawn(async context =>
{
    async Task Query(string module, TupleTerm query, Term? table = null)
    {
        string fun = ((Atom)query.Items[0]).Name;
        Term[] values = table is null ? Cons.Items(query.Items[1]).ToArray()
            : [table, .. Cons.Items(query.Items[1])];
        Term actual = await runtime.Modules.Call(context, module, fun, values);
        Term expected = query.Items[2];
        observations.Add(new {
            Mfa = $"{module}:{fun}/{values.Length}", Table = table is null ? 0 : created,
            Input = query.Items[1].ToString(), Match = expected.Equals(actual),
            Expected = expected.ToString(), Actual = actual.ToString()
        });
    }

    try
    {
        foreach (TupleTerm row in Cons.Items(dates)) await Query("erlang",row);
        foreach (TupleTerm test in Cons.Items(tables))
        {
            Term tab = await runtime.Modules.Call(context, "ets", "new", Term.A("traversal"), Term.List(test.Items[0]));
            created++;
            if (test.Items[1] is Atom { Name: "batch" })
                await runtime.Modules.Call(context, "ets", "insert", tab, test.Items[2]);
            else
                foreach (Term row in Cons.Items(test.Items[2]))
                    await runtime.Modules.Call(context, "ets", "insert", tab, row);
            foreach (TupleTerm query in Cons.Items(test.Items[3])) await Query("ets", query, tab);
            await runtime.Modules.Call(context, "ets", "delete", tab);
        }
    }
    catch (Exception e)
    {
        failure = e;
    }
    return Nil.Value;
});
Term status = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(60));
if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
runtime.AssertManagedOnly();
if (status is not Atom { Name: "normal" } || created != 24 || observations.Count != 358)
    throw new InvalidOperationException("Incomplete runtime replay");
File.WriteAllText(args[2],JsonSerializer.Serialize(observations));
