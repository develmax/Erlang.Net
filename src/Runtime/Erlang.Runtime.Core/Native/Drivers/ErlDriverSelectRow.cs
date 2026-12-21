namespace Erlang;

internal sealed class ErlDriverSelectRow
{
    internal ErlDriverSelectRow(nint handle) => Handle = handle;

    internal nint Handle { get; }
    internal ErlDriverPort? Reader { get; set; }
    internal ErlDriverPort? Writer { get; set; }
    internal ErlDriverPort? User { get; set; }
    internal ErlDriverImageLease? ReaderImage { get; set; }
    internal ErlDriverImageLease? WriterImage { get; set; }
    internal ErlDriverImageLease? UserImage { get; set; }
    internal bool StopPending { get; set; }
    internal ulong StopDriver { get; set; }
    internal ulong ReadGeneration { get; set; }
    internal ulong WriteGeneration { get; set; }
    internal bool ReadPending { get; set; }
    internal bool WritePending { get; set; }
    internal ulong Generation { get; set; }
    internal ErlDriverSelection? Wait { get; set; }
    internal List<Task> Pending { get; } = new();
}
