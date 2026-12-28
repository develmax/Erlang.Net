using Erlang;

internal static class CerlCheckNames
{
    internal const string Usage = "Expected <capture.etf> Managed, <capture.etf> Beam <stdlib-beam-directory> <compiler-beam-directory> or <suite.etf> Suite.";
    internal const string Suite = "Suite";
    internal const string CoreSuite = "core_SUITE";
    internal const string CompileSuite = "compile_SUITE";
    internal const string CerlTrees = "cerl_trees";
    internal const string SuiteTimeout = "Timed out in OTP suite case ";
    internal const string SuiteFailed = "Could not publish the tagged OTP suite.";
    internal const string UnsupportedImport = "Unresolved original import ";
    internal const string UnsupportedCorpus = "The capture or selected export ownership does not match OTP.";
    internal const string BeamExtension = ".beam";
    internal const string SystemFlag = "system_flag";
    internal const string TraceDepthFlag = "backtrace_depth";
    internal const int TraceDepth = 32;
    internal const int SuiteCases = 115;
    internal const string Module = "cerl";
    internal const string Lists = "lists";
    internal const string Maps = "maps";
    internal const string IoLib = "io_lib";
    internal const string Internal = "erts_internal";
    internal const string ErlangModule = "erlang";
    internal const string Metadata = "module_info";
    internal const string Value = "value";
    internal const string ExceptionTag = "exception";
    internal const int DiagnosticLength = 1000;
    internal const int DiagnosticLimit = 50;
    internal const int ManagedCasesPerWorker = 64;
    internal const int OriginalCasesPerWorker = 48;
    internal const string TimedOut = "Timed out at corpus row ";
    internal static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    internal static RuntimeModuleSelection[] ManagedSelection() =>
    [
        RuntimeModuleSelection.Managed(Module,[ErlangModule,Lists]),
        RuntimeModuleSelection.Managed(ErlangModule),
        RuntimeModuleSelection.Managed(Lists)
    ];
}
