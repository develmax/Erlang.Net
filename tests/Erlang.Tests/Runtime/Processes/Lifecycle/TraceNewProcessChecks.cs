using static Erlang.Term;
using static Erlang.Tests.TraceNewProcessNames;
using Bifs = Erlang.Tests.ProcLibGuardNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Trace = Erlang.ProcessTraceNames;

namespace Erlang.Tests;

internal static class TraceNewProcessChecks
{
    internal static async Task Run()
    {
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Bifs.ErlangModule),
            RuntimeModuleSelection.Managed(Collector.Module)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        runtime.Modules.Register(
            Worker,
            Ping,
            1,
            (_, args) => ValueTask.FromResult(args[0])
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(Check);
        runtime.AssertManagedOnly();
    }

    private static async Task<bool> Check(ProcessContext parent)
    {
        var runtime = parent.Runtime;

        ValueTask<Term> Call(string name, params Term[] args) => runtime.Modules.Call(
            parent,
            Bifs.ErlangModule,
            name,
            args
        );

        ValueTask<Term> Internal(string name, params Term[] args) => runtime.Modules.Call(
            parent,
            Collector.Module,
            name,
            args
        );
        var mfa = Tuple(A(Worker), A(Ping), I(1));
        var events = List(A(Trace.Call));
        var flags = List(A(Trace.Arity), A(Trace.Call));
        var yes = A(Collector.True);
        var no = A(ProcLibHibernateLimitNames.False);

        async Task State(Term target, Term expectedFlags, Term expectedTracer)
        {
            Equal(Tuple(A(Trace.Flags), expectedFlags), await Call(Trace.Info, target, A(Trace.Flags)));
            Equal(Tuple(A(Trace.Tracer), expectedTracer), await Call(Trace.Info, target, A(Trace.Tracer)));
        }

        await using var earlier = new RuntimeNodeFoundationHostActor(runtime);
        await State(A(New), Nil.Value, Nil.Value);
        Equal(I(0), await Call(
            Trace.Configure,
            A(New),
            yes,
            List(A(Trace.Arity))
        ));
        await State(A(NewProcesses), List(A(Trace.Arity)), parent.Self);
        Equal(I(0), await Call(
            Trace.Configure,
            A(NewProcesses),
            no,
            List(A(Trace.Arity))
        ));
        await State(A(New), Nil.Value, Nil.Value);
        Equal(I(1), await Call(
            Trace.Pattern,
            mfa,
            yes,
            List(A(Trace.Global))
        ));
        Equal(I(0), await Call(
            Trace.Configure,
            A(New),
            yes,
            events
        ));
        await State(A(NewProcesses), events, parent.Self);
        await State(earlier.Process.Pid, Nil.Value, Nil.Value);
        await using var child = new RuntimeNodeFoundationHostActor(runtime);
        Equal(I(0), await Call(
            Trace.Configure,
            A(NewProcesses),
            no,
            events
        ));
        await State(A(New), Nil.Value, Nil.Value);
        await State(child.Process.Pid, events, parent.Self);
        await using var later = new RuntimeNodeFoundationHostActor(runtime);
        await State(later.Process.Pid, Nil.Value, Nil.Value);
        Equal(A(Hello), await child.InvokeAsync(c => runtime.Modules.Call(
            c,
            Worker,
            Ping,
            A(Hello)
        ).AsTask()));
        var message = await parent.ReceiveAsync<Term>(item => item, TimeSpan.FromSeconds(5)) ?? throw new TimeoutException(Failure);
        Equal(Tuple(
            A(Trace.Message),
            child.Process.Pid,
            A(Trace.Call),
            Tuple(A(Worker), A(Ping), List(A(Hello)))
        ), message);
        Equal(I(1), await Call(
            Trace.Pattern,
            mfa,
            no,
            List(A(Trace.Global))
        ));

        Pid retired;
        await using (var other = new RuntimeNodeFoundationHostActor(runtime))
        {
            retired = other.Process.Pid;
            var explicitTracer = List(A(Trace.Call), Tuple(A(Trace.Tracer), other.Process.Pid));
            Equal(I(0), await Call(
                Trace.Configure,
                A(New),
                yes,
                explicitTracer
            ));
            await State(A(New), events, other.Process.Pid);
            await using var held = new RuntimeNodeFoundationHostActor(runtime);
            Equal(I(0), await Call(
                Trace.Configure,
                A(NewProcesses),
                yes,
                List(A(Trace.Arity))
            ));
            await State(A(New), flags, parent.Self);
            await State(held.Process.Pid, events, other.Process.Pid);
            Equal(I(0), await Call(
                Trace.Configure,
                A(New),
                no,
                List(A(Trace.Arity), Tuple(A(Trace.Tracer), other.Process.Pid))
            ));
            await State(A(NewProcesses), events, other.Process.Pid);
            Equal(I(0), await Call(
                Trace.Configure,
                A(New),
                yes,
                flags
            ));
            Equal(I(0), await Call(
                Trace.Configure,
                A(NewProcesses),
                no,
                events
            ));
            await State(A(New), Nil.Value, Nil.Value);
            Equal(I(0), await Call(
                Trace.Configure,
                A(NewProcesses),
                yes,
                flags
            ));
            Equal(I(0), await Call(
                Trace.Configure,
                A(New),
                yes,
                explicitTracer
            ));
            await State(A(New), flags, other.Process.Pid);
        }
        await State(A(NewProcesses), Nil.Value, Nil.Value);
        Equal(I(0), await Call(
            Trace.Configure,
            A(NewProcesses),
            yes,
            List(A(Trace.Call), Tuple(A(Trace.Tracer), retired))
        ));
        await State(A(New), Nil.Value, Nil.Value);
        var session = (TupleTerm)await Internal(
            Create,
            A(SessionName),
            parent.Self,
            Nil.Value
        );
        try
        {
            Equal(I(0), await Internal(
                Trace.Configure,
                session,
                A(NewProcesses),
                yes,
                flags
            ));
            Equal(Tuple(A(Trace.Flags), flags), await Internal(
                Trace.Info,
                session,
                A(New),
                A(Trace.Flags)
            ));
            Equal(Tuple(A(Session), List(session.Items[1])), await Internal(
                Trace.Info,
                A(Any),
                A(NewProcesses),
                A(Session)
            ));
            await using var named = new RuntimeNodeFoundationHostActor(runtime);
            Equal(Tuple(A(Trace.Flags), flags), await Internal(
                Trace.Info,
                session,
                named.Process.Pid,
                A(Trace.Flags)
            ));
            await State(named.Process.Pid, Nil.Value, Nil.Value);
        }
        finally
        {
            Equal(yes, await Internal(Destroy, session));
        }
        Equal(Tuple(A(Session), Nil.Value), await Internal(
            Trace.Info,
            A(Any),
            A(New),
            A(Session)
        ));

        return true;
    }

    private static void Equal(Term expected, Term observed)
    {
        if (!expected.Equals(observed)) throw new InvalidOperationException($"{Failure} {expected} {observed}");
    }
}
