using Erlang;

await using var runtime = new ProcessRuntime();
var timeout = TimeSpan.FromSeconds(5);
var inputs = new List<int> { 2, 4, 6 };
var worker = runtime.Spawn(async context =>
{
    var count = erl(context) { length(@inputs) };
    Console.WriteLine(count);

    return count;
});
var reason = await worker.Completion.WaitAsync(timeout);
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
    throw new InvalidOperationException(reason.ToString());
