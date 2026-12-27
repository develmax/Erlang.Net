using Erlang;

namespace HybridBasics;

internal static class OneMessage
{
    public static ProcessHandle Start(ProcessRuntime runtime)
    {
        var process = runtime.Spawn(async erlangProcess =>
        {
            var result = receive
                {square, Number} -> Number * Number
            end.
            Console.WriteLine(result);

            return result;
        });

        runtime.Send(process.Pid, Term.Tuple(Term.A(Demo.Square), Term.I(7)));

        return process;
    }
}
