namespace Erlang.Tests;

internal static class SchedulerManagedTestNames
{
    private const string Prefix = "runtime/scheduler-managed/";
    internal const string Startup = Prefix + "explicit-lists-selection-and-provider";
    internal const string Samples = Prefix + "sample-tags-and-owner-retirement";
    internal const string Seconds = Prefix + "receive-timeout-mail-and-subscription";
    internal const string Totals = Prefix + "weighting-io-and-cross-samples";
    internal const string Numbers = Prefix + "zero-negative-large-and-mismatched-rows";
    internal const string Errors = Prefix + "function-clauses-zip-tails-and-badarith";
    internal const string Failure = "Scheduler library contract failed";
    internal const string Application = "runtime_tools";
    internal const string Name = "scheduler";
    internal const string File = "scheduler.erl";
    internal const string Sample = "sample";
    internal const string GetSample = "get_sample";
    internal const string SampleAll = "sample_all";
    internal const string GetSampleAll = "get_sample_all";
    internal const string Utilization = "utilization";
    internal const string Normal = "normal";
    internal const string Cpu = "cpu";
    internal const string Io = "io";
    internal const string Total = "total";
    internal const string Weighted = "weighted";
    internal const string BadGenerators = "bad_generators";
    internal const string SafeDivide = "safe_div";
    internal const string Percent = "percent";
    internal const string Percent100 = "100.0%";
    internal const string Percent75 = "75.0%";
    internal const string Percent50 = "50.0%";
    internal const string Percent0 = "0.0%";
    internal const string PercentNegative0 = "-0.0%";
    internal const string Marker = "pending_mail";
    internal const string Invalid = "invalid_scheduler";
    internal const string Zip = "-utilization/2-zlc$^0/2-0-";
    internal const int BadTimeout = 4_294_968;
    internal const int LargePower = 120;
    internal const int NoFloat = 2000;
    internal const int MinimumWaitMilliseconds = 990;
    internal static readonly (string Name, int Arity)[] Exports =
    [
        (Sample, 0), (GetSample, 0), (SampleAll, 0), (GetSampleAll, 0),
        (Utilization, 1), (Utilization, 2)
    ];
}
