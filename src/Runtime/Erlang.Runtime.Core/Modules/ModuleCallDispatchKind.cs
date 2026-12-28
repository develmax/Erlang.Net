namespace Erlang;

internal enum ModuleCallDispatchKind
{
    Direct,
    ManagedMissingExport,
    UndefinedFunctionHandler
}
