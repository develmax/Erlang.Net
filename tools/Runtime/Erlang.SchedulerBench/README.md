# Comparing Erlang.NET schedulers

See [how to choose a strategy and when to switch](../../../docs/scheduler-strategies.md) and [the local comparison and CSV files](results/README.md).

Choose a policy at startup or switch a live runtime between process turns. The default preserves the existing dispatcher. The same module code, actor tasks, reductions, mailboxes, signals, dirty workers and OTP libraries are used throughout.

```csharp
await using var runtime = new ProcessRuntime(4, new ProcessRuntimeOptions
{
    Scheduler = SchedulerStrategy.DeterministicScheduler,
    SchedulerSeed = 1
});
```

* CompatibleScheduler keeps local placement, priority queues, cooperative reduction boundaries and work stealing.
* OptimizedScheduler spreads unbound spawns across online lanes, skips empty steal sources and caches the steal queue order. Binding and multi-scheduling blocks take precedence. Neither policy pins OS threads.
* DeterministicScheduler keeps one normal scheduler online. Zero seed keeps FIFO for fresh equal-priority work. A nonzero seed uses xorshift32 to vary the order of adjacent newly admitted normal actors. Spawn siblings from one scheduled parent for a controlled admission sequence. Bindings above 1 are invalid in this mode. External arrivals, wall-clock timers, dirty/native completions and CLR task races are not virtualized. This is not general record/replay.

## Switch without restarting

```csharp
await using var runtime = new ProcessRuntime(4);
var receiver = runtime.Spawn(async context =>
{
    await context.ReceiveAsync<Term>(message => message);

    return Nil.Value;
});

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await runtime.SwitchSchedulerAsync(SchedulerStrategy.OptimizedScheduler, cancellationToken: timeout.Token);
await runtime.SwitchSchedulerAsync(SchedulerStrategy.DeterministicScheduler, seed: 17, cancellationToken: timeout.Token);
runtime.Send(receiver.Pid, Term.I(42));
await runtime.SwitchSchedulerAsync(SchedulerStrategy.CompatibleScheduler, cancellationToken: timeout.Token);
await receiver.Completion;
```

Use `await` from the host or an actor. Blocking the caller inside a normal actor prevents its turn from ending. The dispatcher serializes requests, pauses new normal actor turns, drains in-flight turns, then changes policy under its queue lock. Existing PIDs, mailboxes, process state and OTP registrations remain live. A long synchronous callback can delay the transition. Cancellation before commitment releases the pause. An active native barrier, an online count transition or a binding above lane 1 when entering deterministic mode can cause an `InvalidOperationException` with the old policy intact. Retry after the conflict clears.

`Scheduler` reads the committed policy. `ActorDispatchCapacity` stays fixed, while `OnlineSchedulerCount` reports online normal lanes. The runtime restores the previous online count after deterministic mode, including when started in deterministic mode. Calling deterministic again resets its seed. Timers, dirty work and external events continue. Switching does not rewind prior actor or mailbox history.

Run with zero measured rounds to exercise all six directed transitions, queued messages, actor-initiated changes, competing requests, cancellation and restoration. Use at least two workers to include binding checks.

## Run from the checkout root with the repository SDK

```powershell
$project = 'tools/Runtime/Erlang.SchedulerBench'
dotnet build $project -c Release
dotnet run --no-build --project $project -c Release -- 4 0
dotnet run --no-build --project $project -c Release -- 1 6 1 > single.csv
dotnet run --no-build --project $project -c Release -- 4 6 1 > multi.csv
```

Arguments are requested normal workers, measured rounds and workload multiplier. Zero rounds runs only the shared checks. Use multiples of three to balance execution order. Each sample gets a fresh runtime and one untimed warmup batch. Startup, disposal, percentile sorting and reporting are outside the measured interval. Runtime background activity is included. Run on an idle machine with the same power settings. Repeat for different worker counts. All modes run serially, rotating first position each round.

Standard error shows median throughput and ratio to CompatibleScheduler. CSV contains raw samples, actual normal workers, wall time, process CPU time, managed allocated bytes per operation, GC counts and per-batch ping round-trip p95 in microseconds. The one-worker run compares equal parallelism. The multi-worker run measures scaling, with deterministic still at one worker.

| Workload | One operation | Base batch |
| --- | --- | --- |
| spawn | Spawn through normal exit | 500 processes |
| reduce | Cooperative reduction checkpoint | 16 actors × 50,000 |
| select | Self-send and match past one skipped message | 16 actors × 500 |
| ping | Send and await validated echo from another actor | 16 pairs × 200 |

These are end-to-end host API workloads including worker creation. Compare within a row. Throughput is higher-is-better, latency and allocation lower-is-better. Use the median of the per-batch p95 values for a typical batch, not as a pooled percentile. The shared checks exercise reduction turns, selective receive, zero timeout, exit signals, monitor notification, termination and seed replay under controlled admissions. Full OTP parity, distributed workloads and unconstrained replay remain separate validation work.
