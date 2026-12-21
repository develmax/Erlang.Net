using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DdllErrorOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DdllErrorOriginalNames.Output,
            System.Guid.NewGuid().ToString(DdllErrorOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime();
            ProcessRuntime owner = runtime;
            await DdllErrorOriginalPreparation.Prepare171Async(owner);
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        DdllErrorOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DdllErrorOriginalNames.Runtime,
                        DdllErrorOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DdllErrorOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DdllErrorOriginalNames.Actual + file + DdllErrorOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DdllErrorOriginalNames.Run, DdllErrorOriginalNames.Values);
            await Capture(DdllErrorOriginalNames.Stacks, DdllErrorOriginalNames.StackValues);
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
        foreach (string file in new[] { DdllErrorOriginalNames.Values, DdllErrorOriginalNames.StackValues })
        {
            byte[] bytes = DdllFormatterSameHost.Expected(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DdllErrorOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DdllErrorOriginalNames.Expected + file + DdllErrorOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DdllErrorOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DdllErrorOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : DdllErrorOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DdllErrorOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                OriginalProfile = DdllFormatterSameHost.ProfileIdentity(),
                Expected = DdllErrorOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                DerivedWindowsFormatterFacet = true,
                OrdinaryActorOnly = true,
                WholeOriginalDriver7Claim = false,
                ProfileArity = 2,
                ProfileSourceShapePreserved = true,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DdllErrorOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DdllErrorOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
