namespace Erlang;

internal static class NifNativeMapValueNames
{
    internal const int Found = 1;
    internal const int MissingOrNotMap = 0;
    internal const int HostFailure = 0;
    internal const string NullOutput = "Native map value lookup requires an output pointer when a key is present.";
}
