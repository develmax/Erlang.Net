namespace Erlang;

// Issuance under the real registry M creates this one-shot literal grant.
// Its physical builder never has to reacquire M after VM admission closes.
internal sealed class PreparedLoaderGrant : IThreadPoolWorkItem
{
    private readonly object gate807 = new();
    private ModuleLiteralLease? literals807;
    private bool claimed807, closed807, registered807;
    private PreparedLoaderReservation? reservation807;
    internal ModuleRegistry Issuer807 { get; }
    internal PreparedBeamImage Image807 { get; }
    internal PreparedLoaderOwner? FailedCandidate807 { get; set; }
    internal Exception? CleanupFailure807 { get; set; }
    internal TaskCompletionSource Closed807 { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource PhysicalCompleted807 { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Completed807 { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal PreparedLoaderGrant(ModuleRegistry issuer, PreparedBeamImage image, ModuleLiteralLease? literals)
    {
        Issuer807 = issuer;
        Image807 = image;
        literals807 = literals;
    }

    internal bool IsClosed807
    {
        get
        {
            lock (gate807) return closed807;
        }
    }
    internal bool IsRegistered807
    {
        get
        {
            lock (gate807) return registered807;
        }
    }

    internal ModuleLiteralLease? Claim807(ModuleRegistry issuer, PreparedBeamImage image)
    {
        lock (gate807)
        {
            if (!ReferenceEquals(issuer, Issuer807) || !ReferenceEquals(image, Image807) || claimed807)
                throw new InvalidOperationException(PreparedLoaderNames.Invalid);
            ObjectDisposedException.ThrowIf(closed807, PreparedLoaderNames.Closed);
            claimed807 = true;
            ModuleLiteralLease? result = literals807;
            literals807 = null;

            return result;
        }
    }

    internal void PublishReservation807(PreparedLoaderReservation reservation, bool registered)
    {
        lock (gate807)
        {
            if (closed807 || reservation807 is not null)
                throw new InvalidOperationException(PreparedLoaderNames.Invalid);
            reservation807 = reservation;
            registered807 = registered;
        }
    }

    internal PreparedLoaderReservation? TakeReservation807()
    {
        lock (gate807)
        {
            PreparedLoaderReservation? result = reservation807;
            reservation807 = null;

            return result;
        }
    }

    internal void CloseAdmission807()
    {
        lock (gate807) closed807 = true;
        Closed807.TrySetResult();
    }

    internal void ReleaseUnclaimed807()
    {
        ModuleLiteralLease? pending;
        lock (gate807)
        {
            pending = literals807;
            literals807 = null;
        }
        pending?.Dispose();
    }

    public void Execute() => Issuer807.CompletePreparedBuilderMetadata807(this);
}
