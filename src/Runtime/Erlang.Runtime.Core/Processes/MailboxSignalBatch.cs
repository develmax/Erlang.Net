namespace Erlang;

internal readonly record struct MailboxSignalBatch(int Processed, bool Deferred, bool Remaining)
{
    internal bool PendingBacking { get; init; }
    internal bool PolicyMove { get; init; }
}
