using System.Security.Cryptography;
using static Erlang.Tests.DelayedFileNames;

namespace Erlang.Tests;

internal sealed partial class DelayedFileContract
{
    internal const string LifecycleFixture = "delayed_file_lifetime.etf";
    private const string LifecycleDigest = "BDEA6356241601F137FC0743D507C836255C3A1B9C82910320836F6B176AE07B";
    private const int Episodes = 9;
    private const string Large = "large";
    private const string LargeClose = "large_close";
    private const string Down = "DOWN";
    private const string Collect = "garbage_collect";
    private const string Read = "read";
    private const string Write = "write";
    private const string Binary = "binary";
    private const string Position = "position";
    private const string Current = "cur";
    private const string Send = "send";
    private const string Exit = "exit";
    private const string Kill = "kill";
    private const string External = "external";
    private const string Worker = "worker";
    private const string Problem = "problem";
    private const string Held = "held";
    private const string Ready = "ready";
    private const string Done = "done";
    private const string TryLock = "try_lock";
    private const string Acquired = "acquired";

    internal static async Task<byte[]> Lifetime(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == LifecycleDigest);
        var rows = new List<Term>();
        await Run(
            image,
            async vm =>
        {
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                using var tree = new DelayedFileContract();
                var kind = (Atom)row.Items[0];
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    var result = await tree.Episode(caller, kind.Name);
                    if (!result.Equals(row.Items[1]))
                        throw new InvalidDataException($"{Failure} {kind} expected {row.Items[1]}, got {result}");
                    rows.Add(Term.Tuple(kind, result));
                }
                );
            }
        }
        );
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == Episodes && fixture.AsSpan().SequenceEqual(bytes));

        return bytes;
    }

    private async ValueTask<Term> Episode(ProcessContext caller, string kind)
    {
        var vm = caller.Runtime;
        var parent = caller.Self;
        var (owner, ownerRef) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            bool large = kind is Large or LargeClose;
            var modes = Term.List(
                Term.A(RawKind),
                Term.A(Binary),
                Term.A(Write),
                Term.Tuple(Term.A(Delayed), Term.I(large ? 8192 : 64), Term.I(60000))
            );
            var opened = await vm.Modules.Call(
                child,
                FileApi,
                Open,
                Filename,
                modes
            );
            if (opened is not TupleTerm
                {
                    Items: [Atom { Name: Ok }, TupleTerm
                    {
                        Items: [Atom { Name: Descriptor }, Atom { Name: Module }, MapTerm fields]
                    } fd]
                })
                throw new InvalidDataException($"{Failure} {opened}");

            static BitString Repeat(byte value, int count) => new(Enumerable.Repeat(value, count).ToArray());
            var payload = Term.List(Repeat(97, large ? 3000 : 1), Term.I(98), Repeat(99, large ? 2300 : 1));
            Require(await vm.Modules.Call(
                child,
                FileApi,
                Write,
                fd,
                payload
            ) is Atom { Name: Ok });
            if (kind == Held)
                Require(await vm.Modules.Call(
                    child,
                    PrimBuffer,
                    TryLock,
                    fields.Get(Term.A(BufferKey))
                ) is Atom { Name: Acquired });
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                parent,
                Term.Tuple(Term.A(Ready), fd)
            );
            _ = await child.ReceiveAsync(value => value is Atom { Name: Done } ? value : null);
            if (kind is Close or LargeClose) Require(await vm.Modules.Call(
                child,
                FileApi,
                Close,
                fd
            ) is Atom { Name: Ok });
            if (kind is Problem or Kill) _ = await vm.Modules.Call(
                child,
                Runtime,
                Exit,
                Term.A(kind)
            );

            return Nil.Value;
        }
        );
        var fd = (TupleTerm)(await caller.ReceiveAsync(value => value switch
        {
            TupleTerm { Items: [Atom { Name: Ready }, var device] } => device,
            TupleTerm { Items: [Atom { Name: Down }, var key, _, _, var reason] } when key.Equals(ownerRef)
                => throw new InvalidDataException($"{Failure} {kind} {reason}"),
            _ => null
        }))!;
        var worker = (Pid)((MapTerm)fd.Items[2]).Get(Term.A(PidKey));
        var workerRef = vm.Monitor(caller, worker);
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            Collect,
            owner.Pid
        ) is Atom { Name: True });
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            Collect,
            worker
        ) is Atom { Name: True });
        Require(await vm.Modules.Call(caller, Runtime, Collect) is Atom { Name: True });
        Require(!Exclusive());

        async ValueTask<Term> Probe()
        {
            var snapshot = await vm.Modules.Call(
                caller,
                FileApi,
                ReadFile,
                Filename
            );

            async ValueTask<Term> Try(string function, params Term[] args)
            {
                try
                {
                    return await vm.Modules.Call(
                        caller,
                        FileApi,
                        function,
                        [fd, .. args]
                    );
                }
                catch (ErlangException error)
                {
                    return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
                }
            }

            return Term.Tuple(
                snapshot,
                Term.List(
                    await Try(Write, Nil.Value),
                    await Try(Write, new BitString("x"u8)),
                    await Try(Read, Term.I(1)),
                    await Try(Position, Term.A(Current)),
                    await Try(Close)
                )
            );
        }

        async ValueTask<Term> Reason(ReferenceTerm reference)
            => (await caller.ReceiveAsync(value => value is TupleTerm
            { Items: [Atom { Name: Down }, var key, _, _, var reason] } && key.Equals(reference) ? reason : null))!;

        var before = await Probe();
        if (kind == External) vm.Exit(caller, owner.Pid, Term.A(Kill));
        else
        {
            if (kind == Worker) vm.Exit(caller, worker, Term.A(Kill));
            vm.Send(owner.Pid, Term.A(Done));
        }
        var ownerReason = await Reason(ownerRef);
        var workerReason = await Reason(workerRef);
        var after = await Probe();
        for (int i = 0; i < Attempts && !Exclusive(); i++) await Task.Delay(Interval, caller.Cancellation);
        Require(Exclusive());

        return Term.Tuple(
            before,
            ownerReason,
            workerReason,
            after
        );
    }

    private bool Exclusive()
    {
        try
        {
            using var stream = System.IO.File.Open(
                PathName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
