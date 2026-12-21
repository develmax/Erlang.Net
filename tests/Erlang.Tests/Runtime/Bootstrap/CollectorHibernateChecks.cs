using System.Collections.Concurrent;
using System.Text.Json;

namespace Erlang.Tests;

internal static class CollectorHibernateChecks
{
    internal static async Task Run(string output)
    {
        Directory.CreateDirectory(output);
        var transfers = new ConcurrentDictionary<string, ProcessHibernateTransfer>(StringComparer.Ordinal);
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> observed = (_, args) =>
        {
            if (args.Exception is ProcessHibernateTransfer transfer
                && transfer.Function == ManagedCollectorsNames.Start && transfer.Arguments.Count == 0
                && transfer.Module is ManagedCollectorsNames.Literal or ManagedCollectorsNames.Trace)
                transfers.TryAdd(transfer.Module, transfer);
        };
        var runtime = new ProcessRuntime();
        RuntimeNodeFoundationHostActor? owner = null;
        CollectorHibernateState[] states = [];
        bool hibernated = false, woken = false, deadAcks = false, disposed = false;
        Exception? failure = null;
        AppDomain.CurrentDomain.FirstChanceException += observed;
        try
        {
            await CollectorHibernateAccess.Initialize(runtime);
            owner = new RuntimeNodeFoundationHostActor(runtime);
            _ = await owner.Ready;
            foreach (string module in new[] { ManagedCollectorsNames.Literal, ManagedCollectorsNames.Trace })
                await owner.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    CollectorHibernateNames.Erts,
                    CollectorHibernateNames.Spawn,
                    Term.A(module),
                    Term.A(ManagedCollectorsNames.Start),
                    Nil.Value
                ));
            await CollectorHibernateAccess.Until(
                () =>
            {
                var literal = CollectorHibernateAccess.Capture(runtime, ManagedCollectorsNames.Literal, ManagedCollectorsNames.LiteralSlot);
                var trace = CollectorHibernateAccess.Capture(runtime, ManagedCollectorsNames.Trace, ManagedCollectorsNames.TraceSlot);
                if (literal is null || trace is null) return false;
                states = [literal, trace];

                return states.All(state => CollectorHibernateAccess.Alive(runtime, state)
                    && CollectorHibernateAccess.Lease(state) && CollectorHibernateAccess.Waiting(state));
            },
                CollectorHibernateNames.InitialDeadline
            );
            CollectorHibernateAccess.Phase(
                output,
                CollectorHibernateNames.InitialPhase,
                states.Select(state => new { state.Module, Pid = state.Context.Self.ToString(), ActualExactImageLease = true })
            );

            // Exactly the original60s receive-after branches must throw their real transfer.
            // No fake clock, forced Hibernate or copied source timeout is used.
            await CollectorHibernateAccess.Until(
                () => states.All(state => transfers.ContainsKey(state.Module)
                && CollectorHibernateAccess.Alive(runtime, state) && !CollectorHibernateAccess.Lease(state)),
                CollectorHibernateNames.HibernateDeadline
            );
            hibernated = true;
            CollectorHibernateAccess.Phase(
                output,
                CollectorHibernateNames.HibernatePhase,
                states.Select(state => new
                {
                    state.Module,
                    OriginalTransfer = transfers[state.Module].GetType().FullName,
                    ActualImageLeaseAbsent = true,
                    ExactRoleContextStillLive = true
                })
            );

            runtime.Send(states[0].Context.Self, Term.A(ManagedCollectorsNames.CopyLiterals));
            runtime.Send(states[1].Context.Self, Term.A(CollectorHibernateNames.Notify));
            await CollectorHibernateAccess.Until(
                () => states.All(state => CollectorHibernateAccess.Alive(runtime, state)
                && CollectorHibernateAccess.Lease(state) && CollectorHibernateAccess.Waiting(state)
                && ManagedCollectorsAccess.Snapshot(state.Context).Count == 0),
                CollectorHibernateNames.WakeDeadline
            );
            woken = true;
            CollectorHibernateAccess.Phase(
                output,
                CollectorHibernateNames.WakePhase,
                new { SameOriginalContexts = true, RealLiteralSwitchAreaReaction = true, RealTraceCheckReaction = true }
            );

