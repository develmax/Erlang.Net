namespace Erlang.Tests;

internal static class ManagedOnlyTestNames
{
    internal const string Prefix = "runtime/managed-only/";
    internal const string Startup = Prefix + "reject-beam-and-registry-imports-before-start";
    internal const string Manifest = Prefix + "reject-before-file-access-and-preserve-policy";
    internal const string ClrCaller = Prefix + "clr-caller-and-managed-library-selection";
    internal const string Statistics = Prefix + "private-statistics-without-original-images";
    internal const string Primitives = Prefix + "native-bindings-and-closure-metadata";
    internal const string Loader = Prefix + "prepared-and-guest-beam-loading";
    internal const string Execution = Prefix + "direct-and-indirect-execution-with-sticky-failure";
    internal const string Pending = Prefix + "foreign-pending-image-rejected-before-staging";
    internal const string Deferred = Prefix + "later-actor-rejects-captured-beam-closure";
    internal const string PendingResource = "BeamOnLoad.fresh_success.new.beam_on_load_fresh_success.beam";
    internal const string PendingHash = "59C8A07B362337A38E76DB3661B6B91BF3650D235631FA7D47B20488365BC20D";
    internal const string Port = Prefix + "deny-external-process-before-launch";
    internal const string Failed = "Managed-only policy or execution result differs.";
    internal const string ExpectedViolation = "Expected a managed-only violation.";
    internal const string Diagnostic = "Managed-only execution rejected ";
    internal const string GcImage = "gcStatisticsPrivateImage";
    internal const string GcPreparation = "gcStatisticsPreparation";
    internal const string TrapPreparation = "statisticsTrapPreparation";
    internal const string ResumeAction = "CreateErtsInternalResumeAction";
    internal const int InternalNativeCount = 71;
    internal const string Internal = "erts_internal";
    internal const string SystemFlag = "system_flag";
    internal const string Stats = "statistics";
    internal const string GarbageCollection = "garbage_collection";
    internal const string GarbageCollect = "garbage_collect";
    internal const string Microstates = "microstate_accounting";
    internal const string WallTime = "scheduler_wall_time";
    internal const string Undefined = "undefined";
    internal const string True = "true";
    internal const string False = "false";
    internal const string Prepare = "prepare_loading";
    internal const string Load = "load_module";
    internal const string Apply = "apply";
    internal const string OpenPort = "open_port";
    internal const string Spawn = "spawn";
    internal const string ExternalCommand = "managed_only_never_start_me";
    internal const string Callback = "managed_only_callback";
    internal const string Ignored = "caught";
    internal const string Missing = "managed_only_missing";
}
