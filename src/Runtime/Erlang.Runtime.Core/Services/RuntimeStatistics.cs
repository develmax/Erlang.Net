using System.Diagnostics;
using System.Numerics;

namespace Erlang;

internal sealed partial class RuntimeStatistics
{
    internal RuntimeUserCpuAccounting UserCpu { get; } = new();
    internal RuntimeMicrostateAccounting Microstates { get; } = new();
    private readonly RuntimeReductionStatistics reductions = new();
    private readonly object gate = new();
    private readonly long started = Stopwatch.GetTimestamp();
    private BigInteger previousWallClock;
    private BigInteger previousUserCpu;

    internal void CommitProcessReductions(long count, bool dirty) => reductions.Commit(count, dirty);

    internal void CommitNormalReductions(ref long pending) => reductions.CommitNormal(ref pending);

    public Term Sample(string key)
    {
        if (key is RuntimeStatisticsNames.Reductions or RuntimeStatisticsNames.ExactReductions)
            return reductions.Sample(key);

        lock (gate)
        {
            if (key == RuntimeStatisticsNames.GarbageCollection) return SampleManagedGarbage457();
            BigInteger total;
            BigInteger previous;
            if (key == RuntimeStatisticsNames.WallClock)
            {
                total = new BigInteger(Stopwatch.GetTimestamp() - started) * RuntimeStatisticsParameters.WallMillisecondsPerSecond / Stopwatch.Frequency;
                previous = previousWallClock;
                previousWallClock = total;
            }
            else
            {
                total = UserCpu.SampleMilliseconds();
                previous = previousUserCpu;
                previousUserCpu = total;
            }

            return Term.Tuple(new Integer(total), new Integer(total - previous));
        }
    }
}
