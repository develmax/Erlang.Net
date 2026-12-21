namespace Erlang.Tests;

internal static class InterpreterCodeChecks
{
    internal static async Task Run()
    {
        var runtime = new ProcessRuntime();
        ProcessContext? context = null;
        try
        {
            Require(!runtime.Modules.HasExport(InterpreterCodeNames.Module, InterpreterCodeNames.CoverageSupport, 0));
            PreparedBeamImage? prepared = null;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                (registry, scope) =>
            {
                // The unchanged source image's whole import selection is explicit.
                var imports = System.Text.Json.JsonSerializer.Deserialize<string[]>(
                    LibraryDependencyOriginalHostChecks.ReadRetainedResource(LibraryDependencyOriginalNames.Dependencies))!;
                prepared = scope.Prepare(() => registry.PrepareBeam(InterpreterCodeResources.Read(), new BeamDependencySelection(imports)));
                var expected = new HashSet<BeamFunctionSignature>
                            {
                                new(InterpreterCodeNames.CoverageSupport, 0), new(InterpreterCodeNames.Mode, 0),
                                new(InterpreterCodeNames.Mode, 1), new(InterpreterCodeNames.SingleArgument[1], 1),
                                new(InterpreterCodeNames.GetCoverage, 2), new(InterpreterCodeNames.SingleArgument[2], 1),
                                new(InterpreterCodeNames.SingleArgument[3], 1)
                            };
                Require(prepared.Name == InterpreterCodeNames.Module && prepared.NativePrimitiveExports.Count == 7
                    && expected.SetEquals(prepared.NativePrimitiveExports));
                Require(!registry.HasExport(InterpreterCodeNames.Module, InterpreterCodeNames.CoverageSupport, 0));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    Require(registry.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
                });
            }
            );
            await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
            {
                context = await actor.Ready;
                await actor.InvokeAsync(async caller =>
                {
                    Require((await runtime.Modules.Call(caller, InterpreterCodeNames.Module, InterpreterCodeNames.CoverageSupport))
                        .Equals(Term.A(ErlangBooleanAtoms.False)));
                    Require(ReferenceEquals(runtime.Modules.SourceOwner(InterpreterCodeNames.Module, InterpreterCodeNames.CoverageSupport, 0), prepared));
                    Term payload = Term.Tuple(
                        Term.A(InterpreterCodeNames.Module),
                        new MapTerm([new KeyValuePair<Term, Term>(Term.I(11), Term.List(Term.I(7), Term.I(8)))])
                    );
                    foreach (int? depth in new int?[] { null, 0, 1, 2, 8 })
                    {
                        if (depth is int actual)
                            _ = await runtime.Modules.Call(
                                caller,
                                ErlangModuleNames.Module,
                                InterpreterCodeNames.SystemFlag,
                                Term.A(InterpreterCodeNames.BacktraceDepth),
                                Term.I(actual)
                            );
                        await Error(
                            runtime,
                            caller,
                            InterpreterCodeNames.Mode,
                            []
                        );
                        foreach (string function in InterpreterCodeNames.SingleArgument)
                        {
                            await Error(
                                runtime,
                                caller,
                                function,
                                [Term.A(function == InterpreterCodeNames.SingleArgument[1]
                                ? InterpreterCodeNames.Function : InterpreterCodeNames.Module)]
                            );
                            await Error(
                                runtime,
                                caller,
                                function,
                                [payload]
                            );
                        }
                        await Error(
                            runtime,
                            caller,
                            InterpreterCodeNames.GetCoverage,
                            [Term.A(InterpreterCodeNames.Function), Term.A(InterpreterCodeNames.Module)]
                        );
                        await Error(
                            runtime,
                            caller,
                            InterpreterCodeNames.GetCoverage,
                            [payload, Term.List(payload)]
                        );
                        Require(LibrarySelectionCancellationPhaseAccess.ActiveLeases(caller) == 0);
                    }

                    return true;
                });
            }
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        Require(context is not null && LibrarySelectionCancellationPhaseAccess.ActiveLeases(context) == 0);
        Require(LibrarySelectionPublicCancellationAccess.Disposed(runtime));
        // An external owner can join the physical dispatcher after the logical dispose.
        await LibrarySelectionPublicCancellationAccess.Dispatcher(runtime)
            .WaitAsync(RuntimeActorDispatchHostParameters.Deadline);
    }

    private static async Task Error(
        ProcessRuntime runtime,
        ProcessContext context,
        string function,
        Term[] arguments
    )
    {
        ErlangException? captured = null;
        try
        {
            _ = await runtime.Modules.Call(
                context,
                InterpreterCodeNames.Module,
                function,
                arguments
            );
        }
        catch (ErlangException failure)
        {
            captured = failure;
        }
        Require(captured is not null && captured.ExceptionClass == ErlangExceptionClasses.Error
            && captured.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
        Term expected = Term.List(Term.Tuple(
            Term.A(InterpreterCodeNames.Module),
            Term.A(function),
            Cons.From(arguments),
            Term.List(Term.Tuple(
                Term.A(InterpreterCodeNames.ErrorInfo),
                new MapTerm([new KeyValuePair<Term, Term>(Term.A(InterpreterCodeNames.ModuleKey), Term.A(InterpreterCodeNames.Formatter))])
            ))
        ));
        Require(captured!.StackTraceTerm.Equals(expected));
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(InterpreterCodeNames.Failure);
    }
}
