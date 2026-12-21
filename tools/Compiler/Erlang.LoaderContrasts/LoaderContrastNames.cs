namespace LoaderContrasts;

internal static class LoaderContrastNames
{
    internal const string OracleStartFailed = "Loader oracle did not start";
    internal const string Usage = "Usage: Erlang.LoaderContrasts installedOtpRoot repositoryRoot newOutput buildEvidence";
    internal const string MissingProof = "Verified pinned source-build evidence is required";
    internal const string BuildLogChanged = "Pinned source build log changed";
    internal const string WrongVersion = "Installed OTP version differs";
    internal const string MissingTools = "Installed erl and erlc are required";
    internal const string ExistingOutput = "Output directory must be new";
    internal const string ScenarioCountMismatch = "Ten independent scenarios required";
    internal const string ChangedInput = "Immutable native input changed: ";
    internal const string RuntimeMismatch = "Actual invoked runtime differs from the pinned JIT build; raw version evidence retained";
    internal const string WrapperMissing = "Compiled direct wrapper is unavailable; raw compile evidence retained";
    internal const string InstructionsMissing = "Actual compiled direct call_on_load and generic apply instruction evidence missing";
    internal const string ContrastsFailed = "Native loader contrasts failed; every raw VM outcome retained";
    internal const string Commit = "ad05823719d77c8faee87348ea39513d4e2f99c5";
    internal const string Tag = "OTP-29.1.1";
    internal const string Version = "29.1.1";
    internal const string ErtsVersion = "17.1";
    internal const string Release = "29";
    internal const string Wrapper = "loader_contrast_wrapper";
    internal const string Declarations = "predeclared-contracts.json";
    internal const string Source = "loader_contrast_wrapper.erl";
    internal const string Caller = "loader_direct_caller";
    internal const string CallerSource = "loader_direct_caller.erl";
    internal const string Report = "loader-contrasts.json";
    internal const int ArgumentCount = 4;
    internal const int TimeoutSeconds = 45;
    internal const int StreamDrainSeconds = 5;
    internal const int CaptureCancellationJoinSeconds = 5;
    internal const int KilledProcessWaitSeconds = 5;
    internal const int CaseCount = 10;
}
