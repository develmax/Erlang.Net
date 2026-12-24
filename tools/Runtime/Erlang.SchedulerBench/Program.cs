using Erlang;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var modes = Enum.GetValues<SchedulerStrategy>();
var normal = Term.A("normal");
var deadline = TimeSpan.FromSeconds(60);
int lanes = args.Length > 0 ? int.Parse(args[0]) : 4;
int rounds = args.Length > 1 ? int.Parse(args[1]) : 5;
int scale = args.Length > 2 ? int.Parse(args[2]) : 1;
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lanes);
ArgumentOutOfRangeException.ThrowIfNegative(rounds);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);

async Task Check(ProcessHandle process)
{
    var exit = await process.Completion.WaitAsync(deadline);
    if (!normal.Equals(exit))
        throw new InvalidOperationException($"Unexpected exit {exit}");
}

async Task<string> Verify(SchedulerStrategy mode, uint seed)
{
    await using var runtime = new ProcessRuntime(lanes, new ProcessRuntimeOptions
    {
        Scheduler = mode,
        SchedulerSeed = seed
    });
    if (runtime.Scheduler != mode || runtime.OnlineSchedulerCount !=
        (mode == SchedulerStrategy.DeterministicScheduler ? 1 : lanes))
        throw new InvalidOperationException("Wrong strategy or worker count");

    var trace = new ConcurrentQueue<int>();
    var root = runtime.Spawn(async parent =>
    {
        var children = Enumerable.Range(1, 12).Select(id => runtime.Spawn(async child =>
        {
            trace.Enqueue(id);
            for (int j = 0; j < 4100; j++)
                await child.ReduceAsync();
            trace.Enqueue(-id);

            return Nil.Value;
        })).ToArray();
        await Task.WhenAll(children.Select(Check));
        var watched = runtime.SpawnMonitor(parent, async child =>
        {
            await child.ReceiveAsync<Term>(t => t);

            return Nil.Value;
        });
        runtime.Exit(parent, watched.Process.Pid, Term.A("kill"));
        var reason = await watched.Process.Completion.WaitAsync(deadline);
        var down = await parent.ReceiveAsync<TupleTerm>(t => t as TupleTerm, deadline);
        if (!Term.A("killed").Equals(reason) || down == null ||
            !down.Equals(Term.Tuple(
                Term.A("DOWN"),
                watched.Reference,
                Term.A("process"),
                watched.Process.Pid,
                reason
            )))
            throw new InvalidOperationException("Invalid monitor notification");

        runtime.Send(parent.Self, Term.I(1));
        runtime.Send(parent.Self, Term.I(2));
        var selected = await parent.ReceiveAsync<Term>(t => t.Equals(Term.I(2)) ? t : null);
        var remaining = await parent.ReceiveAsync<Term>(t => t);
        var empty = await parent.ReceiveAsync<Term>(t => t, TimeSpan.Zero);
        if (!Term.I(2).Equals(selected) || !Term.I(1).Equals(remaining) || empty != null)
            throw new InvalidOperationException("Selective receive failed");

        return Nil.Value;
    });
    await Check(root);
    if (trace.Count != 24 || (runtime.OnlineSchedulerCount == 1 && trace.Take(12).Any(x => x < 0)))
        throw new InvalidOperationException("Reduction fairness failed");

    return string.Join(",", trace);
}

foreach (var mode in modes)
{
    var first = await Verify(mode, 0);
    if (mode == SchedulerStrategy.DeterministicScheduler)
    {
        var seeded = await Verify(mode, 1);
        var fifoReplay = await Verify(mode, 0);
        var seedReplay = await Verify(mode, 1);
        if (first == seeded || first != fifoReplay || seeded != seedReplay)
            throw new InvalidOperationException($"Schedule was not reproducible. FIFO {first} / {fifoReplay}. Seed 1 {seeded} / {seedReplay}");
    }
    Console.Error.WriteLine($"PASS {mode}");
}
await SchedulerSwitchChecks.Run(lanes).WaitAsync(deadline);
Console.Error.WriteLine("PASS live scheduler switches");
if (rounds == 0)
    return;

