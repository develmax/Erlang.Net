using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class AckTraceReplay
{
    internal static async Task Run(
        string directory,
        string outputDirectory,
        string profile,
        string inputSeal
    )
    {
        bool owned = profile switch
        {
            AckOriginalReplayNames.Ordinary => false,
            AckOriginalReplayNames.Private => true,
            _ => throw new ArgumentException(nameof(profile))
        };
        string output = Path.GetFullPath(outputDirectory);
        if (Directory.Exists(output)) throw new IOException(AckOriginalReplayNames.OutputExists);
        Directory.CreateDirectory(output);
        string input = Path.GetFullPath(directory);
        byte[] manifestBytes = File.ReadAllBytes(Path.Combine(input, AckTraceReplayNames.Inputs));
        Require(Convert.ToHexString(SHA256.HashData(manifestBytes)) == inputSeal.ToUpperInvariant());
        using var manifest = JsonDocument.Parse(manifestBytes);
        var row = manifest.RootElement.GetProperty(AckOriginalReplayNames.Files).EnumerateArray().Single();
        Require(row.GetProperty(AckOriginalReplayNames.Name).GetString() == AckTraceReplayNames.Worker);
        byte[] bytes = File.ReadAllBytes(Path.Combine(input, AckTraceReplayNames.Worker));
        Require(bytes.LongLength == row.GetProperty(AckOriginalReplayNames.Bytes).GetInt64()
            && Convert.ToHexString(SHA256.HashData(bytes)) == row.GetProperty(AckOriginalReplayNames.Sha).GetString());
        var errors = new List<string>();
        bool matched = false;
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        PreparedBeamImage? image = null;
        try
        {
            runtime = OwnedGuestRuntimeFactory.Create(owned);
            ProcessRuntime owner = runtime;
            image = owner.Modules.PrepareBeam(bytes, new BeamDependencySelection(AckTraceReplayNames.Dependencies));
            PreparedBeamImage prepared = image;
            await owner.InitializeModulesAsync(registry =>
            {
                Require(registry.PublishPreparedBeam([prepared]).Status == BeamPublicationStatus.Published);
                Require(prepared.NativePrimitiveExports.Count == AckTraceReplayNames.NativeExports);
                foreach (var export in registry.Exports.Where(export => export.Module == prepared.Name))
                    Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), prepared));
            });
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;
            Term observed = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                AckTraceReplayNames.Module, AckTraceReplayNames.Observe));
            Require(observed is TupleTerm { Items.Count: AckTraceReplayNames.WholeArity });
            var whole = (TupleTerm)observed;
            Term[] pairs = Cons.Items(whole.Items[AckTraceReplayNames.RawIndex]).ToArray();
            Require(pairs.Length == AckTraceReplayNames.PairCount);
            foreach (Term value in pairs)
            {
                Require(value is TupleTerm { Items.Count: AckTraceReplayNames.PairArity });
                var pair = (TupleTerm)value;
                // Complete actual/expected tuple equality in this actual VM,
                // independently rechecked after the witness's own assertion.
                Require(pair.Items[AckTraceReplayNames.ActualIndex].Equals(pair.Items[AckTraceReplayNames.ExpectedIndex]));
            }
            matched = true;
            foreach (var route in new[]
            {
                (AckTraceReplayNames.Values, whole.Items[AckTraceReplayNames.ValuesIndex]),
                (AckTraceReplayNames.Raw, whole.Items[AckTraceReplayNames.RawIndex]),
                (AckTraceReplayNames.Whole, observed)
            })
            {
                BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    AckOriginalReplayNames.Encode,
                    route.Item2,
                    Term.List(Term.Tuple(Term.A(AckOriginalReplayNames.MinorVersion), Term.I(AckOriginalReplayNames.MinorVersionValue)))
                ));
                File.WriteAllBytes(Path.Combine(output, route.Item1), wire.ToArray());
            }
        }
        catch (Exception error)
        {
            errors.Add(error.ToString());
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.ActorCleanup + Environment.NewLine + error);
            }
            try
            {
                if (runtime is not null) await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.RuntimeCleanup + Environment.NewLine + error);
            }
            try
            {
                if (image is not null) await image.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.WorkerCleanup + Environment.NewLine + error);
            }
        }
        File.WriteAllText(
            Path.Combine(output, AckOriginalReplayNames.Receipt),
            JsonSerializer.Serialize(
                new
                {
                    Passed = errors.Count == 0 && matched,
                    Profile = profile,
                    ManagedInputSha256 = inputSeal,
                    Errors = errors,
                    CompleteOwnExpectedTracePairsEqual = matched,
                    WholeRawTraceAcrossVmsEqualClaimed = false,
                    RawActualAndExpectedPairsRetained = true,
                    PosthocIdentifierNormalization = false
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        Require(errors.Count == 0 && matched);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(AckTraceReplayNames.Failure);
    }
}
