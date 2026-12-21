namespace Erlang;

internal enum NifNativeLifecyclePermitState
{
    Created,
    Queued,
    Unclaimed,
    Granted,
    Entered,
    Released
}
