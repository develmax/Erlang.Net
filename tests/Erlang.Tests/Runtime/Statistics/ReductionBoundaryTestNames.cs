namespace Erlang.Tests;

internal static class ReductionBoundaryTestNames
{
    private const string Prefix = "runtime/statistics-reduction-boundary/";
    internal const string Self = Prefix + "self-and-schedule-out";
    internal const string Other = Prefix + "exact-waits-for-another-normal-worker";
    internal const string Dirty = Prefix + "dirty-charges-only-in-approximate";
    internal const string Readers = Prefix + "competing-samplers-and-retired-actors";
    internal const string Budget = Prefix + "context-reds-capped-publication";
    internal const string Failure = "Process reduction boundary failed";
    internal const string Probe = "stat_reductions";
    internal const string Charge = "charge";
    internal const int Lanes = 2;
    internal const int Left = 1;
    internal const int Right = 2;
    internal const int First = 37;
    internal const int Second = 53;
    internal const int Iterations = 16;
    internal const int PreviousBudget = 2000;
    internal const int ContextReds = 4000;
}
