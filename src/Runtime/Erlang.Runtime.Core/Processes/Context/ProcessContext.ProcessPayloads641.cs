namespace Erlang;

public sealed partial class ProcessContext
{
    // Access is serialized exclusively by RuntimeProcessPayloadOwner.gate.
    internal bool ProcessPayloadAdmissionClosed641;
}
