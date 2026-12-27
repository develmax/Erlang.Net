using Erlang;

internal static class CoreCheckNames
{
    internal const string Usage = "Expected <capture.etf> Managed, <capture.etf> Beam <stdlib-beam-directory> <compiler-beam-directory> or <suite.etf> Suite.";
    internal const string Suite = "Suite";
    internal const string CompileSuite = "compile_SUITE";
    internal const string Trees = "cerl_trees";
    internal const string Clauses = "cerl_clauses";
    internal const string FoldHelper = "core_fold_fixture";
    internal const int FoldCases = 14;
    internal const string SuiteTimeout = "Timed out in OTP suite case ";
    internal const string SuiteFailed = "Could not publish the tagged OTP suite.";
    internal const string UnsupportedImport = "Unresolved original import ";
    internal const string UnsupportedCorpus = "The capture or selected export ownership does not match OTP.";
    internal const string BeamExtension = ".beam";
    internal const string SystemFlag = "system_flag";
    internal const string TraceDepthFlag = "backtrace_depth";
    internal const int TraceDepth = 32;
    internal const int SuiteCases = 4;
    internal const string Cerl = "cerl";
    internal const string Ordsets = "ordsets";
    internal const string FunctionMarker = "function";
    internal const string Callback = "callback";
    internal const string Identity = "identity";
    internal const string Rename = "rename";
    internal const string Replace = "replace";
    internal const string Count = "count";
    internal const string Collect = "collect";
    internal const string Pre = "pre";
    internal const string Post = "post";
    internal const string PreSkip = "pre_skip";
    internal const string PreReplace = "pre_replace";
    internal const string BadResult = "bad_result";
    internal const string Throw = "throw";
    internal const string Abort = "abort";
    internal const string Marker = "marker";
    internal const string Bad = "bad";
    internal const string Skip = "skip";
    internal const string IsVar = "is_c_var";
    internal const string IsInt = "is_c_int";
    internal const string SetAnn = "set_ann";
    internal const string Renamed = "renamed";
    internal const string CVar = "c_var";
    internal const string Lists = "lists";
    internal const string Maps = "maps";
    internal const string IoLib = "io_lib";
    internal const string Internal = "erts_internal";
    internal const string ErlangModule = "erlang";
    internal const string Metadata = "module_info";
    internal const string Value = "value";
    internal const string ExceptionTag = "exception";
    internal const int DiagnosticLength = 1000;
    internal const int DiagnosticLimit = 150;
    internal const int ManagedCasesPerWorker = 64;
    internal const int OriginalCasesPerWorker = 48;
    internal const string TimedOut = "Timed out at corpus row ";
    internal static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    internal static RuntimeModuleSelection[] ManagedSelection(string module) =>
    [
        RuntimeModuleSelection.Managed(module,module == Trees ? [Cerl,ErlangModule,Lists,Ordsets] : [Cerl,ErlangModule,Lists]),
        RuntimeModuleSelection.Managed(Cerl,[ErlangModule,Lists]),
        .. module == Trees ? new[] { RuntimeModuleSelection.Managed(Ordsets) } : Array.Empty<RuntimeModuleSelection>(),
        RuntimeModuleSelection.Managed(ErlangModule),
        RuntimeModuleSelection.Managed(Lists)
    ];
}
