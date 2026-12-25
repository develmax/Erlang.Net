using Erlang;

await using var runtime = new ProcessRuntime();
var timeout = TimeSpan.FromSeconds(5);
var worker = runtime.Spawn(async erlangProcess =>
{
    var answer = begin 40 + 2 end.
    Console.WriteLine(answer);

    return answer;
});
var reason = await worker.Completion.WaitAsync(timeout);
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
    throw new InvalidOperationException(reason.ToString());
