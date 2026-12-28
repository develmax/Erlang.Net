using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using R = Erlang.Tests.DiskReaderNames;
using D = Erlang.Tests.DiskServiceNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class SafeSupervisorContract
{
    private async ValueTask<Term> OwnerProbe(string command, Term[] arguments)
    {
        switch (command)
        {
            case Eager:
                Remember(Eager, Started(await Call(
                    R.Supervisor,
                    D.Start,
                    A(Kernel),
                    A(SafeMode)
                )));

                return A(S.Ok);
            case Children:
                return await ChildList(processes[((Atom)arguments[0]).Name]);
            case Registry:
                return await RegistryState();
            case Restart:
                return await RestartServer();
            case StopEager:
                return await EndEager();
            case LogInfo:
                return await Details();
            case Suspend:
                var pid = Remember(Worker, (Pid)await Call(R.Server, D.RegistryLookup, A(Owners)));
                monitors[Worker] = context.Runtime.Monitor(context, pid);

                return await Call(R.Sys, Suspend, pid);
            case Pending:
                return await Enqueue(((Atom)arguments[0]).Name, arguments[1], (int)((Integer)arguments[2]).Value);
            case Resume:
                return await Call(R.Sys, Resume, processes[Worker]);
            case Opened:
                return await OwnerResponse(processes[((Atom)arguments[0]).Name], Opened);
            case Block:
                var owner = processes[((Atom)arguments[0]).Name];
                context.Runtime.Send(owner, A(Block));

                return await OwnerResponse(owner, Blocked);
            case Finish:
                var key = ((Atom)arguments[0]).Name;
                var finishing = processes[key];
                context.Runtime.Send(finishing, T(A(Stop), arguments[1]));

                return await WaitDown(finishing, monitors[key]);
            case Closed:
                var reason = await WaitDown(processes[Worker], monitors[Worker]);
                await WaitRegistryCleanup();

                return reason;
            default:
                throw new InvalidDataException($"{Failure} {command}");
        }
    }

    private async ValueTask<Term> ChildList(Pid supervisor)
    {
        var children = await Call(R.Supervisor, WhichChildren, supervisor);
        var result = new List<Term>();
        foreach (var child in Cons.Items(children))
        {
            if (child is not TupleTerm { Items: [Atom { Name: D.Supervisor or R.Server } name, var pid, var type, var modules] })
                continue;
            result.Add(T(
                name,
                Boolean(pid.Equals(await Where(name.Name))),
                type,
                modules
            ));
        }

        return Cons.From(result);
    }

    private async ValueTask<Term> RegistryState()
    {
        var server = await Where(R.Server);
        var owners = new List<Term>();
        foreach (string table in new[] { Names, Pids })
            owners.Add(Boolean(server.Equals(await Call(
                R.Ets,
                Info,
                A(table),
                A(Owner)
            ))));

        return T(Boolean(server is Pid), Boolean(await Where(D.Supervisor) is Pid), Cons.From(owners));
    }

    private async ValueTask<Term> RestartServer()
    {
        var old = (Pid)await Where(R.Server);
        var reference = context.Runtime.Monitor(context, old);
        var stopped = await Call(
            R.Supervisor,
            TerminateChild,
            processes[Eager],
            A(R.Server)
        );
        var reason = await WaitDown(old, reference);
        Require(Missing(await Where(R.Server)));
        var restarted = Started(await Call(
            R.Supervisor,
            RestartChild,
            processes[Eager],
            A(R.Server)
        ));

        return T(
            stopped,
            reason,
            Boolean(!old.Equals(restarted)),
            Boolean(restarted.Equals(await Where(R.Server))),
            Boolean(restarted.Equals(await Call(
                R.Ets,
                Info,
                A(Names),
                A(Owner)
            )))
        );
    }

    private async ValueTask<Term> EndEager()
    {
        var supervisor = processes[Eager];
        var worker = (Pid)await Call(R.Server, D.RegistryLookup, A(Eager));
        var monitor = context.Runtime.Monitor(context, worker);
        var stopped = await Call(
            Gen,
            Stop,
            supervisor,
            A(Shutdown),
            I(WaitMilliseconds)
        );
        var reason = await WaitDown(worker, monitor);
        await WaitExit(supervisor, A(Shutdown));

        return T(
            stopped,
            reason,
            await Where(D.Supervisor),
            await Where(R.Server)
        );
    }

    private async ValueTask<Term> Details()
    {
        var log = await Call(R.Log, Info, A(Owners));
        var entries = Cons.Items(log).Cast<TupleTerm>().ToArray();
        var result = new List<Term>();
        foreach (var field in new[] { Name, Owners, Users, Status, Mode, Format })
            result.Add(entries.Single(pair => pair.Items[0].Equals(A(field))));

        return Cons.From(result);
    }

    private async ValueTask<Term> OwnerResponse(Pid pid, string stage)
    {
        var reply = await Receive(item => item is TupleTerm { Items: [var owner, var operation, _] }
            && pid.Equals(owner) && operation.Equals(A(stage)));

        return ((TupleTerm)reply).Items[^1];
    }
}
