using System.Diagnostics;
using System.Text.Json;
using Erlang;

RuntimeLibrarySelection selection = new([RuntimeModuleSelection.Managed("ets")]);
await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection);
int[] counts = [96, 192, 384];
Process process = Process.GetCurrentProcess();
var actor = runtime.Spawn(async context =>
{
    ValueTask<Term> Call(string name, params Term[] arguments) =>
        runtime.Modules.Call(context, "ets", name, arguments);

    foreach (int count in counts)
    {
        Term table = await Call("new", Term.A("benchmark"), Term.List(
            Term.A("set"),
            Term.A("private"),
            Term.Tuple(Term.A("keypos"), Term.I(2))
        ));
        TimeSpan startedCpu = process.TotalProcessorTime;
        long started = Stopwatch.GetTimestamp();
        for (int key = 0; key < count; key++)
        {
            await Call("insert", table, Term.Tuple(Term.A("row"), Term.I(key), Term.I(key)));
        }

        for (int key = 0; key < count; key += 3)
        {
            await Call("insert", table, Term.Tuple(Term.A("row"), Term.I(key), Term.I(-key)));
            await Call("update_counter", table, Term.I(key), Term.I(1));
        }

        double elapsed = Stopwatch.GetElapsedTime(started).TotalSeconds;
        double cpu = (process.TotalProcessorTime - startedCpu).TotalSeconds;
        await Call("insert", table, Term.Tuple(Term.A("float"), new FloatTerm(1.0), Term.I(7)));
        Term first = await Call("lookup", table, Term.I(0));
        Term integer = await Call("lookup", table, Term.I(1));
        Term floating = await Call("lookup", table, new FloatTerm(1.0));
        Term missing = await Call("lookup", table, Term.I(-1));
        Term entries = await Call("info", table, Term.A("size"));
        if (!first.Equals(Term.List(Term.Tuple(Term.A("row"), Term.I(0), Term.I(1)))) ||
            !integer.Equals(Term.List(Term.Tuple(Term.A("row"), Term.I(1), Term.I(1)))) ||
            !floating.Equals(Term.List(Term.Tuple(Term.A("float"), new FloatTerm(1.0), Term.I(7)))) ||
            !missing.Equals(Nil.Value) || !entries.Equals(Term.I(count + 1)))
        {
            throw new InvalidOperationException("ETS benchmark values differ.");
        }

        await Call("delete", table);
        Console.WriteLine(JsonSerializer.Serialize(new { Count = count, Elapsed = elapsed, Cpu = cpu, Rows = count + 1 }));
    }

    return Term.A("ok");
});
Term exit = await actor.Completion;
if (!exit.Equals(Term.A("normal")))
{
    Console.Error.WriteLine(exit);

    return 1;
}

return 0;
