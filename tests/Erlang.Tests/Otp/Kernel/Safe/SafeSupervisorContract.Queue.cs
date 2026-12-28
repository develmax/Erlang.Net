using Stopwatch = System.Diagnostics.Stopwatch;
using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using R = Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class SafeSupervisorContract
{
    private async ValueTask<Term> Enqueue(string label, Term options, int count)
    {
        var parent = context.Self;
        var (actor, monitor) = context.Runtime.SpawnMonitor(context, child => RunOwner(child, parent));
        Remember(label, actor.Pid);
        monitors[label] = monitor;
        context.Runtime.Send(actor.Pid, options);

        var timer = Stopwatch.StartNew();
        while (true)
        {
            var state = await Call(R.Sys, State, A(R.Server));
            if (state is TupleTerm
                {
                    Items: [Atom { Name: StateTag }, Cons
                    {
                        Head: TupleTerm
                        {
                            Items: [Atom { Name: Pending }, Atom { Name: Owners }, var worker,
                                TupleTerm { Items: [Atom { Name: Open }, _] }, TupleTerm { Items: [var first, _] },
                                Atom { Name: R.BooleanTrue }, var queue]
                        },
                        Tail: Nil
                    }]
                }
                && worker.Equals(processes[Worker]) && Cons.Items(queue).Count() == count)
            {
                var pending = Cons.Items(queue).Select(item => item is TupleTerm
                {
                    Items: [TupleTerm { Items: [Atom { Name: Open }, _] }, TupleTerm { Items: [Pid sender, _] }]
                }
                    ? sender : throw new InvalidDataException(Failure));

                return T(first, Cons.From(pending));
            }
            if (timer.ElapsedMilliseconds >= WaitMilliseconds)
                throw new TimeoutException($"{Failure} pending {count} {Brief(state)}");
            await Task.Delay(1);
        }
    }

    private async ValueTask WaitRegistryCleanup()
    {
        var timer = Stopwatch.StartNew();
        while (!Missing(await Call(R.Server, DiskServiceNames.RegistryLookup, A(Owners))))
        {
            if (timer.ElapsedMilliseconds >= WaitMilliseconds) throw new TimeoutException(Failure);
            await Task.Delay(1);
        }
    }

    private static async ValueTask<Term> RunOwner(ProcessContext child, Pid parent)
    {
        var deadline = TimeSpan.FromMilliseconds(WaitMilliseconds);
        var options = await child.ReceiveAsync(static item => item, deadline);
        var reply = await child.Runtime.Modules.Call(
            child,
            R.Log,
            Open,
            options ?? throw new TimeoutException(Failure)
        );
        child.Runtime.Send(parent, T(child.Self, A(Opened), reply));
        while (true)
        {
            var request = await child.ReceiveAsync(static item => item, deadline);
            if (request is TupleTerm { Items: [Atom { Name: Stop }, var reason] })
                throw new ErlangException(reason, ErlangExceptionClasses.Exit);
            if (request is not Atom { Name: Block }) throw new InvalidDataException(Failure);
            var blocked = await child.Runtime.Modules.Call(
                child,
                R.Log,
                Block,
                A(Owners),
                A(R.BooleanTrue)
            );
            child.Runtime.Send(parent, T(child.Self, A(Blocked), blocked));
        }
    }
}
