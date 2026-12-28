using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using R = Erlang.Tests.DiskReaderNames;
using D = Erlang.Tests.DiskServiceNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class SafeSupervisorContract
{
    private async ValueTask<Term> Receive(Func<Term, bool> match)
        => await context.ReceiveAsync(item => match(item) ? item : null, TimeSpan.FromMilliseconds(WaitMilliseconds))
            ?? throw new TimeoutException(Failure);

    private async ValueTask<Term> WaitDown(Pid process, ReferenceTerm monitor)
    {
        var message = await Receive(item =>
            item is TupleTerm { Items: [Atom { Name: Down }, var id, Atom { Name: Process }, var pid, _] }
                && monitor.Equals(id) && process.Equals(pid));

        return ((TupleTerm)message).Items[^1];
    }

    private async ValueTask WaitExit(Pid process, Term reason)
    {
        _ = await Receive(item => item is TupleTerm { Items: [Atom { Name: D.Exit }, var pid, var why] }
            && process.Equals(pid) && reason.Equals(why));
    }

    private async ValueTask<Term> TableFields()
    {
        var values = new List<Term>();
        foreach (string name in new[] { TableType, Protection, NamedTable, Owner })
            values.Add(await Call(
                R.Ets,
                Info,
                A(Table),
                A(name)
            ));

        return Cons.From(values);
    }

    private async ValueTask<Term> ShutdownController()
    {
        var pid = processes[Service];
        var monitor = context.Runtime.Monitor(context, pid);
        var stopped = await Call(Gen, Stop, pid);
        var reason = await WaitDown(pid, monitor);
        await WaitExit(pid, reason);

        return T(stopped, reason, await Where(Controller));
    }

    private async ValueTask<Term> ControlLoad(TupleTerm app, Term response)
    {
        var client = context.Self;
        var (actor, monitor) = context.Runtime.SpawnMonitor(
            context,
            async child =>
        {
            var request = await child.ReceiveAsync(static item => item);
            var result = await child.Runtime.Modules.Call(
                child,
                Controller,
                Load,
                request!
            );
            child.Runtime.Send(client, T(child.Self, result));

            return Nil.Value;
        }
        );
        context.Runtime.Send(actor.Pid, app);
        var signal = await Receive(item => item is TupleTerm { Items: [Atom { Name: LoadRequest }, var name] }
            && name.Equals(app.Items[1]));
        context.Runtime.Send(processes[Service], T(A(LoadReply), app.Items[1], response));
        var reply = await Receive(item => item is TupleTerm { Items: [var sender, _] } && sender.Equals(actor.Pid));

        var reason = await WaitDown(actor.Pid, monitor);
        // OTP replies before unloading a declined application. Let the controller
        // finish handle_info/2 before the next command reads its ETS table.
        _ = await Call(R.Sys, State, A(Controller));

        return T(signal, ((TupleTerm)reply).Items[1], reason);
    }

    private async ValueTask<Term> LostParent(Term kernel)
    {
        var parent = context.Self;
        var (actor, link) = context.Runtime.SpawnMonitor(
            context,
            async child =>
        {
            var request = await child.ReceiveAsync(static item => item);
            var controller = Started(await child.Runtime.Modules.Call(
                child,
                Controller,
                Start,
                request!
            ));
            child.Runtime.Send(parent, T(A(Service), controller));
            _ = await child.ReceiveAsync(item => item is Atom { Name: S.Done } ? item : null);

            return Nil.Value;
        }
        );
        context.Runtime.Send(actor.Pid, kernel);
        var ready = await Receive(item => item is TupleTerm { Items: [Atom { Name: Service }, Pid] });
        var controller = (Pid)((TupleTerm)ready).Items[1];
        Require(controller.Equals(await Where(Controller)));
        var monitor = context.Runtime.Monitor(context, controller);
        context.Runtime.Send(actor.Pid, A(S.Done));

        return T(await WaitDown(actor.Pid, link), await WaitDown(controller, monitor), await Where(Controller));
    }

    internal async Task Portable()
    {
        _ = await Runtime(D.Flag, A(D.Trap), A(R.BooleanTrue));
        try
        {
            _ = await Call(Kernel, Init, A(SafeMode));
            throw new InvalidDataException(Failure);
        }
        catch (ErlangException error) when (error.ExceptionClass == S.Error && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)))
        {
        }

        var controller = Remember(Service, Started(await Call(Controller, Start, descriptor)));
        Require(controller.Equals(await Call(
            R.Ets,
            Info,
            A(Table),
            A(Owner)
        )));
        Require((await Call(
            Application,
            GetEnv,
            A(Kernel),
            A(Name),
            A(Fallback)
        )).Equals(A(Fallback)));
        Require((await Call(Controller, Load, A(NotOnPath))).Equals(T(A(S.Error), T(A(UnsupportedDescriptor), A(NotOnPath)))));
        Require(await Call(Kernel, Init, A(SafeMode)) is TupleTerm { Items: [Atom { Name: S.Ok }, TupleTerm { Items: [MapTerm, Nil] }] });
        Require(IsOk(await Call(Kernel, Stop, A(SafeMode))));

        // Verify the shutdown callback through a real registered name. Only this
        // VM's caller owns the name. Its lifetime exceeds that of the controller.
        Require((await Runtime(Register, A(Normal), context.Self)).Equals(A(R.BooleanTrue)));
        Require(IsOk(await Call(
            Application,
            SetEnv,
            A(Kernel),
            A(ShutdownFunction),
            T(A(R.Runtime), A(Unregister))
        )));
        Require((await Where(Normal)).Equals(context.Self));
        Require((await ShutdownController()).Equals(T(A(S.Ok), A(Normal), A(S.Undefined))));
        Require(Missing(await Where(Normal)));
        Require(Missing(await Call(
            R.Ets,
            Info,
            A(Table),
            A(Owner)
        )));
    }
}
