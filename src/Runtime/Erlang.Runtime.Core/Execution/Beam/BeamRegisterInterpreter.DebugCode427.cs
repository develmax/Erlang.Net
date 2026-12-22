namespace Erlang;

internal static partial class BeamRegisterInterpreter
{
    // This code owner executes decoded instructions through its managed register
    // dispatch. It owns no ERTS threaded process_main/opcode native address
    // range. CLR JIT machine code is a different resource and is not measured.
    // A future native-threaded implementation must provide its own profile;
    // NativeAOT/unknown method bodies are refused, not relabeled as this one.
    private static readonly Lazy<DebugCodeProfile?> debugCode427 = new(() =>
        executionHandler432 is null ? null : DebugCodeProfile.CaptureManagedRegisterOwner(
            executionHandler432.Method.DeclaringType!, executionHandler432.Method.Name, typeof(BeamRegisterState)));

    internal static DebugCodeProfile? ManagedDebugCodeProfile427 => debugCode427.Value;
}
