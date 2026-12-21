namespace Erlang.Tests;

internal static class DebugLocksChecks
{
    internal static async Task Source()
    {
        await using var runtime = new ProcessRuntime();
        PreparedBeamImage? image = null;
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            DebugLocksAccess.Require(!registry.HasExport(DebugLocksNames.Module, DebugLocksNames.Clear, 0));
            image = scope.Prepare(() => registry.PrepareBeam(DebugLocksAccess.Beam(), new BeamDependencySelection([DebugLocksNames.Runtime])));
            DebugLocksAccess.Require(image.Name == DebugLocksNames.Module && image.NativePrimitiveExports.Count == DebugLocksNames.Signatures.Length);
            foreach (var s in DebugLocksNames.Signatures) DebugLocksAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                DebugLocksAccess.Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                var exports = registry.Exports.Where(e => e.Module == DebugLocksNames.Module).ToArray();
                DebugLocksAccess.Require(exports.Length == 6);
                foreach (var e in exports) DebugLocksAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
            });
        }
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term profile = await runtime.Modules.Call(
                context,
                DebugLocksNames.Runtime,
                DebugLocksNames.SystemInfo,
                Term.A(DebugLocksNames.LockCounting)
            );
            DebugLocksAccess.Require(profile.Equals(Term.A(DebugLocksNames.False)));
            foreach (var s in DebugLocksNames.Signatures)
            {
                Term[] args = Enumerable.Repeat<Term>(Nil.Value, s.Arity).ToArray();
                bool badarg = false;
                try
                {
                    Term value = await runtime.Modules.Call(
                        context,
                        DebugLocksNames.Module,
                        s.Function,
                        args
                    );
                    DebugLocksAccess.Require(s.Function != DebugLocksNames.Control && value.Equals(Term.A(DebugLocksNames.Error)));
                }
                catch (ErlangException error)
                {
                    if (error.StackTraceTerm is Cons { Head: TupleTerm { Items.Count: 4 } frame }) badarg = s.Function == DebugLocksNames.Control && error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)) && frame.Items[0].Equals(Term.A(DebugLocksNames.Module)) && frame.Items[1].Equals(Term.A(s.Function)) && frame.Items[2].Equals(Cons.From(args));
                    DebugLocksAccess.Require(badarg);
                }
            }

            return true;
        });
    }

    internal static async Task Owner()
    {
        var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        ProcessContext? saved = null;
        try
        {
            await runtime.InitializeModulesAsync(_ => { });
            await foreign.InitializeModulesAsync(_ => { });
            ErlangFunction body = DebugLocksAccess.Capture(runtime, DebugLocksNames.Collect, 0);
            await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
            {
                saved = await actor.Ready;
                await using var other = new RuntimeNodeFoundationHostActor(foreign);
                await other.InvokeAsync(async context =>
            {
                bool refused = false;
                try
                {
                    _ = await body(context, []);
                }
                catch (ArgumentException)
                {
                    refused = true;
                }
                DebugLocksAccess.Require(refused);

                return true;
            });
                await actor.InvokeAsync(async context =>
            {
                DebugLocksAccess.Cancel(context);
                bool refused = false;
                try
                {
                    _ = await body(context, []);
                }
                catch (OperationCanceledException)
                {
                    refused = true;
                }
                DebugLocksAccess.Require(refused);

                return true;
            });
            }
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                _ = await body(saved!, []);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            DebugLocksAccess.Require(closed);
        }
        finally
        {
            await runtime.DisposeAsync();
        }
    }
}
