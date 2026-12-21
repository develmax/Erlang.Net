using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.NifNativeBackend;

internal static class NifDirtyDriver
{
    internal static async Task Run(string[] arguments, Func<bool, Task<ProcessRuntime>>? runtimeFactory = null)
    {
        if (arguments.Length != 5 || !OperatingSystem.IsWindows())
            throw new InvalidDataException(NifDirtyNames.Arguments);
        string admissionPath = Path.GetFullPath(arguments[0]);
        Verify(admissionPath, arguments[1]);
        using var admission = JsonDocument.Parse(File.ReadAllBytes(admissionPath));
        JsonElement root = admission.RootElement;
        Require(root.GetProperty(NifDirtyNames.FieldStatus).GetString() == NifDirtyNames.AdmissionStatus);
        Require(root.GetProperty(NifDirtyNames.FieldPin).GetString() == NifDirtyNames.Pin);
        foreach (var input in root.GetProperty(NifDirtyNames.FieldInputs).EnumerateArray())
            Verify(
                input.GetProperty(NifDirtyNames.FieldPath).GetString()!,
                input.GetProperty(NifDirtyNames.FieldSha256).GetString()!
            );
        string route = arguments[2];
        Require(route is NifDirtyNames.RouteOrdinary or NifDirtyNames.RouteReviewed);
        bool owned = arguments[3] switch
        {
            NifDirtyNames.ProfileOrdinary => false,
            NifDirtyNames.ProfileOwned => true,
            _ => throw new InvalidDataException(NifDirtyNames.Arguments)
        };
        string output = Path.GetFullPath(arguments[4]);
        Require(!Directory.Exists(output));
        Directory.CreateDirectory(output);
        string library = root.GetProperty(NifDirtyNames.FieldNativeLibraryPath).GetString()!;
        Require(Path.IsPathFullyQualified(library) && library.EndsWith(NifDirtyNames.LibrarySuffix, StringComparison.OrdinalIgnoreCase));
        string librarySha = root.GetProperty(NifDirtyNames.FieldNativeLibrarySha256).GetString()!;
        Verify(library, librarySha);
        Verify(
            root.GetProperty(NifDirtyNames.FieldBuildReceiptPath).GetString()!,
            root.GetProperty(NifDirtyNames.FieldBuildReceiptSha256).GetString()!
        );
        Require(MapFamilyNativeModuleHandle.Find(library) == 0);
        int environments = NifNativeCallEnvironment.ActiveCount;
        long buffers = NifNativeBinaryStorage.LiveBufferCount;
        int binaries = NifNativeBinaryRegistry.NativeOwnedCount;
        int mutexes795 = NifNativeAllocationOwner.LiveMutexCount795;
        int policyCalls = 0;
        string mode = root.GetProperty(NifDirtyNames.FieldMode).GetString()!;
        string observerModule526 = root.TryGetProperty(NifDirtyNames.FieldObserverModule526, out var observer526)
            ? observer526.GetString()! : NifDirtyNames.ObserverModule;
        string nifModule526 = root.TryGetProperty(NifDirtyNames.FieldNifModule526, out var native526)
            ? native526.GetString()! : NifDirtyNames.NifModule;
        var declaredModules526 = root.GetProperty(NifDirtyNames.FieldImages).EnumerateArray()
            .Select(image => image.GetProperty(NifDirtyNames.FieldModule).GetString()).ToArray();
        Require(declaredModules526.Contains(observerModule526) && declaredModules526.Contains(nifModule526));
        Require(mode is NifDirtyNames.ProbeMode or NifDirtyNames.WholeMode or NifDirtyNames.ControlMode);
        string barrier = Path.Combine(output, NifDirtyNames.BarrierFile), marker = Path.Combine(output, NifDirtyNames.UnloadMarkerFile);
        Require((barrier + marker).All(character => character is > '\0' and < '\u0080'));
        ProcessRuntime? runtime = null;
        var images = new List<PreparedBeamImage>();
        Exception? failure = null;
        byte[]? actualRaw = null, actualDeterministic = null;
        try
        {
            runtime = runtimeFactory is null ? NativeOwnedProfile.Create(owned) : await runtimeFactory(owned);
            Require(runtime.OwnedTermsPilot506 == owned);
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                (registry, scope) =>
            {
                string[] declarations = root.GetProperty(NifDirtyNames.FieldDependencies).EnumerateArray().Select(value => value.GetString()!).ToArray();
                var errors = new List<Exception>();
                var publication = new List<PreparedBeamImage>();
                foreach (var image in root.GetProperty(NifDirtyNames.FieldImages).EnumerateArray())
                {
                    try
                    {
                        string path = image.GetProperty(NifDirtyNames.FieldPath).GetString()!;
                        Verify(path, image.GetProperty(NifDirtyNames.FieldSha256).GetString()!);
                        string module = image.GetProperty(NifDirtyNames.FieldModule).GetString()!;
                        if (registry.SourceOwner(module, NifDirtyNames.ModuleInfoFunction, 0) is PreparedBeamImage existing)
                        {
                            Require(existing.OriginalBeamSha256 == image.GetProperty(NifDirtyNames.FieldSha256).GetString());
                            images.Add(existing);
                            continue;
                        }
                        PreparedBeamImage prepared = scope.Prepare(() => registry.PrepareBeam(File.ReadAllBytes(path), new BeamDependencySelection(declarations)));
                        Require(prepared.Name == module);
                        images.Add(prepared);
                        publication.Add(prepared);
                    }
                    catch (Exception error)
                    {
                        errors.Add(error);
                    }
                }
                if (errors.Count != 0)
                    throw new AggregateException(errors);

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    if (publication.Count != 0)
                        Require(registry.PublishPreparedBeam(publication.ToArray()).Status == BeamPublicationStatus.Published);
                });
            }
            );
            if (mode == NifDirtyNames.ControlMode)
            {
                var missing = new List<string>();
                foreach (var requirement in root.GetProperty(NifDirtyNames.FieldControlDependencies).EnumerateArray())
                {
                    string module = requirement.GetProperty(NifDirtyNames.FieldModule).GetString()!;
                    string function = requirement.GetProperty(NifDirtyNames.FieldFunction).GetString()!;
                    int arity = requirement.GetProperty(NifDirtyNames.FieldArity).GetInt32();
                    if (!runtime.Modules.HasExport(module, function, arity)
                        || !(runtime.Modules.IsNativeEntry(module, function, arity)
                            || runtime.Modules.SourceOwner(module, function, arity) is PreparedBeamImage))
                        missing.Add(module + NifDirtyNames.ModuleSeparator + function + NifDirtyNames.AritySeparator + arity);
                }
                File.WriteAllText(Path.Combine(output, NifDirtyNames.FileDependencyGatesJson), JsonSerializer.Serialize(missing));
                if (missing.Count != 0)
                    throw new InvalidOperationException(NifDirtyNames.MissingDependencies + string.Join(NifDirtyNames.MissingSeparator, missing));
            }
            if (route == NifDirtyNames.RouteReviewed)
                runtime.Modules.InstallReviewedNativeExecutionPolicy(path =>
                {
                    Interlocked.Increment(ref policyCalls);
                    Require(string.Equals(Path.GetFullPath(path), library, StringComparison.OrdinalIgnoreCase));

                    return new NifNativeReviewedBasicAbi(library, librarySha, root.GetProperty(NifDirtyNames.FieldBuildReceiptSha256).GetString()!);
                });
            ProcessRuntime current = runtime;
            var sourceOwners = images.Select(image =>
            {
                var exports = current.Modules.Exports.Where(export => export.Module == image.Name).ToArray();
                Require(exports.Length > 0 && exports.All(export => ReferenceEquals(
                    current.Modules.SourceOwner(export.Module, export.Function, export.Arity), image)));

                return new { image.Name, image.OriginalBeamSha256, Exports = exports.Select(export => new { export.Function, export.Arity }).ToArray() };
            }).ToArray();
            File.WriteAllText(Path.Combine(output, NifDirtyNames.FileSourceOwnersBeforeJson), JsonSerializer.Serialize(sourceOwners));
            await NifNativeHarness.Context(
                current,
                async context =>
            {
                Term io = await current.Modules.Call(
                    context,
                    NifDirtyNames.ErlangModule,
                    NifDirtyNames.SystemInfoFunction,
                    Term.A(NifDirtyNames.IoSelector)
                );
                Term cpu = await current.Modules.Call(
                    context,
                    NifDirtyNames.ErlangModule,
                    NifDirtyNames.SystemInfoFunction,
                    Term.A(NifDirtyNames.CpuSelector)
                );
                Require(io.Equals(Term.I(NifDirtyNames.IoWorkers)) && cpu.Equals(Term.I(1)));
                await File.WriteAllTextAsync(
                    Path.Combine(output, NifDirtyNames.RuntimeProfileFile),
                    JsonSerializer.Serialize(new { ActualIoWorkers = io.ToString(), ActualCpuWorkers = cpu.ToString(), OwnedProfile = owned })
                );
                Term observed;
                if (mode == NifDirtyNames.ControlMode)
                    observed = await current.Modules.Call(
                        context,
                        observerModule526,
                        NifDirtyNames.ObserveControlFunction,
                        Term.String(library[..^NifDirtyNames.LibrarySuffix.Length]),
                        Term.String(barrier),
                        Term.String(marker),
                        Term.Tuple(
                            Term.A(root.GetProperty(NifDirtyNames.FieldKind).GetString()!),
                            Term.A(root.GetProperty(NifDirtyNames.FieldLifecycle).GetString()!)
                        )
                    );
                else
                    observed = await current.Modules.Call(
                        context,
                        observerModule526,
                        NifDirtyNames.ObserveFunction,
                        Term.String(library[..^NifDirtyNames.LibrarySuffix.Length]),
                        Term.A(mode)
                    );
                actualRaw = await Encode(context, observed, false);
                actualDeterministic = await Encode(context, observed, true);
                await File.WriteAllBytesAsync(Path.Combine(output, NifDirtyNames.FileObservedEtf), actualRaw);
                await File.WriteAllBytesAsync(Path.Combine(output, NifDirtyNames.FileObservedDeterministicEtf), actualDeterministic);
                Require(images.All(image => current.Modules.Exports.Where(export => export.Module == image.Name)
                    .All(export => ReferenceEquals(current.Modules.SourceOwner(export.Module, export.Function, export.Arity), image))));
                if (observed is TupleTerm { Items: [Atom { Name: NifDirtyNames.RaisedTag }, _, _, _] })
                    throw new InvalidOperationException(NifDirtyNames.ObserverRaised);
            }
            );
        }
        catch (Exception error)
        {
            failure = error;
            try
            {
                await File.WriteAllTextAsync(Path.Combine(output, NifDirtyNames.FileFailureTxt), error.ToString());
                if (error is ErlangException guest)
                    await File.WriteAllBytesAsync(
                        Path.Combine(output, NifDirtyNames.FileGuestFailure),
                        ExternalTermFormat.Encode(
                        Term.Tuple(Term.A(guest.ExceptionClass), guest.Reason, guest.StackTraceTerm))
                    );
            }
            catch (Exception diagnostic)
            {
                failure = Combine(failure, diagnostic);
            }
        }
        finally
        {
            try
            {
                if (mode == NifDirtyNames.ControlMode)
                    await File.WriteAllTextAsync(barrier, NifDirtyNames.ReleaseContents);
                foreach (PreparedBeamImage image in images.Where(image => image.Name == nifModule526))
                    await image.ExecutionIdentity.Image.NifBindings.RetireAsync().WaitAsync(NifNativeHarnessNames.Deadline);
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            try
            {
                if (runtime is not null)
                    await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
        }
        bool moduleAbsentAfter = MapFamilyNativeModuleHandle.Find(library) == 0;
        NifNativeAllocationDomainSnapshot allocationLedger = runtime?.NativeAllocationSnapshot ?? default;
        bool allocationLedgerClean = allocationLedger.JoinedOwners == 0
            && allocationLedger.Allocations.Count == 0
            && allocationLedger.Allocations.RequestedBytes == 0
            && allocationLedger.Allocations.BackingRequestBytes == 0;
        int mutexesAfter795 = NifNativeAllocationOwner.LiveMutexCount795;
        bool mutexLedgerClean795 = mutexesAfter795 == mutexes795;
        bool clean = moduleAbsentAfter
            && allocationLedgerClean
            && mutexLedgerClean795
            && NifNativeCallEnvironment.ActiveCount == environments
            && NifNativeBinaryStorage.LiveBufferCount == buffers
            && NifNativeBinaryRegistry.NativeOwnedCount == binaries;
        if (!clean)
            failure = Combine(failure, new InvalidOperationException(NifDirtyNames.Cleanup));
        Verify(library, librarySha);
        bool rawEqual = actualRaw is not null && actualRaw.AsSpan().SequenceEqual(File.ReadAllBytes(root.GetProperty(NifDirtyNames.FieldOriginalRawPath).GetString()!));
        bool deterministicEqual = actualDeterministic is not null && actualDeterministic.AsSpan().SequenceEqual(File.ReadAllBytes(root.GetProperty(NifDirtyNames.FieldOriginalDeterministicPath).GetString()!));
        bool captured = failure is null && actualRaw is not null && actualDeterministic is not null;
        if (captured && (!rawEqual || !deterministicEqual))
            failure = Combine(failure, new InvalidOperationException(NifDirtyNames.RawMismatch));
        if (policyCalls != (route == NifDirtyNames.RouteReviewed ? 1 : 0) && failure is null)
            failure = new InvalidOperationException(NifDirtyNames.PolicyMismatch);
        if (failure is not null)
            File.WriteAllText(Path.Combine(output, NifDirtyNames.FileFailureTxt), failure.ToString());
        File.WriteAllText(
            Path.Combine(output, NifDirtyNames.FileCompletionJson),
            JsonSerializer.Serialize(
                new
                {
                    Captured = captured,
                    RawComparisonPassed = rawEqual && deterministicEqual,
                    ExecutionAndCleanupPassed = captured,
                    ChildPassedFiniteRawComparison = failure is null,
                    AdmissionSha256 = arguments[1],
                    Route = route,
                    OwnedProfile = owned,
                    Mode = mode,
                    RawWholeEqual = rawEqual,
                    DeterministicWholeEqual = deterministicEqual,
                    NormalizationPerformed = false,
                    NativeEnvironmentAndBinaryBaselinesRestored = clean,
                    NativeModuleAbsentBeforeAndAfter = moduleAbsentAfter,
                    NativeAllocationLedgerBaselineRestored = allocationLedgerClean,
                    NativeAllocationLedgerAfter = allocationLedger,
                    NativeMutexRegistryBaselineRestored = mutexLedgerClean795,
                    NativeMutexRegistryBefore = mutexes795,
                    NativeMutexRegistryAfter = mutexesAfter795,
                    NativeCountsBefore = new { Environments = environments, Buffers = buffers, Binaries = binaries },
                    NativeCountsAfter = new { Environments = NifNativeCallEnvironment.ActiveCount, Buffers = NifNativeBinaryStorage.LiveBufferCount, Binaries = NifNativeBinaryRegistry.NativeOwnedCount },
                    PolicyCalls = policyCalls,
                    TypedCausalAndPidReferenceOwnerProtocol = mode == NifDirtyNames.ProbeMode ? NifDirtyNames.FiniteRawFlagProtocol : NifDirtyNames.PendingCausalProtocol,
                    OriginalCleanupEtfCompared = false,
                    SourceCleanupProtocol = NifDirtyNames.PendingSourceCleanupProtocol,
                    SchedulerCapacityAndCompleteEvalErrorLaunchContext = NifDirtyNames.ProtocolPending,
                    FullCompatibilityClaimed = false,
                    WholeContractsClosed = 0,
                    Error = failure?.ToString()
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static async Task<byte[]> Encode(ProcessContext context, Term observed, bool deterministic)
    {
        Term minor = Term.Tuple(Term.A(NifDirtyNames.MinorVersionOption), Term.I(NifDirtyNames.SerializationMinorVersion));
        Term options = deterministic ? Term.List(Term.A(NifDirtyNames.DeterministicOption), minor) : Term.List(minor);
        var bytes = (BitString)await context.Runtime.Modules.Call(
            context,
            NifDirtyNames.ErlangModule,
            NifDirtyNames.EncodeFunction,
            observed,
            options
        );

        return bytes.ToArray();
    }

    private static Exception Combine(Exception? previous, Exception next) => previous is null ? next : new AggregateException(previous, next);

    private static void Verify(string path, string expected)
    {
        Require(Path.IsPathFullyQualified(path) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) == expected.ToUpperInvariant());
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(NifDirtyNames.Broken);
    }
}
