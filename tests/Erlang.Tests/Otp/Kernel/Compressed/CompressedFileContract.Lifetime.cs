using System.Security.Cryptography;
using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract
{
    internal const string LifecycleFixture = "compressed_file_lifetime.etf";
    private const string LifecycleDigest = "9BCDC6D45B8C335CF5A880D5B159BA2E20C8BD96B7DF02CA6623984E041D1241";
    private const int Episodes = 11;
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
    private const string Reader = "reader";
    private const string Plain = "plain";
    private const string Nested = "delayed";
    private const string None = "none";
    private const string Gzip = "gzip";
    private const string Ready = "ready";
    private const string Done = "done";
    private const string Handle = "handle";
    private const string PidKey = "pid";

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
                using var tree = new CompressedFileContract();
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
        bool reader = kind is Reader or Plain;
        if (reader)
        {
            Term seed = new BitString("abc"u8);
            if (kind == Reader) seed = await vm.Modules.Call(
                caller,
                Zlib,
                Gzip,
                seed
            );
            Require(await vm.Modules.Call(
                caller,
                FileApi,
                WriteFile,
                Filename,
                seed
            ) is Atom { Name: Ok });
        }
        var (owner, ownerRef) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            var modes = Term.List(
                Term.A(RawKind),
                Term.A(Binary),
                Term.A(Format),
                Term.A(reader ? Read : Write)
            );
            if (kind == Nested) modes = new Cons(Term.Tuple(Term.A(Delayed), Term.I(128), Term.I(60000)), modes);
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
                    { Items: [Atom { Name: Descriptor }, Atom { Name: Module }, TupleTerm] } fd]
                })
                throw new InvalidDataException($"{Failure} {opened}");
            if (reader)
            {
                var first = await vm.Modules.Call(
                    child,
                    FileApi,
                    Read,
                    fd,
                    Term.I(1)
                );
                Require(first.Equals(Term.Tuple(Term.A(Ok), new BitString("a"u8))));
            }
            else
            {
                static BitString Repeat(byte value, int count) => new(Enumerable.Repeat(value, count).ToArray());
                bool large = kind is Large or LargeClose;
                var payload = Term.List(Repeat(97, large ? 30000 : 1), Term.I(98), Repeat(99, large ? 23000 : 1));
                Require(await vm.Modules.Call(
                    child,
                    FileApi,
                    Write,
                    fd,
                    payload
                ) is Atom { Name: Ok });
            }

            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                parent,
                Term.Tuple(Term.A(Ready), fd)
            );
            _ = await child.ReceiveAsync(value => value is Atom { Name: Done } ? value : null);
            if (kind is Close or LargeClose)
                Require(await vm.Modules.Call(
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
        var worker = (Pid)((TupleTerm)fd.Items[2]).Items[1];
        var workerRef = vm.Monitor(caller, worker);
        ReferenceTerm? nested = null;
        if (kind == Nested)
        {
            var data = await State(caller, worker, Opened);
            var inner = (TupleTerm)data.Get(Term.A(Handle));
            var next = (Pid)((MapTerm)inner.Items[2]).Get(Term.A(PidKey));
            nested = vm.Monitor(caller, next);
        }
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
                Platform(snapshot),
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
        var childReason = nested == null ? Term.A(None) : await Reason(nested);
        var after = await Probe();
        for (int i = 0; i < Attempts && !Exclusive(); i++) await Task.Delay(Interval, caller.Cancellation);
        Require(Exclusive());

        return Term.Tuple(
            before,
            ownerReason,
            workerReason,
            childReason,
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
