namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Mirrors the real frame/heap admission required by the slow temporary
    // borrow/import route. Closing or unregistered frames take that old route.
    internal bool IsRegisteredOpenImmediateFrame157(ProcessTermFrame frame)
    {
        if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException(CellStorageNames.GateRequired);

        return !closing && !frame.IsDisposed && frames.Contains(frame);
    }
}
