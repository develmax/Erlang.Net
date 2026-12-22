namespace Erlang.HaltProbe;

internal static class NativeHaltTrackNames
{
    internal const string ChangedContract = "Declared halt contract count or identities changed";
    public const string Command = "--halt";
    public const string Usage = "Usage: Erlang.HaltProbe --halt <erl-executable> <report.json> [case-artifacts-directory]";
    public const string Baseline = "OTP-29.2.1";
    public const string Version = "29.2.1";
    public const string DeclaredSourceCommit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f";
    public const string VersionCommand = "{ok,V}=file:read_file(filename:join([code:root_dir(),\"releases\",erlang:system_info(otp_release),\"OTP_VERSION\"])),io:format(\"~s\",[V]),erlang:halt(0).";
    public const string CasesDirectory = "halt-native-cases";
    public const string LedgerSuffix = ".predeclared.json";
    public const string DumpEnvironment = "ERL_CRASH_DUMP";
    public const string DumpFile = "erl_crash.dump";
    public const string DumpSecondsEnvironment = "ERL_CRASH_DUMP_SECONDS";
    public const string DumpBytesEnvironment = "ERL_CRASH_DUMP_BYTES";
    public const string DumpPublicKeyEnvironment = "ERL_CRASH_DUMP_PUBLIC_KEY";
    public const string DumpSignature = "=erl_crash_dump:0.5\n";
    public const int DumpPrefixLength = 64;
    public const int InfrastructureExit = 2;
    public const int ComparisonFailureExit = 1;
    public const int Planned = 28;
    public const int ComparablePlanned = 26;
    public const int PhysicalPlanned = 2;
}
