namespace Erlang.NifNativeBackend;

internal static class NifNativeFilenameControlNames
{
    internal const string Pass = "Managed native filename controls passed; native libraries NOT loaded.";
    internal const string Mode = "--managed-filename-controls";
    internal const string Stem = "native_filename_béta";
    internal const string AsciiStem = "native_filename";
    internal const string Ignored = "ignored-after-native-nul";
    internal const string ErrorPrefix = "Failed to load NIF library ";
    internal const string MissingInitializer = "Failed to find library init function: '";
    internal const string TooLong = "Library name too long";
    internal const string LoaderDetail = "native_filename.so: missing";
    internal const string WithoutDuplicate = "Failed to load NIF library: 'native_filename.so: missing'";
    internal const int FirstRejectedWindowsStemBytes = 4092;
    internal const uint MissingWindowsModule = 126;
    internal const uint MissingWindowsProcedure = 127;
}
