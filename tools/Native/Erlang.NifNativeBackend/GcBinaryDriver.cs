using System.Security.Cryptography;
using System.Text.Json;
namespace Erlang.NifNativeBackend;

internal static class GcBinaryDriver
{
    internal static async Task Run(string[] args)
    {
        Require(args.Length == 4);
        Verify(args[0], args[1]);
        using var admission = JsonDocument.Parse(File.ReadAllBytes(args[0]));
        JsonElement plan = admission.RootElement;
        Require(Text(plan, NifDirtyNames.FieldStatus) == GcBinaryNames.Admission
            && Text(plan, NifDirtyNames.FieldPin) == NifDirtyNames.Pin);

        void CheckInputs()
        {
            Verify(args[0], args[1]);
            foreach (var row in plan.GetProperty(NifDirtyNames.FieldInputs).EnumerateArray())
                Verify(Text(row, NifDirtyNames.FieldPath), Text(row, NifDirtyNames.FieldSha256));
        }
        CheckInputs();
        Verify(Text(plan, GcBinaryNames.Beam), Text(plan, GcBinaryNames.BeamHash));
        Verify(Text(plan, GcBinaryNames.Coverage), Text(plan, GcBinaryNames.CoverageHash));
        bool owned = args[2] switch
        {
            NifDirtyNames.ProfileOrdinary => false,
            NifDirtyNames.ProfileOwned => true,
            _ => throw new InvalidDataException(GcBinaryNames.Failure)
        };
        string output = Path.GetFullPath(args[3]);
        Require(!Directory.Exists(output));
        Directory.CreateDirectory(output);
        var errors = new List<string>();
        var runtime = NativeOwnedProfile.Create(owned);
        bool equal = false, closed = false;
        int beforeExports = runtime.Modules.Exports.Count;
        try
        {
            Require(runtime.OwnedTermsPilot506 == owned);
            PreparedBeamImage image = runtime.Modules.PrepareBeam(
                File.ReadAllBytes(Text(plan, GcBinaryNames.Beam)),
                new BeamDependencySelection([ErlangModuleNames.Module, GcBinaryNames.Module])
            );
            await runtime.InitializeModulesAsync(registry =>
            {
                Require(image.Name == GcBinaryNames.Module && image.NativePrimitiveExports.Count == 0
                    && image.OriginalBeamSha256 == Text(plan, GcBinaryNames.BeamHash));
                Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                Require(ReferenceEquals(registry.SourceOwner(GcBinaryNames.Module, GcBinaryNames.Capture, 0), image));
                File.WriteAllText(
                    Path.Combine(output, GcBinaryNames.Provenance),
                    JsonSerializer.Serialize(new
                    {
                        image.OriginalBeamSha256,
                        CurrentRuntime = typeof(ProcessRuntime).Assembly.Location,
                        CurrentRuntimeSha256 = Hash(typeof(ProcessRuntime).Assembly.Location),
                        RuntimeMvid = typeof(ProcessRuntime).Assembly.ManifestModule.ModuleVersionId,
                        FixtureExports = registry.Exports.Count(export => export.Module == GcBinaryNames.Module),
                        NativeFixtureExports = image.NativePrimitiveExports.Count,
                        LibraryApiRegistryDelta = 0,
                        ActualMfaWorkerStartedByOriginalCompiledCapture = true
                    })
                );
            });
            await NifNativeHarness.Context(
                runtime,
                async context =>
            {
                // BOTH engines execute this SAME original capture/0. It starts
                // real spawn_monitor/3 MFA entry, so parent host/erl_eval frames
                // cannot contaminate the caught worker error stacks.
                Term rows = await runtime.Modules.Call(context, GcBinaryNames.Module, GcBinaryNames.Capture);
                byte[] raw = await Encode(context, rows, false);
                byte[] deterministic = await Encode(context, rows, true);
                File.WriteAllBytes(Path.Combine(output, NifDirtyNames.FileObservedEtf), raw);
                File.WriteAllBytes(Path.Combine(output, NifDirtyNames.FileObservedDeterministicEtf), deterministic);
                equal = raw.AsSpan().SequenceEqual(File.ReadAllBytes(Text(plan, NifDirtyNames.FieldOriginalRawPath)))
                    && deterministic.AsSpan().SequenceEqual(File.ReadAllBytes(Text(plan, NifDirtyNames.FieldOriginalDeterministicPath)));
                Require(equal);
            }
            );
            Require(runtime.Modules.Exports.Count(export => export.Module != GcBinaryNames.Module) == beforeExports);
        }
        catch (Exception error)
        {
            errors.Add(error.ToString());
            if (error is ErlangException guest)
                File.WriteAllBytes(
                    Path.Combine(output, NifDirtyNames.FileGuestFailure),
                    ExternalTermFormat.Encode(Term.Tuple(Term.A(guest.ExceptionClass), guest.Reason, guest.StackTraceTerm))
                );
        }
        finally
        {
            try
            {
                await runtime.DisposeAsync().AsTask().WaitAsync(NifNativeHarnessNames.Deadline);
                closed = true;
            }
            catch (Exception error)
            {
                errors.Add(error.ToString());
            }
            try
            {
                CheckInputs();
            }
            catch (Exception error)
            {
                errors.Add(error.ToString());
            }
        }
        File.WriteAllText(
            Path.Combine(output, NifDirtyNames.FileCompletionJson),
            JsonSerializer.Serialize(
                new
                {
                    Passed = errors.Count == 0 && equal && closed,
                    WholeRawAndDeterministicEqual = equal,
                    RuntimeClosed = closed,
                    Profile = args[2],
                    AdmissionSha256 = args[1],
                    SourceStacksProjected = false,
                    FramesDropped = false,
                    NormalizationPerformed = false,
                    LibraryApiRegistryDelta = 0,
                    FullCompatibilityClaimed = false,
                    Errors = errors
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        if (errors.Count != 0) throw new AggregateException(errors.Select(value => new InvalidOperationException(value)));
    }

    private static async Task<byte[]> Encode(ProcessContext context, Term rows, bool deterministic)
    {
        Term minor = Term.Tuple(Term.A(NifDirtyNames.MinorVersionOption), Term.I(NifDirtyNames.SerializationMinorVersion));
        Term options = deterministic ? Term.List(Term.A(NifDirtyNames.DeterministicOption), minor) : Term.List(minor);

        return ((BitString)await context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            NifDirtyNames.EncodeFunction,
            rows,
            options
        )).ToArray();
    }

    private static string Text(JsonElement root, string name) => root.GetProperty(name).GetString()!;

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static void Verify(string path, string expected) => Require(Path.IsPathFullyQualified(path) && Hash(path) == expected.ToUpperInvariant());

    private static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(GcBinaryNames.Failure);
    }
}
