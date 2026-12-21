namespace Erlang;

// One actual child roster lease, retained through Apply/Finish/Release.
internal sealed class ErlDriverAsyncAccountingCapture
{
    internal ErlDriverNativeAsyncAccounting.Lease? Lease { get; }
    internal ErlDriverAsyncAccountingCaptureReply Metadata { get; }
    internal bool Applied, Finished, Failed, Busy;
    internal string? Action;
    internal TaskCompletionSource? Running;

    internal ErlDriverAsyncAccountingCapture(
        ErlDriverNativeAsyncAccounting.Lease? lease,
        ErlDriverAsyncAccountingCaptureReply metadata
    )
    {
        Lease = lease;
        Metadata = metadata;
    }
}
