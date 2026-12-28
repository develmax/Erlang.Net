using static Erlang.Term;
using static Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskReaderContract
{
    private static Term Pack(Term term) => new BitString(ExternalTermFormat.Encode(term));

    private static Term Answer(Pid sender, Term request)
    {
        Term Continue(Term position) => Term.Tuple(
            A(S.Continuation),
            sender,
            position,
            Nil.Value
        );

        if (request is Atom { Name: Info }) return Term.List(Term.Tuple(A(S.FileApi), Term.String(Control)));
        if (request is TupleTerm { Items: [Atom { Name: Chunk }, _, Nil, Integer limit] })
        {
            if (limit.Value == MaxCount)
                return Term.Tuple(Continue(I(63)), Term.List(Pack(A(Right)), Pack(A(Left))));
            if (limit.Value == 3)
                return Term.Tuple(Continue(Term.Tuple(I(2), I(75))), Term.List(Pack(I(3)), Pack(I(2)), Pack(I(1))), I(2));
        }

        return Term.Tuple(A(Data), request);
    }

    private static async ValueTask<Term> Respond(ProcessContext worker)
    {
        while (true)
        {
            var message = await worker.ReceiveAsync(entry => entry);
            if (message is Atom { Name: S.Done }) return Nil.Value;
            if (message is not TupleTerm { Items: [Pid sender, var request] }) throw new InvalidDataException(Failure);

            void Reply(Term data) => worker.Runtime.Send(sender, Term.Tuple(A(Log), worker.Self, data));
            Reply(Term.Tuple(A(Stale), A(Stop)));
            Reply(Term.Tuple(A(Short)));
            Reply(Answer(sender, request));
        }
    }

    private async ValueTask<Term> Begin()
    {
        var vm = context.Runtime;
        var table = await vm.Modules.Call(
            context,
            Ets,
            New,
            A(Table),
            Term.List(A(Named), A(Set))
        );
        Require(table.Equals(A(Table)));
        peer = vm.Spawn(Respond);
        var created = await vm.Modules.Call(
            context,
            Ets,
            Insert,
            table,
            Term.Tuple(A(Name), peer.Pid)
        );
        Require(created.Equals(A(BooleanTrue)));
        var ended = vm.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
        Require(await ended.Completion.WaitAsync(TimeSpan.FromSeconds(S.Deadline)) is Atom { Name: S.Normal });
        dead = ended.Pid;

        return A(S.Ok);
    }

    private async ValueTask<Term> CheckRemaining()
    {
        var vm = context.Runtime;
        vm.Send(peer!.Pid, A(S.Done));
        Require(await peer.Completion.WaitAsync(TimeSpan.FromSeconds(S.Deadline)) is Atom { Name: S.Normal });
        var deleted = await vm.Modules.Call(
            context,
            Ets,
            Delete,
            A(Table)
        );
        Require(deleted.Equals(A(BooleanTrue)));
        int count = 0;
        while (await context.ReceiveAsync(item => item, TimeSpan.Zero) is Term message)
        {
            Require(message is TupleTerm { Items: [Atom { Name: Log }, Pid sender, TupleTerm reply] }
                && peer.Pid.Equals(sender)
                && reply.Items is [Atom { Name: Short }] or [Atom { Name: Stale }, Atom { Name: Stop }]);
            count++;
        }
        peer = null;

        return I(count);
    }

    private async ValueTask<Term> Transfer(Term reader)
    {
        var vm = context.Runtime;
        var owner = context.Self;
        var child = vm.Spawn(async caller =>
        {
            var copy = await caller.ReceiveAsync(entry => entry);
            Term response;
            try
            {
                var result = await vm.Modules.Call(
                    caller,
                    Reader,
                    Chunk,
                    copy!,
                    I(1)
                );
                response = Term.Tuple(A(S.Returned), result);
            }
            catch (ErlangException error)
            {
                response = Term.Tuple(A(error.ExceptionClass), error.Reason);
            }
            vm.Send(owner, Term.Tuple(caller.Self, response));

            return Nil.Value;
        });
        vm.Send(child.Pid, reader);
        Require(await child.Completion.WaitAsync(TimeSpan.FromSeconds(S.Deadline)) is Atom { Name: S.Normal });
        var delivered = await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [Pid sender, var response] } && sender.Equals(child.Pid) ? response : null,
            TimeSpan.Zero
        );

        return delivered ?? throw new InvalidDataException(Failure);
    }
}
