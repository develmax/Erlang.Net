namespace Erlang.Tests;

internal static class ProcessReductionSnapshotNames
{
    private const string Prefix = "runtime/statistics-reduction-snapshot/";
    internal const string Held = Prefix + "held-actor-and-duplicate-keys";
    internal const string Both = Prefix + "reciprocal-active-turns";
    internal const string Continuous = Prefix + "continuous-cooperative-work";
    internal const string Death = Prefix + "target-termination";
    internal const string Failure = "Remote process reduction snapshot failed";
    internal const int Left = 1;
    internal const int Right = 2;
    internal const int Lanes = 2;
    internal const int Initial = 11;
    internal const int Additional = 17;
    internal const int Cycles = 12;
}
