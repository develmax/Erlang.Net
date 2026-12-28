using static Erlang.Term;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    internal static async Task Callback()
    {
        await using var vm = new ProcessRuntime(2);
        var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var message = Tuple(A(Done), Tuple(I(1), List(I(2))));
        vm.Modules.Register(
            CallbackModule,
            Run,
            1,
            async (actor, arguments) =>
        {
            try
            {
                var parent = (Pid)arguments[0];
                object heap = Property(actor, CallbackHeap);

                long Free() => (long)Property(heap, CallbackFree);
                await vm.Modules.Call(actor, ProcessMemoryContractNames.Runtime, CallbackCollect);
                long initial = Free();
                Term trace;
                try
                {
                    await vm.Modules.Call(
                        actor,
                        ProcessMemoryContractNames.Runtime,
                        CallbackFlag,
                        A(CallbackMinimum),
                        I(-1)
                    );
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException failure)
                {
                    Require(failure.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
                    trace = failure.StackTraceTerm;
                }
                long captured = Free();
                Require(initial - captured == 31);
                Require(ReferenceEquals(vm.Send(parent, message), message));
                Require(captured - Free() == 8);
                await vm.Modules.Call(actor, ProcessMemoryContractNames.Runtime, CallbackCollect);
                Require(Free() == initial);
                result.TrySetResult(trace);

                return A(Done);
            }
            catch (Exception error)
            {
                result.TrySetException(error);
                throw;
            }
        }
        );
        await using var owner = new RuntimeNodeFoundationHostActor(vm);
        await owner.InvokeAsync(async actor =>
        {
            await vm.Modules.Call(
                actor,
                ProcessMemoryContractNames.Runtime,
                CallbackSpawn,
                A(CallbackModule),
                A(Run),
                List(actor.Self)
            );
            Term trace = await result.Task.WaitAsync(Deadline);
            Require(trace is Cons { Head: TupleTerm { Items: [Atom, Atom { Name: CallbackFlag }, var args, Cons] } }
                && args.Equals(List(A(CallbackMinimum), I(-1))));
            var received = await actor.ReceiveAsync<Term>(value => value, Deadline);
            Require(message.Equals(received));

            return A(Done);
        });
    }
}
