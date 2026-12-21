namespace Erlang;

internal enum ErlDriverPortTaskKind : uint
{
    Timeout,
    ReadyInput,
    ReadyOutput,
    ReadyAsync,
    ProcessExit,
    StopSelect,
    Stop
}
