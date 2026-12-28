using System.Security.Cryptography;
using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract
{
    internal const string ControlFixture = "compressed_file_control.etf";
    private const string ControlDigest = "A50BD1EF2F8595A37C96C616F2FB89EE46871C4D3B3E1BD22ED490405BBEC9E3";
    private const int ControlGroups = 6;
    private const int DirectCases = 25;
    private const string Writer = "writer";
    private const string One = "one";
    private const string Active = "active";
    private const string PlainState = "passthrough";
    private const string Invalid = "invalid";
    private const string OpenActive = "opened_active";
    private const string OpenPlain = "opened_passthrough";
    private const string Start = "start";
    private const string GetState = "get_state";
    private const string Postponed = "postponed";
    private const string Infinity = "infinity";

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
                using var tree = new CompressedFileContract();
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    var value = ((Atom)row.Items[0]).Name switch
                    {
                        Writer => await tree.OpenFailure(caller, Deflate, Format),
                        Reader => await tree.OpenFailure(caller, Inflate, Format),
                        One => await tree.OpenFailure(caller, Inflate, FirstMember),
                        Active => await tree.OpenReader(caller, true),
                        PlainState => await tree.OpenReader(caller, false),
                        Invalid => await Direct(caller, row.Items[1]),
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
        byte[] result = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == ControlGroups && result.AsSpan().SequenceEqual(fixture));

        return result;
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

    private async ValueTask<Term> OpenFailure(ProcessContext caller, string module, string option)
    {
        var vm = caller.Runtime;
        var token = vm.MakeReference();
        var start = await vm.Modules.Call(
            caller,
            Machine,
            Start,
            Term.A(module),
            Term.Tuple(caller.Self, token, Term.List(Term.A(option))),
            Nil.Value
        );
        if (start is not TupleTerm { Items: [Atom { Name: Ok }, Pid worker] })
            throw new InvalidDataException($"{Failure} {start}");
        var reference = vm.Monitor(caller, worker);
        var data = await State(caller, worker, Opening);
        Require(data.Get(Term.A(Secret)).Equals(token));
        var before = await Shape(caller, data);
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

        return Term.Tuple(before, response, await Stopped(caller, worker, reference));
    }

    private async ValueTask<Term> OpenReader(ProcessContext caller, bool active)
    {
        var vm = caller.Runtime;
        Term bytes = new BitString("abc"u8);
        if (active) bytes = await vm.Modules.Call(
            caller,
            Zlib,
            Gzip,
            bytes
        );
        Require(await vm.Modules.Call(
            caller,
            FileApi,
            WriteFile,
            Filename,
            bytes
        ) is Atom { Name: Ok });
        var modes = Term.List(
            Term.A(RawKind),
            Term.A(Binary),
            Term.A(Read),
            Term.A(Format)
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
                { Items: [Atom { Name: Descriptor }, Atom { Name: Module }, TupleTerm { Items: [_, Pid worker] }] } device]
            })
            throw new InvalidDataException($"{Failure} {opened}");
        var reference = vm.Monitor(caller, worker);
        var first = await vm.Modules.Call(
            caller,
            FileApi,
            Read,
            device,
            Term.I(1)
        );
        Require(first.Equals(Term.Tuple(Term.A(Ok), new BitString("a"u8))));
        string name = active ? OpenActive : OpenPlain;
        var data = await State(caller, worker, name);
        Require(await vm.Modules.Call(
            caller,
            Runtime,
            Collect,
            worker
        ) is Atom { Name: True });
        var shape = await Shape(caller, data);
        Require(await vm.Modules.Call(
            caller,
            FileApi,
            Close,
            device
        ) is Atom { Name: Ok });

        return Term.Tuple(Term.A(name), shape, await Stopped(caller, worker, reference));
    }
}
