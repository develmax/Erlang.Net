namespace Erlang;

// Required actual parent VM operations. A provider cannot be composed without
// the real port registry/backpressure/budget/DDLL implementation behind these.
internal interface IErlDriverPortHost
{
    // Publish/stage actual VM exit only; child stop runs after callback return.
    int Failure(
        ErlDriverPortIdentity port,
        Term reason,
        bool eof,
        bool unlink
    );

    void SetBusy(ErlDriverPortIdentity port, bool busy);

    ErlDriverBusyLimits BusyLimits(ErlDriverPortIdentity port, ulong? low, ulong? high);

    int ConsumeTimeslice(ErlDriverPortIdentity port, int percent);

    int LockDriver(ErlDriverPortIdentity port);
}
