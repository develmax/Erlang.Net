using static Erlang.Term;
using static Erlang.Tests.ProcLibHibernateLimitNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static partial class ProcLibHibernateLimitChecks
{
    // Paired ordinary major controls. No sleep takes place in this worker.
    // A shared charge changes the threshold but not the reported heap size.
    private static async Task CheckOrdinaryNotices(ProcessRuntime runtime, RuntimeNodeFoundationHostActor actor)
    {
        runtime.Modules.Register(
            Worker,
            Guard.Worker,
            1,
            async (child, args) =>
        {
            Equal(A(Guard.Undefined), await Bif(
                child,
                Guard.Put,
                I(0),
                args[0]
            ));
            Equal(A(Collector.True), await Bif(child, Collector.Function));
            Equal(args[0], child.Dictionary[I(0)]);

            return A(Guard.Normal);
        }
        );
        foreach (bool shared in new[] { false, true })
            foreach (bool kill in new[] { true, false })
                foreach (int limit in new[] { 465, 466, 467, 529, 530, 531 })
                {
                    try
                    {
                        await actor.InvokeAsync(parent => VerifyOrdinaryNotice(
                            parent,
                            shared,
                            kill,
                            limit
                        ));
                    }
                    catch (Exception error)
                    {
                        throw new InvalidOperationException($"{Failure} {limit} {kill} {shared}", error);
                    }
                }
    }

    private static async Task<bool> VerifyOrdinaryNotice(
        ProcessContext parent,
        bool shared,
        bool kill,
        int limit
    )
    {
        Term Flag(bool enabled) => A(enabled ? Collector.True : False);
        var maximum = new MapTerm([new(A(Size), I(limit)), new(A(Arena.Kill), Flag(kill)),
            new(A(Logger), Flag(true)), new(A(Shared), Flag(shared))]);
        var options = List(
            A(Guard.MonitorTag),
            Tuple(A(Minimum), I(233)),
            Tuple(A(Threshold), I(0)),
            Tuple(A(Maximum), maximum)
        );
        var handle = (TupleTerm)await Bif(
            parent,
            Guard.SpawnOpt,
            A(Worker),
            A(Guard.Worker),
            List(new BitString(new byte[512])),
            options
        );
        var pid = (Pid)handle.Items[0];
        bool excess = limit < 466 + (shared ? 512 / IntPtr.Size : 0);
        if (excess)
        {
            var notice = await Receive(parent);
            if (notice is not TupleTerm { Items: [Atom { Name: Log }, Atom { Name: Error }, _, var args, MapTerm] })
                throw new InvalidOperationException($"{Failure} {notice}");
            var message = Cons.Items(args).ToArray();
            Require(message.Length == 8);
            Equal(pid, message[0]);
            Equal(I(limit), message[1]);
            Equal(I(466), message[2]);
            Equal(Flag(kill), message[3]);
            Equal(Flag(true), message[4]);
            Equal(I(0), message[5]);
            Equal(I(466), FieldValue(message[6], Arena.Block));
            Equal(I(0), FieldValue(message[6], OldHeapBlock));
        }
        var reason = A(excess && kill ? Arena.Killed : Guard.Normal);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            handle.Items[1],
            A(Guard.Process),
            pid,
            reason
        ), await Receive(parent));

        return true;
    }
}
