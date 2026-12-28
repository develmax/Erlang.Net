using System.Numerics;

namespace Erlang;

// OTP-29.2.1 erl_process.c:12103-12138 reads normal and dirty process
// queues for reductions, and normal process queues for exact_reductions.
internal sealed class RuntimeReductionStatistics
{
    private readonly object gate = new();
    private BigInteger normalCompleted;
    private BigInteger dirtyCompleted;
    private BigInteger previousApproximate;
    private BigInteger previousExact;

    internal void CommitNormal(ref long pending)
    {
        // The normal scheduler and a concurrent exit can both publish the
        // terminating turn. Drain and account under one lock so neither can
        // expose completion while the other's charge is still unpublished.
        lock (gate)
        {
            long count = Interlocked.Exchange(ref pending, 0);
            if (count != 0)
                normalCompleted += count;
        }
    }

    internal void Commit(long count, bool dirty)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
            return;
        lock (gate)
        {
            if (dirty)
                dirtyCompleted += count;
            else
                normalCompleted += count;
        }
    }

    internal Term Sample(string key)
    {
        BigInteger total, previous;
        lock (gate)
        {
            if (key == RuntimeStatisticsNames.Reductions)
            {
                total = normalCompleted + dirtyCompleted;
                previous = previousApproximate;
                previousApproximate = total;
            }
            else if (key == RuntimeStatisticsNames.ExactReductions)
            {
                total = normalCompleted;
                previous = previousExact;
                previousExact = total;
            }
            else
            {
                throw new ArgumentException(nameof(key));
            }
        }

        return Term.Tuple(new Integer(total), new Integer(total - previous));
    }
}
