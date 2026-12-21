namespace Erlang;

internal interface IErlDriverMonitorHost
{
    ErlDriverMonitorRegistration Register(
        ErlDriverPortIdentity port,
        ulong attempt,
        ulong targetActor,
        Pid target
    );

    int Unregister(ErlDriverPortIdentity port, ulong attempt);
}
