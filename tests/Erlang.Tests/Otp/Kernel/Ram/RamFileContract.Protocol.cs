using static Erlang.Tests.RamFileContractNames;

namespace Erlang.Tests;

internal sealed partial class RamFileContract
{
    private const string Header = "protocol";
    private const string FakeExit = "fake_exit";
    private const string Closed = "closed";
    private const string DataTag = "data";
    private const string Query = "get_size";
    private const int Number = 3;
    private const int PayloadLength = 3;
    private const string RetryTag = "retry";
    private const string NoMemory = "enomem";
    private const string Position = "position";
    private const string Current = "cur";
    private const int ErrorReply = 1;
    private const int DataReply = 2;
    private const int HeaderWidth = 5;

    private static async Task<Term> Retry(ProcessContext caller)
    {
        var vm = caller.Runtime;
        var opened = await vm.Modules.Call(
            caller,
            Module,
            Open,
            Term.String(Payload),
            Term.List(Term.A(Read), Term.A(Binary))
        );
        var handle = (TupleTerm)((TupleTerm)opened).Items[1];
        var port = handle.Items[2];
        var response = new Cons(Term.I(ErrorReply), Term.String(NoMemory));
        vm.Send(caller.Self, Term.Tuple(port, Term.Tuple(Term.A(DataTag), response)));
        var read = await vm.Modules.Call(
            caller,
            Module,
            Read,
            handle,
            Term.I(1)
        );
        var data = Cons.From(
            new Term[] { Term.I(DataReply), Term.I(0), Term.I(0), Term.I(0), Term.I(1) },
            new BitString(new byte[] { (byte)Payload[1] })
        );
        var pending = Term.Tuple(port, Term.Tuple(Term.A(DataTag), data));
        var received = await caller.ReceiveAsync(value => value.Equals(pending) ? value : null, TimeSpan.Zero);
        if (received is not TupleTerm { Items: [_, TupleTerm { Items: [_, var payload] }] })
            throw new InvalidDataException(Failure);
        for (int i = 0; i < HeaderWidth; i++) payload = ((Cons)payload).Tail;
        var position = await vm.Modules.Call(
            caller,
            Module,
            Position,
            handle,
            Term.A(Current)
        );
        var closed = await vm.Modules.Call(
            caller,
            Module,
            Close,
            handle
        );

        return Term.Tuple(
            Term.A(RetryTag),
            read,
            payload,
            position,
            closed
        );
    }

    private static async Task<Term> Protocol(ProcessContext caller, Term input)
    {
        // A pre-existing packet must be decoded first. Consume the actual
        // response as well so its bytes cannot influence the next request.
        var source = (TupleTerm)input;
        Require(source.Items[0] is Atom { Name: Header });
        var actual = new List<Term>();
        var vm = caller.Runtime;
        foreach (TupleTerm row in Cons.Items(source.Items[1]))
        {
            var opened = await vm.Modules.Call(
                caller,
                Module,
                Open,
                Term.String(Payload),
                Term.List(Term.A(Read))
            );
            var handle = (TupleTerm)((TupleTerm)opened).Items[1];
            var port = handle.Items[2];
            Term bytes = row.Items[0];
            var packet = bytes is Atom { Name: FakeExit }
                ? Term.Tuple(Term.A(Exit), port, Term.A(Closed))
                : Term.Tuple(port, Term.Tuple(Term.A(DataTag), bytes));
            vm.Send(caller.Self, packet);
            Term result;
            try
            {
                var value = await vm.Modules.Call(
                    caller,
                    Module,
                    Query,
                    handle
                );
                result = Term.Tuple(Term.A(Returned), value);
            }
            catch (ErlangException error)
            {
                result = Term.Tuple(Term.A(Raised), Term.A(error.ExceptionClass), error.Reason);
            }
            var data = Term.List(
                Term.I(Number),
                Term.I(0),
                Term.I(0),
                Term.I(0),
                Term.I(PayloadLength)
            );
            var reply = Term.Tuple(port, Term.Tuple(Term.A(DataTag), data));
            Require(await caller.ReceiveAsync(message => message.Equals(reply) ? message : null, TimeSpan.Zero) is not null);
            Require(await vm.Modules.Call(
                caller,
                Module,
                Close,
                handle
            ) is Atom { Name: Ok });
            actual.Add(Term.Tuple(bytes, result));
        }
        Require(actual.Count == ProtocolCases);

        return Term.Tuple(Term.A(Header), Cons.From(actual));
    }
}
