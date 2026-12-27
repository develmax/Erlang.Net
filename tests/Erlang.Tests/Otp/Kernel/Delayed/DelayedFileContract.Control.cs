using System.Security.Cryptography;
using static Erlang.Tests.DelayedFileNames;

namespace Erlang.Tests;

internal sealed partial class DelayedFileContract
{
    internal const string ControlFixture = "delayed_file_control.etf";
    private const string ControlDigest = "3A40EE35D921FB0ECFB89AEBCA1B47430AE33FE07E7907A4DB43161374559651";
    private const string Timers = "timers";
    private const string Invalid = "invalid";
    private const string Start = "start";
    private const string GetState = "get_state";
    private const string Postponed = "postponed";
    private const string Infinity = "infinity";
    private const string CancelTimer = "cancel_timer";
    private const string ReadTimer = "read_timer";
    private const string WaitMessage = "$wait";
    private const string SynchronousFlush = "$synchronous_flush";
    private const string Unlock = "unlock";
    private const string Bad = "bad";
    private const string Tail = "tail";
    private const string Unexpected = "unexpected";
    private const string Message = "message";
    private const string Pwrite = "pwrite";

    internal static async Task<byte[]> Control(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == ControlDigest);
        var rows = new List<Term>();
        await Run(
            image,
            async vm =>
        {
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                using var tree = new DelayedFileContract();
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    var value = ((Atom)row.Items[0]).Name switch
                    {
                        Opening => await tree.OpeningFailure(caller),
                        Timers => await tree.TimerConflict(caller),
                        Invalid => await CheckErrors(caller),
                        _ => throw new InvalidDataException(Failure)
                    };
                    if (!value.Equals(row.Items[1]))
                        throw new InvalidDataException($"{Failure} {row.Items[0]} expected {row.Items[1]}, got {value}");
                    rows.Add(Term.Tuple(row.Items[0], value));
                }
                );
            }
        }
        );
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        Require(fixture.AsSpan().SequenceEqual(bytes));

        return bytes;
    }

    private static async ValueTask<MapTerm> State(ProcessContext caller, Pid machine, string expected)
    {
        var state = await caller.Runtime.Modules.Call(
            caller,
            Sys,
            GetState,
            machine
        );
        if (state is TupleTerm { Items: [Atom name, MapTerm data] } && name.Name == expected)
            return data;
        throw new InvalidDataException($"{Failure} {state}");
    }

    private static async ValueTask<Term> Stopped(ProcessContext caller, Pid machine, ReferenceTerm reference)
        => (await caller.ReceiveAsync(value => value is TupleTerm
        { Items: [Atom { Name: Down }, var key, Atom { Name: Process }, var pid, var reason] }
            && key.Equals(reference) && pid.Equals(machine) ? reason : null))!;

    private async ValueTask<Term> OpeningFailure(ProcessContext caller)
    {
        var vm = caller.Runtime;
        var token = vm.MakeReference();
        var init = Term.Tuple(caller.Self, token, Term.List(Term.A(Delayed)));
        var start = await vm.Modules.Call(
            caller,
            Machine,
            Start,
            Term.A(Module),
            init,
            Nil.Value
        );
        if (start is not TupleTerm { Items: [Atom { Name: Ok }, Pid worker] })
            throw new InvalidDataException($"{Failure} {start}");
        var reference = vm.Monitor(caller, worker);
        var data = await State(caller, worker, Opening);
        Require(data.Get(Term.A(TimerKey)) is Atom { Name: None }
            && data.Get(Term.A(Secret)).Equals(token) && data.Get(Term.A(PidKey)).Equals(worker));
        _ = await vm.Modules.Call(
            caller,
            Machine,
            Cast,
            worker,
            Term.A(Postponed)
        );
        Require(data.Equals(await State(caller, worker, Opening)));
        var request = Term.Tuple(
            Term.A(OpenMessage),
            token,
            Filename,
            Term.List(Term.A(Binary), Term.A(Read))
        );
        var response = await vm.Modules.Call(
            caller,
            Machine,
            CallTag,
            worker,
            request,
            Term.A(Infinity)
        );
        var used = await vm.Modules.Call(
            caller,
            PrimBuffer,
            Size,
            data.Get(Term.A(BufferKey))
        );

        return Term.Tuple(
            Boolean(data.Get(Term.A(Owner)).Equals(caller.Self)),
            Boolean(data.Get(Term.A(DelayedFileNames.Monitor)) is ReferenceTerm),
            used,
            data.Get(Term.A(Delay)),
            data.Get(Term.A(Time)),
            response,
            await Stopped(caller, worker, reference)
        );
    }

    private async ValueTask<Term> TimerConflict(ProcessContext caller)
    {
        var vm = caller.Runtime;
        var modes = Term.List(
            Term.A(RawKind),
            Term.A(Binary),
            Term.A(Write),
            Term.Tuple(Term.A(Delayed), Term.I(64), Term.I(60000))
        );
        var opened = await vm.Modules.Call(
            caller,
            FileApi,
            Open,
            Filename,
            modes
        );
        if (opened is not TupleTerm
            {
                Items: [Atom { Name: Ok }, TupleTerm
                {
                    Items: [Atom { Name: Descriptor }, Atom { Name: Module }, MapTerm data]
                } fd]
            })
            throw new InvalidDataException($"{Failure} {opened}");
        var worker = (Pid)data.Get(Term.A(PidKey));
        var buffer = data.Get(Term.A(BufferKey));
        var reference = vm.Monitor(caller, worker);
        var started = await State(caller, worker, Opened);
        var token = started.Get(Term.A(Secret));
        Require(started.Get(Term.A(TimerKey)) is Atom { Name: None });

        async ValueTask<Term> Timer() => (await State(caller, worker, Opened)).Get(Term.A(TimerKey));

        ValueTask<Term> Used() => vm.Modules.Call(
            caller,
            PrimBuffer,
            Size,
            buffer
        );

        ValueTask<Term> Bytes() => vm.Modules.Call(
            caller,
            FileApi,
            ReadFile,
            Filename
        );

        async ValueTask Send(string command) =>
            Require(await vm.Modules.Call(
                caller,
                Machine,
                CallTag,
                worker,
                Term.A(command),
                Term.A(Infinity)
            ) is Atom { Name: Ok });

        async ValueTask Append(BitString value) =>
            Require(await vm.Modules.Call(
                caller,
                FileApi,
                Write,
                fd,
                value
            ) is Atom { Name: Ok });

        await Append(new BitString("a"u8));
        var first = await Timer();
        await Append(new BitString("bc"u8));
        vm.Send(worker, Term.Tuple(Term.A(TimedOut), vm.MakeReference()));
        Require((await Timer()).Equals(first));
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            CancelTimer,
            first
        ) is Integer);
        Require(await vm.Modules.Call(
            caller,
            PrimBuffer,
            TryLock,
            buffer
        ) is Atom { Name: Acquired });
        // Deliver a matching timeout while the owner holds the lock. A cast
        // from the worker must arm a new timer without consuming the bytes.
        vm.Send(worker, Term.Tuple(Term.A(TimedOut), token));
        await Send(WaitMessage);
        var second = await Timer();
        var pending = Term.Tuple(
            Boolean(second is ReferenceTerm),
            Boolean(!second.Equals(first)),
            await Used(),
            await Bytes()
        );
        Require(await vm.Modules.Call(
            caller,
            PrimBuffer,
            Unlock,
            buffer
        ) is Atom { Name: Ok });
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            CancelTimer,
            second
        ) is Integer);
        vm.Send(worker, Term.Tuple(Term.A(TimedOut), token));
        Require(await Timer() is Atom { Name: None });
        var flushed = Term.Tuple(await Used(), await Bytes());
        await Append(new BitString("de"u8));
        var third = await Timer();
        await Send(SynchronousFlush);
        await Send(WaitMessage);
        var sync = Term.Tuple(
            Boolean(third is ReferenceTerm),
            await vm.Modules.Call(
                caller,
                Runtime,
                ReadTimer,
                third
            ),
            await Used(),
            await Bytes()
        );
        Require(await vm.Modules.Call(
            caller,
            FileApi,
            Close,
            fd
        ) is Atom { Name: Ok });

        return Term.Tuple(
            pending,
            flushed,
            sync,
            await Stopped(caller, worker, reference)
        );
    }

    private static async ValueTask<Term> CheckErrors(ProcessContext caller)
    {
        var empty = new MapTerm(new Dictionary<Term, Term>());
        var descriptor = Term.Tuple(Term.A(Descriptor), Term.A(Module), empty);
        var secret = new MapTerm(new Dictionary<Term, Term> { [Term.A(Secret)] = Term.A(Token) });
        var bad = Term.A(Bad);

        async ValueTask<Term> Try(string name, params Term[] args)
        {
            try
            {
                return await caller.Runtime.Modules.Call(
                    caller,
                    Module,
                    name,
                    args
                );
            }
            catch (ErlangException error)
            {
                return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
            }
        }

        return Term.List(
            await Try(Write, bad, Nil.Value),
            await Try(Write, bad, Term.List(bad)),
            await Try(Write, bad, Term.String("x")),
            await Try(Write, descriptor, Term.String("a")),
            await Try(Close, descriptor),
            await Try(
                Pwrite,
                bad,
                Term.I(1),
                Term.List(bad)
            ),
            await Try(Pwrite, bad, new Cons(Term.A(Invalid), Term.A(Tail))),
            await Try(Init, bad),
            await Try(Init, Term.Tuple(caller.Self, Term.A(Token), Term.A(Other))),
            await Try(
                Opened,
                Term.A(Unexpected),
                Term.A(Message),
                empty
            ),
            await Try(
                Opened,
                Term.A(Info),
                Term.Tuple(Term.A(TimedOut), Term.A(Token)),
                secret
            )
        );
    }
}
