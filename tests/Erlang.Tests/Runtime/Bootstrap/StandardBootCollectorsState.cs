namespace Erlang.Tests;

internal sealed record StandardBootCollectorsState(
    string Module,
    ProcessContext Actor,
    object Slot,
    PreparedBeamImage Source,
    ModuleCodeImage Image
);
