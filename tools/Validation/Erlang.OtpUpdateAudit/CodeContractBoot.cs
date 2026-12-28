using System.Text;
using Erlang;

internal sealed class CodeContractBoot : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("otp-code-contract-");

    internal async Task Start(ProcessRuntime engine)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        root.CreateSubdirectory("lib");
        string boot = Path.Combine(root.FullName, "audit");
        var setup = engine.Spawn(async caller =>
        {
            await engine.Modules.Call(caller, "prim_file", "on_load");

            return Nil.Value;
        });
        var exit = await setup.Completion.WaitAsync(stop.Token);
        if (!exit.Equals(Term.A("normal"))) throw new InvalidOperationException(exit.ToString());

        Term path = Term.String(root.FullName);
        Term script = Term.Tuple(
            Term.A("script"),
            Term.Tuple(Term.String("audit"), Term.String("1")),
            Term.List(
                Term.Tuple(Term.A("preLoaded"), Nil.Value),
                Term.Tuple(Term.A("path"), Term.List(path)),
                Term.Tuple(Term.A("kernel_load_completed")),
                Term.Tuple(Term.A("apply"), Term.Tuple(Term.A("erl_prim_loader"), Term.A("set_path"), Term.List(Nil.Value))),
                Term.Tuple(
                    Term.A("kernelProcess"),
                    Term.A("code_server"),
                    Term.Tuple(
                    Term.A("code_server"), Term.A("start_link"), Term.List(Term.List(path, Term.A("interactive"))))
                ),
                Term.Tuple(Term.A("progress"), Term.A("started"))
            )
        );
        File.WriteAllBytes(boot + ".boot", ExternalTermFormat.Encode(script));
        string[] arguments = ["-root", root.FullName, "-bindir", root.FullName, "-boot", boot, "-mode", "interactive"];
        await engine.StartOtpBootAsync(arguments.Select(value => new BitString(Encoding.UTF8.GetBytes(value))), stop.Token);
    }

    public void Dispose()
    {
        File.Delete(Path.Combine(root.FullName, "audit.boot"));
        var lib = new DirectoryInfo(Path.Combine(root.FullName, "lib"));
        if (lib.Exists) lib.Delete();
        root.Delete();
    }
}
