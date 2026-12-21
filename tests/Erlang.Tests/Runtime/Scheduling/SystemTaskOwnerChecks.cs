extern alias NifNativeBackend;

using System.Reflection;
namespace Erlang.Tests;

internal static class SystemTaskOwnerChecks
{
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(SystemTaskOwnerNames.Failure);
    }

    private static ValueTask<Term> Request(
        ProcessContext c,
        Pid target,
        string priority,
        Term operation
    )
     => c.Runtime.Modules.Call(
         c,
         SystemTaskOwnerNames.Module,
         SystemTaskOwnerNames.Request,
         target,
         Term.A(priority),
         operation
     );

    private static ValueTask<Term> Bind(ProcessContext c, int lane) => c.Runtime.Modules.Call(
        c,
        SystemTaskOwnerNames.Runtime,
        SystemTaskOwnerNames.Flag,
        Term.A(SystemTaskOwnerNames.Scheduler),
        Term.I(lane)
    );

    private static Term Operation(string kind, int id) => kind == SystemTaskOwnerNames.Gc
     ? Term.Tuple(Term.A(kind), Term.I(id), Term.A(SystemTaskOwnerNames.Minor))
     : Term.Tuple(Term.A(kind), Term.I(id));

    private static bool IsReply(Term value, string kind, int id) => value is TupleTerm { Items.Count: 3 } t
     && t.Items[0].Equals(Term.A(kind)) && t.Items[1].Equals(Term.I(id));

    private static ushort MinorCount(ProcessContext c)
    {
        object policy = typeof(ProcessContext).GetProperty(SystemTaskOwnerNames.Policy, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(c)!;

        return (ushort)policy.GetType().GetField(SystemTaskOwnerNames.MinorField, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(policy)!;
    }

    internal static async Task Binding()
    {
        await using var runtime = new ProcessRuntime();
        Require(!runtime.Modules.HasExport(SystemTaskOwnerNames.Module, SystemTaskOwnerNames.Request, 3));
        await runtime.InitializeModulesAsync(registry =>
      {
          RuntimeBootstrapInternalSystemTasks428.Register(runtime, registry);
          RuntimeBootstrapInternalSystemTasks428.Register(runtime, registry);
      });
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        bool refused = false;
        try
        {
            RuntimeBootstrapInternalSystemTasks428.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async c =>
        {
            foreach (string f in new[] { SystemTaskOwnerNames.Check, SystemTaskOwnerNames.Handle })
            {
                bool notsup = false;
                try
                {
                    if (f == SystemTaskOwnerNames.Check) await runtime.Modules.Call(
                        c,
                        SystemTaskOwnerNames.Module,
                        f,
                        Term.I(0),
                        Term.I(0)
                    );
                    else await runtime.Modules.Call(
                        c,
                        SystemTaskOwnerNames.Module,
                        f,
                        Term.Tuple()
                    );
                }
                catch (ErlangException error)
                {
                    notsup = error.Reason.Equals(Term.A(SystemTaskOwnerNames.NotSupported));
                }
                Require(notsup);
            }
            Require((await Request(
                c,
                c.Self,
                SystemTaskOwnerNames.Normal,
                Operation(SystemTaskOwnerNames.Test, 0)
            )).Equals(Term.A(SystemTaskOwnerNames.Ok)));
            Term? reply = await c.Mailbox.ReceiveAsync<Term>(v => IsReply(v, SystemTaskOwnerNames.Test, 0) ? v : null, SystemTaskOwnerNames.Deadline, c.Cancellation);
            Require(reply!.Equals(Term.Tuple(Term.A(SystemTaskOwnerNames.Test), Term.I(0), Term.A(SystemTaskOwnerNames.True))));

            return true;
        });
    }

    internal static async Task Priority()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalSystemTasks428.Register(runtime, registry));
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext t = await target.Ready;
        await requester.InvokeAsync(async c => await Bind(c, 1));
        await target.InvokeAsync(async c => await Bind(c, 2));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? held = null;
        try
        {
            held = target.Invoke(c =>
         {
             entered.Set();
             Require(release.Wait(SystemTaskOwnerNames.Deadline));

             return true;
         });
            Require(entered.Wait(SystemTaskOwnerNames.Deadline));
            await requester.InvokeAsync(async c =>
            {
                string[] order = [SystemTaskOwnerNames.Low, SystemTaskOwnerNames.Normal, SystemTaskOwnerNames.High, SystemTaskOwnerNames.Maximum];
                for (int i = 0; i < order.Length; i++) Require((await Request(
                    c,
                    t.Self,
                    order[i],
                    Operation(SystemTaskOwnerNames.Test, i)
                )).Equals(Term.A(SystemTaskOwnerNames.Ok)));
                Require(await c.Mailbox.ReceiveAsync<Term>(v => v is TupleTerm x && x.Items[0].Equals(Term.A(SystemTaskOwnerNames.Test)) ? v : null, TimeSpan.Zero, c.Cancellation) is null);

                return true;
            });
            release.Set();
            Require(await held);
            await requester.InvokeAsync(async c =>
            {
                for (int i = 3; i >= 0; i--)
                {
                    Term? reply = await c.Mailbox.ReceiveAsync<Term>(
                        v => v is TupleTerm x && x.Items[0].Equals(Term.A(SystemTaskOwnerNames.Test)) ? v : null,
                        SystemTaskOwnerNames.Deadline,
                        c.Cancellation
                    );
                    Require(reply!.Equals(Term.Tuple(Term.A(SystemTaskOwnerNames.Test), Term.I(i), Term.A(SystemTaskOwnerNames.True))));
                }

                return true;
            });
            await target.InvokeAsync(async c => RequireNormal(await runtime.Modules.Call(
                c,
                SystemTaskOwnerNames.Runtime,
                SystemTaskOwnerNames.Info,
                c.Self,
                Term.A(SystemTaskOwnerNames.Priority)
            )));
        }
        finally
        {
            release.Set();
            if (held is not null) await held;
        }
    }

    private static bool RequireNormal(Term value)
    {
        Require(value.Equals(Term.Tuple(Term.A(SystemTaskOwnerNames.Priority), Term.A(SystemTaskOwnerNames.Normal))));

        return true;
    }

    internal static async Task Death()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalSystemTasks428.Register(runtime, registry));
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext t = await target.Ready;
        await requester.InvokeAsync(async c => await Bind(c, 1));
        await target.InvokeAsync(async c => await Bind(c, 2));
        ushort before = MinorCount(t);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? held = null;
        try
        {
            held = target.Invoke(c =>
         {
             entered.Set();
             Require(release.Wait(SystemTaskOwnerNames.Deadline));

             return true;
         });
            Require(entered.Wait(SystemTaskOwnerNames.Deadline));
            await requester.InvokeAsync(async c =>
            {
                ReferenceTerm monitor = runtime.Monitor(c, t.Self);
                Require((await Request(
                    c,
                    t.Self,
                    SystemTaskOwnerNames.Normal,
                    Operation(SystemTaskOwnerNames.Gc, 1)
                )).Equals(Term.A(SystemTaskOwnerNames.Ok)));
                runtime.Exit(c, t.Self, Term.A(SystemTaskOwnerNames.Kill));
                Term? first = await c.Mailbox.ReceiveAsync<Term>(_ => _, SystemTaskOwnerNames.Deadline, c.Cancellation);
                Require(first!.Equals(Term.Tuple(Term.A(SystemTaskOwnerNames.Gc), Term.I(1), Term.A(SystemTaskOwnerNames.False))));
                Term? down = await c.Mailbox.ReceiveAsync<Term>(
                    v => v is TupleTerm { Items.Count: 5 } x && x.Items[0].Equals(Term.A(SystemTaskOwnerNames.Down)) && x.Items[1].Equals(monitor) ? v : null,
                    SystemTaskOwnerNames.Deadline,
                    c.Cancellation
                );
                Require(down is not null && MinorCount(t) == before);

                return true;
            });
            release.Set();
            Require(await held);
            Require((await target.Process.Completion.WaitAsync(SystemTaskOwnerNames.Deadline)).Equals(Term.A(SystemTaskOwnerNames.Killed)));
        }
        finally
        {
            release.Set();
            if (held is not null) await held;
        }
    }


    private static async Task<ProcessContext[]> TraceStartup514(ProcessRuntime runtime)
    {
        var records = new TaskCompletionSource<Term[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tracerReady = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle tracer = runtime.Spawn(async context =>
        {
            tracerReady.TrySetResult(context);
            try
            {
                var actual = new Term[SystemTaskOwnerNames.TraceEvents514];
                for (int index = 0; index < actual.Length; index++)
                    actual[index] = (await context.ReceiveAsync<Term>(value => value, SystemTaskOwnerNames.Deadline))!;
                records.TrySetResult(actual);
                await stop.Task.WaitAsync(SystemTaskOwnerNames.Deadline);
            }
            catch (Exception failure)
            {
                records.TrySetException(failure);
                throw;
            }

            return Nil.Value;
        });
        ProcessContext tracerContext = await tracerReady.Task.WaitAsync(SystemTaskOwnerNames.Deadline);
        object gate = ManagedCollectorsAccess.Field(runtime, ManagedCollectorPrestartNames.Gate)!;
        ProcessContext parent;
        lock (gate)
            parent = (ProcessContext)((System.Collections.IDictionary)ManagedCollectorsAccess.Field(runtime, ManagedCollectorPrestartNames.Processes)!)[runtime.InitializationPid]!;
        object tracing = ManagedCollectorsAccess.Property(runtime, SystemTaskOwnerNames.Tracing514)!;

        object? TraceCall(string methodName, params object?[] arguments)
            => ManagedCollectorsAccess.Invoke(
                tracing,
                tracing.GetType(),
                methodName,
                arguments
            );
        object[] slots = ((Array)ManagedCollectorsAccess.Field(runtime, SystemTaskOwnerNames.HandlerSlots514)!).Cast<object>().ToArray();
        Require(slots.Length == SystemTaskOwnerNames.HandlerCount514);
        PreparedBeamImage image = (PreparedBeamImage)runtime.Modules.SourceOwner(SystemTaskOwnerNames.HandlerModule514, ManagedCollectorsNames.Start, 0)!;
        ProcessContext[] actors = new ProcessContext[slots.Length];
        try
        {
            // Same actual bytes/hash, independently prepared but never published:
            // source identity must be refused before any privileged role starts.
            using (Stream source = typeof(SystemTaskOwnerChecks).Assembly.GetManifestResourceStream(SystemTaskOwnerNames.HandlerPrefix + SystemTaskOwnerNames.HandlerBeam)!)
            using (var memory = new MemoryStream())
            {
                source.CopyTo(memory);
                byte[] bytes = memory.ToArray();
                Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) == SystemTaskOwnerNames.HandlerHash);
                await using PreparedBeamImage unpublished = runtime.Modules.PrepareBeam(bytes,
                    new BeamDependencySelection([SystemTaskOwnerNames.Runtime, SystemTaskOwnerNames.Module]));
                bool refused = false;
                try
                {
                    ManagedCollectorsAccess.Invoke(
                        runtime,
                        typeof(ProcessRuntime),
                        SystemTaskOwnerNames.StartHandlers514,
                        unpublished
                    );
                }
                catch (InvalidOperationException)
                {
                    refused = true;
                }
                Require(refused && slots.All(slot => ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Actor) is null
                    && ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Source) is null
                    && ManagedCollectorsAccess.Property(slot, ManagedCollectorPrestartNames.Reservation) is null));
            }
            TraceCall(SystemTaskOwnerNames.SetTracer514, tracer.Pid);
            TraceCall(
                SystemTaskOwnerNames.TraceSet514,
                parent,
                Term.A(SequenceTraceNames.Label),
                Term.I(SystemTaskOwnerNames.TraceLabel514)
            );
            TraceCall(
                SystemTaskOwnerNames.TraceSet514,
                parent,
                Term.A(SequenceTraceNames.Send),
                Term.A(SystemTaskOwnerNames.True)
            );
            TraceCall(
                SystemTaskOwnerNames.TraceSet514,
                parent,
                Term.A(SequenceTraceNames.Receive),
                Term.A(SystemTaskOwnerNames.True)
            );
            TraceCall(
                SystemTaskOwnerNames.TraceSet514,
                parent,
                Term.A(SequenceTraceNames.Serial),
                Term.Tuple(Term.I(0), Term.I(0))
            );
            Term groupLeader = runtime.GetGroupLeader(parent);
            RuntimeBootstrapInternalSystemTasks428.StartOriginalHandlers(runtime);
            lock (gate)
                for (int index = 0; index < slots.Length; index++)
                {
                    object slot = slots[index];
                    actors[index] = (ProcessContext)ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Actor)!;
                    Require(actors[index] is not null && ReferenceEquals(ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Source), image)
                        && ManagedCollectorsAccess.Property(slot, ManagedCollectorPrestartNames.Reservation) is not null);
                    object actualPriority = ManagedCollectorsAccess.Property(actors[index], SystemTaskOwnerNames.SchedulingPriority514)!;
                    Require(actualPriority.ToString() == SystemTaskOwnerNames.StartupPriorities514[index]
                        && Equals(actualPriority, ManagedCollectorsAccess.Property(slot, SystemTaskOwnerNames.SlotPriority514)));
                }
            Require(actors.Select(actor => actor.Self).Distinct().Count() == SystemTaskOwnerNames.HandlerCount514);
            RuntimeBootstrapInternalSystemTasks428.StartOriginalHandlers(runtime);
            lock (gate)
                for (int index = 0; index < slots.Length; index++)
                    Require(ReferenceEquals(ManagedCollectorsAccess.Property(slots[index], ManagedCollectorsNames.Actor), actors[index]));
            Term[] actual = await records.Task.WaitAsync(SystemTaskOwnerNames.Deadline);
            var references = new HashSet<Term>();

            Term Notice(
                string kind,
                long previous,
                long serial,
                Term sender,
                Term destination,
                Term message
            )
                => Term.Tuple(
                    Term.A(SequenceTraceNames.Message),
                    Term.I(SystemTaskOwnerNames.TraceLabel514),
                    Term.Tuple(
                        Term.A(kind),
                        Term.Tuple(Term.I(previous), Term.I(serial)),
                        sender,
                        destination,
                        message
                    )
                );
            for (int index = 0; index < actors.Length; index++)
            {
                int offset = index * SystemTaskOwnerNames.TraceEventsPerHandler514;
                Require(actual[offset] is TupleTerm { Items.Count: 3 } notification && notification.Items[2] is TupleTerm { Items.Count: 5 });
                var details = (TupleTerm)((TupleTerm)actual[offset]).Items[2];
                Require(details.Items[4] is TupleTerm { Items.Count: 8 });
                var requestActual = (TupleTerm)details.Items[4];
                Term reference = requestActual.Items[1];
                Require(reference is ReferenceTerm && references.Add(reference));
                Term request = Term.Tuple(
                    Term.A(SequenceTraceNames.SpawnRequest),
                    reference,
                    parent.Self,
                    groupLeader,
                    Term.Tuple(Term.A(SystemTaskOwnerNames.HandlerModule514), Term.A(ManagedCollectorsNames.Start), Term.I(0)),
                    Nil.Value,
                    Term.A(SequenceTraceNames.SpawnReply),
                    Nil.Value
                );
                Term reply = Term.Tuple(
                    Term.A(SequenceTraceNames.SpawnReply),
                    reference,
                    Term.A(SystemTaskOwnerNames.Ok),
                    actors[index].Self
                );
                var serials = SystemTaskOwnerNames.StartupSerials514[index];
                Term[] expected = [
                    Notice(
                        SequenceTraceNames.Send,
                        serials.PreviousRequest,
                        serials.Request,
                        parent.Self,
                        actors[index].Self,
                        request
                    ),
                    Notice(
                        SequenceTraceNames.Receive,
                        serials.PreviousRequest,
                        serials.Request,
                        parent.Self,
                        actors[index].Self,
                        request
                    ),
                    Notice(
                        SequenceTraceNames.Send,
                        serials.PreviousReply,
                        serials.Reply,
                        actors[index].Self,
                        parent.Self,
                        reply
                    ),
                    Notice(
                        SequenceTraceNames.Receive,
                        serials.PreviousReply,
                        serials.Reply,
                        actors[index].Self,
                        parent.Self,
                        reply
                    )
                ];
                for (int field = 0; field < expected.Length; field++) Require(actual[offset + field].Equals(expected[field]));
            }
            Require(ManagedCollectorsAccess.Snapshot(tracerContext).Count == 0);

            return actors;
        }
        finally
        {
            try
            {
                TraceCall(
                    SystemTaskOwnerNames.TraceSet514,
                    parent,
                    Term.A(SequenceTraceNames.Token),
                    Nil.Value
                );
                TraceCall(SystemTaskOwnerNames.SetTracer514, Term.A(SystemTaskOwnerNames.False));
            }
            finally
            {
                stop.TrySetResult();
                await tracer.Completion.WaitAsync(SystemTaskOwnerNames.Deadline);
            }
        }
    }

    internal static async Task DirtySignals()
    {
        await using var runtime = new ProcessRuntime(2);
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
        {
            await runtime.InitializeModulesAsync(_ =>
            {
                {
                    RuntimeBootstrapInternalSystemTasks428.Register(runtime, registry);
                }
                {
                    RuntimeBootstrapProcessAlive425.Register(runtime, registry);
                }
            });
            using var stream = typeof(SystemTaskOwnerChecks).Assembly.GetManifestResourceStream(SystemTaskOwnerNames.HandlerPrefix + SystemTaskOwnerNames.HandlerBeam)!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            byte[] image = bytes.ToArray();
            Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image)) == SystemTaskOwnerNames.HandlerHash);
            PreparedBeamImage handler = scope.Prepare(() => registry.PrepareBeam(image, new BeamDependencySelection([SystemTaskOwnerNames.Runtime, SystemTaskOwnerNames.Module])));

            return _ =>
            {
                Require(handler.NativePrimitiveExports.Count == 0 && registry.PublishPreparedBeam([handler]).Status == BeamPublicationStatus.Published);
            };
        }
        );
        ProcessContext[] startupActors514 = await TraceStartup514(runtime);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext t = await target.Ready;
        await requester.InvokeAsync(async c => await Bind(c, 1));
        await target.InvokeAsync(async c => await Bind(c, 2));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? dirty = null;
        try
        {
            dirty = target.InvokeAsync(async c =>
            {
                await DirtyNativeAccess.Schedule(
                    c,
                    SystemTaskOwnerNames.Cpu,
                    [],
                    (actual, _) =>
       {
           Require(ReferenceEquals(actual, t) && DirtyNativeAccess.Kind(actual) == SystemTaskOwnerNames.Cpu && !DirtyNativeAccess.NormalTurn(actual));
           entered.Set();
           Require(release.Wait(SystemTaskOwnerNames.Deadline));

           return Nil.Value;
       }
                );

                return true;
            });
            Require(entered.Wait(SystemTaskOwnerNames.Deadline));
            Action verifyDeferredBacking = NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingChecks.PrepareDirtyTarget(t);
            await requester.InvokeAsync(async c =>
            {
                ReferenceTerm reference = runtime.MakeReference();
                Require((await runtime.Modules.Call(
                    c,
                    SystemTaskOwnerNames.Module,
                    SystemTaskOwnerNames.Alive,
                    t.Self,
                    reference
                )).Equals(Term.A(SystemTaskOwnerNames.Ok)));
                Term? reply = await c.Mailbox.ReceiveAsync<Term>(v => v is TupleTerm { Items.Count: 2 } x && x.Items[0].Equals(reference) ? v : null, SystemTaskOwnerNames.Deadline, c.Cancellation);
                Require(reply!.Equals(Term.Tuple(reference, Term.A(SystemTaskOwnerNames.True))));
                // The actual physical worker is still held: only the genuine selected source
                // handler can admit this target's pending ordered liveness control here.
                Require(!release.IsSet && dirty is { IsCompleted: false });
                verifyDeferredBacking();

                return true;
            });
            release.Set();
            Require(await dirty);
        }
        finally
        {
            release.Set();
            if (dirty is not null) await dirty;
        }
        await target.DisposeAsync();
        await requester.DisposeAsync();
        await runtime.DisposeAsync();
        foreach (object slot in (Array)ManagedCollectorsAccess.Field(runtime, SystemTaskOwnerNames.HandlerSlots514)!)
            foreach (string member in new[] { ManagedCollectorsNames.Actor, ManagedCollectorsNames.Source, ManagedCollectorPrestartNames.Reservation })
                Require(ManagedCollectorsAccess.Property(slot, member) is null);
        foreach (ProcessContext actor in startupActors514)
        {
            Require((bool)ManagedCollectorsAccess.Property(actor, SystemTaskOwnerNames.Terminated514)!);
            var unwound = (TaskCompletionSource)ManagedCollectorsAccess.Property(actor, ManagedCollectorPrestartNames.Unwound)!;
            // Dispose may return before an ordinary actor finishes its CLR
            // continuation (self-disposal is supported). Join physical unwind
            // before inspecting its completion; logical termination stays checked.
            await unwound.Task.WaitAsync(SystemTaskOwnerNames.Deadline);
            Require(unwound.Task.IsCompletedSuccessfully);
        }
    }
}
