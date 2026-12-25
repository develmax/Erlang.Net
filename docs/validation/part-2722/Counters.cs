using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var rows = new List<Term>();
var filter = new FunctionTerm(2, (_, args) =>
{
    if (args[0] is MapTerm map && map.TryGet(Term.A("msg"), out var msg)
        && msg is TupleTerm { Items: [Atom { Name: "report" }, MapTerm body] }
        && body.TryGet(Term.A("report"), out var report) && report is Cons own)
        rows.Add(own.Head);
    return ValueTask.FromResult<Term>(Term.A("stop"));
});
var timeout = TimeSpan.FromSeconds(10);
var parent = runtime.Spawn(c => runtime.Modules.Call(c, "logger", "add_primary_filter",
    Term.A("audit"), Term.Tuple(filter, Term.A("none"))));
if (!(await parent.Completion.WaitAsync(timeout)).Equals(Term.A("normal")))
    throw new InvalidOperationException("Cannot register logger filter");
foreach (int size in new[] { 233, 233, 376, 610, 987 })
{
    var configure = runtime.Spawn(async c =>
    {
        await runtime.Modules.Call(c, "erlang", "system_flag", Term.A("min_heap_size"), Term.I(size));
        return Term.A("normal");
    });
    if (!(await configure.Completion.WaitAsync(timeout)).Equals(Term.A("normal")))
        throw new InvalidOperationException("Cannot configure heap");
    rows.Clear();
    var child = runtime.Spawn(c => runtime.Modules.Call(c, "proc_lib", "init_p",
        parent.Pid, Nil.Value, Term.A("proc_lib"), Term.A("wake_up"),
        Term.List(Term.A("erlang"), Term.A("exit"), Term.List(Term.A("boom")))));
    var reason = await child.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("boom")) || rows.Count != 2)
        throw new InvalidOperationException($"Unexpected {reason}, {rows.Count} reports");
    Term Field(Term row, string name) => Cons.Items(row).Cast<TupleTerm>()
        .Single(pair => pair.Items[0].Equals(Term.A(name))).Items[1];
    if (!Field(rows[0], "stack_size").Equals(Term.I(32)) || !Field(rows[1], "stack_size").Equals(Term.I(29)))
        throw new InvalidOperationException("Nested stack mismatch");
    Console.WriteLine($"{size} [{{{Field(rows[0],"reductions")},{Field(rows[0],"heap_size")}}},{{{Field(rows[1],"reductions")},{Field(rows[1],"heap_size")}}}]");
}
