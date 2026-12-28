namespace Erlang;

// Keep the generated library's dispatch in its own assembly. The runtime
// never loads the compiler or enumerates user-supplied module providers.
internal interface IRuntimeDirectOtp
{
    void RegisterDirect(ModuleRegistry registry, string module);
}
