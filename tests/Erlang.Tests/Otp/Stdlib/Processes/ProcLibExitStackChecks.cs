using Erlang.Otp;

namespace Erlang.Tests;

internal static class ProcLibExitStackChecks
{
    internal static async Task Run()
    {
        const string cases = "tests/Erlang.Tests/Resources/ProcLibLifecycle/crash.etf";
        await using var runtime = new ProcessRuntime(1);
        OtpModules.Register(runtime.Modules);
        var bytes = File.ReadAllBytes(cases);
        var capture = runtime.ImportExternalTerm(bytes);
        if (capture.Used != bytes.Length) throw new InvalidDataException(cases);
        var deadline = TimeSpan.FromSeconds(10);
        var errors = new List<string>();
        int checkedRows = 0;
        var observer = runtime.Spawn(async context =>
        {
            foreach (var item in Cons.Items(capture.Term))
            {
                var row = Cons.Items(item).ToArray();
                var function = ((Atom)row[0]).Name;
                var arguments = Cons.Items(row[1]).ToArray();
                var (child, reference) = runtime.SpawnMonitor(context,
                    actor => runtime.Modules.Call(
                        actor,
                        "proc_lib",
                        function,
                        arguments
                    ));
                if (function == "hibernate") runtime.Send(child.Pid, Term.A("wake"));
                var expected = Term.Tuple(
                    Term.A("DOWN"),
                    reference,
                    Term.A("process"),
                    child.Pid,
                    row[2]
                );
                var down = await context.ReceiveAsync(message => message, deadline);
                var reason = await child.Completion.WaitAsync(deadline);
                if (!expected.Equals(down) || !row[2].Equals(reason))
                    errors.Add($"{function} {row[1]} expected {expected}, got {down}, exit {reason}");
                checkedRows++;
            }

            return Nil.Value;
        });
        var result = await observer.Completion.WaitAsync(TimeSpan.FromSeconds(45));
        if (checkedRows != 28 || !result.Equals(Term.A("normal")) || errors.Count != 0)
            throw new InvalidOperationException($"proc_lib observer={result}, rows={checkedRows}, failures={errors.Count}\n"
                + string.Join(Environment.NewLine, errors));
    }
}
