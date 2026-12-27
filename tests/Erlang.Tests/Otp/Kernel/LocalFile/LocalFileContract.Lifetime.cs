using System.Security.Cryptography;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    internal const string LifetimeFile = "local_file_lifecycle.etf";
    internal const string LifetimeDigest = "E3EF4A49073FE3C52059FAAA39826F80B4E367B88449795BF0C7C107DD1717E0";
    private const string RawKind = "raw";
    private const string ServerKind = "server";
    private const string Read = "read";
    private const string Binary = "binary";
    private const string Position = "position";
    private const string Current = "cur";
    private const string ReadInfo = "read_file_info";
    private const string Close = "close";
    private const string Normal = "normal";
    private const string Kill = "kill";
    private const string Ready = "ready";
    private const string Send = "send";
    private const string Done = "done";
    private const string Down = "DOWN";
    private const string Collect = "garbage_collect";
    private const int ReleaseAttempts = 200;
    private const int ReleaseInterval = 10;

    internal static async Task<byte[]> Lifetime(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == LifetimeDigest);
        var rows = new List<Term>();
        using var tree = new LocalFileContract();
        string path = Path.Combine(tree.root.FullName, Owner);
        File.WriteAllBytes(path, "abc"u8.ToArray());
        await Run(
            image,
            false,
            async caller =>
        {
            foreach (string kind in new[] { RawKind, ServerKind })
                foreach (string reason in new[] { Normal, Kill })
                {
                    var result = await OwnerEpisode(
                        caller,
                        path,
                        kind,
                        reason
                    );
                    rows.Add(Term.Tuple(Term.A(kind), Term.A(reason), result));
                }
        }
        );
        byte[] output = ExternalTermFormat.Encode(Cons.From(rows));
        if (!output.AsSpan().SequenceEqual(fixture)) throw new InvalidDataException($"{Failure} {Cons.From(rows)}");

        return output;
    }

    private static async Task<Term> OwnerEpisode(
        ProcessContext caller,
        string path,
        string kind,
        string reason
    )
    {
        var vm = caller.Runtime;
        var recipient = caller.Self;
        var (owner, ownerMonitor) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            var modes = kind == RawKind ? Term.List(Term.A(Read), Term.A(RawKind), Term.A(Binary))
                : Term.List(Term.A(Read), Term.A(Binary));
            var opened = await vm.Modules.Call(
                child,
                FileApi,
                Open,
                Term.String(path),
                modes
            );
            if (opened is not TupleTerm { Items: [Atom { Name: Ok }, var device] }) throw new InvalidDataException(Failure);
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
        var file = (await caller.ReceiveAsync(value => value switch
        {
            TupleTerm { Items: [Atom { Name: Ready }, var handle] } => handle,
            TupleTerm { Items: [Atom { Name: Down }, var monitor, _, _, var failure] } when monitor.Equals(ownerMonitor)
                => throw new InvalidDataException($"{Failure} {failure}"),
            _ => null
        }))!;
        Require((file is Pid) == (kind == ServerKind));
        var deviceMonitor = file is Pid pid ? vm.Monitor(caller, pid) : null;
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            Collect,
            owner.Pid
        ) is Atom { Name: True });
        if (file is Pid device)
            Require(await vm.Modules.Call(
                caller,
                Runtime,
                Collect,
                device
            ) is Atom { Name: True });
        Require(await vm.Modules.Call(caller, Runtime, Collect) is Atom { Name: True });
        if (OperatingSystem.IsWindows()) Require(!CanOpenExclusively(path));

        async ValueTask<Term> Call(string function, params Term[] arguments)
        {
            try
            {
                return await vm.Modules.Call(
                    caller,
                    FileApi,
                    function,
                    [file, .. arguments]
                );
            }
            catch (ErlangException error)
            {
                return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
            }
        }

        async ValueTask<Term> State()
        {
            var first = await Call(Read, Term.I(1));
            var position = await Call(Position, Term.A(Current));
            var info = await Call(ReadInfo);
            if (info is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm fields] })
                info = Term.Tuple(Term.A(Ok), fields.Items[1]);

            return Term.Tuple(first, position, info);
        }

        async ValueTask<Term> ExitReason(ReferenceTerm reference)
            => (await caller.ReceiveAsync(value =>
                value is TupleTerm { Items: [Atom { Name: Down }, var key, _, _, var exitReason] }
                    && key.Equals(reference) ? exitReason : null))!;

        var before = await State();
        if (reason == Kill) vm.Exit(caller, owner.Pid, Term.A(Kill));
        else vm.Send(owner.Pid, Term.A(Done));
        var exited = await ExitReason(ownerMonitor);
        Term deviceExit = deviceMonitor == null ? Term.A(Undefined) : await ExitReason(deviceMonitor);
        var after = await State();
        var close = await Call(Close);
        if (OperatingSystem.IsWindows())
        {
            for (int retry = 0; retry < ReleaseAttempts && !CanOpenExclusively(path); ++retry)
                await Task.Delay(ReleaseInterval, caller.Cancellation);
            Require(CanOpenExclusively(path));
        }

        return Term.Tuple(
            before,
            exited,
            deviceExit,
            after,
            close
        );
    }

    private static bool CanOpenExclusively(string path)
    {
        try
        {
            using var stream = File.Open(
                path,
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
