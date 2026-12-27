using static Erlang.Term;
using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Timer()
    {
        const string name = AllocatorBackendNames.FixedSize;
        var runtime = await Create();
        object arena = Get(runtime, Names.Fixed);

        object[] Timers() => ((Array)Call(arena, Names.Capture)!).Cast<object>().ToArray();

        await using (runtime)
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            Task<Term> Start(string operation) => actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                operation,
                I(Names.PersistentDelay),
                context.Self,
                I(Names.Marker)
            ));

            Task<Term> Access(string operation, Term timer) => actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                operation,
                timer
            ));

            Term early = await Start(TimerModuleNames.SendAfter);
            Require(Timers().Length == 1 && (int)Get(arena, Names.Live) == 0);
            await Configure(
                actor,
                runtime,
                name,
                Names.Threshold
            );
            Term first = await Start(TimerModuleNames.StartTimer);
            Term second = await Start(TimerModuleNames.SendAfter);
            object[] window = Timers();
            Require(window.Length == 3 && window.All(row => (string)Get(row, Names.Kind) == AllocatorGatherNames.TimerType
                && (ulong)Get(row, Names.Span) == Names.ScheduleBytes));
            object?[] shared = window.Select(row => row.GetType().GetProperty(Names.Placement, Flags)!.GetValue(row))
                .Where(item => item is not null).ToArray();
            Require(shared.Length == 2 && ReferenceEquals(shared[0], shared[1]));
            ulong[] sizes = Extents(await Query(
                actor,
                runtime,
                name,
                true
            ));
            Require(sizes.Length == 2 && sizes[0] == Names.ScheduleBytes && sizes[1] > Names.ScheduleBytes);
            await Configure(
                actor,
                runtime,
                name,
                AllocatorControlTestNames.MinimumThreshold
            );
            Require(await Access(TimerModuleNames.CancelTimer, early) is Integer);
            Require(await Access(TimerModuleNames.CancelTimer, first) is Integer);
            Require((await Access(TimerModuleNames.ReadTimer, first)).Equals(A(ErlangBooleanAtoms.False)));
            Require(await Access(TimerModuleNames.ReadTimer, second) is Integer);
            // The remaining timer must be cancelled by actor termination.
        }
        Require(Timers().Length == 0 && (int)Get(arena, Names.Live) == 0);
    }
}
