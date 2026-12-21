namespace Erlang;

internal static class NativeBinaryInfoNames
{
    internal const string Invalid = "Invalid native binary information chain.";
    internal const string RuntimeGate = "Native binary information requires capture outside the runtime monitor.";
    internal const string ModuleGate = "Native binary information requires capture outside the module monitor.";
}
