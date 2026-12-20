namespace Erlang;

internal sealed record SourceOnLoadPlan(
    string Name,
    object Owner,
    ModuleCodeDescriptor Descriptor,
    Func<ProcessContext, ModuleCodeImage, ValueTask<Term>> Invoke,
    Action<ModuleRegistry, ModuleCodeImage> Publish
);
