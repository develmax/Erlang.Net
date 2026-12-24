using Erlang;

namespace HybridBasics;

internal static class Expression
{
    public static ProcessHandle Start(ProcessRuntime runtime)
    {
        return runtime.Spawn(async erlangProcess =>
        {
            var answer = begin 40 + 2 end.
            Console.WriteLine(answer);

            return answer;
        });
    }
}
