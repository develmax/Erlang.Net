namespace Erlang;

internal sealed partial class NifImageBindings
{
    private Exception?[]? resourcePublicationFailures527;

    internal void RecordResourcePublicationFailures527(Exception?[] failures)
        => Interlocked.CompareExchange(ref resourcePublicationFailures527, failures, null);

    internal NifResourceImagePin RetainLoadingResource527(NifImageBindingReservation authority)
    {
        var pin = new NifResourceImagePin(this);
        lock (gate)
        {
            if (phase != NifImageBindingPhase.Initializing || !ReferenceEquals(reservation, authority))
                throw new InvalidOperationException(NativeResourceMagicNames.LoadPhase);
            activeCalls = checked(activeCalls + 1);
            pin.Admit524();
        }

        return pin;
    }
}
