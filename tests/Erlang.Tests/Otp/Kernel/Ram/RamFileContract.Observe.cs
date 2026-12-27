using static Erlang.Tests.RamFileContractNames;

namespace Erlang.Tests;

internal sealed partial class RamFileContract
{
    private Term Resolve(Term argument)
        => argument is Atom key && handles.TryGetValue(key.Name, out var handle) ? handle : argument;

    private async Task<Term> Observe(ProcessContext caller, TupleTerm row)
    {
        string module = ((Atom)row.Items[0]).Name;
        string function = ((Atom)row.Items[1]).Name;
        string slot = ((Atom)row.Items[2]).Name;
        Term[] args = Cons.Items(row.Items[3]).Select(Resolve).ToArray();
        Term reply;
        try
        {
            reply = await caller.Runtime.Modules.Call(
                caller,
                module,
                function,
                args
            );
        }
        catch (ErlangException error)
        {
            return Term.Tuple(
                Term.A(Raised),
                Term.A(error.ExceptionClass),
                error.Reason,
                Frame(error.StackTraceTerm, function)
            );
        }
        if (reply is TupleTerm
            {
                Items: [Atom { Name: Ok }, TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: Module }, PortTerm port] } handle]
            })
        {
            Require(function == Open && slot != NoHandle && handles.TryAdd(slot, handle));
            var connected = await caller.Runtime.Modules.Call(
                caller,
                Runtime,
                PortInfo,
                port,
                Term.A(Connected)
            );
            Require(connected is TupleTerm { Items: [Atom { Name: Connected }, var owner] } && owner.Equals(caller.Self));
            reply = Term.Tuple(Term.A(Ok), Term.A(Module));
        }

        return Term.Tuple(Term.A(Returned), reply);
    }

    private static Term Frame(Term? stack, string function)
    {
        if (stack is not Cons { Head: TupleTerm { Items: [Atom { Name: Module } module, Atom name, var arguments, var location] } }
            || name.Name != function)
            return Term.A(Other);
        var arity = arguments is Integer ? arguments : Term.I(Cons.Items(arguments).Count());
        Term line = Term.A(Missing);
        foreach (Term item in Cons.Items(location))
            if (item is TupleTerm { Items: [Atom { Name: Line }, var value] })
            {
                line = value;
                break;
            }

        return Term.Tuple(
            module,
            name,
            arity,
            line
        );
    }
}
