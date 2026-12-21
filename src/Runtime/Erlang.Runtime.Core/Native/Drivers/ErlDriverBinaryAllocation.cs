namespace Erlang;

internal sealed class ErlDriverBinaryAllocation(nuint length)
{
    internal nuint Length = length;
    internal long References = 1;
}
