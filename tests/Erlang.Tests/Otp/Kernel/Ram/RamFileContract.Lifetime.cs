using System.Security.Cryptography;
using static Erlang.Tests.RamFileContractNames;

namespace Erlang.Tests;

internal sealed partial class RamFileContract
{
    internal const string LifecycleFixture = "ram_file_lifetime.etf";
    private const string LifecycleDigest = "1DC9A3D1FA8B99A913E620C3825A44CFCECB9F9B1C191A9A09F5C27C70DD421C";
    private const string Normal = "normal";
    private const string Kill = "kill";
    private const string Transfer = "transfer";
    private const string Read = "read";
    private const string Write = "write";
    private const string Binary = "binary";
    private const string Close = "close";
    private const string GetFile = "get_file";
    private const string Connect = "port_connect";
    private const string Ready = "ready";
    private const string Done = "done";
    private const string Down = "DOWN";
    private const string DriverName = "name";
    private const string External = "os_pid";
    private const string Trap = "trap";
    private const string Unrelated = "unrelated";
    private const string Exit = "EXIT";
    private const string Kept = "kept";
    private const string False = "false";
    private const string Send = "send";
    private const int ProtocolCases = 12;
    private const string Payload = "abc";
    private const string Replacement = "X";

    private static Atom Bool(bool result) => Term.A(result ? Enabled : False);

    internal static async Task<byte[]> Lifetime(byte[] fixture, byte[]? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == LifecycleDigest);
        var rows = new List<Term>();
        Term protocol = Cons.Items(ExternalTermFormat.Decode(fixture)).Last();
        await Run(
            image,
            vm => OsContract.Exercise(
                vm,
                async caller =>
        {
            _ = await vm.Modules.Call(
                caller,
                Runtime,
                Flag,
                Term.A(TrapExit),
                Term.A(Enabled)
            );
            foreach (string mode in new[] { Normal, Kill, Transfer })
                rows.Add(await Owner(caller, mode));
            rows.Add(await Trapping(caller));
            rows.Add(await Retry(caller));
            rows.Add(await Protocol(caller, protocol));
        }
            )
        );
        byte[] result = ExternalTermFormat.Encode(Cons.From(rows));
        if (!fixture.AsSpan().SequenceEqual(result)) throw new InvalidDataException($"{Failure} {Cons.From(rows)}");

        return result;
    }

    private static async Task<Term> Owner(ProcessContext caller, string mode)
    {
        var vm = caller.Runtime;
        var recipient = caller.Self;
        var (owner, monitor) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            var opened = await vm.Modules.Call(
                child,
                Module,
                Open,
                Term.String(Payload),
                Term.List(Term.A(Read), Term.A(Write), Term.A(Binary))
            );
            if (opened is not TupleTerm
                {
                    Items: [Atom { Name: Ok }, TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: Module }, PortTerm port] } device]
                })
                throw new InvalidDataException(Failure);
            var initial = await vm.Modules.Call(
                child,
                Runtime,
                PortInfo,
                port,
                Term.A(Connected)
            );
            Require(initial.Equals(Term.Tuple(Term.A(Connected), child.Self)));
            if (mode == Transfer)
            {
                var changed = await vm.Modules.Call(
                    child,
                    Runtime,
                    Connect,
                    port,
                    recipient
                );
                Require(changed is Atom { Name: Enabled });
            }
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                recipient,
                Term.Tuple(Term.A(Ready), device)
            );
            _ = await child.ReceiveAsync(value => value is Atom { Name: Done } ? value : null);

            return Nil.Value;
        }
        );
        var descriptor = (TupleTerm)(await caller.ReceiveAsync(value => value switch
        {
            TupleTerm { Items: [Atom { Name: Ready }, TupleTerm file] } => file,
            TupleTerm { Items: [Atom { Name: Down }, var key, _, _, var problem] } when key.Equals(monitor)
                => throw new InvalidDataException($"{Failure} {mode} {problem}"),
            _ => null
        }))!;
        Term handle = descriptor.Items[2];

        ValueTask<Term> Info(params Term[] args) => vm.Modules.Call(
            caller,
            Runtime,
            PortInfo,
            [handle, .. args]
        );

        var connected = await Info(Term.A(Connected));
        Require(connected is TupleTerm { Items: [Atom { Name: Connected }, Pid] });
        var name = await Info(Term.A(DriverName));
        var osPid = await Info(Term.A(External));
        if (mode == Kill)
            vm.Exit(caller, owner.Pid, Term.A(Kill));
        else
            vm.Send(owner.Pid, Term.A(Done));
        Term reason = (await caller.ReceiveAsync(value => value is TupleTerm
        { Items: [Atom { Name: Down }, var key, _, var pid, var result] }
            && key.Equals(monitor) && pid.Equals(owner.Pid) ? result : null))!;

        ValueTask<Term> Invoke(string function, params Term[] args) => vm.Modules.Call(
            caller,
            Module,
            function,
            [descriptor, .. args]
        );

        Term data = Term.List(
            Bool(await Info() is not Atom { Name: Missing }),
            await Invoke(Read, Term.I(1)),
            await Invoke(Write, Term.String(Replacement)),
            await Invoke(GetFile),
            await Invoke(Close),
            await Info(),
            await Drained(caller, handle)
        );

        return Term.Tuple(
            Term.A(mode),
            Bool(((TupleTerm)connected).Items[1].Equals(recipient)),
            name,
            osPid,
            reason,
            data
        );
    }

    private static async Task<Term> Drained(ProcessContext caller, Term port)
    {
        var reply = await caller.ReceiveAsync(
            message => message is TupleTerm { Items: [Atom { Name: Exit }, var sender, _] } && sender.Equals(port) ? message : null,
            TimeSpan.Zero
        );

        return Bool(reply is null);
    }

    private static async Task<Term> Trapping(ProcessContext caller)
    {
        var vm = caller.Runtime;
        var opened = await vm.Modules.Call(
            caller,
            Module,
            Open,
            new BitString(Array.Empty<byte>()),
            Nil.Value
        );
        var file = (TupleTerm)((TupleTerm)opened).Items[1];
        var unrelated = Term.A(Unrelated);
        var retained = Term.Tuple(Term.A(Exit), unrelated, Term.A(Kept));
        vm.Send(caller.Self, unrelated);
        vm.Send(caller.Self, retained);
        Require(await vm.Modules.Call(
            caller,
            Module,
            Close,
            file
        ) is Atom { Name: Ok });
        Term first = await Drained(caller, file.Items[2]);
        Require(await vm.Modules.Call(
            caller,
            Module,
            Close,
            file
        ) is Atom { Name: Ok });
        Term second = await Drained(caller, file.Items[2]);

        async Task<Term> Remains(Term value)
            => Bool(await caller.ReceiveAsync(message => message.Equals(value) ? message : null, TimeSpan.Zero) is not null);

        return Term.Tuple(
            Term.A(Trap),
            first,
            second,
            await Remains(unrelated),
            await Remains(retained)
        );
    }
}
