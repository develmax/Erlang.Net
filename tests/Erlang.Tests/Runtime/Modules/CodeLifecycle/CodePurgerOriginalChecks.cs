using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class CodePurgerOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(CodePurgerOriginalNames.Output,
            System.Guid.NewGuid().ToString(CodePurgerOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime(1);
            ProcessRuntime owner = runtime;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                owner,
                (registry, scope) =>
            {
                var declared = new BeamDependencySelection(new[] { CodePurgerOriginalNames.Runtime, CodePurgerOriginalNames.File, CodePurgerOriginalNames.Internal, CodePurgerOriginalNames.Purger, CodePurgerHostNames.Subject, CodePurgerOriginalNames.Module });
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.FacetBeam), declared));
                PreparedBeamImage purger = scope.Prepare(() => registry.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.PurgerBeam), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.WorkerBeam), declared));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    CodePurgerOriginalAccess.Require(registry.PublishPreparedBeam(new[] { facet, purger, worker }).Status == BeamPublicationStatus.Published);
                    CodePurgerOriginalAccess.Require(facet.NativePrimitiveExports.Count == CodePurgerOriginalNames.NativeCount
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(CodePurgerOriginalNames.NativeFunction, 2))
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(CodePurgerOriginalNames.Request, 3)));
                    CodePurgerOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == CodePurgerOriginalNames.TotalExports);
                    CodePurgerOriginalAccess.Require(purger.NativePrimitiveExports.Count == 0
                    && registry.Exports.Count(export => export.Module == purger.Name) == CodePurgerOriginalNames.PurgerExports);
                    foreach (var image in new[] { facet, purger, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            CodePurgerOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                });
            }
            );
            typeof(ProcessRuntime).GetMethod(CodePurgerOriginalNames.StartBeforeBoot, CodePurgerHostNames.Flags)!.Invoke(owner, null);
            long readiness = Environment.TickCount64;
            while (owner.WhereIs(CodePurgerOriginalNames.Purger) is not Pid
                && Environment.TickCount64 - readiness < CodePurgerHostNames.Deadline.TotalMilliseconds) await Task.Delay(1);
            CodePurgerOriginalAccess.Require(owner.WhereIs(CodePurgerOriginalNames.Purger) is Pid role
                && CodePurgerHostAccess.Field(owner, CodePurgerHostNames.Actor) is ProcessContext sourceActor
                && sourceActor.Self.Equals(role)
                && ReferenceEquals(
                    CodePurgerHostAccess.Field(owner, CodePurgerHostNames.Source),
                    owner.Modules.SourceOwner(CodePurgerOriginalNames.Purger, CodePurgerHostNames.Start, 0)
                ));
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        CodePurgerOriginalNames.Module,
                        function,
                        new BitString(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.FirstBeam)),
                        new BitString(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.SecondBeam)),
                        new BitString(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.RejectedBeam))
                    ));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        CodePurgerOriginalNames.Runtime,
                        CodePurgerOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, CodePurgerOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, CodePurgerOriginalNames.Actual + file + CodePurgerOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(CodePurgerOriginalNames.Run, CodePurgerOriginalNames.Values);
            await Capture(CodePurgerOriginalNames.Stacks, CodePurgerOriginalNames.StackValues);
        }
        catch (Exception error)
        {
            errors.Add(new { Preparation = error.ToString() });
        }
        finally
        {
            if (runtime is not null)
                try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { RuntimeCleanup = error.ToString() });
                }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { ActorCleanup = error.ToString() });
                }
        }
        // Decode expectations only after both independent routes and real owner cleanup.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        foreach (string file in new[] { CodePurgerOriginalNames.Values, CodePurgerOriginalNames.StackValues })
        {
            byte[] bytes = CodePurgerOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, CodePurgerOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, CodePurgerOriginalNames.Expected + file + CodePurgerOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == CodePurgerOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    CodePurgerOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    CodePurgerOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, CodePurgerOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = CodePurgerOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OrderedProcessSignals = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        CodePurgerOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == CodePurgerOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
