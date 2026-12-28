using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using R = Erlang.Tests.DiskReaderNames;
using D = Erlang.Tests.DiskServiceNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class SafeSupervisorContract
{
    private static TupleTerm T(params Term[] items) => Term.Tuple(items);

    private static Atom Boolean(bool value) => A(value ? R.BooleanTrue : S.False);

    private static bool IsOk(Term value) => value is Atom { Name: S.Ok };

    private static bool Missing(Term value) => value is Atom { Name: S.Undefined };

    private static Pid Started(Term value)
        => value is TupleTerm { Items: [Atom { Name: S.Ok }, Pid pid] }
            ? pid : throw new InvalidDataException($"{Failure} {Brief(value)}");

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Runtime(string function, params Term[] args) => Call(R.Runtime, function, args);

    private ValueTask<Term> Where(string name) => Runtime(D.Where, A(name));

    private Pid Remember(string key, Pid pid)
    {
        processes[key] = pid;
        labels[pid] = key;

        return pid;
    }

    private async ValueTask Prepare(string mode, string folder)
    {
        _ = await Runtime(D.Flag, A(D.Trap), A(R.BooleanTrue));
        if (mode == ControllerCase) return;
        Remember(Service, Started(await Call(Controller, Start, descriptor)));
        if (mode != OwnersCase) return;
        var path = Term.String(char.ToLowerInvariant(folder[0]) + folder[1..].Replace('\\', '/'));
        Require(IsOk(await Call(S.FileApi, S.Cwd, path)));
        var supervisor = await Call(
            R.Supervisor,
            D.Start,
            T(A(Local), A(Safe)),
            A(Kernel),
            A(SafeMode)
        );
        Remember(SafeMode, Started(supervisor));
        Require(Missing(await Where(R.Server)) && Missing(await Where(D.Supervisor)));
    }

    private async ValueTask Cleanup(string mode)
    {
        if (mode == OwnersCase)
        {
            Require(IsOk(await Call(Gen, Stop, processes[SafeMode])));
            Require(Missing(await Where(Safe)) && Missing(await Where(R.Server)) && Missing(await Where(D.Supervisor)));
        }
        if (mode != ControllerCase) _ = await ShutdownController();
        Require(Missing(await Where(Controller)));
    }

    private Term Expand(Term item) => item switch
    {
        Atom { Name: SelfMarker } => context.Self,
        Atom { Name: DescriptorMarker } => descriptor,
        TupleTerm tuple => T(tuple.Items.Select(Expand).ToArray()),
        Cons => Cons.From(Cons.Items(item).Select(Expand)),
        _ => item
    };

    private Term Strip(Term result) => result switch
    {
        Pid pid => A(labels[pid]),
        ReferenceTerm or FunctionTerm => throw new InvalidDataException(Failure),
        TupleTerm tuple => T(tuple.Items.Select(Strip).ToArray()),
        Cons => Cons.From(Cons.Items(result).Select(Strip)),
        _ => result
    };

    private async ValueTask<Term> Observe(TupleTerm command)
    {
        if (command is not { Items: [Atom module, Atom function, var arguments] })
            throw new InvalidDataException(Failure);
        var args = Cons.Items(arguments).Select(Expand).ToArray();
        if (module.Name == CheckCommand)
            return T(A(Returned), Strip(await Probe(function.Name, args)));
        Require(module.Name is Controller or Application or Kernel or R.Log or R.Server);
        try
        {
            var returned = await Call(module.Name, function.Name, args);
            if (module.Name == Controller && function.Name == Start) Remember(Service, Started(returned));

            return T(A(Returned), Strip(returned));
        }
        catch (ErlangException fault)
        {
            var top = fault.StackTraceTerm is Cons { Head: TupleTerm { Items: [var m, var f, var a, _] } }
                ? T(m, f, a is Integer ? a : I(Cons.Items(a).Count()))
                : (Term)Nil.Value;

            return T(A(fault.ExceptionClass), Strip(fault.Reason), top);
        }
    }

    private async ValueTask<Term> Probe(string command, Term[] args) => command switch
    {
        ControllerTable => await TableFields(),
        StateTag => await Call(R.Sys, State, A(Controller)),
        InitialState => T(await Call(R.Sys, State, A(Controller)), await Call(Lists, Sort, await Call(R.Ets, TabToList, A(Table)))),
        Bind => await Call(
            R.Ets,
            Insert,
            A(Table),
            T(T(A(Master), args[0]), context.Self)
        ),
        Unbind => await Call(
            R.Ets,
            Delete,
            A(Table),
            T(A(Master), args[0])
        ),
        ControlledLoad => await ControlLoad((TupleTerm)args[0], args[1]),
        Unloaded => await Receive(item => item is TupleTerm { Items: [Atom { Name: UnloadedNotice }, _] }),
        StopController => await ShutdownController(),
        ParentExit => await LostParent(args[0]),
        _ => await OwnerProbe(command, args)
    };
}