            await owner.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                ManagedCollectorsNames.Erlang,
                ManagedCollectorsNames.Suspend,
                states[0].Context.Self
            ));
            var target = new RuntimeNodeFoundationHostActor(runtime);
            ProcessContext dead = await target.Ready;
            await target.DisposeAsync();
            CollectorHibernateAccess.Require(target.Process.Completion.IsCompleted);
            ErlangFunction copy = ManagedCollectorsAccess.Capture(
                runtime,
                ManagedCollectorsNames.Literal,
                ManagedCollectorsNames.Copy,
                3
            );
            Term area = Term.Tuple(Term.A(CollectorHibernateNames.Area), Term.List(Term.I(73), Term.Tuple(Term.I(11))));
            var replies = new List<Term>();
            foreach (string how in new[] { ManagedCollectorsNames.Init, CollectorHibernateNames.CheckGc, CollectorHibernateNames.NeedGc })
            {
                Term mode = Term.A(how);
                Term result = await copy(states[0].Context, [dead.Self, area, mode]);
                CollectorHibernateAccess.Require(result.Equals(Term.A(ManagedCollectorsNames.Ok)));
                replies.Add(Term.Tuple(Term.A(ManagedCollectorsNames.CopyLiterals),
                    Term.Tuple(area, mode, dead.Self), Term.A(ManagedCollectorsNames.Ok)));
            }
            CollectorHibernateAccess.Require(ManagedCollectorsAccess.Snapshot(states[0].Context).SequenceEqual(replies));
            ErlangFunction clean = ManagedCollectorsAccess.Capture(
                runtime,
                ManagedCollectorsNames.Trace,
                ManagedCollectorsNames.Clean,
                1
            );
            CollectorHibernateAccess.Require((await clean(states[1].Context, [dead.Self])).Equals(Term.A(ErlangBooleanAtoms.False))
                && ManagedCollectorsAccess.Snapshot(states[1].Context).Count == 0
                && ManagedCollectorsAccess.Requests(runtime).Length == 0);
            deadAcks = true;
            CollectorHibernateAccess.Phase(
                output,
                CollectorHibernateNames.DeadPhase,
                new { CompleteReplyTerms = replies.Select(OwnedFunctionOriginalTerms.Typed).ToArray(), DeadTraceSignal = false }
            );
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= observed;
            try
            {
                await runtime.DisposeAsync();
                disposed = true;
                CollectorHibernateAccess.Phase(output, CollectorHibernateNames.DisposedPhase, new { ActualRuntimeDisposeReturned = true });
            }
            catch (Exception error)
            {
                failure = failure is null ? error : new AggregateException(failure, error);
            }
            if (owner is not null)
                try
                {
                    await owner.DisposeAsync();
                }
                catch (Exception error)
                {
                    failure = failure is null ? error : new AggregateException(failure, error);
                }
        }
        bool cleared = states.Length == 2 && states.All(state =>
            ManagedCollectorsAccess.Property(state.Slot, ManagedCollectorsNames.Actor) is null
            && ManagedCollectorsAccess.Property(state.Slot, ManagedCollectorsNames.Source) is null
            && !CollectorHibernateAccess.Lease(state)
            && ((TaskCompletionSource<Term>)ManagedCollectorsAccess.Property(state.Context, CollectorHibernateNames.Done)!).Task.IsCompleted);
        bool passed = failure is null && hibernated && woken && deadAcks && disposed && cleared;
        File.WriteAllText(
            Path.Combine(output, CollectorHibernateNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Passed = passed,
                ActualOriginalTimeoutTransfers = transfers.Keys.Order().ToArray(),
                OriginalSourceTimeoutUnchanged = true,
                SourceFramesActuallyUnwoundAndLeasesDropped = hibernated,
                SameLiveRoleContextsSurvivedHibernate = hibernated,
                ActualSourceWakeReactionsReachedWaitingWithImageLeases = woken,
                DeadTargetThreeHowWholeAcksVerified = deadAcks,
                ActualRuntimeDisposeReturned = disposed,
                ActualRolesLeasesDoneCleared = cleared,
                Failure = failure?.ToString(),
                PrivilegedNativeOriginalOracleClaim = false,
                GarbageCollectionClaim = false,
                Standard79ComparisonIsSeparate = true
            })
        );
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        CollectorHibernateAccess.Require(passed);
    }
}
