using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.AllocatorControlTestNames;

namespace Erlang.Tests;

internal static class AllocatorControlChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term flag = A(RuntimeSystemFlagNames.Allocator);
            Term threshold = A(AllocatorBackendNames.SingleBlockThreshold);
            Term other = A(Unknown);
            Term tooLarge = new Integer(BigInteger.One << 64);
            Term ets = A(AllocatorBackendNames.Ets);
            Term disabled = A(SystemAllocatorQueryNames.NotSupported);

            async Task Check(Term request, bool invalid = false, bool accepted = false)
            {
                try
                {
                    Term result = await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        SequenceTraceNames.SystemFlag,
                        [flag, request]
                    );
                    if (!invalid && result.Equals(accepted ? A(Accepted) : disabled))
                        return;
                }
                catch (ErlangException error) when (invalid)
                {
                    Term info = new MapTerm([new(A(ProcessTraceNames.ErrorModule), A(ProcessTraceNames.ErrorFormatter))]);
                    Term frame = Tuple(
                        A(ErlangModuleNames.Module),
                        A(SequenceTraceNames.SystemFlag),
                        List(flag, request),
                        List(Tuple(A(ErlangErrorMetadataNames.ErrorInfo), info))
                    );
                    if (error.ExceptionClass == ErlangExceptionClasses.Error &&
                        error.Reason.Equals(A(ErlangErrorReasons.BadArgument)) &&
                        error.StackTraceTerm is Cons first && first.Head.Equals(frame))
                        return;
                }

                throw new InvalidOperationException(Failed);
            }

            foreach (string name in AllocatorGatherNames.Allocators)
            {
                Term allocator = A(name);
                bool active = name is not (AllocatorBackendNames.System or AllocatorBackendNames.Test);
                await Check(Tuple(allocator, other, I(-1)));
                await Check(Tuple(allocator, other, tooLarge));
                await Check(Tuple(allocator, threshold, I(-1)), active);
                await Check(Tuple(allocator, threshold, tooLarge), active);
                await Check(Tuple(allocator, threshold, I(0)));
                await Check(Tuple(allocator, threshold, I(UpperUnsupportedThreshold)));

                bool adjustable = name is AllocatorBackendNames.Ets or AllocatorBackendNames.Standard
                    or AllocatorBackendNames.Literal or AllocatorBackendNames.LongLived or AllocatorBackendNames.Driver
                    or AllocatorBackendNames.ProcessHeap or AllocatorBackendNames.Binary
                    or AllocatorBackendNames.Temporary or AllocatorBackendNames.ShortLived or AllocatorBackendNames.FixedSize;
                await Check(Tuple(allocator, threshold, I(MinimumThreshold)), accepted: adjustable);
                await Check(Tuple(allocator, threshold, I(TuningRequest)), accepted: adjustable);
                await Check(Tuple(allocator, threshold, new Integer(ulong.MaxValue)), accepted: adjustable);
            }
            foreach (string name in new[] { Unknown, Aligned, AllocatorBackendNames.Mseg, AllocatorBackendNames.Mapped, AllocatorBackendNames.Utility })
                await Check(Tuple(A(name), threshold, I(0)), true);

            await Check(Nil.Value, true);
            await Check(Tuple(ets, threshold), true);
            await Check(Tuple(I(0), threshold, I(0)), true);
            await Check(Tuple(ets, Nil.Value, I(0)), true);
            await Check(Tuple(ets, threshold, new FloatTerm(1)), true);
            await Check(Tuple(A(AllocatorBackendNames.System), other, Nil.Value), true);

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
