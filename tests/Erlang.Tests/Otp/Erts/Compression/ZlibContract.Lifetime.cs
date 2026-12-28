using System.Security.Cryptography;
using static Erlang.Tests.ZlibContractNames;

namespace Erlang.Tests;

internal static partial class ZlibContract
{
    private const string Collect = "garbage_collect";
    private const string Send = "send";
    private const string Down = "DOWN";
    private const string Encode = "term_to_binary";
    private const string Decode = "binary_to_term";
    private const string Compress = "compress";
    private const string Inflate = "inflate";
    private const string Closed = "closed";
    private const string Orphan = "orphan";
    private const string InitReader = "inflateInit";
    private const string InitWriter = "deflateInit";
    private const string ResetReader = "inflateReset";
    private const string EndReader = "inflateEnd";
    private const string EndWriter = "deflateEnd";
    private const string Safe = "safeInflate";
    private const string Gunzip = "gunzip";
    private const string Transfer = "set_controlling_process";
    private const string Ready = "ready";
    private const string Proceed = "proceed";
    private const string Sent = "sent";
    private const string Absent = "absent";
    private const string Finished = "finished";
    private const string Continue = "continue";
    private const string Finish = "finish";
    private const string True = "true";
    private const string Default = "default";
    private const string Method = "deflated";
    private const int GzipWindow = 31;
    private const int MemoryLevel = 8;
    private const int Repeat = 1300;

    private static byte[] Payload()
    {
        byte[] chunk = [.. "repeated bytes"u8, byte.MaxValue, 0];

        return Enumerable.Repeat(chunk, Repeat).SelectMany(value => value).ToArray();
    }

    internal static async Task<byte[]> Lifetime(byte[] fixture)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == LifetimeDigest);
        await using var vm = await Create();
        var rows = new List<Term>();
        await Exercise(
            vm,
            async caller =>
        {
            foreach (TupleTerm item in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                string mode = ((Atom)item.Items[0]).Name;
                var result = await Episode(caller, mode);
                Require(result.Equals(item.Items[1]));
                rows.Add(Term.Tuple(item.Items[0], result));
            }
        }
        );
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == Episodes && bytes.AsSpan().SequenceEqual(fixture));
        vm.AssertManagedOnly();

        return bytes;
    }

    private static async Task<Term> Episode(ProcessContext caller, string mode)
    {
        var vm = caller.Runtime;
        var parent = caller.Self;
        var (owner, monitor) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            var stream = await vm.Modules.Call(child, Module, Open);

            ValueTask<Term> Run(string function, params Term[] args)
                => vm.Modules.Call(
                    child,
                    Module,
                    function,
                    new[] { stream }.Concat(args).ToArray()
                );
            Term first;
            switch (mode)
            {
                case Compress:
                    Require(await Run(
                        InitWriter,
                        Term.A(Default),
                        Term.A(Method),
                        Term.I(GzipWindow),
                        Term.I(MemoryLevel),
                        Term.A(Default)
                    )
                        is Atom { Name: Ok });
                    first = await Run(Deflate, new BitString(Payload()));
                    break;
                case Inflate:
                    Require(await Run(InitReader) is Atom { Name: Ok });
                    var bytes = await vm.Modules.Call(
                        child,
                        Module,
                        Compress,
                        new BitString(Payload())
                    );
                    var chunk = (TupleTerm)await Run(Safe, bytes);
                    Require(chunk.Items[0] is Atom { Name: Continue });
                    first = chunk.Items[1];
                    break;
                case Closed:
                    first = await Run(Close);
                    break;
                default:
                    first = await Run(InitReader);
                    break;
            }
            Require(await vm.Modules.Call(child, Runtime, Collect) is Atom { Name: True });
            var encoded = await vm.Modules.Call(
                child,
                Runtime,
                Encode,
                stream
            );
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                parent,
                Term.Tuple(
                    Term.A(Ready),
                    stream,
                    encoded,
                    first
                )
            );
            _ = await child.ReceiveAsync(message => message is Atom { Name: Proceed } ? message : null);
            var status = mode == Orphan ? Term.A(Absent) : await Run(Transfer, parent);
            var lost = mode == Orphan ? await Run(ResetReader) : await Attempt(child, Close, stream);
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                parent,
                Term.Tuple(Term.A(Sent), status, lost)
            );

            return Nil.Value;
        }
        );
        var ready = (TupleTerm)(await caller.ReceiveAsync(item => item is TupleTerm { Items: [Atom { Name: Ready }, _, _, _] } ? item : null))!;
        var reference = ready.Items[1];
        var denied = await Attempt(caller, Close, reference);
        _ = await vm.Modules.Call(
            caller,
            Runtime,
            Send,
            owner.Pid,
            Term.A(Proceed)
        );
        var message = (TupleTerm)(await caller.ReceiveAsync(item => item is TupleTerm { Items: [Atom { Name: Sent }, _, _] } ? item : null))!;
        var exit = await caller.ReceiveAsync(item => item is TupleTerm { Items: [Atom { Name: Down }, var key, _, Pid child, var reason] }
            && key.Equals(monitor) && owner.Pid.Equals(child) ? reason : null);
        Require(exit is Atom { Name: Normal });
        Require(await vm.Modules.Call(caller, Runtime, Collect) is Atom { Name: True });
        var restored = await vm.Modules.Call(
            caller,
            Runtime,
            Decode,
            ready.Items[2]
        );
        Require(restored.Equals(reference));
        Term rest;
        switch (mode)
        {
            case Compress:
                var tail = "tail"u8.ToArray();
                var part = await vm.Modules.Call(
                    caller,
                    Module,
                    Deflate,
                    restored,
                    new BitString(tail),
                    Term.A(Finish)
                );
                var plain = (BitString)await vm.Modules.Call(
                    caller,
                    Module,
                    Gunzip,
                    Term.List(ready.Items[3], part)
                );
                Require(plain.ToArray().SequenceEqual(Payload().Concat(tail)));
                rest = Term.Tuple(part, await vm.Modules.Call(
                    caller,
                    Module,
                    EndWriter,
                    restored
                ));
                break;
            case Inflate:
                var chunk = (TupleTerm)await vm.Modules.Call(
                    caller,
                    Module,
                    Safe,
                    restored,
                    Nil.Value
                );
                Require(chunk.Items[0] is Atom { Name: Finished });
                rest = Term.Tuple(chunk.Items[1], await vm.Modules.Call(
                    caller,
                    Module,
                    EndReader,
                    restored
                ));
                break;
            case Closed:
                rest = await Attempt(caller, InitReader, restored);
                break;
            default:
                rest = await Attempt(caller, ResetReader, restored);
                break;
        }

        return Term.Tuple(
            denied,
            message.Items[1],
            message.Items[2],
            mode == Compress ? Platform(ready.Items[3]) : ready.Items[3],
            rest,
            await Attempt(caller, Close, restored)
        );
    }
}
