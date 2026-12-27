namespace Erlang.Tests;

internal static class BinaryMoveNames
{
    internal const string ChainCase = "runtime/ordinary-binary-move/alias-chain-promotion-and-sweep";
    internal const string ReturnCase = "runtime/ordinary-binary-move/portable-return-slice-copy-and-retirement";
    internal const string ReturnAcrossCase = "runtime/ordinary-binary-move/portable-return-isolation-across-actors";
    internal const string PinCase = "runtime/ordinary-binary-move/borrow-and-published-address";
    internal const string HibernateCase = "runtime/ordinary-binary-move/hibernate-slices-independent-headers-and-pins";
    internal const string ReadonlyCompact = "TryCompactReadonlyHibernate";
    internal const string AllLive = "AllHibernatedBinaryChargesLive";
    internal const string Detach = "DetachResourceView577";
    internal const string Charge = "SharedBinaryWords";
    internal const string Backing = "OrdinaryBinary";
    internal const string Retirement = "Retired";
    internal const string RestoreMinimum = "RestoreResumedMinimum";
    internal const string Shift = "shift";
    internal const string Alias = "alias";
    internal const string PinHeader = "pin_header";
    internal const string PinView = "pin_view";
    internal const string HibernateMail = "runtime/ordinary-binary-move/hibernate-unpublished-recipient-retirement";
    internal const string MailboxRoots = "MailboxRoots593";
    internal const string PrepareMessage = "PrepareMailboxMessageWithLiteral824Async";
    internal const string Mailbox = "Mailbox";
    internal const string Placement = "MessageQueuePlacementMode";
    internal const string PlacementFlag = "message_queue_data";
    internal const string OnHeap = "on_heap";
    internal const string OffHeap = "off_heap";
    internal const string Owner = "Owner";
    internal const string AsTask = "AsTask";
    internal const string Result = "Result";
    internal const string Graph = "Graph";
    internal const string GraphOwned = "HasGraphReferences593";
    internal const string BinaryInfo = "ReadBinaryInfo822";
    internal const string References = "References";
    internal const string NativeCase = "runtime/ordinary-binary-move/nif-resource-chain-address-and-retirement";
    internal const string Borrow = "Borrow";
    internal const string Module = "erlang";
    internal const string Gc = "garbage_collect";
    internal const string Type = "type";
    internal const string Minor = "minor";
    internal const string Info = "process_info";
    internal const string Binaries = "binary";
    internal const string NativeBinary = "Binary";
    internal const int BinRefWords = 3;
    internal const int NextOffset = 2;
    internal const string Failure = "A binary chain lost its address, storage, root or alias during collection.";
}
