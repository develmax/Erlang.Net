namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    // Async-local admission belongs to this real invocation, including a dirty
    // worker's captured context. Never read the actor's mutable CurrentOwned506.
    internal static Term AdmitNativeResult524(ProcessRuntime runtime, Term value)
    {
        if (!NativeResourceRoots.Contains524(value) && !ReMagicRoots.Contains597(value) && !BinaryProgramRoots.Contains598(value) && !PreparedLoaderRoots.Contains807(value)) return value;
        for (OwnedTermInvocation? invocation = active.Value; invocation is not null; invocation = invocation.previousActive)
            if (!invocation.IsDisposed && ReferenceEquals(invocation.Runtime, runtime))
                return invocation.Frame.Retain(value);
        throw new NotSupportedException(NativeResourceLifetimeNames.GuestRootsRequired);
    }

    internal static Term AdmitNativeStoredResult524(Term value)
        => AdmitNativeStoredResultSelected594(value, null);

    internal static Term AdmitNativeStoredResultSelected594(Term value, AtomicsHostCopyTransaction? transaction)
    {
        if (Active is not { IsDisposed: false }
            && value is BitString { ResourceBacking577.NativeStorage524: OrdinaryBinaryBacking ordinary } binary)
            return ordinary.ExportPortable(binary);
        if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.PreparedBeam } prepared
            && PreparedLoaderRoots.Direct807(prepared) is { } preparedOwner)
            return AdmitRehydratedPrepared807(prepared, preparedOwner, transaction);
        if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Counters421 } counters
            && CountersRoots.Direct596(counters) is { } countersBacking)
            return AdmitRehydratedCountersSelected596(counters, countersBacking, transaction);
        if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.BinarySearchPattern } program
            && BinaryProgramRoots.Direct598(program) is { } programBacking)
            return AdmitRehydratedBinary598(program, programBacking, transaction);
        if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Regex411 } regex
            && ReMagicRoots.Direct597(regex) is { } regexBacking)
            return AdmitRehydratedRegex597(regex, regexBacking, transaction);
        if (value is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 } atomics
            && AtomicsRoots.Direct586(atomics) is { } backing)
            return AdmitRehydratedAtomicsSelected594(atomics, backing, transaction);
        if (!NativeResourceRoots.Contains524(value)) return value;
        OwnedTermInvocation? invocation = Active;
        if (invocation is { IsDisposed: false })
            return AdmitNativeResult524(invocation.Runtime, value);

        return NativeTermHostScope524.AdmitCurrent524(value);
    }
}
