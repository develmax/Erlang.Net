namespace Erlang;

internal sealed partial class ErlDriverAsyncServices
{
    private readonly ErlDriverNativeAsyncAccounting? accounting1151;
    private readonly bool accountingConfigured1151;
    internal bool IsAccountingConfigured1151 => accountingConfigured1151;
    internal ErlDriverNativeAsyncAccounting? AccountingOwner1151 => accounting1151;
    private uint AsyncLanes1151 => accounting1151?.Count ?? pool!.Lanes;

    internal static ErlDriverAsyncServices CreateAccounted1151(
        Func<nint, ErlDriverPortReadLease?> acquire,
        ErlDriverThreadBridge bridge,
        ErlDriverTermTokens tokens,
        uint asyncThreads,
        ErlDriverPortJobs jobs,
        ErlDriverPdlServices pdl,
        ErlDriverServiceFault fault
    ) => new(
        acquire,
        bridge,
        tokens,
        asyncThreads,
        jobs,
        pdl,
        fault,
        true
    );

    private void SubmitAsync1151(
        uint lane,
        ulong owner,
        ulong identity,
        nint invoke,
        nint data
    )
    {
        if (accounting1151 is null)
        {
            pool!.Submit(
                lane,
                owner,
                identity,
                invoke,
                data
            );

            return;
        }
        using var lease = accounting1151.Acquire();
        lease.Submit(
            lane,
            owner,
            identity,
            invoke,
            data
        );
    }
}
