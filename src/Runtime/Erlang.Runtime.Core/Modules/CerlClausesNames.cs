namespace Erlang;

internal static class CerlClausesNames
{
    internal const string Module = "cerl_clauses";
    internal static readonly string[] Dependencies = [CerlNames.Module, ErlangModuleNames.Module, ListModuleNames.Module];
    internal const string IsCatchall = "is_catchall";
    internal const string AnyCatchall = "any_catchall";
    internal const string EvalGuard = "eval_guard";
    internal const string Match = "match";
    internal const string MatchList = "match_list";
    internal const string Reduce = "reduce";
    internal const string AllVars = "all_vars";
    internal const string MatchData = "match_1";
    internal const string Impossible = "none";
    internal const string UnknownGuard = "none";
    internal const string Unknown = "any";
    internal const string GuardValue = "value";
    internal const string UnknownData = "-match_1/3-lc$^0/1-0-";
    internal const string UnknownList = "-match_list/2-lc$^0/1-0-";
}
