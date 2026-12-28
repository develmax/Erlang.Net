namespace Erlang;

public sealed partial class RuntimeReferenceResources
{
    internal ResourceReferenceTerm CreateManagedRegex(ManagedFilenamePattern pattern)
        => Create(ReferenceResourceKind.ManagedRegex, pattern);

    internal ReferenceResourceLease<ManagedFilenamePattern>? AcquireManagedRegex(ReferenceTerm reference)
        => Acquire<ManagedFilenamePattern>(reference, ReferenceResourceKind.ManagedRegex);
}
