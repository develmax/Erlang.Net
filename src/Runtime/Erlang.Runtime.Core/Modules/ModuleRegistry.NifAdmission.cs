namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal ValueTask<NifImageLoadReservation> ReserveNifImageAsync(ProcessContext context)
        => ReserveNifImageCore544Async(context, nativeUpgrade: false);

    internal ValueTask<NifImageLoadReservation> ReserveNativeNifImage544Async(ProcessContext context)
        => ReserveNifImageCore544Async(context, nativeUpgrade: true);

    private async ValueTask<NifImageLoadReservation> ReserveNifImageCore544Async(
        ProcessContext context,
        bool nativeUpgrade
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!ReferenceEquals(context.Runtime.Modules, this))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.ForeignRuntime);
        SourceCodeEntry caller = context.CaptureExecutingCode()
            ?? throw new NifImageAdmissionException(NifImageAdmissionFailure.NoExecutingCaller);
        lock (gate)
            ThrowIfNifClosing();
        var permission = await AcquireCodeModificationAsync(context).ConfigureAwait(false);
        SourceCodeLease? lease = null;
        NifImageBindingReservation? binding = null;
        try
        {
            return permission.Run(() =>
            {
                lock (gate)
                {
                    ThrowIfNifClosing();
                    context.Cancellation.ThrowIfCancellationRequested();
                    var generation = CaptureNifGeneration(context, caller, nativeUpgrade);
                    // SourceLoadNifCall retains the invoking frame. The binding owns
                    // a separate lease on the selected module generation.
                    lease = ReserveSourceCode(context, generation.TargetImage);
                    binding = generation.TargetImage.NifBindings.Begin(generation.TargetDescriptor);

                    var reservation = new NifImageLoadReservation(
                        this,
                        permission,
                        lease,
                        binding,
                        generation
                    );
                    OwnNifReservation(reservation);

                    return reservation;
                }
            });
        }
        catch
        {
            try
            {
                binding?.Dispose();
            }
            finally
            {
                try
                {
                    lease?.Dispose();
                }
                finally
                {
                    permission.Dispose();
                }
            }
            throw;
        }
    }

    private NifImageAdmissionGeneration CaptureNifGeneration(
        ProcessContext context,
        SourceCodeEntry caller,
        bool nativeUpgrade
    )
    {
        string module = caller.Image.Module;
        if (!context.IsExecutingCode(caller.Image))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.NoExecutingCaller);
        var current = codeImages.GetValueOrDefault(module);
        var previous = oldCode.GetValueOrDefault(module);
        var descriptor = codeDescriptors.GetValueOrDefault(module);
        var pending = pendingBeamImages.GetValueOrDefault(module);
        if (ReferenceEquals(previous?.Image, caller.Image))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.OldCode);
        bool currentCaller = ReferenceEquals(current, caller.Image);
        if (currentCaller)
        {
            // The internal exact-image API cannot redirect callers. The public
            // OTP path selects on_load after the old-code check in erts_load_nif.
            if (pending is not null && !nativeUpgrade)
                throw new NifImageAdmissionException(NifImageAdmissionFailure.PendingCurrentAmbiguous);
            if (descriptor is null)
                throw new NifImageAdmissionException(NifImageAdmissionFailure.MissingDescriptor);
            if (!ReferenceEquals(caller.Image.ExecutionOwner, caller.Owner)
                && !ReferenceEquals(descriptor.SourceOwner, caller.Owner)
                && !functions.Any(entry => entry.Key.Module == module && ReferenceEquals(entry.Value, caller.Owner))
                && !sourceOwners.Any(entry => entry.Key.Module == module && ReferenceEquals(entry.Value, caller.Owner)))
                throw new NifImageAdmissionException(NifImageAdmissionFailure.OwnerMismatch);
        }
        else if (pending is null || !ReferenceEquals(pending.CodeImage, caller.Image)
            || (!ReferenceEquals(pending, caller.Owner) && !ReferenceEquals(pending.ExecutionOwner, caller.Owner)))
        {
            throw new NifImageAdmissionException(NifImageAdmissionFailure.UnknownImage);
        }

        if (pending is not null && !CanBindPendingNif(pending, caller))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.UnknownImage);

        var targetImage = pending?.CodeImage ?? caller.Image;
        var target = pending?.Descriptor ?? descriptor!;
        var origin = pending is null ? NifImageAdmissionOrigin.Current : NifImageAdmissionOrigin.PendingOnLoad;
        var previousNifImage = pending is null ? previous?.Image : current ?? previous?.Image;
        if (NifImageBindingStore.IsCreated(targetImage) && targetImage.NifBindings.Phase == NifImageBindingPhase.Ready)
            throw new NifImageAdmissionException(NifImageAdmissionFailure.Reload);
        bool hasPreviousNativeImage = previousNifImage is not null && NifImageBindingStore.IsCreated(previousNifImage)
            && previousNifImage.NifBindings.Phase == NifImageBindingPhase.Ready;
        if (hasPreviousNativeImage && !nativeUpgrade)
            throw new NifImageAdmissionException(NifImageAdmissionFailure.UpgradeUnsupported);

        return new(
            context,
            caller,
            origin,
            targetImage,
            target,
            current,
            previous?.Image,
            hasPreviousNativeImage ? previousNifImage : null,
            descriptor,
            pending,
            functions.Where(entry => entry.Key.Module == module).ToDictionary(entry => entry.Key, entry => entry.Value),
            sourceOwners.Where(entry => entry.Key.Module == module).ToDictionary(entry => entry.Key, entry => entry.Value)
        );
    }

    // Only the current image can issue a new call once the callback has
    // returned. Its ticket remains pending until finish_after_on_load/2.
    private static bool CanBindPendingNif(BeamOnLoadTicket pending, SourceCodeEntry caller)
        => pending.CurrentPhase is BeamOnLoadPhase.Staged or BeamOnLoadPhase.Running
            || (pending.CurrentPhase == BeamOnLoadPhase.Completed && !ReferenceEquals(pending.CodeImage, caller.Image));

    internal void CommitNifImage(
        NifImageLoadReservation reservation,
        NifImageBindingReservation binding,
        KeyValuePair<(string Name, int Arity), ErlangFunction>[] bindings,
        IAsyncDisposable owner
    )
    {
        using var modification = CodeModification.Enter();
        lock (gate)
        {
            ThrowIfNifClosing();
            ValidateNativeGeneration544(reservation);
            var generation = reservation.Generation;
            string module = generation.Caller.Image.Module;
            reservation.BeginCommit();
            binding.Publish(bindings, owner);
            if (generation.Origin == NifImageAdmissionOrigin.Current)
                informationSnapshots.Remove(module);
        }
    }

    internal NifNativeBindingTransition PrepareNativeUpgrade544(
        NifImageLoadReservation reservation,
        NifImageBindingReservation binding,
        NifPreparedImageBindings prepared,
        NifNativeLibraryOwner candidate,
        NativeResourceLoadTransaction resources
    )
    {
        using var modification = CodeModification.Enter();
        lock (gate)
        {
            ValidateNativeGeneration544(reservation);
            reservation.BeginCommit();

            return resources.PrepareBindings544(
                reservation.Generation.Context.Runtime,
                binding,
                prepared,
                candidate
            );
        }
    }

    private void ValidateNativeGeneration544(NifImageLoadReservation reservation)
    {
        ThrowIfNifClosing();
        var generation = reservation.Generation;
        string module = generation.Caller.Image.Module;
        var pending = pendingBeamImages.GetValueOrDefault(module);
        if (!ReferenceEquals(codeImages.GetValueOrDefault(module), generation.CurrentImage)
            || !ReferenceEquals(oldCode.GetValueOrDefault(module)?.Image, generation.OldImage)
            || !ReferenceEquals(codeDescriptors.GetValueOrDefault(module), generation.CurrentDescriptor)
            || !ReferenceEquals(pending, generation.PendingTicket)
            || !MatchesNifBodies(module, generation))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.GenerationChanged);
        if (generation.Origin == NifImageAdmissionOrigin.PendingOnLoad
            && (pending is null || !ReferenceEquals(pending.CodeImage, reservation.Image)
                || !ReferenceEquals(pending.Descriptor, generation.TargetDescriptor)
                || !CanBindPendingNif(pending, generation.Caller)))
            throw new NifImageAdmissionException(NifImageAdmissionFailure.GenerationChanged);
        generation.Context.Runtime.ThrowIfHalted();
        generation.Context.Cancellation.ThrowIfCancellationRequested();
    }

    private bool MatchesNifBodies(string module, NifImageAdmissionGeneration generation)
    {
        var bodies = functions.Where(entry => entry.Key.Module == module).ToArray();
        var owners = sourceOwners.Where(entry => entry.Key.Module == module).ToArray();

        return bodies.Length == generation.Bodies.Count && owners.Length == generation.SourceOwners.Count
            && bodies.All(entry => generation.Bodies.TryGetValue(entry.Key, out var body) && ReferenceEquals(body, entry.Value))
            && owners.All(entry => generation.SourceOwners.TryGetValue(entry.Key, out var owner) && ReferenceEquals(owner, entry.Value));
    }
}
