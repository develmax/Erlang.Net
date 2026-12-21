namespace Erlang;

internal enum NifNativeInitializationPhase
{
    Created,
    Opened,
    Prepared,
    Invoking,
    NativeSucceeded,
    Closing,
    Closed,
    RetainedFailure
}
