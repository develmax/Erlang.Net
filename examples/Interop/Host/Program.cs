using Erlang;
using Erlang.Generated;
using static Erlang.Term;

await using var runtime = new ProcessRuntime(maximumActorConcurrency: 1);
var modules = runtime.Modules;
ErlangModule_worker.Register(modules);
ErlangModule_query.Register(modules);
ErlangModule_routing_policy.Register(modules);
using var shutdown = new CancellationTokenSource();
var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
modules.Register(
    "trusted",
    "double",
    1,
    (_, values) => Adapter.Call(values[0], entered, shutdown.Token)
);
modules.Register(
    "demo",
    "answer",
    0,
    (_, _) => ValueTask.FromResult<Term>(I(42))
);
var limit = TimeSpan.FromSeconds(10);
var counter = Start();
runtime.Send(counter.Pid, Tuple(A(Protocol.Add), I(3)));
await Check(Ask(counter, "read"), I(3));
await Check(Ask(counter, "unknown"), A(Protocol.Timeout));
await Check(Quote(Protocol.Quote), Tuple(I(42), I(7)));
await Check(Quote(Protocol.Cancel), Tuple(A(Protocol.Cancelled), I(7)));
await Check(Call("demo", "answer"), I(42));
await Check(Call("worker", "service", I(21)), I(42));
await Check(Call("worker", "service", A(Protocol.Bad)), A(Protocol.Badarg));
await Check(Call("worker", "service", I(int.MaxValue)), A(Protocol.Overflow));
await Check(Call("worker", "service", I(long.MaxValue)), A(Protocol.Badarg));
var pending = Call("worker", "service", I(0));
try
{
    await entered.Task.WaitAsync(limit);
    await Check(Ask(counter, "read"), I(3));
}
finally
{
    shutdown.Cancel();
}
await Check(pending, A(Protocol.Cancelled));
await Stop(counter);

var first = Start();
await Check(Ask(first, "ping"), I(1));
runtime.Send(first.Pid, A(Protocol.Crash));
if ((await first.Completion.WaitAsync(limit)).Equals(A(Protocol.Normal)))
    throw new InvalidOperationException();
var second = Start();
if (first.Pid.Equals(second.Pid))
    throw new InvalidOperationException();
await Check(Ask(second, "ping"), I(1));
await Stop(second);

var chat = new BitString("chat"u8);
await Check(Call(
    "routing_policy",
    "route",
    chat,
    I(4096)
), Tuple(A(Protocol.Ok), Tuple(new BitString("interactive"u8), I(65536))));
await Check(Call(
    "routing_policy",
    "route",
    chat,
    I(65537)
), Tuple(A(Protocol.Error), A(Protocol.TooLarge)));
await Check(Call(
    "routing_policy",
    "route",
    chat,
    I(-1)
), Tuple(A(Protocol.Error), A(Protocol.UnsupportedInput)));
Console.WriteLine("PASS host, bridge, restart, selective receive, routes");

await Measurements.Run(list => Call("query", "run", list), args.Length == 0 ? 154 : int.Parse(args[0]));

Task<Term> Quote(string action) => Call(
    "worker",
    "select_quote",
    I(5),
    A(action)
);

ProcessHandle Start() => runtime.Spawn(async ctx => await modules.Call(
    ctx,
    "worker",
    "loop",
    I(0)
));

async Task Stop(ProcessHandle handle)
{
    runtime.Send(handle.Pid, A(Protocol.Stop));
    await Check(handle.Completion, A(Protocol.Normal));
}

Task<Term> Ask(ProcessHandle handle, string action) => Call(
    "worker",
    "ask",
    handle.Pid,
    A(action)
);

async Task<Term> Call(string module, string function, params Term[] args)
{
    var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
    var process = runtime.Spawn(async ctx =>
    {
        result.SetResult(await modules.Call(
            ctx,
            module,
            function,
            args
        ));

        return Nil.Value;
    });
    await Check(process.Completion, A(Protocol.Normal));

    return await result.Task.WaitAsync(limit);
}

async Task Check(Task<Term> task, Term expected)
{
    var actual = await task.WaitAsync(limit);
    if (!actual.Equals(expected))
        throw new InvalidOperationException($"{expected} != {actual}");
}
