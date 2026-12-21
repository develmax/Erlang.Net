using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalPortsOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalPortsOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalPortsOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime();
            ProcessRuntime owner = runtime;
            await InternalPortsOriginalPreparation.Prepare171Async(owner);
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        InternalPortsOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalPortsOriginalNames.Runtime,
                        InternalPortsOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalPortsOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalPortsOriginalNames.Actual + file + InternalPortsOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalPortsOriginalNames.Run, InternalPortsOriginalNames.Values);
            await Capture(InternalPortsOriginalNames.Stacks, InternalPortsOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalPortsOriginalNames.Values, InternalPortsOriginalNames.StackValues })
        {
            byte[] bytes = InternalPortsOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalPortsOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalPortsOriginalNames.Expected + file + InternalPortsOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalPortsOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalPortsOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : InternalPortsOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalPortsOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalPortsOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                DerivedNativePortFacet = true,
                OrdinaryActorOnly = true,
                WholeOriginalInternal71Claim = false,
                ProfileArity = 2,
                ProfileSourceShapePreserved = true,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        InternalPortsOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalPortsOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
