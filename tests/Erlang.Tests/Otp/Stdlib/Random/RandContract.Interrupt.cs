using System.Security.Cryptography;
using static Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal sealed partial class RandContract
{
    internal const string InterruptFixture = "rand_interrupt.etf";
    private const string InterruptHash = "6FED632284D47EDC24AF0CA472B45EC3730CA676A1B4C1981D07F3DD5B5DB11A";
    private const string ProcessInfo = "process_info";
    private const string Reductions = "reductions";
    private const string Kill = "kill";
    private const int InterruptCount = 4;
    private const int Progress = 128;

    internal static async Task<byte[]> Interrupt(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == InterruptHash);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        if (image == null) vm.AssertManagedOnly();
        else Require(vm.LibrarySelection.Modules.Single(item => item.Module == Module).InputSha256 == Images[Module]);
        var rows = new List<Term>();
        await Exercise(
            vm,
            async caller =>
        {
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                var operation = (TupleTerm)row.Items[0];
                var name = ((Atom)operation.Items[0]).Name;
                var args = Cons.Items(operation.Items[1]).ToArray();
                var (worker, reference) = vm.SpawnMonitor(caller, async child => await vm.Modules.Call(
                    child,
                    Module,
                    name,
                    args
                ));
                try
                {
                    while (true)
                    {
                        var info = await vm.Modules.Call(
                            caller,
                            Runtime,
                            ProcessInfo,
                            worker.Pid,
                            Term.A(Reductions)
                        );
                        if (info is not TupleTerm { Items: [Atom { Name: Reductions }, Integer count] })
                            throw new InvalidDataException($"{Failure} {operation} {info}");
                        if (count.Value >= Progress) break;
                        await caller.YieldExecution();
                    }
                    Require(!worker.Completion.IsCompleted);
                }
                finally
                {
                    vm.Exit(caller, worker.Pid, Term.A(Kill));
                }
                var reason = (await caller.ReceiveAsync(value => value is TupleTerm
                { Items: [Atom { Name: Down }, var key, _, Pid child, var exit] }
                        && reference.Equals(key) && worker.Pid.Equals(child) ? exit : null))!;
                Require(row.Items[1].Equals(reason));
                rows.Add(Term.Tuple(operation, reason));
            }
        }
        );
        var output = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == InterruptCount && fixture.AsSpan().SequenceEqual(output));
        if (image == null) vm.AssertManagedOnly();

        return output;
    }
}
