using static Erlang.Term;
using static Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskReaderContract
{
    private Term state = A(S.Undefined);
    private ProcessHandle? peer;
    private Pid? dead;
    private readonly Dictionary<Term, int> handles = [];

    private Term Expand(Term value)
    {
        if (value is Atom { Name: S.State }) return state;
        if (value is Atom { Name: S.PidOwner }) return context.Self;
        if (value is Atom { Name: Peer }) return peer!.Pid;
        if (value is Atom { Name: Dead }) return dead!;
        if (value is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Expand).ToArray());
        if (value is Cons cell) return new Cons(Expand(cell.Head), Expand(cell.Tail));

        return value;
    }

    private Term Strip(Term value)
    {
        if (value is TupleTerm { Items: [Atom { Name: S.Descriptor }, Atom { Name: S.Raw }, MapTerm data] })
        {
            Require(data.Get(A(S.PidOwner)).Equals(context.Self));
            var handle = data.Get(A(S.Handle));
            Require(handle is ReferenceTerm && data.Entries.Count == 4 && data.Get(A(S.Ahead)).Equals(I(0)));
            Require(data.Get(A(S.BufferKey)) is ReferenceTerm buffer && !handle.Equals(buffer));
            handles.TryAdd(handle, handles.Count + 1);

            return Term.Tuple(A(S.Descriptor), A(S.Raw), I(handles[handle]));
        }
        if (value is Pid pid)
        {
            if (pid.Equals(context.Self)) return A(S.PidOwner);
            Require(pid.Equals(peer?.Pid));

            return A(Peer);
        }
        if (value is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Strip).ToArray());
        if (value is Cons cell) return new Cons(Strip(cell.Head), Strip(cell.Tail));
        Require(value is not (ReferenceTerm or MapTerm));

        return value;
    }

    private static bool IsWrap(Term value) =>
        value is TupleTerm { Items: [Atom { Name: Wrap }, _, _, _, _, _, _] };

    private async ValueTask<Term> Observe(TupleTerm command)
    {
        string module = ((Atom)command.Items[0]).Name;
        string function = ((Atom)command.Items[1]).Name;
        var args = Cons.Items(command.Items[2]).Select(Expand).ToArray();
        Require(module is Reader or Server or Log or S.Inspection);

        try
        {
            Term result = module == S.Inspection
                ? await Inspect(function, args)
                : await context.Runtime.Modules.Call(
                    context,
                    module,
                    function,
                    args
                );
            if (result is TupleTerm { Items: [Atom { Name: S.Ok }, var opened] } && IsWrap(opened))
                state = opened;
            if (result is TupleTerm { Items: [var next, _, ..] } && IsWrap(next))
                state = next;

            return Term.Tuple(A(S.Returned), Strip(result));
        }
        catch (ErlangException error)
        {
            return Term.Tuple(A(error.ExceptionClass), Strip(error.Reason));
        }
    }

    private ValueTask<Term> Inspect(string function, Term[] args) => function switch
    {
        Listen => Begin(),
        Other => Transfer(args[0]),
        Finish => CheckRemaining(),
        _ => throw new InvalidDataException(Failure)
    };
}
