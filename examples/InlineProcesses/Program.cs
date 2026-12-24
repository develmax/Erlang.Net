// erlang: mixed
using Erlang;

await using var runtime = new ProcessRuntime();
if (args is ["verify"])
{
    await DebugChecks.Verify(runtime);
    await CaptureChecks.Verify(runtime);
}

string prefix = "Hello";
var printed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var worker = runtime.Spawn(async context =>
{
    _ = erl(context) {
        receive
            {hello, Name} -> io:format("~s ~s~n", [@prefix, Name])
        end
    };

    printed.SetResult();

    return erl(context) {
        receive
            {stop} -> ok
        end
    };
});
runtime.Send(worker, ("hello", "World"));
await printed.Task.WaitAsync(TimeSpan.FromSeconds(5));
runtime.Send(worker, "stop");
var reason = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(5));
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
    throw new InvalidOperationException(reason.ToString());
