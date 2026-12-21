namespace Erlang.Tests;

internal enum BeamClosedWaitShape
{
    Throw,
    MutualCycle,
    Return,
    CaughtReturn,
    UnknownTail,
    UninitializedRoot
}
