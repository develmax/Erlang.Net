namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal void RequireBinaryInfoCapture822()
    {
        if (System.Threading.Monitor.IsEntered(gate))
            throw new InvalidOperationException(NativeBinaryInfoNames.RuntimeGate);
        Modules.RequireBinaryInfoCapture822();
    }
}
