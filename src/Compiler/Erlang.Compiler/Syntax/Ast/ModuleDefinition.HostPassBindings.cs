namespace Erlang.Compiler;

public sealed partial record ModuleDefinition
{
    // The compiler host registers its private input modules as host services.
    // Their closures keep source identity and transport with that binding.
    internal bool UsesHostPassBindings { get; init; }
}
