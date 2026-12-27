using Erlang;
using HybridBasics;

await using var runtime = new ProcessRuntime();
ProcessHandle process = args switch
{
    ["expression"] => Expression.Start(runtime),
    ["message"] => OneMessage.Start(runtime),
    [] or ["greeting"] => await Greeting.StartAsync(runtime),
    _ => throw new ArgumentException(Demo.Usage)
};

Term reason = await process.Completion.WaitAsync(Demo.Timeout);
if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
{
    throw new InvalidOperationException(reason.ToString());
}
