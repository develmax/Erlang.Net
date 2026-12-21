using System.Reflection;
using System.Text.Json;
using static Erlang.Tests.OriginalReferenceNames;

namespace Erlang.Tests;

internal static partial class OriginalReferenceReplay
{
    private static async Task RunAdmittedCounters610(
        string repository,
        OriginalReferenceAdmission receipt,
        string metadataCompletion,
        string metadataSha,
        bool owned,
        string output,
        OriginalAtomicsAdmission counters
    )
    {
        output = System.IO.Path.GetFullPath(output);
        if (Directory.Exists(output))
            throw new InvalidDataException(Failure);
        RuntimeNativeMetadataImage metadata = OriginalFloatMetadata.ReadProvider(
            repository,
            receipt.ProviderBeforePath,
            metadataCompletion,
            metadataSha
        );
        string subjectName = OriginalCountersNames.Subject;
        Directory.CreateDirectory(output);
        var expectedProfile = OriginalCountersProtocol.Read(ExternalTermFormat.Decode(
            File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.RawPath)))).Profile;
        var expectedDeterministic = OriginalCountersProtocol.Read(ExternalTermFormat.Decode(
            File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.DeterministicPath)))).Profile;
        Require(expectedProfile == expectedDeterministic);
        OriginalCountersNegativeControls.Check(File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.RawPath)));
        OriginalCountersNegativeControls.Check(File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.DeterministicPath)));
        var runtime = OriginalCountersRuntime.Create(owned, metadata, expectedProfile);
        Exception? primary588 = null;
        try
        {
            bool actualOwned = (bool)typeof(ProcessRuntime).GetProperty(
                OwnedGuestNames.PrivateOption,
                BindingFlags.Instance | BindingFlags.NonPublic
            )!.GetValue(runtime)!;
            Require(actualOwned == owned);
            await DebugSameHostAccess.Initialize(runtime);
            await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugSharing425.Register(runtime, registry));
            using PreparedBeamImage nativeCounters = CountersOriginalPreparation.Prepare(runtime, runtime.Modules);
            await runtime.InitializeModulesAsync(registry =>
            {
                Require(registry.PublishPreparedBeam(nativeCounters).Status == BeamPublicationStatus.Published);
                // This existing source-authenticated five-clause bridge is not
                // whole-module erts_internal admission. Install the independent
                // atomics constructor after publishing its module image.
                RuntimeBootstrapAtomics.Register(runtime, registry);
            });
            PreparedBeamImage[] stockImages = OriginalAtomicsImages.Prepare(runtime, repository, counters);
            PreparedBeamImage subject = runtime.Modules.PrepareBeam(
                File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.BeamPath)),
                new BeamDependencySelection(DynamicApplyBoundaryImports.Read(
                    File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.BeamPath))))
            );
            PreparedBeamImage worker = runtime.Modules.PrepareBeam(
                File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.WorkerBeamPath)),
                new BeamDependencySelection(new[] { Core, subjectName })
            );
            Require(subject.Name == subjectName && worker.Name == Worker
                && !subject.HasOnLoad && !worker.HasOnLoad
                && subject.NativePrimitiveExports.Count == 0 && worker.NativePrimitiveExports.Count == 0
                && subject.OriginalBeamSha256 == receipt.BeamSha256
                && worker.OriginalBeamSha256 == receipt.WorkerBeamSha256);
            OriginalAtomicsImages.RequireWorkers(repository, counters, [subject, worker]);
            Require(runtime.Modules.PublishPreparedBeam([.. stockImages, subject, worker]).Status == BeamPublicationStatus.Published);
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ProcessHandle controller = runtime.Spawn(async context =>
            {
                IDisposable? returnedHostOwnership610 = null;
                try
                {
                    Require(ReferenceEquals(runtime.Modules.SourceOwner(subjectName, OriginalReferenceNames.Run, 0), subject)
                        && ReferenceEquals(runtime.Modules.SourceOwner(Worker, OriginalReferenceNames.Run, 1), worker)
                        && ReferenceEquals(runtime.Modules.SourceOwner(Worker, WorkerFunction, WorkerArity), worker));
                    OriginalAtomicsImages.RequireOwners(
                        runtime,
                        stockImages,
                        repository,
                        counters
                    );
                    await OriginalAtomicsImages.CaptureOwners(
                        context,
                        runtime,
                        stockImages,
                        output,
                        OriginalAtomicsMetadataNames.BeforePhase
                    );
                    await OriginalCountersRuntime.RequireProfile(context, expectedProfile);
                    object[] nativeFive = OriginalCountersRuntime.RequireNativeFive(runtime);
                    foreach (var signature in OriginalCountersNames.NativeFive)
                        Require(ReferenceEquals(runtime.Modules.SourceOwner(OriginalCountersFields.ErtsInternal,
                            signature.Item1, signature.Item2), nativeCounters));
                    foreach (var export in OriginalCountersNames.PublicSix)
                        Require(ReferenceEquals(
                            runtime.Modules.SourceOwner(OriginalCountersFields.Counters, export.Item1, export.Item2),
                            stockImages.Single(image => image.Name == OriginalCountersFields.Counters)
                        ));
                    Term actual = await runtime.Modules.Call(
                        context,
                        Worker,
                        OriginalReferenceNames.Run,
                        Term.A(subjectName)
                    );
                    OriginalCountersRuntime.RequireOutside(context);
                    returnedHostOwnership610 = OriginalCountersResultOwnership.CaptureHostCarriers(actual);
                    Term minor = Term.Tuple(Term.A(MinorVersion), Term.I(2));
                    var raw = (BitString)await runtime.Modules.Call(
                        context,
                        Core,
                        Encode,
                        actual,
                        Term.List(minor)
                    );
                    var deterministic = (BitString)await runtime.Modules.Call(
                        context,
                        Core,
                        Encode,
                        actual,
                        Term.List(Term.A(Deterministic), minor)
                    );
                    byte[] actualRaw = raw.ToArray();
                    byte[] actualDeterministic = deterministic.ToArray();
                    await File.WriteAllBytesAsync(System.IO.Path.Combine(output, RawFile), actualRaw);
                    await File.WriteAllBytesAsync(System.IO.Path.Combine(output, DeterministicFile), actualDeterministic);
                    byte[] original = File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.DeterministicPath));
                    byte[] originalRaw = File.ReadAllBytes(OriginalReferenceAdmissionReader.Resolve(repository, receipt.RawPath));
                    _ = OriginalCountersProtocol.Read(actual);
                    bool successfulCases = true;
                    bool rawEqual = actualRaw.AsSpan().SequenceEqual(originalRaw);
                    bool deterministicEqual = actualDeterministic.AsSpan().SequenceEqual(original);
                    OriginalCountersResult ownRefDefault = OriginalCountersCompare.Compare(originalRaw, actualRaw);
                    OriginalCountersResult ownRefDeterministic = OriginalCountersCompare.Compare(original, actualDeterministic);
                    bool ownRefProtocol = OriginalCountersCompare.SameBinding(ownRefDefault, ownRefDeterministic);
                    bool protocolPassed = ownRefProtocol;
                    Require(ReferenceEquals(runtime.Modules.SourceOwner(subjectName, OriginalReferenceNames.Run, 0), subject)
                        && ReferenceEquals(runtime.Modules.SourceOwner(Worker, OriginalReferenceNames.Run, 1), worker)
                        && ReferenceEquals(runtime.Modules.SourceOwner(Worker, WorkerFunction, WorkerArity), worker));
                    OriginalAtomicsImages.RequireOwners(
                        runtime,
                        stockImages,
                        repository,
                        counters
                    );
                    await OriginalAtomicsImages.CaptureOwners(
                        context,
                        runtime,
                        stockImages,
                        output,
                        OriginalAtomicsMetadataNames.AfterPhase
                    );
                    await File.WriteAllTextAsync(
                        System.IO.Path.Combine(output, ComparisonFile),
                        JsonSerializer.Serialize(new
                        {
                            Passed = protocolPassed && successfulCases,
                            OwnReferenceProtocolOptIn = true,
                            OwnReferenceProtocolPassed = ownRefProtocol,
                            OwnReferenceDefault = ownRefDefault,
                            OwnReferenceDeterministic = ownRefDeterministic,
                            RequiredSuccessfulCases = successfulCases,
                            OriginalBasedNegativeControlsPassed = true,
                            ActualProfileCheckedBeforeSubject = true,
                            WholeDefaultEtfEqual = rawEqual,
                            WholeDeterministicEtfEqual = deterministicEqual,
                            OwnedProfile = actualOwned,
                            SourcePin = Pin,
                            SubjectBeamSha256 = receipt.BeamSha256,
                            StockImages = stockImages.Select(image => new
                            {
                                image.Name,
                                image.OriginalBeamSha256,
                                NativeMd5 = Convert.ToHexString(image.NativeMd5.ToArray()),
                                Dependencies = image.RegistryModuleDependencies.Order(StringComparer.Ordinal).ToArray()
                            }).ToArray(),
                            WorkerBeamSha256 = receipt.WorkerBeamSha256,
                            WorkerSourceSha256 = receipt.WorkerSourceSha256,
                            EffectiveNativeMetadataSha256 = metadata.OriginalBeamSha256,
                            WholeRawValuesAndStacksCompared = true,
                            Comparison = OriginalCountersNames.ComparisonLaw,
                            OriginalProfile = expectedProfile,
                            NativeFiveBindings = nativeFive,
                            NativeFiveSourceOwnerBeamSha256 = nativeCounters!.OriginalBeamSha256,
                            NativeFiveUsesScopedPinnedClauses = true,
                            WholeErtsInternalImageAdmitted = false,
                            NativeFiveExecutionEvidence = OriginalCountersFields.NativeFiveExecutionEvidence,
                            PublicSixOriginalSourceOwners = OriginalCountersNames.PublicSix.Select(signature => new { Function = signature.Item1, Arity = signature.Item2 }).ToArray(),
                            RawEtfRetained = true,
                            RawEtfRewritten = false,
                            FullContractsClosed = 0
                        })
                    );
                    Require(protocolPassed && successfulCases);
                    completed.TrySetResult();
                }
                catch (Exception error)
                {
                    try
                    {
                        await File.WriteAllTextAsync(System.IO.Path.Combine(output, FailureFile), error.ToString());
                        completed.TrySetException(error);
                    }
                    catch (Exception evidenceError)
                    {
                        completed.TrySetException(new AggregateException(error, evidenceError));
                    }
                }

                finally
                {
                    OriginalCountersRuntime.RequireOutside(context);
                    returnedHostOwnership610?.Dispose();
                }

                return Nil.Value;
            });
            await completed.Task.WaitAsync(Deadline);
            Require((await controller.Completion.WaitAsync(Deadline)).Equals(Term.A(Normal)));
        }
        catch (Exception error)
        {
            primary588 = error;
            throw;
        }
        finally
        {
            try
            {
                await runtime.DisposeAsync().AsTask().WaitAsync(Deadline);
                var counterCleanup = runtime.CountersStorage421;
                var atomicsCleanup = runtime.AtomicsStorage413;
                bool physicalClosed610 = counterCleanup.Closed && counterCleanup.LiveArrays == 0
                    && counterCleanup.OwnedNativeBytes == 0 && counterCleanup.ActiveInvocations == 0
                    && counterCleanup.Created == counterCleanup.Freed && atomicsCleanup.Closed
                    && atomicsCleanup.LiveArrays == 0 && atomicsCleanup.OwnedNativeBytes == 0
                    && atomicsCleanup.ActiveInvocations == 0 && atomicsCleanup.Created == atomicsCleanup.Freed;
                await File.WriteAllTextAsync(
                    System.IO.Path.Combine(output, OriginalCountersFields.Cleanup610Json),
                    JsonSerializer.Serialize(new
                    {
                        PhysicalClosed = physicalClosed610,
                        Counters = counterCleanup,
                        Atomics = atomicsCleanup,
                        OwnedProfile = owned,
                        ComparisonAloneIsNotCompletion = true
                    })
                );
                Require(physicalClosed610);
            }
            catch (Exception cleanup)
            {
                if (primary588 is not null) throw new AggregateException(primary588, cleanup);
                throw;
            }
        }
    }

}
