namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal HamtHashLeases RetainNativeMapHashes504(OtpMapRuntimeIdentityProvider hashes)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(hamtAdmissionClosed429 || disposed || IsHaltRequested, this);
            var owner = hamtIndex429 ??= new(this);

            return hashes.TransferHamtLeases429(owner);
        }
    }
}
