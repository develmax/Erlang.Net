namespace Erlang;

internal sealed record ErlDriverStartResult(nint Data, int NativeErrno)
{
    internal bool Failed => (long)Data is ErlDriverPortNames.StartGeneralFailure
        or ErlDriverPortNames.StartErrnoFailure or ErlDriverPortNames.StartBadArgument;
}
