using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalTextAuxOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalTextAuxOriginalNames.Output, System.Guid.NewGuid().ToString(InternalTextAuxOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var failures = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime(InternalTextAuxOriginalNames.Participants);
            ProcessRuntime owner = runtime;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                owner,
                (registry, scope) =>
            {
                var dependencies = new BeamDependencySelection(new[] { InternalTextAuxOriginalNames.Runtime, InternalTextAuxOriginalNames.File, InternalTextAuxOriginalNames.Internal, InternalTextAuxOriginalNames.Module });
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(InternalTextAuxOriginalAccess.Resource(InternalTextAuxOriginalNames.FacetBeam), dependencies));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(InternalTextAuxOriginalAccess.Resource(InternalTextAuxOriginalNames.WorkerBeam), dependencies));
                InternalTextAuxOriginalAccess.Require(facet.NativePrimitiveExports.Count == InternalTextAuxOriginalNames.NativeCount
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(InternalTextAuxOriginalNames.Text, 2))
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(InternalTextAuxOriginalNames.Auxiliary, 0)));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    InternalTextAuxOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    InternalTextAuxOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == InternalTextAuxOriginalNames.TotalExports);
                    foreach (var image in new[] { facet, worker }) foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                        InternalTextAuxOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                });
            }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;
            foreach (var route in new[] { (InternalTextAuxOriginalNames.Run, InternalTextAuxOriginalNames.Values), (InternalTextAuxOriginalNames.RunStacks, InternalTextAuxOriginalNames.Stacks) })
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context, InternalTextAuxOriginalNames.Module, route.Item1));
                    var wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalTextAuxOriginalNames.Runtime,
                        InternalTextAuxOriginalNames.Encode,
                        value
                    ));
                    captured.Add(route.Item2, (value, wire.ToArray()));
                    System.IO.File.WriteAllBytes(Path.Combine(output, InternalTextAuxOriginalNames.Actual + route.Item2), wire.ToArray());
                    System.IO.File.WriteAllText(
                        Path.Combine(output, InternalTextAuxOriginalNames.Actual + route.Item2 + InternalTextAuxOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    failures.Add(new { Route = route.Item2, Failure = error.ToString() });
                }
        }
        catch (Exception error)
        {
            failures.Add(new { Preparation = error.ToString() });
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            catch (Exception error)
            {
                failures.Add(new { ActorCleanup = error.ToString() });
            }
            try
            {
                if (runtime is not null) await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                failures.Add(new { RuntimeCleanup = error.ToString() });
            }
        }
        var differences = new List<object>();
        var own = new List<object>();
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        int examined = 0, strict = 0, strictEqual = 0, ownCount = 0, ownAccepted = 0;

        void Rows(Term expected, Term actual, string route)
        {
            Term[] left = Cons.Items(expected).ToArray(), right = Cons.Items(actual).ToArray();
            InternalTextAuxOriginalAccess.Require(left.Length == InternalTextAuxOriginalNames.Rows && right.Length == left.Length);
            for (int index = 0; index < left.Length; index++)
            {
                examined++;
                if (left[index] is TupleTerm { Items: [Atom { Name: InternalTextAuxOriginalNames.OwnCase }, TupleTerm { Items: [Atom { Name: InternalTextAuxOriginalNames.Value }, Integer native] }] })
                {
                    ownCount++;
                    Term wanted = Term.Tuple(
                        Term.A(InternalTextAuxOriginalNames.OwnCase),
                        Term.Tuple(Term.A(InternalTextAuxOriginalNames.Value), Term.I(InternalTextAuxOriginalNames.Participants))
                    );
                    bool accepted = native.Value > 0 && right[index].Equals(wanted);
                    if (accepted) ownAccepted++;
                    own.Add(new { Route = route, Index = index, Accepted = accepted, NativeComplete = OwnedFunctionOriginalTerms.Typed(left[index]), ManagedComplete = OwnedFunctionOriginalTerms.Typed(right[index]), NumericEqualityClaim = false });
                }
                else
                {
                    strict++;
                    bool equal = left[index].Equals(right[index]) && ExternalTermFormat.Encode(left[index], new EtfEncodingOptions { MinorVersion = 2 }).AsSpan().SequenceEqual(ExternalTermFormat.Encode(right[index], new EtfEncodingOptions { MinorVersion = 2 }));
                    if (equal) strictEqual++; else differences.Add(new { Route = route, Index = index, Expected = OwnedFunctionOriginalTerms.Typed(left[index]), Actual = OwnedFunctionOriginalTerms.Typed(right[index]) });
                }
            }
        }
        foreach (string file in new[] { InternalTextAuxOriginalNames.Values, InternalTextAuxOriginalNames.Stacks })
        {
            byte[] expectedBytes = InternalTextAuxOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(expectedBytes);
            System.IO.File.WriteAllBytes(Path.Combine(output, InternalTextAuxOriginalNames.Expected + file), expectedBytes);
            System.IO.File.WriteAllText(
                Path.Combine(output, InternalTextAuxOriginalNames.Expected + file + InternalTextAuxOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && expectedBytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            if (file == InternalTextAuxOriginalNames.Values) Rows(expected, actual.Term, file);
            else
            {
                Term[] left = Cons.Items(expected).ToArray(), right = Cons.Items(actual.Term).ToArray();
                InternalTextAuxOriginalAccess.Require(left.Length == 5 && right.Length == 5);
                for (int index = 0; index < left.Length; index++)
                {
                    InternalTextAuxOriginalAccess.Require(left[index] is TupleTerm { Items.Count: 3 } && right[index] is TupleTerm { Items.Count: 3 });
                    var l = (TupleTerm)left[index];
                    var a = (TupleTerm)right[index];
                    if (!l.Items[0].Equals(a.Items[0]) || !l.Items[1].Equals(a.Items[1])) differences.Add(new { Route = file, Profile = index, Expected = OwnedFunctionOriginalTerms.Typed(left[index]), Actual = OwnedFunctionOriginalTerms.Typed(right[index]) });
                    Rows(l.Items[2], a.Items[2], file + index);
                }
            }
        }
        System.IO.File.WriteAllText(
            Path.Combine(output, InternalTextAuxOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Examined = examined,
                StrictRows = strict,
                StrictEqual = strictEqual,
                OwnStateRows = ownCount,
                OwnStateAccepted = ownAccepted,
                OwnState = own,
                WholeRawEtf = raw,
                WholeTerms = whole,
                Failures = failures,
                Differences = differences,
                Projection = false,
                OwnStateCase = InternalTextAuxOriginalNames.OwnCase,
                PhysicalThreadCountParity = false,
                WholeInternal71Claim = false,
                FullNumericCompatibilityClaim = false
            })
        );
        InternalTextAuxOriginalAccess.Require(failures.Count == 0 && differences.Count == 0 && examined == InternalTextAuxOriginalNames.WholeRows
            && strict == InternalTextAuxOriginalNames.StrictRows && strictEqual == strict && ownCount == InternalTextAuxOriginalNames.OwnRows && ownAccepted == ownCount);
    }
}
