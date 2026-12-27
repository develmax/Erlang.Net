using Erlang.Otp;

namespace Erlang.Tests;

internal static class ProcLibOptionStackChecks
{
    internal static async Task Run()
    {
        const string image = "src/Otp/Original/Foundation/Erlang.Otp.Erts.Beam/Otp/ebin/erlang.beam";
        const string cases = "tests/Erlang.Tests/Resources/ProcLibOptions/options.etf";
        var options = new ProcessRuntimeOptions { NativeMetadataImage = new RuntimeNativeMetadataImage(File.ReadAllBytes(image)) };
        await using var runtime = new ProcessRuntime(options);
        OtpModules.Register(runtime.Modules);
        var bytes = File.ReadAllBytes(cases);
        var capture = runtime.ImportExternalTerm(bytes);
        if (capture.Used != bytes.Length) throw new InvalidDataException(cases);
        int checkedRows = 0;
        var errors = new List<string>();
        var actor = runtime.Spawn(async context =>
        {
            await runtime.Modules.Call(
                context,
                "erlang",
                "register",
                Term.A("otp_option_parent"),
                context.Self
            );
            foreach (var item in Cons.Items(capture.Term))
            {
                var row = Cons.Items(item).ToArray();
                var function = ((Atom)row[0]).Name;
                var arguments = Cons.Items(row[1]).ToArray();
                try
                {
                    await runtime.Modules.Call(
                        context,
                        "proc_lib",
                        function,
                        arguments
                    );
                    errors.Add($"Unexpected success for {function} {row[1]}");
                }
                catch (ErlangException error)
                {
                    if (error.ExceptionClass != "error" || !error.Reason.Equals(Term.A("badarg"))
                        || !row[2].Equals(error.StackTraceTerm))
                        errors.Add($"{function} {row[1]} expected {row[2]}, got {error.Reason} {error.StackTraceTerm}");
                }
                checkedRows++;
            }

            return Nil.Value;
        });
        var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(30));
        if (checkedRows != 40 || !reason.Equals(Term.A("normal")) || errors.Count != 0)
            throw new InvalidOperationException($"proc_lib exit={reason}, rows={checkedRows}, failures={errors.Count}\n"
                + string.Join(Environment.NewLine, errors));
    }
}
