namespace Erlang.NifNativeBackend;

internal static class ReadonlyTraceTransitionNames
{
    internal const string Failure = "Readonly trace transition lost current routing/token/placement or source binary custody.";
    internal const int ChangedTokenLabel = 304;
    internal const byte PayloadByte = 0xA7;
}