async Task<int> Work(ProcessRuntime runtime, string name, long[]? latencies = null)
{
    int count = checked(scale * (name == "spawn" ? 500 : 16));
    int iterations = name switch
    {
        "spawn" => 1,
        "reduce" => 50000,
        "ping" => 200,
        _ => 500
    };
    var requests = new List<Task>();
    for (int i = 0; i < count; i++)
    {
        int offset = i * iterations;
        var worker = runtime.Spawn(async context =>
        {
            if (name == "reduce")
            {
                for (int n = 0; n < iterations; n++)
                    await context.ReduceAsync();
            }
            if (name == "select")
            {
                var skip = Term.I(0);
                var take = Term.I(1);
                runtime.Send(context.Self, skip);
                for (int n = 0; n < iterations; n++)
                {
                    runtime.Send(context.Self, take);
                    var found = await context.ReceiveAsync<Term>(t => take.Equals(t) ? t : null);
                    if (!take.Equals(found))
                        throw new InvalidOperationException("Lost match");
                }
                if (!skip.Equals(await context.ReceiveAsync<Term>(t => t)))
                    throw new InvalidOperationException("Lost skipped message");
            }
            if (name == "ping")
            {
                var peer = runtime.Spawn(async receiver =>
                {
                    for (int n = 0; n < iterations; n++)
                    {
                        var message = await receiver.ReceiveAsync<Term>(t => t);
                        runtime.Send(context.Self, message!);
                    }

                    return Nil.Value;
                });
                for (int n = 0; n < iterations; n++)
                {
                    var message = Term.I(n);
                    long sent = Stopwatch.GetTimestamp();
                    runtime.Send(peer.Pid, message);
                    if (!message.Equals(await context.ReceiveAsync<Term>(t => t)))
                        throw new InvalidOperationException("Wrong echo");
                    if (latencies != null)
                        latencies[offset + n] = Stopwatch.GetTimestamp() - sent;
                }
                await Check(peer);
            }

            return Nil.Value;
        });
        requests.Add(Check(worker));
    }
    await Task.WhenAll(requests);

    return checked(count * iterations);
}

Console.WriteLine("workload,mode,workers,round,operations,ms,ops_per_sec,bytes_per_op,cpu_ms,gc0,gc1,gc2,ping_p95_us");
Console.Error.WriteLine($"{Environment.OSVersion}, CLR {Environment.Version}, {Environment.ProcessorCount} logical processors");
using var process = Process.GetCurrentProcess();
foreach (string workload in new[] { "spawn", "reduce", "select", "ping" })
{
    var samples = modes.ToDictionary(mode => mode, _ => new List<double>());
    for (int round = 0; round < rounds; round++)
    {
        for (int i = 0; i < modes.Length; i++)
        {
            var mode = modes[(round + i) % modes.Length];
            await using var runtime = new ProcessRuntime(lanes, new ProcessRuntimeOptions { Scheduler = mode });
            int warmupOps = await Work(runtime, workload);
            var latencies = workload == "ping" ? new long[warmupOps] : null;
            int g0 = GC.CollectionCount(0);
            int g1 = GC.CollectionCount(1);
            int g2 = GC.CollectionCount(2);
            var cpu = process.TotalProcessorTime;
            long startBytes = GC.GetTotalAllocatedBytes(true);
            long start = Stopwatch.GetTimestamp();
            int ops = await Work(runtime, workload, latencies);
            var elapsed = Stopwatch.GetElapsedTime(start);
            long bytes = GC.GetTotalAllocatedBytes(true) - startBytes;
            double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
            int gen0 = GC.CollectionCount(0) - g0;
            int gen1 = GC.CollectionCount(1) - g1;
            int gen2 = GC.CollectionCount(2) - g2;
            string p95 = "";
            if (latencies != null)
            {
                Array.Sort(latencies);
                p95 = (latencies[(int)Math.Ceiling(ops * 0.95) - 1] * 1e6 / Stopwatch.Frequency).ToString("F2");
            }
            samples[mode].Add(ops / elapsed.TotalSeconds);
            Console.WriteLine($"{workload},{mode},{runtime.OnlineSchedulerCount},{round + 1},{ops}," +
                $"{elapsed.TotalMilliseconds:F4},{ops / elapsed.TotalSeconds:F2},{(double)bytes / ops:F3},{cpuMs:F2}," +
                $"{gen0},{gen1},{gen2},{p95}");
        }
    }
    double baseline = 0;
    foreach (var mode in modes)
    {
        var values = samples[mode];
        values.Sort();
        double median = (values[(rounds - 1) / 2] + values[rounds / 2]) / 2;
        if (mode == SchedulerStrategy.CompatibleScheduler)
            baseline = median;
        Console.Error.WriteLine($"{workload,-8} {mode,-24} {median,12:F0} ops/s {median / baseline:F2}x");
    }
}
