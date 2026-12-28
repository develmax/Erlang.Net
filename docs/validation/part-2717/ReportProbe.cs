using Erlang;
using Erlang.Otp;
using System.Text.Json;

await using var runtime = new ProcessRuntime(1);
OtpModules.Register(runtime.Modules);
Term[] Read(string path) => Cons.Items(runtime.ImportExternalTerm(File.ReadAllBytes(path)).Term).ToArray();
var cases = Read(args[0]);
var reports = Read(args[1]);
var events = new List<Term>();
var filter = new FunctionTerm(2, (_, values) =>
{
    if (values[0] is MapTerm map && map.TryGet(Term.A("msg"), out var msg)
        && msg is TupleTerm { Items: [Atom { Name: "report" }, MapTerm body] }
        && body.TryGet(Term.A("report"), out var report) && report is Cons own)
        events.Add(own.Head);
    return ValueTask.FromResult<Term>(Term.A("stop"));
});
var setup = runtime.Spawn(c => runtime.Modules.Call(c, "logger", "add_primary_filter",
    Term.A("audit"), Term.Tuple(filter, Term.A("none"))));
if (!(await setup.Completion).Equals(Term.A("normal"))) throw new InvalidOperationException("filter failed");
var results = new List<object>();
if (cases.Length != reports.Length) throw new InvalidDataException();
for (int i = 0; i < cases.Length; i++)
{
    events.Clear();
    var row = Cons.Items(cases[i]).ToArray();
    var function = ((Atom)row[0]).Name;
    var arguments = Cons.Items(row[1]).ToArray();
    var actor = runtime.Spawn(c => runtime.Modules.Call(c, "proc_lib", function, arguments));
    if (function == "hibernate") runtime.Send(actor.Pid, Term.A("wake"));
    var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    var got = events.Count == 0 ? (Term)Nil.Value : events.Single();
    var expected = Cons.Items(reports[i]).Cast<TupleTerm>().ToArray();
    var actual = Cons.Items(got).Cast<TupleTerm>().ToArray();
    var fields = new List<object>();
    foreach (var pair in expected)
    {
        var key = ((Atom)pair.Items[0]).Name;
        var observed = actual.SingleOrDefault(x => x.Items[0].Equals(pair.Items[0]))?.Items[1];
        bool equal = key == "pid" ? actor.Pid.Equals(observed) : pair.Items[1].Equals(observed);
        fields.Add(new { key, equal, original = pair.Items[1].ToString(), managed = observed?.ToString() });
    }
    bool layout = expected.Select(x => x.Items[0]).SequenceEqual(actual.Select(x => x.Items[0]));
    results.Add(new { function, exitMatches = reason.Equals(row[2]), layout, fields });
}
File.WriteAllText(args[2],JsonSerializer.Serialize(results,new JsonSerializerOptions { WriteIndented = true }));
