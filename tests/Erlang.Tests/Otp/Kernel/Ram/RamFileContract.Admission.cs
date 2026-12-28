using System.Reflection;

namespace Erlang.Tests;

internal sealed partial class RamFileContract
{
    private const string Ports = "Ports";
    private const string Predicate = "IsSelectedRamFile";
    private const string Spawn = "spawn";
    private const string SpawnFile = "spawn_executable";
    private const string Program = "ram_file_drv";
    private const string Suffix = "ram_file_drv extra";
    private const string Prefix = "other_ram_file_drv";
    private const string Case = "RAM_FILE_DRV";
    private const string Driver = "spawn_driver";

    internal static void Admission(ProcessRuntime runtime, bool enabled)
    {
        // Evaluate the actual internal selection predicate. None of the
        // negative inputs may be sent to a native or external frontend.
        const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Instance;
        var ports = runtime.GetType().GetProperty(Ports, members)!.GetValue(runtime)!;
        var choose = ports.GetType().GetMethod(Predicate, members)!.CreateDelegate<Func<Term, bool>>(ports);
        var name = Term.String(Program);
        Require(choose(Term.Tuple(Term.A(Spawn), name)) == enabled);
        Require(!choose(Term.Tuple(Term.A(SpawnFile), name)));
        Require(!choose(Term.Tuple(Term.A(Driver), name)));
        Require(!choose(Term.Tuple(Term.A(Spawn), Term.String(Suffix))));
        Require(!choose(Term.Tuple(Term.A(Spawn), Term.String(Prefix))));
        Require(!choose(Term.Tuple(Term.A(Spawn), Term.String(Case))));
        Require(!choose(Term.Tuple(Term.A(Spawn), Term.A(Program))));
        Require(!choose(Term.Tuple(Term.A(Spawn), Term.List(name))));
        Require(!choose(Term.Tuple(Term.A(Spawn), name, Nil.Value)));
    }
}
