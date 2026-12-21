namespace Erlang.Tests;

internal static class DebuggerDisabledChecks
{
    internal static async Task Run()
    {
        var runtime = new ProcessRuntime();
        var foreign = new ProcessRuntime();
        ProcessContext? retained = null;
        try
        {
            PreparedBeamImage? image = null;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                (registry, scope) =>
            {
                DebuggerDisabledAccess.Require(!registry.HasExport(DebuggerDisabledTestNames.Module, "supported", 0));
                image = scope.Prepare(() => registry.PrepareBeam(DebuggerDisabledAccess.Beam(), new BeamDependencySelection(["erlang"])));
                DebuggerDisabledAccess.Require(image.Name == DebuggerDisabledTestNames.Module
                    && image.NativePrimitiveExports.Count == DebuggerDisabledTestNames.Signatures.Length
                    && new HashSet<BeamFunctionSignature>(DebuggerDisabledTestNames.Signatures
                        .Select(s => new BeamFunctionSignature(s.Function, s.Arity))).SetEquals(image.NativePrimitiveExports));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    DebuggerDisabledAccess.Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                });
            }
            );
            await foreign.InitializeModulesAsync(_ => { });
            ErlangFunction captured = DebuggerDisabledAccess.Capture(runtime);
            await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
            {
                retained = await actor.Ready;
                await actor.InvokeAsync(async context =>
                {
                    foreach (var signature in DebuggerDisabledTestNames.Signatures)
                    {
                        Term[] args = Enumerable.Repeat<Term>(Nil.Value, signature.Arity).ToArray();
                        try
                        {
                            Term result = await runtime.Modules.Call(
                                context,
                                DebuggerDisabledTestNames.Module,
                                signature.Function,
                                args
                            );
                            DebuggerDisabledAccess.Require(signature.Function == "supported"
                                && result.Equals(Term.A(ErlangBooleanAtoms.False)));
                        }
                        catch (ErlangException error)
                        {
                            DebuggerDisabledAccess.Require(signature.Function != "supported"
                                && error.ExceptionClass == ErlangExceptionClasses.Error
                                && error.Reason.Equals(Term.A(ErlangErrorReasons.UndefinedFunction)));
                        }
                        DebuggerDisabledAccess.Require(ReferenceEquals(
                            runtime.Modules.SourceOwner(DebuggerDisabledTestNames.Module, signature.Function, signature.Arity), image));
                    }

                    return true;
                });
                await using var other = new RuntimeNodeFoundationHostActor(foreign);
                await other.InvokeAsync(async context =>
                {
                    bool refused = false;
                    try
                    {
                        _ = await captured(context, []);
                    }
                    catch (ArgumentException)
                    {
                        refused = true;
                    }
                    DebuggerDisabledAccess.Require(refused);

                    return true;
                });
                await actor.InvokeAsync(async context =>
                {
                    DebuggerDisabledAccess.Cancel(context);
                    bool refused = false;
                    try
                    {
                        _ = await captured(context, []);
                    }
                    catch (OperationCanceledException)
                    {
                        refused = true;
                    }
                    DebuggerDisabledAccess.Require(refused);

                    return true;
                });
            }
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                _ = await captured(retained!, []);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            DebuggerDisabledAccess.Require(closed);
        }
        finally
        {
            try
            {
                await runtime.DisposeAsync();
            }
            finally
            {
                await foreign.DisposeAsync();
            }
        }
    }
}
