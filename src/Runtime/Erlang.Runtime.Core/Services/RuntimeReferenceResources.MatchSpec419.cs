namespace Erlang;

public sealed partial class RuntimeReferenceResources
{
    internal ResourceReferenceTerm CreateMatchSpec419(EtsCompiledProgram program)
        => Create(ReferenceResourceKind.CompiledMatchSpecification419, program);

    internal ReferenceResourceLease<EtsCompiledProgram>? AcquireMatchSpec419(ReferenceTerm reference)
        => Acquire<EtsCompiledProgram>(reference, ReferenceResourceKind.CompiledMatchSpecification419);
}
