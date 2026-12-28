using Erlang;

internal static class SofsCheckNames
{
    internal const string Usage = "Expected <capture.etf> Managed, <capture.etf> Beam <stdlib-beam-directory> or <suite.etf> Suite.";
    internal const string Suite = "Suite";
    internal const string SuiteModule = "sofs_SUITE";
    internal const string SuiteTimeout = "Timed out in OTP suite case ";
    internal const string SuiteFailed = "Could not publish the tagged OTP suite.";
    internal const string UnsupportedCorpus = "The capture or selected export ownership does not match OTP.";
    internal const string UnknownCallback = "Unrecognized corpus callback.";
    internal const string TableLeak = "ETS tables remained after graph replay.";
    internal const string BeamExtension = ".beam";
    internal const string SystemFlag = "system_flag";
    internal const string TraceDepthFlag = "backtrace_depth";
    internal const int TraceDepth = 32;
    internal const int SuiteCases = 59;
    internal const string Module = "sofs";
    internal const string Digraph = "digraph";
    internal const string Ets = "ets";
    internal const string Queue = "queue";
    internal const string Lists = "lists";
    internal const string ErlangModule = "erlang";
    internal const string Metadata = "module_info";
    internal const string Function = "function";
    internal const string Event = "callback";
    internal const string External = "external";
    internal const string Binary = "binary";
    internal const string Identity = "identity";
    internal const string Keep = "keep";
    internal const string Drop = "drop";
    internal const string Invalid = "invalid";
    internal const string Unexpected = "unexpected";
    internal const string Fail = "fail";
    internal const string Late = "late";
    internal const string Fourth = "fourth";
    internal const string Split = "split";
    internal const string Singleton = "singleton";
    internal const string First = "first";
    internal const string Second = "second";
    internal const string Duplicate = "duplicate";
    internal const string ReversePair = "reverse_pair";
    internal const string TypeError = "type_error";
    internal const string Constant = "constant";
    internal const string Marker = "marker";
    internal const string Value = "value";
    internal const string ExceptionTag = "exception";
    internal const string True = "true";
    internal const string False = "false";
    internal const string AtomType = "atom";
    internal const string ResultConstant = "const";
    internal const string Alpha = "alpha";
    internal const string Beta = "beta";
    internal const string Element = "element";
    internal const string Set = "set";
    internal const string FromTerm = "from_term";
    internal const string ToExternal = "to_external";
    internal const string FromExternal = "from_external";
    internal const string ToGraph = "family_to_digraph";
    internal const string FromGraph = "digraph_to_family";
    internal const string Graph = "graph";
    internal const string All = "all";
    internal const string New = "new";
    internal const string Delete = "delete";
    internal const string AddVertex = "add_vertex";
    internal const string AddEdge = "add_edge";
    internal const string Vertices = "vertices";
    internal const string Edges = "edges";
    internal const string Edge = "edge";
    internal const string OutNeighbours = "out_neighbours";
    internal const string Info = "info";
    internal const string Memory = "memory";
    internal const int DiagnosticLength = 720;
    internal const int DiagnosticLimit = 32;
    internal const int ManagedCasesPerWorker = 16;
    internal const int OriginalCasesPerWorker = 12;
    internal const string TimedOut = "Timed out at corpus row ";
    internal static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    internal static RuntimeModuleSelection[] ManagedSelection() =>
    [
        RuntimeModuleSelection.Managed(Module,[Digraph]),
        RuntimeModuleSelection.Managed(Digraph,[ErlangModule,Ets,Lists,Queue]),
        RuntimeModuleSelection.Managed(ErlangModule),
        RuntimeModuleSelection.Managed(Ets),
        RuntimeModuleSelection.Managed(Lists),
        RuntimeModuleSelection.Managed(Queue)
    ];
}
