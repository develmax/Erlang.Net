namespace Erlang;

public sealed partial class ProcessRuntime
{
    private NifNativeVmEnvironmentAllocator? independentEnvironmentAllocator709;

    internal NifNativeVmEnvironmentAllocator IndependentEnvironmentAllocator709
        => LazyInitializer.EnsureInitialized(
            ref independentEnvironmentAllocator709,
            () => new NifNativeVmEnvironmentAllocator(this)
        );
}
