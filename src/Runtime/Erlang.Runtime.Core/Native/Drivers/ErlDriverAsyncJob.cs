namespace Erlang;

internal sealed class ErlDriverAsyncJob
{
    internal ErlDriverAsyncJob(
        int identity,
        ErlDriverPort port,
        nint data,
        ErlDriverAsyncNativeTypes.Work? free,
        ErlDriverImageLease image,
        ErlDriverPdl? pdl
    )
    {
        Identity = identity;
        Port = port;
        Data = data;
        Free = free;
        Image = image;
        Pdl = pdl;
    }

    internal int Identity { get; }
    internal ErlDriverPort Port { get; }
    internal nint Data { get; }
    internal ErlDriverAsyncNativeTypes.Work? Free { get; }
    internal ErlDriverImageLease Image { get; }
    internal ErlDriverPdl? Pdl { get; }
    internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Completed;
    internal int Cleaned;
}
