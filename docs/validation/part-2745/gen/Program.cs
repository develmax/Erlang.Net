using System.Runtime.ExceptionServices;
using Erlang;
using static Erlang.Term;

bool beam = args.Length > 1 && args[1] != "managed";
bool mixed = args.Length == 3;
bool strict = !beam && !mixed;
var choices = new List<RuntimeModuleSelection>();
string[] dependencies = ["erlang", "lists", "maps", "erts_internal", "sys", "gen_server", "proc_lib", "gen"];
string[] observers = ["gen_sys_observer391", "gen_sys_server391", "gen_status_callback391", "gen_status_legacy391", "gen_server_SUITE"];
if (mixed)
{
    dependencies = [.. dependencies, .. observers];
}
foreach (var module in dependencies)
{
    bool observer = observers.Contains(module);
    choices.Add(observer || beam && module is "gen" or "proc_lib"
        ? RuntimeModuleSelection.BeamWithRegistryImports(module, File.ReadAllBytes(Path.Combine(args[observer ? 2 : 1], module + ".beam")), dependencies)
        : RuntimeModuleSelection.Managed(module));
}
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(choices),
    new RuntimeLibraryStartupOptions { ManagedOnly = strict },
    CancellationToken.None
);
var input = (TupleTerm)vm.ImportExternalTerm(File.ReadAllBytes(args[0])).Term;
var exports = Cons.Items(input.Items[0]).Cast<TupleTerm>()
    .Select(t => (((Atom)t.Items[0]).Name,(int)((Integer)t.Items[1]).Value)).ToHashSet();
var actualExports = vm.Modules.Exports.Where(mfa => mfa.Item1 == "gen" && mfa.Item2 != "module_info")
    .Select(mfa => (mfa.Item2,mfa.Item3)).ToHashSet();
if (!exports.SetEquals(actualExports) ||
    exports.Any(mfa => (vm.Modules.SourceOwner("gen", mfa.Item1, mfa.Item2) is not null) != beam))
    throw new InvalidOperationException("gen export or backend mismatch");
Console.WriteLine($"gen {(beam ? "BEAM" : "managed")} exports {exports.Count}");
var proc = Cons.Items(input.Items[2]).Cast<TupleTerm>()
    .Select(t => (((Atom)t.Items[0]).Name, (int)((Integer)t.Items[1]).Value)).ToHashSet();
var actualProc = vm.Modules.Exports.Where(mfa => mfa.Item1 == "proc_lib" && mfa.Item2 != "module_info")
    .Select(mfa => (mfa.Item2, mfa.Item3)).ToHashSet();
if (!proc.SetEquals(actualProc) ||
    proc.Any(mfa => (vm.Modules.SourceOwner("proc_lib", mfa.Item1, mfa.Item2) is not null) != beam))
    throw new InvalidOperationException("proc_lib export or backend mismatch");
Console.WriteLine($"proc_lib {(beam ? "BEAM" : "managed")} exports {proc.Count}");
int count = 0;
int failed = 0;
Exception? problem = null;
var worker = vm.Spawn(async c =>
{
    try
    {
        foreach (var row in Cons.Items(input.Items[1]).Cast<TupleTerm>())
        {
            var function = ((Atom)row.Items[0]).Name;
            var arguments = Cons.Items(row.Items[1]).ToArray();
            Term actual;
            try
            {
                actual = Tuple(A("return"), await vm.Modules.Call(c, "gen", function, arguments));
            }
            catch (ErlangException error)
            {
                var trace = Cons.From(Cons.Items(error.StackTraceTerm).Where(frame =>
                    frame is TupleTerm { Items: [Atom { Name: "gen" },_,_,_] }));
                actual = Tuple(A(error.ExceptionClass), error.Reason, trace);
            }
            var expected = row.Items[2];
            count++;
            if (!expected.Equals(actual))
            {
                failed++;
                Console.WriteLine($"Mismatch {count} {function} {row.Items[1]}\nOTP {expected}\nNET {actual}");
            }
        }
        if (mixed)
        {
            var reference = (TupleTerm)vm.ImportExternalTerm(File.ReadAllBytes(Path.Combine(args[2], "observer.etf"))).Term;
            var stacks = await vm.Modules.Call(c, observers[0], "run_stacks", A("all"));
            var wanted = Cons.Items(reference.Items[0]).Cast<TupleTerm>().ToArray();
            var got = Cons.Items(stacks).Cast<TupleTerm>().ToArray();
            if (wanted.Length != 5 || got.Length != wanted.Length)
                throw new InvalidOperationException("Depth coverage");
            foreach (var (profile, result) in wanted.Zip(got))
            {
                if (!profile.Items[0].Equals(result.Items[0]))
                    throw new InvalidOperationException("Depth mismatch");
                var left = Cons.Items(profile.Items[1]).Cast<TupleTerm>().ToArray();
                var right = Cons.Items(result.Items[1]).Cast<TupleTerm>().ToArray();
                if (left.Length != 72 || right.Length != left.Length)
                    throw new InvalidOperationException("Effect row coverage");
                foreach (var (original, probe) in left.Zip(right))
                {
                    count++;
                    if (!original.Equals(probe))
                    {
                        failed++;
                        Console.WriteLine($"Effect mismatch {profile.Items[0]} {original.Items[0]}\nOTP {original}\nNET {probe}");
                    }
                }
            }
            var upstream = await vm.Modules.Call(c, "gen_server_SUITE", "reply_by_alias_with_payload", Nil.Value);
            if (!upstream.Equals(reference.Items[1]) || !upstream.Equals(A("ok")))
                throw new InvalidOperationException("Upstream alias reply");
            count++;
        }
    }
    catch (Exception ex)
    {
        problem = ex;
    }

    return Nil.Value;
});
var reason = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(45));
if (problem is not null)
    ExceptionDispatchInfo.Capture(problem).Throw();
if (!reason.Equals(A("normal")))
    throw new InvalidOperationException(reason.ToString());
if (strict)
{
    vm.AssertManagedOnly();
    if (typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp."))
        || Directory.EnumerateFiles(AppContext.BaseDirectory,"*.beam", SearchOption.AllDirectories).Any()
        || File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll"))
        || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Erlang.Runtime.Beam"))
        throw new InvalidOperationException("Unexpected original dependency");
}
Console.WriteLine($"matched {count - failed}/{count}");
return failed == 0 ? 0 : 1;
