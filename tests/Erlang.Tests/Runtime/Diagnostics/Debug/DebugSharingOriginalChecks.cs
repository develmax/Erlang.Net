using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DebugSharingOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DebugSharingOriginalNames.Output,
            System.Guid.NewGuid().ToString(DebugSharingOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        var ownRaw = new Dictionary<string, bool>();
        var ownOrdinals = new Dictionary<string, Dictionary<string, int>>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = await DebugSharingAccess.SourceRuntime();
            ProcessRuntime owner = runtime;
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        DebugSharingOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DebugSharingOriginalNames.Runtime,
                        DebugSharingOriginalNames.Encode,
                        value
                    ));
                    if (file is DebugSharingOriginalNames.Values or DebugSharingOriginalNames.StackValues)
                    {
                        Term originalExpected = OwnedFunctionOriginalTerms.Decode(DebugSharingOriginalAccess.Resource(file));
                        var ownExpected = await caller.InvokeAsync(_ => Task.FromResult(AtomMapWireExpected.Encode(originalExpected)));
                        ownRaw[file] = ownExpected.Bytes.AsSpan().SequenceEqual(wire.ToArray());
                        ownOrdinals[file] = ownExpected.Indices;
                        File.WriteAllBytes(Path.Combine(output, AtomMapWireNames.OwnPrefix + file), ownExpected.Bytes);
                    }
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DebugSharingOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DebugSharingOriginalNames.Actual + file + DebugSharingOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DebugSharingOriginalNames.Run, DebugSharingOriginalNames.Values);
            await Capture(DebugSharingOriginalNames.Stacks, DebugSharingOriginalNames.StackValues);
            await Capture("sharing", "sharing.etf");
            await Capture("layouts", "layouts.etf");
        }
        catch (Exception error)
        {
            errors.Add(new { Preparation = error.ToString() });
        }
        finally
        {
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { ActorCleanup = error.ToString() });
                }
            if (runtime is not null)
                try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { RuntimeCleanup = error.ToString() });
                }
        }
        // Decode expectations only after both independent routes and real owner cleanup.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        foreach (string file in new[] { DebugSharingOriginalNames.Values, DebugSharingOriginalNames.StackValues })
        {
            byte[] bytes = DebugSharingOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DebugSharingOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DebugSharingOriginalNames.Expected + file + DebugSharingOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DebugSharingOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DebugSharingOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DebugSharingOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        bool sharingEqual = false;
        object? layoutEvidence = null;
        try
        {
            byte[] expected = DebugSharingOriginalAccess.Resource("sharing.etf");
            Term expectedTerm = OwnedFunctionOriginalTerms.Decode(expected);
            File.WriteAllBytes(Path.Combine(output, "expected-sharing.etf"), expected);
            File.WriteAllText(
                Path.Combine(output, "expected-sharing.etf.json"),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedTerm))
            );
            sharingEqual = captured.TryGetValue("sharing.etf", out var sharing) && expectedTerm.Equals(sharing.Term)
                && expected.AsSpan().SequenceEqual(sharing.Bytes);
            byte[] expectedLayout = DebugSharingOriginalAccess.Resource("layouts.etf");
            Term layout = OwnedFunctionOriginalTerms.Decode(expectedLayout);
            File.WriteAllBytes(Path.Combine(output, "expected-layouts.etf"), expectedLayout);
            File.WriteAllText(Path.Combine(output, "expected-layouts.etf.json"), JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(layout)));
            bool present = captured.TryGetValue("layouts.etf", out var actualLayout);
            layoutEvidence = new
            {
                Present = present,
                Held = true,
                SourcePhysicalLayoutNumericEqualityClaim = false,
                ExactTermsEqual = present && layout.Equals(actualLayout.Term),
                RawEqual = present && expectedLayout.AsSpan().SequenceEqual(actualLayout.Bytes),
                Expected = OwnedFunctionOriginalTerms.Typed(layout),
                Actual = present ? OwnedFunctionOriginalTerms.Typed(actualLayout.Term) : null
            };
        }
        catch (Exception error)
        {
            errors.Add(new { SharingAndHeldLayout = error.ToString() });
        }
        File.WriteAllText(
            Path.Combine(output, DebugSharingOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DebugSharingOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                OwnAtomOrdinalWholeRawEtf = ownRaw,
                OwnAtomOrdinals = ownOrdinals,
                OriginalRawMapOrderDifferencesRetained = true,
                Errors = errors,
                Differences = differences,
                SharingWholeTermAndRawEqual = sharingEqual,
                PhysicalLayouts = layoutEvidence,
                SourceDerivedPartialDebug = true,
                WholeOriginalDebugClaim = false,
                PhysicalNumericEqualityClaim = false,
                OriginalCompilerVmRerunFromConsumer = false,
                ActualSettledOriginalRequiredByMaterializer = true,
                LogicalWordLayoutProfile = "Own immutable Term graph logical64; physical map/binary/global-empty partitions held",
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DebugSharingOriginalAccess.Require(sharingEqual && errors.Count == 0 && differences.Count == 0
            && examined == DebugSharingOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && ownRaw.Count >= raw.Count && ownRaw.Values.All(value => value));
    }
}
