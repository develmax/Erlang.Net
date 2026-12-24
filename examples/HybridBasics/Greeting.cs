using Erlang;

namespace HybridBasics;

internal static class Greeting
{
    public static async Task<ProcessHandle> StartAsync(ProcessRuntime runtime)
    {
        var printed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = runtime.Spawn(async erlangProcess =>
        {
            while (true)
            {
                var result = receive
                    {hello, Name} -> io:format("Hello ~s~n", [Name]);
                    {stop} -> stop
                end.
                if (result.Equals(Term.A(Demo.Stop)))
                {
                    return Term.A(IoResultAtoms.Ok);
                }

                printed.TrySetResult();
            }
        });

        runtime.Send(process.Pid, Term.Tuple(Term.A(Demo.Hello), Term.String("World")));
        await printed.Task.WaitAsync(Demo.Timeout);
        runtime.Send(process.Pid, Term.Tuple(Term.A(Demo.Stop)));

        return process;
    }
}
