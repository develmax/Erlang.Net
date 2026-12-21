namespace Erlang;

public sealed partial class RuntimeReferenceResources
{
    internal ResourceReferenceTerm CreateTraceSession425(TraceSessionHandle handle)
        => Create(ReferenceResourceKind.TraceSession425, handle);

    internal ReferenceResourceLease<TraceSessionHandle>? AcquireTraceSession425(ReferenceTerm reference)
        => Acquire<TraceSessionHandle>(reference, ReferenceResourceKind.TraceSession425);
}
