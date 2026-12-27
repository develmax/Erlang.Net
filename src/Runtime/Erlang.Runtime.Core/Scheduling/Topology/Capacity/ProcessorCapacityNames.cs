namespace Erlang;

internal static class ProcessorCapacityNames
{
    internal const string Configured = "logical_processors";
    internal const string Online = "logical_processors_online";
    internal const string Available = "logical_processors_available";
    internal const string Quota = "cpu_quota";
    internal const string Unknown = "unknown";
    internal const string WindowsLibrary = "kernel32.dll";

    internal static bool IsSelector(string key) => key is Configured or Online or Available or Quota;
}
