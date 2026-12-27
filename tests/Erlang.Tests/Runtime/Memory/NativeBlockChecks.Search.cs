using static Erlang.Term;
using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;
using Search = Erlang.Tests.BinarySearchHostNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task SearchStorage()
    {
        foreach (string mode in new[] { Search.Single, Search.Multiple, BinaryModuleNames.Matches })
            foreach (bool cancel in new[] { false, true })
                try
                {
                    await SearchAtYield(mode, cancel);
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException(mode, error);
                }
    }

    private static async Task SearchAtYield(string mode, bool cancel)
    {
        await using var runtime = await Create();
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        bool output = mode == BinaryModuleNames.Matches;
        string allocator = output ? AllocatorBackendNames.ShortLived : AllocatorBackendNames.Temporary;
        object arena = Get(runtime, output ? Names.ShortLived : Names.Temporary);
        string function = output ? BinaryModuleNames.Matches : BinaryModuleNames.CompilePattern;
        var needle = new BitString(new byte[Search.PatternBytes / 2]);
        Term[] arguments = mode switch
        {
            Search.Single => [new BitString(new byte[Search.PatternBytes])],
            Search.Multiple => [List(needle, needle)],
            _ => [new BitString(new byte[Names.SearchLength]), new BitString([0])]
        };
        int threshold = cancel ? Names.Threshold : AllocatorControlTestNames.MinimumThreshold;
        await Configure(
            observer,
            runtime,
            allocator,
            threshold
        );
        var hold = new ListLengthYieldContext();
        var paused = new TaskCompletionSource<Task<Term>>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle worker = runtime.Spawn(async context =>
        {
            try
            {
                int remaining = (int)Get(context, BinaryWorkloadNames.Remaining);
                Require(remaining > Names.RemainingSearchBudget);
                for (int i = Names.RemainingSearchBudget; i < remaining; i++) await context.ReduceAsync();
                SynchronizationContext? prior = SynchronizationContext.Current;
                Task<Term> pending;
                SynchronizationContext.SetSynchronizationContext(hold);
                try
                {
                    pending = runtime.Modules.Call(
                        context,
                        BinaryModuleNames.Module,
                        function,
                        arguments
                    ).AsTask();
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(prior);
                }
                paused.TrySetResult(pending);

                return await pending;
            }
            catch (Exception error)
            {
                paused.TrySetException(error);
                throw;
            }
        });
        Task<Term>? current = null;

        async Task Kill() => await observer.Invoke(context =>
        {
            runtime.Exit(context, worker.Pid, A(Search.Kill));

            return true;
        });

        try
        {
            current = await paused.Task.WaitAsync(Search.Deadline);
            Require(!current.IsCompleted);
            var entries = (Array)Call(arena, Names.Capture)!;
            object entry = entries.Cast<object>().Single();
            Require((string)Get(entry, Names.Kind) == (output ? AllocatorGatherNames.SearchType : AllocatorGatherNames.ScratchType));
            ulong bytes = (ulong)Get(entry, Names.Span);
            if (output)
            {
                // At least two growths have copied real match indices.
                Require(bytes > AllocatorControlTestNames.MinimumThreshold && bytes < Names.Threshold);
                ulong slots = bytes / (2 * sizeof(int));
                Require(slots % BinarySearchParameters.InitialMatchCapacity == 0 &&
                    ulong.IsPow2(slots / BinarySearchParameters.InitialMatchCapacity));
            }
            else
                Require(bytes == (ulong)(IntPtr.Size * Search.PatternBytes));
            object? carrier = entry.GetType().GetProperty(Names.Placement, Flags)!.GetValue(entry);
            Require((carrier is not null) == cancel);
            ulong extent = Extents(await Query(
                observer,
                runtime,
                allocator,
                true
            )).Single();
            Require(cancel ? extent > bytes : extent == bytes);
            await Configure(
                observer,
                runtime,
                allocator,
                cancel ? AllocatorControlTestNames.MinimumThreshold : Names.Threshold
            );
            if (cancel) await Kill();
            await hold.ResumeUntil(current);
            Term reason = await worker.Completion.WaitAsync(Search.Deadline);
            Require(reason.Equals(A(cancel ? Search.Killed : Search.Normal)));
            if (cancel)
                Require(current.IsCanceled);
            else if (output)
            {
                var matches = Cons.Items(await current).ToArray();
                Require(matches.Length == Names.SearchLength);
                for (int i = 0; i < matches.Length; i++) Require(matches[i].Equals(Tuple(I(i), I(1))));
            }
            else
                Require(await current is TupleTerm pattern && pattern.Items[0].Equals(A(mode)));
            Require(((Array)Call(arena, Names.Capture)!).Length == 0 && (int)Get(arena, Names.Live) == 0);
        }
        finally
        {
            if (current is null || !current.IsCompleted)
            {
                await Kill();
                if (current is not null) await hold.ResumeUntil(current);
            }
            await worker.Completion.WaitAsync(Search.Deadline);
        }
    }
}
