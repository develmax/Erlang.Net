namespace Erlang.Tests;

internal sealed record CollectorHibernateState(
    string Module,
    object Slot,
    ProcessContext Context,
    PreparedBeamImage Source,
    ModuleCodeImage Image
);
