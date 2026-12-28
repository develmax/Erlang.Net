using System.Collections.Frozen;

namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> CaptureBeamPrimitives(BeamLinkedCode code, string originalBeamSha256)
    {
        // Only the pinned erlang image may shadow a real Erlang body (e.g. apply or min).
        bool pinned = originalBeamSha256 == GcStatisticsNames.ImageSha256;
        var required = code.Functions
            .Where(function => pinned && function.Module == ErlangModuleNames.Module
                && NativeBuiltinCatalog.Contains(function.Module, function.Name, function.Arity)
                || BeamNativePrimitives.IsStub(code, function))
            .Select(function => (function.Module, function.Name, function.Arity));

        return CaptureNativePrimitives(required, code);
    }

    private IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> CaptureNativePrimitives(
        IEnumerable<(string Module, string Name, int Arity)> required,
        BeamLinkedCode? code
    )
    {
        var primitives = new Dictionary<(string Function, int Arity), ErlangFunction>();
        var unbound = new List<(string Module, string Name, int Arity)>();
        var owned507 = owningRuntime is not null
            ? new Dictionary<ErlangFunction, OwnedBindingKind>(ReferenceEqualityComparer.Instance) : null;
        lock (gate)
        {
            foreach (var function in required)
            {
                var signature = function;
                if (!sourceOwners.ContainsKey(signature) && IsNativeEntry(signature.Module, signature.Name, signature.Arity))
                {
                    ErlangFunction canonical = functions[signature];
                    primitives.Add((function.Name, function.Arity), canonical);
                    OwnedBindingKind kind = SelectedOwnedBinding507(signature, canonical);
                    if (owned507 is not null && kind is OwnedBindingKind.PureAliasRead or OwnedBindingKind.LocalDictionary or OwnedBindingKind.RuntimeRead535 or OwnedBindingKind.LocalMessage or OwnedBindingKind.LocalListAppend or OwnedBindingKind.LocalValueBif354 or OwnedBindingKind.LocalDebugCopy377 or OwnedBindingKind.LocalOsEnvironment401 or OwnedBindingKind.ReviewedManagedLibrary)
                        owned507[canonical] = kind;
                }
                else if (sourceOwners.GetValueOrDefault(signature) is PreparedBeamImage previous
                    && ReferenceEquals(codeImages.GetValueOrDefault(signature.Module), previous.ExecutionIdentity.Image)
                    && previous.ExecutionIdentity.NativePrimitives.TryGetValue((function.Name, function.Arity), out ErlangFunction? primitive))
                {
                    primitives.Add((function.Name, function.Arity), primitive);
                    OwnedBindingKind kind = NativeBorrowKind507(previous.ExecutionIdentity, primitive);
                    if (owned507 is not null && kind is OwnedBindingKind.PureAliasRead or OwnedBindingKind.LocalDictionary or OwnedBindingKind.RuntimeRead535 or OwnedBindingKind.LocalMessage or OwnedBindingKind.LocalListAppend or OwnedBindingKind.LocalValueBif354 or OwnedBindingKind.LocalDebugCopy377 or OwnedBindingKind.LocalOsEnvironment401 or OwnedBindingKind.ReviewedManagedLibrary)
                        owned507[primitive] = kind;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && owningRuntime is not null
                    && owningRuntime.TryCaptureDdll422(
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction ddll422
                    ))
                    primitives.Add((function.Name, function.Arity), ddll422);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && UnicodeNative.TryCapture(
                        this,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction unicode
                    )
                    && code is not null
                    && code.Exports.Any(export => export.Name == UnicodeNativeNames.ToBinaryTrap && export.Arity == 2)
                    && code.Exports.Any(export => export.Name == UnicodeNativeNames.ToListTrap && export.Arity == 2))
                {
                    primitives.Add((function.Name, function.Arity), unicode);
                    if (owned507 is not null)
                    {
                        owned507[unicode] = OwnedBindingKind.ReviewedManagedLibrary;
                    }
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && MathNative.TryCapture(
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction math
                    ))
                    primitives.Add((function.Name, function.Arity), math);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && PrimFileEncodingNative.TryCapture(
                        this,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction primFileEncoding
                    ))
                    primitives.Add((function.Name, function.Arity), primFileEncoding);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InterpreterCodeNative.TryCapture(
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction interpreterCode
                    ))
                    primitives.Add((function.Name, function.Arity), interpreterCode);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && FileNameEncodingNative.TryCapture(
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction encoding
                    ))
                    primitives.Add((function.Name, function.Arity), encoding);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && WarningMapNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction warningMap
                    ))
                    primitives.Add((function.Name, function.Arity), warningMap);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && OsNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction os
                    ))
                {
                    primitives.Add((function.Name, function.Arity), os);
                    // Exact Windows native stub body captured above. No public
                    // registration or other OS signature receives this grant.
                    if (owned507 is not null && OperatingSystem.IsWindows() && signature.Name == OsNativeNames.Env && signature.Arity == 0)
                        owned507[os] = OwnedBindingKind.LocalOsEnvironment401;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && NetKernelNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction netKernel
                    ))
                    primitives.Add((function.Name, function.Arity), netKernel);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && IoPrintableRangeNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction printableRange
                    ))
                    primitives.Add((function.Name, function.Arity), printableRange);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && ErtsInternalScalarNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalScalar
                    ))
                    primitives.Add((function.Name, function.Arity), internalScalar);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalOwnerNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalOwner
                    ))
                    primitives.Add((function.Name, function.Arity), internalOwner);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && BeamfileMd5Native.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction beamfileMd5
                    ))
                    primitives.Add((function.Name, function.Arity), beamfileMd5);

                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && BeamfileChunkNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction beamfileChunk
                    ))
                    primitives.Add((function.Name, function.Arity), beamfileChunk);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && PersistentTermNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction persistentTerm
                    ))
                    primitives.Add((function.Name, function.Arity), persistentTerm);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && TryCaptureRegex413(
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out var regex
                    ))
                    primitives.Add((function.Name, function.Arity), regex);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugUnalignedNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugUnaligned
                    ))
                    primitives.Add((function.Name, function.Arity), debugUnaligned);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DistDecodeNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction distDecode
                    ))
                    primitives.Add((function.Name, function.Arity), distDecode);

                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DirtyQueryNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction dirtyQuery
                    ))
                    primitives.Add((function.Name, function.Arity), dirtyQuery);

                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugSameNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugSame
                    ))
                {
                    primitives.Add((function.Name, function.Arity), debugSame);
                    if (owned507 is not null)
                        owned507[debugSame] = OwnedBindingKind.PureAliasRead;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugInternalNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugInternal
                    ))
                    primitives.Add((function.Name, function.Arity), debugInternal);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugLockNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugLocks
                    ))
                    primitives.Add((function.Name, function.Arity), debugLocks);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebuggerDisabledNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out var debugger
                    ))
                    primitives.Add((function.Name, function.Arity), debugger);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && CountersNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction counters
                    ))
                {
                    primitives.Add((function.Name, function.Arity), counters);
                    if (owned507 is not null) owned507[counters] = OwnedBindingKind.RuntimeRead535;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && AtomicsNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction atomics
                    ))
                {
                    primitives.Add((function.Name, function.Arity), atomics);
                    if (owned507 is not null) owned507[atomics] = OwnedBindingKind.RuntimeRead535;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && ManagedCollectorNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction collector
                    ))
                    primitives.Add((function.Name, function.Arity), collector);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && MapKeysNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction mapKeys426
                    ))
                {
                    primitives.Add((function.Name, function.Arity), mapKeys426);
                    if (owned507 is not null)
                        owned507[mapKeys426] = OwnedBindingKind.PureAliasRead;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalProcessNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalProcess425
                    ))
                    primitives.Add((function.Name, function.Arity), internalProcess425);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && ProcessAliveNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction processAlive425
                    ))
                    primitives.Add((function.Name, function.Arity), processAlive425);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && CheckProcessCodeNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction checkOwnCode
                    ))
                    primitives.Add((function.Name, function.Arity), checkOwnCode);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugDispatchNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugDispatch432
                    ))
                    primitives.Add((function.Name, function.Arity), debugDispatch432);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugCodeNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugCodeProfile
                    ))
                    primitives.Add((function.Name, function.Arity), debugCodeProfile);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugSharingNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugSharing425
                    ))
                {
                    primitives.Add((function.Name, function.Arity), debugSharing425);
                    if (owned507 is not null && (signature.Name is DebugSharingNames.Flat or DebugSharingNames.Shared))
                        owned507[debugSharing425] = OwnedBindingKind.PureAliasRead;
                    else if (owned507 is not null && signature.Name == DebugSharingNames.Copy)
                        owned507[debugSharing425] = OwnedBindingKind.LocalDebugCopy377;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DebugDirtyNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction debugDirty424
                    ))
                    primitives.Add((function.Name, function.Arity), debugDirty424);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalTraceNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalTrace425
                    ))
                    primitives.Add((function.Name, function.Arity), internalTrace425);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalGarbageCollectionNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalGc428
                    ))
                    primitives.Add((function.Name, function.Arity), internalGc428);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalSystemTaskNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalSystemTask428
                    ))
                    primitives.Add((function.Name, function.Arity), internalSystemTask428);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && HamtMapNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction hamtMap430
                    ))
                {
                    primitives.Add((function.Name, function.Arity), hamtMap430);
                    if (owned507 is not null && (signature.Name == HamtNativeNames.Children))
                        owned507[hamtMap430] = OwnedBindingKind.PureAliasRead;
                }
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalPortLoaderNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalPortLoader428
                    ))
                    primitives.Add((function.Name, function.Arity), internalPortLoader428);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalSpawnRequestNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalSpawn429
                    ))
                    primitives.Add((function.Name, function.Arity), internalSpawn429);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalTextAuxiliaryNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalTextAux430
                    ))
                    primitives.Add((function.Name, function.Arity), internalTextAux430);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalSystemCheckNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalSystemCheck431
                    ))
                    primitives.Add((function.Name, function.Arity), internalSystemCheck431);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalDistributionProfileNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction distributionProfile429
                    ))
                    primitives.Add((function.Name, function.Arity), distributionProfile429);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalPurgeNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction internalPurge432
                    ))
                    primitives.Add((function.Name, function.Arity), internalPurge432);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DistChannelNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction distChannel429
                    ))
                    primitives.Add((function.Name, function.Arity), distChannel429);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && DistSpawnNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction distSpawn430
                    ))
                    primitives.Add((function.Name, function.Arity), distSpawn430);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && AllocatorGatherNative.TryCapture(
                        owningRuntime,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction allocatorGather434
                    ))
                    primitives.Add((function.Name, function.Arity), allocatorGather434);
                else if (!functions.ContainsKey(signature) && !sourceOwners.ContainsKey(signature)
                    && InternalBootstrapNativeCapture.TryCapture(
                        owningRuntime,
                        this,
                        signature.Module,
                        signature.Name,
                        signature.Arity,
                        out ErlangFunction bootstrapPrimitive,
                        out OwnedBindingKind bootstrapKind
                    ))
                {
                    primitives.Add((function.Name, function.Arity), bootstrapPrimitive);
                    if (owned507 is not null && bootstrapKind != OwnedBindingKind.Opaque)
                        owned507[bootstrapPrimitive] = bootstrapKind;
                }
                else
                    unbound.Add(signature);
            }
        }

        if (unbound.Count != 0)
        {
            var failure = new NotSupportedException(BeamRegisterNames.Unsupported);
            failure.Data[BeamNativePrimitiveNames.NativePrimitiveSignature] = Array.AsReadOnly(unbound.ToArray());
            throw failure;
        }

        var captured = primitives.ToFrozenDictionary();
        if (owned507 is { Count: > 0 })
            preparedOwnedCapabilities507.Add(captured, new(owned507.ToFrozenDictionary<ErlangFunction, OwnedBindingKind>(ReferenceEqualityComparer.Instance)));


        return captured;
    }
}
