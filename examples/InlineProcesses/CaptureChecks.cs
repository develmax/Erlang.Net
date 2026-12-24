// erlang: mixed
using Erlang;

internal static class CaptureChecks
{
    internal static async Task Verify(ProcessRuntime runtime)
    {
        var inputs = new List<int> { 1, 2, 3 };
        var check = runtime.Spawn(async erlangProcess =>
        {
            var value = erl { lists:sum(@inputs) };
            if (value != 6)
                throw new InvalidOperationException(value.ToString());
            var count = erl(erlangProcess) { length(@inputs) };
            if (!count.Equals(Term.I(3)))
                throw new InvalidOperationException(count.ToString());
            var pid = erl { self() };

            return pid;
        });
        var exit = await check.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        if (!exit.Equals(Term.A(ProcessExitReasons.Normal)))
            throw new InvalidOperationException(exit.ToString());
    }
}
