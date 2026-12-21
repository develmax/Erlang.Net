namespace Erlang;

internal enum DdllParentReferenceKind
{
    Loaded,
    AwaitingLoad,
    AwaitingUnload,
    AwaitingUnloadOnly
}
