namespace Erlang;

internal readonly record struct NifNativeFunction(nint Pointer, DirtyNativeKind Kind)
{
    internal static DirtyNativeKind ReadKind(
        uint flags,
        string module,
        string function,
        uint arity
    ) => flags switch
    {
        NifNativeSchedulingNames.NormalFlag => DirtyNativeKind.Normal,
        NifNativeSchedulingNames.CpuFlag => DirtyNativeKind.Cpu,
        NifNativeSchedulingNames.IoFlag => DirtyNativeKind.Io,
        _ => throw new NifNativeEntryAdmissionException(
            NifNativeDiagnostics.UntrustedFunction,
            new NifNativeLoadReason(
                NifNativeLoadReasonKind.IllegalFlags521,
                module,
                string.Empty,
                function,
                arity,
                0
            )
            { Flags521 = flags }
        )
    };
}
