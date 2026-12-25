using Erlang;

await using var runtime = new ProcessRuntime();
var timeout = TimeSpan.FromSeconds(5);
var inputs = new List<int> { 2, 4, 6 };
var worker = runtime.Spawn(async erlangProcess =>
{
    int total = erl { lists:sum(@inputs) };
    Term pid = erl { self() };
    Console.WriteLine($"Sum = {total}, same process = {pid.Equals(erlangProcess.Self)}");

    return pid;
});
var reason = await worker.Completion.WaitAsync(timeout);
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
    throw new InvalidOperationException(reason.ToString());
