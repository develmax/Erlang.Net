using System.Security.Cryptography;
using System.Text.Json;
using Erlang;

namespace Erlang.Tests;

internal static class PrimTtyOriginalChecks
{
    internal static async Task Run(string output, string admission)
    {
        Directory.CreateDirectory(output);
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        (Term? Value, byte[]? Bytes) actualValues = (null, null), actualStacks = (null, null);
        object[] sourceOwners = [];
        try
        {
            runtime = await PrimTtyOriginalRuntime.Create(admission);
            actor = new RuntimeNodeFoundationHostActor(runtime);
            ProcessRuntime owner = runtime;
            RuntimeNodeFoundationHostActor caller = actor;
            await caller.InvokeAsync(async context =>
            {
                // Real hosted configuration fixture: table exists, no kernel override.
                // Unchanged application/controller get_env reads its actual ETS default.
                Term table = await owner.Modules.Call(
                    context,
                    PrimTtyOriginalNames.Ets,
                    PrimTtyOriginalNames.New,
                    Term.A(PrimTtyOriginalNames.AcTable),
                    Term.List(Term.A(PrimTtyOriginalNames.Named),
                        Term.A(PrimTtyOriginalNames.Public), Term.A(PrimTtyOriginalNames.Set))
                );
                PrimTtyOriginalAccess.Require(table.Equals(Term.A(PrimTtyOriginalNames.AcTable)));
                Term loaded = await owner.Modules.Call(context, PrimTtyOriginalNames.Tty, PrimTtyOriginalNames.Load);
                PrimTtyOriginalAccess.Require(loaded.Equals(Term.A(PrimTtyOriginalNames.Ok)));

                return true;
            });

            async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context, PrimTtyOriginalNames.Module, function));
                    BitString bytes = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        PrimTtyOriginalNames.Runtime,
                        PrimTtyOriginalNames.Encode,
                        value
                    ));
                    File.WriteAllBytes(Path.Combine(output, raw), bytes.ToArray());
                    File.WriteAllText(Path.Combine(output, typed), JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value)));

                    return (value, bytes.ToArray());
                }
                catch (Exception error)
                {
                    errors.Add(new { Function = function, Failure = error.ToString() });

                    return (null, null);
                }
            }
            actualValues = await Capture(PrimTtyOriginalNames.Run,
                PrimTtyOriginalNames.ActualValues, PrimTtyOriginalNames.TypedActualValues);
            actualStacks = await Capture(PrimTtyOriginalNames.Stacks,
                PrimTtyOriginalNames.ActualStacks, PrimTtyOriginalNames.TypedActualStacks);
            sourceOwners = runtime.Modules.Exports.Where(export =>
                    export.Module == PrimTtyOriginalNames.Tty || export.Module == PrimTtyOriginalNames.Module)
                .Select(export => (object)new
                {
                    export.Module,
                    export.Function,
                    export.Arity,
                    SourceOwned = runtime.Modules.SourceOwner(export.Module, export.Function, export.Arity) is PreparedBeamImage
                })
                .ToArray();
        }
        catch (Exception error)
        {
            errors.Add(new { PreparationOrExecution = error.ToString() });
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
        // Both real routes and cleanup settle before expectation decode; no ImportExternalTerm.
        byte[] originalValues = PrimTtyOriginalAccess.Resource(PrimTtyOriginalNames.ValuesFile);
        byte[] originalStacks = PrimTtyOriginalAccess.Resource(PrimTtyOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, PrimTtyOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, PrimTtyOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, PrimTtyOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, PrimTtyOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                PrimTtyOriginalNames.Run,
                PrimTtyOriginalNames.Rows,
                differences,
                ref examined
            );
        if (actualStacks.Value is not null)
            equal += Profiles(
                expectedStacks,
                actualStacks.Value,
                differences,
                ref examined
            );
        bool wholeValues = expectedValues.Equals(actualValues.Value), wholeStacks = expectedStacks.Equals(actualStacks.Value);
        bool rawValues = actualValues.Bytes is not null && originalValues.AsSpan().SequenceEqual(actualValues.Bytes);
        bool rawStacks = actualStacks.Bytes is not null && originalStacks.AsSpan().SequenceEqual(actualStacks.Bytes);
        File.WriteAllText(
            Path.Combine(output, PrimTtyOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = PrimTtyOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                SourceOwners = sourceOwners,
                Errors = errors,
                Differences = differences,
                ExpectedValuesSha256 = Convert.ToHexString(SHA256.HashData(originalValues)),
                ExpectedStacksSha256 = Convert.ToHexString(SHA256.HashData(originalStacks)),
                SameCompiledWorkerAndOriginalPrimTty = true,
                ProfileArity = 2,
                OriginalRe8Selected = false,
                GenuineOptInRe5 = true,
                HostedEmptyAcTableFixture = true,
                KernelBootClaim = false,
                FrameProjection = false,
                ProfileEnvelopeRewritten = false,
                CompatibilityPromotion = false
            })
        );
        PrimTtyOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == PrimTtyOriginalNames.WholeRows && equal == examined
            && wholeValues && wholeStacks && rawValues && rawStacks);
    }

    private static int Profiles(
        Term expected,
        Term actual,
        List<object> differences,
        ref int examined
    )
    {
        Term[] left = IoPrintableOriginalTerms.List(expected, out bool originalProper);
        Term[] right = IoPrintableOriginalTerms.List(actual, out bool actualProper);
        if (!originalProper || !actualProper || left.Length != PrimTtyOriginalNames.ProfileCount
            || right.Length != PrimTtyOriginalNames.ProfileCount)
            differences.Add(new
            {
                OriginalProper = originalProper,
                ActualProper = actualProper,
                OriginalProfiles = left.Length,
                ActualProfiles = right.Length
            });
        int equal = 0;
        for (int index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            Term? original = index < left.Length ? left[index] : null;
            Term? observed = index < right.Length ? right[index] : null;
            if (original is not TupleTerm { Items.Count: 2 } first || observed is not TupleTerm { Items.Count: 2 } second)
            {
                differences.Add(new
                {
                    Profile = index,
                    InvalidShape = true,
                    Original = original is null ? null : OwnedFunctionOriginalTerms.Typed(original),
                    Actual = observed is null ? null : OwnedFunctionOriginalTerms.Typed(observed)
                });
                continue;
            }
            if (!first.Items[0].Equals(second.Items[0]))
                differences.Add(new
                {
                    Profile = index,
                    HeaderEqual = false,
                    Original = OwnedFunctionOriginalTerms.Typed(first),
                    Actual = OwnedFunctionOriginalTerms.Typed(second)
                });
            equal += IoPrintableOriginalComparison.Rows(
                first.Items[1],
                second.Items[1],
                index,
                PrimTtyOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
