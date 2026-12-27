namespace Erlang;

public sealed partial class RuntimeReferenceResources
{
    internal ResourceReferenceTerm CreateZlib(ZlibResource resource) => Create(ReferenceResourceKind.Zlib, resource);

    internal ReferenceResourceLease<ZlibResource>? AcquireZlib(ReferenceTerm reference)
        => Acquire<ZlibResource>(reference, ReferenceResourceKind.Zlib);
}
