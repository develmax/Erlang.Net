using static Erlang.Term;
using static Erlang.Tests.DiskServiceNames;
using R = Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskServiceContract
{
    private Term cursor = A(S.Undefined);
    private Term logPid = A(S.Undefined);

    private Term Log => context.Dictionary.TryGetValue(A(DictionaryKey), out var current) ? current : A(S.Undefined);

    private Term Expand(Term term)
    {
        if (term is Atom { Name: S.PidOwner }) return context.Self;
        if (term is Atom { Name: Server }) return server;
        if (term is Atom { Name: LogPid }) return logPid;
        if (term is Atom { Name: Cursor }) return cursor;
        if (term is Atom { Name: Record }) return Log;
        if (term is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Expand).ToArray());
        if (term is Cons cell) return new Cons(Expand(cell.Head), Expand(cell.Tail));

        return term;
    }

    private Term Strip(Term value)
    {
        if (value is TupleTerm { Items: [Atom { Name: S.Descriptor }, Atom { Name: S.Raw }, MapTerm data] })
        {
            Require(data.Get(A(S.PidOwner)).Equals(context.Self));
            var handle = data.Get(A(S.Handle));
            Require(handle is ReferenceTerm && data.Entries.Count == 4 && data.Get(A(S.Ahead)).Equals(I(0)));
            Require(data.Get(A(S.BufferKey)) is ReferenceTerm buffer && !handle.Equals(buffer));

            return A(Descriptor);
        }
        if (value is Pid pid)
        {
            if (pid.Equals(context.Self)) return A(S.PidOwner);
            if (pid.Equals(server)) return A(Server);
            Require(pid.Equals(logPid));

            return A(LogPid);
        }
        if (value is TupleTerm tuple) return Term.Tuple(tuple.Items.Select(Strip).ToArray());
        if (value is Cons cell) return new Cons(Strip(cell.Head), Strip(cell.Tail));
        Require(value is not (ReferenceTerm or MapTerm));

        return value;
    }

    private async ValueTask<Term> Observe(TupleTerm command)
    {
        var module = ((Atom)command.Items[0]).Name;
        var function = ((Atom)command.Items[1]).Name;
        var args = Cons.Items(command.Items[2]).Select(Expand).ToArray();
        Require(module is R.Server or R.Log or R.Sys or S.Inspection);

        try
        {
            var result = module == S.Inspection
                ? await Inspect(function) : await context.Runtime.Modules.Call(
                    context,
                    module,
                    function,
                    args
                );
            if (result is TupleTerm
                {
                    Items: [Atom { Name: S.Ok }, _,
                TupleTerm { Items: [Atom { Name: DictionaryKey }, ..] } opened, _]
                })
                context.Dictionary[A(DictionaryKey)] = opened;
            if (result is TupleTerm { Items: [TupleTerm { Items: [Atom { Name: S.Continuation }, _, _, _] } next, _, ..] })
                cursor = next;
            if (module == R.Log && function is R.Open or S.Close)
                logPid = await context.Runtime.Modules.Call(
                    context,
                    R.Server,
                    RegistryLookup,
                    A(LogName)
                );

            return Term.Tuple(A(S.Returned), Strip(result));
        }
        catch (ErlangException error)
        {
            return Term.Tuple(A(error.ExceptionClass), Strip(error.Reason));
        }
    }

    private async ValueTask<Term> Inspect(string function)
    {
        if (function == S.State) return Log;
        if (function == Erase)
        {
            context.Dictionary.Remove(A(DictionaryKey));

            return A(S.Ok);
        }
        Require(function == Notes);
        var pending = new List<Term>();
        var node = await context.Runtime.Modules.Call(context, R.Runtime, RNode);
        while (await context.ReceiveAsync(message => message, TimeSpan.Zero) is Term message)
        {
            if (message is TupleTerm { Items: [Atom { Name: Exit }, Pid, Atom { Name: S.Normal }] }) continue;
            if (message is not TupleTerm { Items: [Atom { Name: R.Log }, var source, var name, var note] } || !source.Equals(node))
                throw new InvalidDataException($"{Failure} {Brief(message)}");
            pending.Add(Term.Tuple(name, note));
        }

        return Cons.From(pending);
    }
}
