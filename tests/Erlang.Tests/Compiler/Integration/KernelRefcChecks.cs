using System.Numerics;
using static Erlang.Tests.KernelRefcTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class KernelRefcChecks
{
    private const string Module = KernelRefcModule.Name;

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, SelectionContract);
        test(Callbacks, CounterLifecycle);
        test(BadInputs, ErrorContract);
        test(MapFrames, MapContract);
        test(MixedServer, () => ServerLifecycle(true));
        test(StrictServer, () => ServerLifecycle(false));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static MapTerm Entry(Term key, Term value) => new([new(key, value)]);

    private static Term State(Term counts) => Entry(A(Key), counts);

    private static Term Call(Term pid, string enabled) => Tuple(A(Key), pid, A(enabled));

    private static ValueTask<Term> Invoke(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            Module,
            function,
            arguments
        );

    private static Task<ProcessRuntime> Create(bool server = false, bool mixed = false)
    {
        List<RuntimeModuleSelection> modules =
        [
            RuntimeModuleSelection.Managed(Module, Dependencies),
            RuntimeModuleSelection.Managed(Internal),
            RuntimeModuleSelection.Managed(Maps),
            RuntimeModuleSelection.Managed(GenServerModule.Name)
        ];
        if (server)
        {
            static RuntimeModuleSelection Original(string module, string[] dependencies)
            {
                string file = module + LibraryProcessNames.Beam;
                byte[] image = LibrarySelectionHostData.Read(LibraryProcessNames.Prefix + file, LibraryProcessNames.Digests[file]);

                return RuntimeModuleSelection.BeamWithRegistryImports(module, image, dependencies);
            }
            modules.Add(RuntimeModuleSelection.Managed(Sys));
            modules.Add(RuntimeModuleSelection.Managed(ListBeamHostNames.Module));
            modules.Add(mixed ? Original(Gen, [ListBeamHostNames.Module, Maps, LibraryProcessNames.ProcessModule, Sys])
                : RuntimeModuleSelection.Managed(Gen));
            modules.Add(mixed ? Original(LibraryProcessNames.ProcessModule, [ListBeamHostNames.Module, Maps, Sys])
                : RuntimeModuleSelection.Managed(LibraryProcessNames.ProcessModule));
        }

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(modules),
            new RuntimeLibraryStartupOptions { ManagedOnly = !mixed },
            CancellationToken.None
        );
    }

    private static async Task SelectionContract()
    {
        foreach (string missing in Dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(item => item != missing));
            }
            catch (ArgumentException)
            {
                continue;
            }

            throw new InvalidOperationException(Failure);
        }
        await using var vm = await Create();
        var row = vm.LibrarySelection.Modules.Single(module => module.Module == Module);
        Require(row.Backend == RuntimeModuleBackend.Managed && row.InputSha256 is null && row.NativePrimitives.Count == 0);
        Require(row.ManagedAssemblies.Any(assembly => assembly.ModuleVersionId == typeof(KernelRefcModule).Module.ModuleVersionId));
        Require(row.Dependencies.Select(item => item.Module).ToHashSet().SetEquals(Dependencies));
        Require(row.Exports.Select(item => (item.Name, item.Arity)).ToHashSet().SetEquals(Exports));
        foreach (var (function, arity) in Exports)
            Require(vm.Modules.HasExport(Module, function, arity));
        vm.AssertManagedOnly();
    }

    private static async Task CounterLifecycle()
    {
        await using var vm = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await using var child = new RuntimeNodeFoundationHostActor(vm);
        var childPid = (await child.Ready).Self;
        await actor.InvokeAsync(async context =>
        {
            Term empty = State(new MapTerm([]));
            Term ignored = A(Ignored);

            Term Flagged(Term reply, Term state) => Tuple(A(Reply), reply, state);

            ValueTask<Term> Request(Term pid, string flag, Term state)
                => Invoke(
                    context,
                    HandleCall,
                    Call(pid, flag),
                    ignored,
                    state
                );

            ValueTask<Term> Observe() => vm.Modules.Call(
                context,
                ErlangModuleNames.Module,
                Stats,
                A(Key)
            );
            Equal(await Invoke(context, Init, Nil.Value), Tuple(A(Ok), empty));
            Equal(await Request(childPid, Invalid, empty), Flagged(A(ErlangErrorReasons.BadArgument), empty));
            Equal(await Request(childPid, False, empty), Flagged(A(False), empty));
            var first = (TupleTerm)await Request(childPid, True, empty);
            var counts = (MapTerm)((MapTerm)first.Items[2]).Get(A(Key));
            var reference = (ReferenceTerm)((TupleTerm)counts.Get(childPid)).Items[1];

            Term Active(Term count) => State(Entry(childPid, Tuple(count, reference)));
            Equal(first, Flagged(A(False), Active(I(1))));
            Require(await Observe() is Cons);
            Equal(await Request(childPid, True, Active(I(1))), Flagged(A(True), Active(I(2))));
            Equal(await Request(context.Self, False, Active(I(2))), Flagged(A(True), Active(I(2))));
            BigInteger large = BigInteger.One << 100;
            Equal(await Request(childPid, True, Active(new Integer(large))), Flagged(A(True), Active(new Integer(large + 1))));
            Equal(await Request(childPid, False, Active(I(2))), Flagged(A(True), Active(I(1))));

            Term Down(Term monitor) => Tuple(
                A(ProcessMessageTags.MonitorDown),
                monitor,
                A(ProcessMonitorKinds.Process),
                childPid,
                A(Normal)
            );
            vm.Send(context.Self, ignored);
            vm.Send(context.Self, Down(reference));
            Equal(await Request(childPid, False, Active(I(1))), Flagged(A(True), empty));
            Equal(await Observe(), A(Undefined));
            Equal((await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero))!, ignored);
            // OTP keeps a user-sent DOWN lookalike when the live monitor was removed.
            Equal((await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero))!, Down(reference));
            Require(context.Mailbox.Count == 0);

            // Once a real monitor has fired, [flush] removes the pending signal.
            var exiting = vm.Spawn(async target =>
            {
                await target.ReceiveAsync<Term>(value => value);

                return Nil.Value;
            });
            var firing = (TupleTerm)await Request(exiting.Pid, True, empty);
            vm.Send(context.Self, ignored);
            vm.Send(exiting.Pid, ignored);
            Equal(await exiting.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline), A(Normal));
            Require(context.Mailbox.Count == 2);
            Equal(await Request(exiting.Pid, False, firing.Items[2]), Flagged(A(True), empty));
            Equal((await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero))!, ignored);
            Require(context.Mailbox.Count == 0);

            var next = (TupleTerm)await Request(childPid, True, empty);
            var pending = (TupleTerm)await Request(childPid, True, next.Items[2]);
            var current = (MapTerm)((MapTerm)pending.Items[2]).Get(A(Key));
            var fresh = (ReferenceTerm)((TupleTerm)current.Get(childPid)).Items[1];
            Require(!reference.Equals(fresh));
            await child.DisposeAsync();
            Term down = (await context.ReceiveAsync<Term>(value => value, RuntimeNodeFoundationHostActorParameters.Deadline))!;
            Equal(down, Down(fresh));
            Equal(await Invoke(
                context,
                HandleInfo,
                down,
                pending.Items[2]
            ), Tuple(A(NoReply), empty));
            Equal(await Observe(), A(Undefined));
            Equal(await Invoke(
                context,
                HandleInfo,
                ignored,
                empty
            ), Tuple(A(NoReply), empty));
            Equal(await Invoke(
                context,
                HandleCast,
                ignored,
                empty
            ), Tuple(A(NoReply), empty));
            Equal(await Invoke(
                context,
                CodeChange,
                ignored,
                empty,
                ignored
            ), Tuple(A(Ok), empty));
            Equal(await Invoke(
                context,
                Terminate,
                ignored,
                empty
            ), A(Ok));

            return true;
        });
        vm.AssertManagedOnly();
    }

    private static async Task<Term> Trace(ValueTask<Term> operation, Term reason)
    {
        try
        {
            _ = await operation;
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Equal(error.Reason, reason);

            return error.StackTraceTerm;
        }

        throw new InvalidOperationException(ExpectedFailure);
    }

    private static Term Frame(
        string module,
        string function,
        Term arguments,
        int line
    )
    {
        var filename = module == Maps ? MapsFile : InternalFile;
        Term location = List(Tuple(A(KernelRefcTestNames.File), Term.String(filename)), Tuple(A(Line), I(line)));

        return Tuple(
            A(module),
            A(function),
            arguments,
            location
        );
    }

    private static Term MapError(Term function, Term source, int line)
        => Tuple(
            A(Maps),
            A(Map),
            List(function, source),
            List(
                Tuple(A(KernelRefcTestNames.File), Term.String(MapsFile)),
                Tuple(A(Line), I(line)),
                Tuple(A(ErlangErrorMetadataNames.ErrorInfo), Entry(A(ErrorModule), A(Formatter)))
            )
        );

    private static async Task ErrorContract()
    {
        await using var vm = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            Term bad = A(Bad);
            Term badMap = Tuple(A(ErlangErrorReasons.BadMap), bad);
            Equal(await Trace(Invoke(context, Init, bad), A(ErlangErrorReasons.FunctionClause)), List(Frame(
                Module,
                Init,
                List(bad),
                52
            )));
            foreach (var flag in new[] { True, False })
            {
                ValueTask<Term> Request(Term counts) => Invoke(
                    context,
                    HandleCall,
                    Call(context.Self, flag),
                    bad,
                    State(counts)
                );
                bool start = flag == True;
                string helper = start ? DoStart : DoStop;
                Term caller = Frame(
                    Module,
                    HandleCall,
                    I(3),
                    start ? 61 : 58
                );
                Equal(await Trace(Request(bad), badMap), List(Tuple(
                    A(Module),
                    A(helper),
                    I(3),
                    Nil.Value
                ), caller));
                Term mismatch = Tuple(A(ErlangErrorReasons.CaseClause), bad);
                Equal(await Trace(Request(Entry(context.Self, bad)), mismatch), List(Frame(
                    Module,
                    helper,
                    I(3),
                    start ? 92 : 107
                ), caller));
                var stack = await Trace(Request(Entry(context.Self, Tuple(bad, A(Reference)))), A(ErlangErrorReasons.BadArithmetic));
                Equal(((Cons)stack).Tail, List(Frame(
                    Module,
                    helper,
                    I(3),
                    start ? 103 : 121
                ), caller));
            }
            Term down = Tuple(
                A(ProcessMessageTags.MonitorDown),
                A(Reference),
                A(ProcessMonitorKinds.Process),
                context.Self,
                A(Normal)
            );
            Term handler = Frame(
                Module,
                HandleInfo,
                I(2),
                75
            );
            var invalid = (Cons)await Trace(Invoke(
                context,
                HandleInfo,
                down,
                bad
            ), badMap);
            var cleanup = (FunctionTerm)((Cons)((TupleTerm)invalid.Head).Items[2]).Head;
            Require(cleanup.Arity == 2 && cleanup.Environment.Single().Equals(context.Self));
            Equal(invalid, List(MapError(cleanup, bad, 1303), handler));
            var nested = (Cons)await Trace(Invoke(
                context,
                HandleInfo,
                down,
                State(bad)
            ), badMap);
            Equal(nested.Tail, List(
                Frame(
                    Module,
                    Cleanup,
                    I(3),
                    125
                ),
                Frame(
                    Maps,
                    MapHelper,
                    I(3),
                    942
                ),
                Frame(
                    Maps,
                    Map,
                    I(2),
                    927
                ),
                handler
            ));

            return true;
        });
        vm.AssertManagedOnly();
    }

    private static async Task MapContract()
    {
        await using var vm = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            var bad = A(Bad);

            ValueTask<Term> Run(Term callback, Term source) => vm.Modules.Call(
                context,
                Maps,
                Map,
                callback,
                source
            );
            Equal(await Trace(Run(bad, bad), A(ErlangErrorReasons.BadArgument)), List(MapError(bad, bad, 1300)));
            var callback = new FunctionTerm(2, (_, items) => items[0].Equals(I(3))
                ? throw new ErlangException(bad)
                : ValueTask.FromResult(items[1]));
            var malformed = Tuple(I(1), bad, bad);
            Equal(
                await Trace(Run(callback, malformed), Tuple(A(ErlangErrorReasons.BadMap), malformed)),
                List(MapError(callback, malformed, 1303))
            );
            Term helper = Frame(
                Maps,
                MapHelper,
                I(3),
                942
            );
            Term iter = Tuple(I(3), bad, A(None));
            Term caller = Frame(
                Maps,
                Map,
                I(2),
                930
            );
            Equal(await Trace(Run(callback, iter), bad), List(helper, caller));
            iter = Tuple(I(1), bad, Tuple(I(2), bad, iter));
            Equal(await Trace(Run(callback, iter), bad), List(helper, helper, caller));
            Equal(await Trace(Run(callback, Entry(I(3), bad)), bad), List(helper, Frame(
                Maps,
                Map,
                I(2),
                927
            )));

            return true;
        });
        vm.AssertManagedOnly();
    }

    private static async Task ServerLifecycle(bool mixed)
    {
        await using var vm = await Create(server: true, mixed: mixed);
        Require(vm.LibrarySelection.Modules.Count(row => row.Backend == RuntimeModuleBackend.Beam) == (mixed ? 2 : 0));
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            var started = (TupleTerm)await Invoke(context, StartLink);
            var pid = (Pid)started.Items[1];
            Equal(started, Tuple(A(Ok), pid));
            Equal(await Invoke(context, StartLink), Tuple(A(ErlangExceptionClasses.Error), Tuple(A(AlreadyStarted), pid)));
            Equal(await Invoke(context, Key, A(Invalid)), A(ErlangErrorReasons.BadArgument));

            ValueTask<Term> Enable(string flag) => vm.Modules.Call(
                context,
                ErlangModuleNames.Module,
                Flag,
                A(Key),
                A(flag)
            );
            Equal(await Enable(True), A(False));
            Equal(await Enable(True), A(True));
            Term state = await vm.Modules.Call(
                context,
                Sys,
                GetState,
                A(Module)
            );
            var reference = (ReferenceTerm)((TupleTerm)((MapTerm)((MapTerm)state).Get(A(Key))).Get(context.Self)).Items[1];
            Equal(state, State(Entry(context.Self, Tuple(I(2), reference))));
            Equal(await Enable(False), A(True));
            Equal(await Enable(False), A(True));
            Equal(await Enable(False), A(False));
            Equal(await vm.Modules.Call(
                context,
                Sys,
                GetState,
                A(Module)
            ), State(new MapTerm([])));
            Equal(await vm.Modules.Call(
                context,
                GenServerModule.Name,
                Stop,
                A(Module)
            ), A(Ok));
            Equal(await vm.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangModuleNames.WhereIs,
                A(Module)
            ), A(Undefined));

            return true;
        });
        if (!mixed)
            vm.AssertManagedOnly();
    }
}
