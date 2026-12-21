namespace Erlang;

public sealed partial class ProcessRuntime
{
    private ProcessBinaryRegistry? binaryRegistry512;
    internal ProcessBinaryRegistry BinaryRegistry512 => LazyInitializer.EnsureInitialized(ref binaryRegistry512, () => new());
}
