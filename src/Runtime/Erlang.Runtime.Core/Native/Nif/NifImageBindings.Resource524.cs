namespace Erlang;

internal sealed partial class NifImageBindings
{
    internal NifResourceImagePin RetainResourceImage524(NifResourceImagePin? authority = null)
    {
        // Allocate before admitting a new physical library reference.
        var pin = new NifResourceImagePin(this);
        lock (gate)
        {
            bool inherited = authority is not null && authority.IsActiveFor524(this);
            if (!inherited && phase != NifImageBindingPhase.Ready)
                throw new InvalidOperationException(NativeResourceLifetimeNames.ImageUnavailable);
            checked
            {
                activeCalls++;
            }
            pin.Admit524();
        }

        return pin;
    }
}
