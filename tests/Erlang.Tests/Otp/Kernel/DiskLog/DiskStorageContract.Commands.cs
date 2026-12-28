using static Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskStorageContract
{
    private Term current = Term.A(None);
    private Term previous = Term.A(Undefined);

    private static Term At(Term value, Term path)
    {
        foreach (Integer position in Cons.Items(path).Cast<Integer>())
            value = ((TupleTerm)value).Items[(int)position.Value - 1];

        return value;
    }

    private Term Expand(Term value)
    {
        if (value is Atom { Name: State }) return current;
        if (value is TupleTerm { Items: [Atom { Name: Stored }, var saved] }) return At(current, saved);
        if (value is TupleTerm { Items: [Atom { Name: Previous }, var path] }) return At(previous, path);
        if (value is TupleTerm { Items: [Atom { Name: Repeat }, Integer item, Integer size] })
        {
            Require(size.Value.Sign >= 0 && size.Value <= MaximumRepeat);
            var data = new byte[(int)size.Value];
            Array.Fill(data, (byte)item.Value);

            return new BitString(data);
        }
        if (value is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Expand).ToArray());
        if (value is Cons cell) return new Cons(Expand(cell.Head), Expand(cell.Tail));

        return value;
    }

    private Term Strip(Term value)
    {
        if (value is TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: Raw }, MapTerm data] })
        {
            Require(data.Get(Term.A(PidOwner)).Equals(context.Self));
            var handle = data.Get(Term.A(Handle));
            Require(handle is ReferenceTerm);
            var writeOnly = data.Entries.Count == 2;
            if (!writeOnly)
            {
                Require(data.Entries.Count == 4 && data.Get(Term.A(Ahead)).Equals(Term.I(0)));
                Require(data.Get(Term.A(BufferKey)) is ReferenceTerm buffer && !handle.Equals(buffer));
            }

            return Term.Tuple(Term.A(Descriptor), Term.A(Raw), Term.A(writeOnly ? OwnedWrite : Owned));
        }
        if (value is TupleTerm { Items: [Atom { Name: Continuation }, Pid owner, var position, var pending] })
        {
            Require(owner.Equals(context.Self));

            return Term.Tuple(
                Term.A(Continuation),
                Term.A(PidOwner),
                position,
                pending
            );
        }
        if (value is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Strip).ToArray());
        if (value is Cons cell) return new Cons(Strip(cell.Head), Strip(cell.Tail));
        Require(value is not (ReferenceTerm or Pid or MapTerm));

        return value;
    }

    private async ValueTask<Term> Observe(TupleTerm command, HashSet<(string Name, int Arity)> signatures)
    {
        var path = command.Items[0];
        var module = ((Atom)command.Items[1]).Name;
        var function = ((Atom)command.Items[2]).Name;
        var args = Cons.Items(command.Items[3]).Select(Expand).ToArray();
        if (module == Module) signatures.Add((function, args.Length));
        Require(module == Module || module == FileApi && function is WriteFile or ReadFile
            || module == Inspection && function is TimerCheck or Dictionary);

        try
        {
            var result = module == Inspection
                ? await Inspect(function)
                : await context.Runtime.Modules.Call(
                    context,
                    module,
                    function,
                    args
                );
            if (path is not Atom { Name: Keep }) current = At(result, path);
            previous = result;

            return Term.Tuple(Term.A(Returned), Strip(result));
        }
        catch (ErlangException error)
        {
            if (path is not Atom { Name: Keep })
                throw new InvalidDataException($"{Failure} {Brief(command)} {error.ExceptionClass} {Brief(error.Reason)}", error);
            previous = Term.A(Undefined);

            return Term.Tuple(Term.A(error.ExceptionClass), Strip(error.Reason));
        }
    }

    private async ValueTask<Term> Inspect(string function)
    {
        if (function == Dictionary)
            return context.Dictionary.TryGetValue(Term.A(TimerFlag), out Term? value) ? value : Term.A(Undefined);

        return await context.ReceiveAsync(message => message is TupleTerm { Items: [Pid pid, Atom { Name: Flush }] }
            && pid.Equals(context.Self) ? Term.A(Ok) : null) ?? throw new InvalidDataException(Failure);
    }
}
