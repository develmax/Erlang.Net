using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var beam = BeamModule.Prepare(File.ReadAllBytes("artifacts/roots-2735/live_roots.beam"));
foreach (string queue in new[]{"on_heap","off_heap"})
foreach (int n in new[]{17,9001})
{
    var worker = runtime.Spawn(async c =>
    {
        var result = await beam.Invoke(c,"run",Term.I(n),Term.A(queue));
        Console.WriteLine($"{queue} {result}".Replace(", ",","));
        return Term.A("ok");
    });
    var reason = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(8));
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
}
