using Erlang;
using Erlang.Compiler;
using Erlang.Differential;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

const string module = "nif_error_probe";
var release = Path.GetFullPath(args.Single());
foreach (var assembly in new[] { typeof(Execution).Assembly, typeof(ProcessRuntime).Assembly,
                                typeof(Parser).Assembly, typeof(GeneratedModuleCompiler).Assembly })
{
    if (!string.Equals(Path.GetDirectoryName(assembly.Location), release, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"Wrong assembly path {assembly.Location}");
}

string source = File.ReadAllText(module + ".erl");
Term[] rows = Cons.Items(ExternalTermFormat.Decode(File.ReadAllBytes("oracle.etf"))).ToArray();
if (rows.Length != 41 || Directory.Exists("nif_missing"))
    throw new InvalidOperationException("Unexpected oracle or probe directory");
bool mismatch = false;
foreach (var backend in new[] { "AST", "generated", "BEAM" })
{
    await using var runtime = new ProcessRuntime(2);
    using var artifact = backend == "generated" ? GeneratedModuleCompiler.Compile(source) : null;
    if (backend == "BEAM")
    {
        var prepared = runtime.Modules.PrepareBeam(File.ReadAllBytes(module + ".beam"), new BeamDependencySelection([module]));
        if (runtime.Modules.PublishPreparedBeam(prepared).Status != BeamPublicationStatus.Published)
            throw new InvalidOperationException("Publication failed");
    }
    else
    {
        (artifact?.Definition ?? new Parser(source).ParseModule()).Register(runtime.Modules);
    }

    var results = new List<Term>();
    Exception? failure = null;
    int count = 0;
    var process = runtime.Spawn(async context =>
    {
        try
        {
            foreach (var row in rows.Cast<TupleTerm>())
            {
                var name = ((Atom)row.Items[0]).Name;
                var route = ((Atom)row.Items[1]).Name;
                Term path = row.Items[2], info = row.Items[3], expected = row.Items[4];
                Term[] inputs = route is "apply_dynamic" or "non_tail"
                    ? [Term.A("erlang"), Term.A("load_nif"), path, info]
                    : route == "variadic" ? [Term.List(path, info)] : [path, info];
                Term actual;
                try
                {
                    actual = await runtime.Modules.Call(
                        context,
                        module,
                        route,
                        inputs
                    );
                }
                catch (ErlangException error) when (error.StackTraceTerm is Cons stack)
                {
                    actual = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, stack.Head);
                }
                results.Add(Term.Tuple(
                    row.Items[0],
                    row.Items[1],
                    path,
                    info,
                    actual
                ));
                if (expected.Equals(actual))
                    count++;
                else
                {
                    mismatch = true;
                    Console.WriteLine($"{backend} {name} {route} expected {Clip(expected)} actual {Clip(actual)}");
                }
            }
            File.WriteAllBytes(backend + ".etf", ExternalTermFormat.Encode(Cons.From(results)));
        }
        catch (Exception error)
        {
            failure = error;
        }
        return Term.A("ok");
    });
    var status = await process.Completion.WaitAsync(TimeSpan.FromSeconds(60));
    if (failure != null)
        ExceptionDispatchInfo.Capture(failure).Throw();
    if (!status.Equals(Term.A("normal")) || results.Count != rows.Length)
        throw new InvalidOperationException($"Unexpected process exit {status}");
    Console.WriteLine($"{backend} {count}/{rows.Length}, ETF SHA-256 {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(backend + ".etf")))}");
}

return mismatch ? 1 : 0;

static string Clip(Term value)
{
    var text = value.ToString()!;

    return text.Length <= 155 ? text : text[..75] + "..." + text[^75..];
}
