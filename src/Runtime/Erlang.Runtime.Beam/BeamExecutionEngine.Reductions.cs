namespace Erlang;

internal static partial class BeamExecutionEngine
{
    // OTP 29.2.1 bif.tab marks seven heavy entry points. The x86 loader
    // lowers these to i_call_ext without call_light_bif's FCALLS decrement.
    // Their work, including process_info selectors, is charged by the body.
    private static bool IsLightBuiltin(BeamExternalImport call)
        => BeamExternalImports.IsNativePrimitive(call) && call switch
        {
            { Module: ErlangModuleNames.Module, Function: ProcessInfoNames.Function, Arity: 1 or 2 } => false,
            { Module: ErlangModuleNames.Module, Function: ErlangModuleNames.Put, Arity: 2 } => false,
            { Module: ErlangModuleNames.Module, Function: ErlangModuleNames.Erase, Arity: 1 } => false,
            { Module: ErlangModuleNames.Module, Function: ProcessHibernateNames.Function, Arity: 3 } => false,
            { Module: ErtsInternalContract.Module, Function: ErtsInternalFunctions.GarbageCollect or ErtsInternalFunctions.CheckProcessCode, Arity: 1 } => false,
            _ => true
        };

    // These imports have dedicated lowering before the generic BIF rules in
    // OTP x86/ops.tab. Keep their reduction accounting separate from GC frames.
    private static bool UsesLightBifFrame(BeamExternalImport call)
        => IsLightBuiltin(call) && call switch
        {
            { Module: ErlangModuleNames.Module, Function: ErlangBasicBifNames.Apply, Arity: 2 or 3 } => false,
            { Module: ErlangModuleNames.Module, Function: SourceLoadNifNames.Function, Arity: 2 } => false,
            { Module: ErlangModuleNames.Module, Function: BeamLoaderNames.CallOnLoad, Arity: 1 } => false,
            { Module: ErlangModuleNames.Module, Function: ErlangProcessQueryNames.Yield or ProcessHibernateNames.Function, Arity: 0 } => false,
            { Module: OsNativeNames.Module, Function: OsNativeNames.PerfCounter, Arity: 0 } => false,
            _ => true
        };
}
