namespace Erlang;

public sealed partial class BitString
{
    // Root inspection must not pin/revoke a live append writer or copy bytes.
    internal BinaryPayloadHandle CaptureBinaryPayload512()
    {
        ValidateOwnedBits577();

        return new(backing);
    }
}
