using Erlang;

await using var runtime = new ProcessRuntime();
var timeout = TimeSpan.FromSeconds(5);
var printed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var worker = runtime.Spawn(async erlangProcess =>
{
    while (true)
    {
        var result = receive
            {hello, Name} -> io:format("Hello ~s~n", [Name]);
            {stop} -> stop
        end.
        if (result.Equals(GreetingProtocol.Stop))
            return Term.A(IoResultAtoms.Ok);

        printed.TrySetResult();
    }
});
runtime.Send(worker.Pid, Term.Tuple(GreetingProtocol.Hello, Term.String("World")));
await printed.Task.WaitAsync(timeout);
runtime.Send(worker.Pid, Term.Tuple(GreetingProtocol.Stop));
var reason = await worker.Completion.WaitAsync(timeout);
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
    throw new InvalidOperationException(reason.ToString());
