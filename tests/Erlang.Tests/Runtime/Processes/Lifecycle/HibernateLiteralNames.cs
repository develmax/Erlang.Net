namespace Erlang.Tests;

internal static class HibernateLiteralNames
{
    internal const string Purge = "runtime/hibernate-apply-literal-fun-survives-soft-purge-and-retires";
    internal const string Preparation = "runtime/hibernate-apply-literal-fun-rollback-and-no-clr-retention";
    internal const string Lifetime = "Unexpected literal function ownership or lifetime.";
    internal const string Domain = "LiteralDomain800";
    internal const string Table = "beamFunctions";
    internal const string Storage = "OwnedFunctionStorage";
    internal const string Heap = "heap";
    internal const string Entry = "functionEntries";
    internal const string Header = "HeaderWords526";
    internal const string Payload = "RawPayloadWords556";
    internal const string Words = "AllocationWords526";
    internal const string Identity = "Identity";
    internal const string Published = "Published";
    internal const string Resolve = "Resolve";
    internal const string Handle = "target";
    internal const string Address = "address";
    internal const string Image = "image";
    internal const string Resumed = "resumed";
    internal const string CodeOwner = "codeOwnerOpen";
    internal const string Gate = "gate";
    internal const string Retiring = "retiring";
    internal const string Retirement = "Retirement800";
    internal const string Read = "EnterRead800";
    internal const string Enter = "Enter";
    internal const string Foreign = "An owned guest value crossed heaps without the explicit copy boundary.";
}
