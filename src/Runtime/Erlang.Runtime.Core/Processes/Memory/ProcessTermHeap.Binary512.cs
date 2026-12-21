namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal ProcessBinaryFrame EnterBinaryFrame512() => runtime.BinaryRegistry512.Enter512(this);

    internal ProcessBinarySnapshot BinarySnapshot512 => runtime.BinaryRegistry512.Snapshot512(this);
}
