namespace Erlang;

public sealed class BeamOnLoadTicket
{
    internal BeamOnLoadTicket(ModuleRegistry owner, PreparedBeamImage image, BeamPendingGeneration generation)
    {
        Owner = owner;
        prepared = image;
        Generation = generation;
        CodeImage = image.ExecutionIdentity.Image;
    }

    internal ModuleRegistry Owner
    {
        get;
    }
    private readonly PreparedBeamImage? prepared;
    internal PreparedBeamImage Prepared => prepared ?? throw new InvalidOperationException(BeamOnLoadDiagnostics.InvalidState);
    internal SourceOnLoadPlan? Source { get; }
    internal ModuleCodeDescriptor Descriptor => Source?.Descriptor ?? Prepared.Descriptor;
    internal object ExecutionOwner => Source?.Owner ?? Prepared;

    internal BeamOnLoadTicket(ModuleRegistry owner, SourceOnLoadPlan source, BeamPendingGeneration generation)
    {
        Owner = owner;
        Source = source;
        Generation = generation;
        CodeImage = new ModuleCodeImage(source.Name, source.Owner);
    }

    internal BeamPendingGeneration Generation
    {
        get;
    }
    internal ModuleCodeImage CodeImage
    {
        get;
    }
    internal bool HasDeferredExports { get; set; } = true;

    internal BeamOnLoadPhase CurrentPhase
    {
        get; set;
    }
    internal Pid? ExecutingPid { get; set; }
    internal ProcessHandle? CallbackOwner
    {
        get; set;
    }
    internal TaskCompletionSource<BeamOnLoadCallbackOutcome> OutcomeCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource CallbackUnwound { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task CallbackQuiescence => CallbackUnwound.Task;
    public string Module => CodeImage.Module;
    public BeamOnLoadPhase Phase => Owner.PendingOnLoadPhase(this);
    public Task<BeamOnLoadCallbackOutcome> Outcome => OutcomeCompletion.Task;
}
