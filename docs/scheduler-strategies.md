# Choosing and switching Erlang.NET schedulers

Start with `CompatibleScheduler` for a service. Try `OptimizedScheduler` when many independent actors become runnable together and a benchmark shows a benefit. Use `DeterministicScheduler` to test how a controlled ordering of new actors affects the result.

**Switch a running runtime when the workload changes phase and keeping its live processes matters.** If the same policy fits the entire job, configure it once. A switch affects every normal actor in that `ProcessRuntime`, including unrelated tenants and OTP services sharing it.

## Choose by workload

| Situation | Starting policy | What to check before changing |
| --- | --- | --- |
| HTTP requests handled by long-lived actors, queues, chat sessions | Compatible | Measure tail latency, oldest queued request and timeouts under a representative mix. |
| One coordinator creates thousands of independent workers for an import | Optimized as a candidate | Compare completed jobs per second and the latency of any foreground traffic sharing the runtime. |
| One hot actor serializes database writes | Compatible | Measure database waits and the actor's mailbox. A different placement policy cannot execute two turns of the same actor concurrently. |
| Most work waits for HTTP, disk or a dirty native worker | Compatible | Check upstream latency and dirty worker saturation first. These policies govern normal actors. |
| An intermittent test depends on the order in which siblings start | Deterministic from startup | Fix the inputs and seed, record the order, and repeat with several seeds. Retest under both parallel policies. |
| A failure requires true simultaneous execution on multiple cores | Compatible and Optimized | Preserve parallelism. Serial execution can hide the failure. |
| A latency-sensitive service and a recurring bulk job have incompatible goals | Separate their runtimes if the application permits it | A global switch cannot isolate one batch. Compare the cost of isolation with the effect on live traffic. |

### What each policy changes

**Compatible** is the default. An unbound child starts on the current runtime's active parent lane when possible. Host spawns fall back to lane 1. Idle lanes can steal unbound work. This is the baseline for priority queues, cooperative reductions and signal handling. The name does not certify complete BEAM parity.

**Optimized** places new unbound actors round-robin across online lanes, skips empty steal sources and reuses the queue enumeration order. Both parallel policies already support work stealing. Explicit lane bindings and multi-scheduling blocks take precedence. No OS thread pinning is enabled. Switch **before** spawning a burst. Changing policy halfway through a batch does not rebalance every existing actor. With one online lane there is no placement advantage.

**Deterministic** keeps one normal lane online. It preserves the shared priority and reduction rules. Seed zero keeps the ordinary admission order for fresh peers. A nonzero seed can insert a newly ready normal guest immediately before another fresh normal guest at the queue tail. It does not randomize every continuation. Different seeds can produce identical traces. Timers, network input, external task completions, native workers and wall-clock time remain independent sources of variation.

All three share the same execution engine, OTP modules, process identities, links, monitors and mailboxes. The compiler and C# preprocessor need no special mode. Switching preserves queued messages and local state. Which sender reaches a recipient first can still change.

## Run the examples

For complete projects with inputs and self-checks, open [Inventory, LogAnalysis, LastSeat and LiveImport](../examples/Schedulers). The snippets below also work independently.

Use a .NET 10 console project with implicit usings enabled. Reference the runtime bundle from this checkout so the managed OTP assemblies are available. From the repository root run the following commands once.

~~~powershell
dotnet new console -o artifacts/SchedulerGuide -f net10.0
dotnet add artifacts/SchedulerGuide reference src/Runtime/Erlang.Runtime/Erlang.Runtime.csproj
~~~

Each C# block replaces the entire `artifacts/SchedulerGuide/Program.cs`. Run it with `dotnet run --project artifacts/SchedulerGuide -c Release`.

### Example 1. Keep one policy for a service

A request handler with stable traffic needs no transition logic. This example chooses the default explicitly. For a dedicated batch host, change the option to `OptimizedScheduler` before the workers are created.

~~~csharp
using Erlang;

await using var runtime = new ProcessRuntime(4, new ProcessRuntimeOptions
{
    Scheduler = SchedulerStrategy.CompatibleScheduler
});
Console.WriteLine($"{runtime.Scheduler} {runtime.OnlineSchedulerCount}/{runtime.ActorDispatchCapacity}");
~~~

The initial output is `CompatibleScheduler 4/4`. The first number counts online normal lanes. The second is the configured capacity. Neither measures CPU utilization.

## When to switch live

| Transition | Useful trigger | When to stop or reverse it |
| --- | --- | --- |
| Compatible → Optimized | A measured benefit for a known fan-out phase, e.g. the nightly import starts | End of the batch, a latency budget breach or a growing backlog |
| Optimized → Compatible | Return to interactive requests or roll back a performance regression | Reconsider after a new controlled comparison |
| Compatible → Deterministic | An isolated integration test has completed setup and is about to spawn competing actors | After recording the controlled phase |
| Optimized → Deterministic | A parallel fixture build has finished and its actors have acknowledged readiness | After checking the order-dependent invariant |
| Deterministic → Compatible | Resume ordinary traffic in a test host with the same state | Confirm the previous online count and rerun the scenario from scratch under parallel scheduling |
| Deterministic → Optimized | Resume a previously measured bulk phase after a controlled check | Check worker throughput and tail latency again |

For a live incident, collect a trace and reproduce in an isolated runtime first. Switching a busy production node to one normal lane can inflate queues, delay timers observed by actors and change the symptoms. A live switch only affects future scheduling decisions. It cannot reconstruct a race that already occurred.

### Example 2. Enter a batch phase and restore the service

A long-lived coordinator holds a message while short-lived workers run. One host component owns all policy changes. The transition deadline is illustrative. Choose it from the pause your service can tolerate.

~~~csharp
using Erlang;

await using var runtime = new ProcessRuntime(4);
var coordinator = runtime.Spawn(async context =>
{
    var start = await context.ReceiveAsync<Term>(t => t.Equals(Term.I(2)) ? t : null);
    var saved = await context.ReceiveAsync<Term>(t => t);
    if (!Term.I(2).Equals(start) || !Term.I(1).Equals(saved))
        throw new InvalidOperationException("Unexpected mailbox contents");

    return Nil.Value;
});
runtime.Send(coordinator.Pid, Term.I(1));

async Task Change(SchedulerStrategy target)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    await runtime.SwitchSchedulerAsync(target, cancellationToken: timeout.Token);
    Console.WriteLine($"{runtime.Scheduler} on {runtime.OnlineSchedulerCount} lanes");
}

var previous = runtime.Scheduler;
await Change(SchedulerStrategy.OptimizedScheduler);
try
{
    var workers = Enumerable.Range(0, 32).Select(_ => runtime.Spawn(async context =>
    {
        for (int step = 0; step < 5000; step++)
            await context.ReduceAsync();

        return Nil.Value;
    })).ToArray();
    var exits = await Task.WhenAll(workers.Select(worker => worker.Completion));
    if (exits.Any(reason => !Term.A("normal").Equals(reason)))
        throw new InvalidOperationException("A worker failed");
}
finally
{
    await Change(previous);
}

runtime.Send(coordinator.Pid, Term.I(2));
var exit = await coordinator.Completion.WaitAsync(TimeSpan.FromSeconds(5));
if (!Term.A("normal").Equals(exit))
    throw new InvalidOperationException("Coordinator failed");
Console.WriteLine("Coordinator completed");
~~~

With four online lanes the program prints the following lines.

~~~text
OptimizedScheduler on 4 lanes
CompatibleScheduler on 4 lanes
Coordinator completed
~~~

The coordinator consumes message 2 first, then the saved message 1 at the original PID. The example starts in Compatible mode. Each transition gets its own cancellation source so a canceled batch cannot automatically cancel restoration. In a service, log both the batch failure and any restoration failure. Check the actual policy before reopening traffic. Restoring a deterministic policy by name cannot restore its previous pseudo-random sequence position.

### Example 3. Reproduce an order-sensitive test

Create the children from one scheduled parent. With one online lane the parent queues the entire group before yielding. Compare two independent runs with the same seed, then try another seed. Record the trace as well as the seed when reporting a failure.

~~~csharp
using Erlang;

static async Task<string> Trace(uint seed)
{
    await using var runtime = new ProcessRuntime(4, new ProcessRuntimeOptions
    {
        Scheduler = SchedulerStrategy.DeterministicScheduler,
        SchedulerSeed = seed
    });
    var order = new List<int>();
    var parent = runtime.Spawn(async context =>
    {
        var children = Enumerable.Range(1, 8).Select(id => runtime.Spawn(child =>
        {
            order.Add(id);

            return ValueTask.FromResult<Term>(Nil.Value);
        })).ToArray();
        var exits = await Task.WhenAll(children.Select(child => child.Completion));
        if (exits.Any(reason => !Term.A("normal").Equals(reason)))
            throw new InvalidOperationException("Child failed");

        return Nil.Value;
    });
    var exit = await parent.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    if (!Term.A("normal").Equals(exit) || order.Count != 8)
        throw new InvalidOperationException("Incomplete trace");

    return string.Join(",", order);
}

var first = await Trace(17);
var replay = await Trace(17);
if (first != replay)
    throw new InvalidOperationException("Unexpected ordering difference");
Console.WriteLine(first);
Console.WriteLine(await Trace(0));
~~~

Three local runs of this example produced the following traces for seeds 17 and 0 respectively. The assertion checks repeatability for the same input. The exact permutation can change with the implementation.

~~~text
1,2,4,5,3,6,7,8
1,2,3,4,5,6,7,8
~~~

The list has a single writer at a time only because all normal turns in this example share one lane. Use a thread-safe collection when testing parallel modes. To study a phase in an existing test host, first wait for explicit setup acknowledgments, then await `runtime.SwitchSchedulerAsync(SchedulerStrategy.DeterministicScheduler, seed: 17)` before spawning the group. Starting with a fresh runtime makes the initial conditions easier to reproduce.

## Operate a live switch safely

1. **Assign one owner.** Use a host coordinator or a dedicated control actor. The dispatcher serializes requests. It cannot tell that a later request came from an obsolete monitoring decision. Two independent callers can undo each other's changes.
2. **Choose a boundary.** Prefer the point between two batches or after a test fixture reports readiness. Pause new application input if the test requires a stable set of messages. A scheduler change does not drain mailboxes.
3. **Capture the current settings.** Record `Scheduler`, `OnlineSchedulerCount`, `ActorDispatchCapacity`, the requested seed and the reason for changing. Check for processes explicitly bound above lane 1 before entering deterministic mode.
4. **Await the request.** Use `await` from the host or an actor and pass a cancellation token to the switch itself. The dispatcher pauses new normal actor turns and waits for current turns to end. A synchronous callback can hold the transition open. Calling `.Wait()` or `.Result` inside the requesting actor can block the very turn that needs to end. A timeout on the caller's wait alone can leave a switch pending.
5. **Verify and observe.** Read back the mode and online count after completion. Log elapsed transition time, throughput, queue age, timeouts and p95/p99 latency. The returned task signals the policy commit. Actors may already be running under the new policy when the caller resumes.
6. **Restore deliberately.** On exit from deterministic mode, the dispatcher restores the saved online count. A runtime with capacity 8 and 3 online lanes goes from 3 to 1 and back to 3. A runtime created in deterministic mode restores its configured capacity on first exit. Repeating a deterministic request resets the seed, even when the policy name is unchanged. Repeating either parallel policy is a no-op.

### Failure handling

| Observation | Likely cause | Response |
| --- | --- | --- |
| `OperationCanceledException` | Cancellation won while waiting for a turn or for another switch | Check current state and the blocking callback. Keep the current policy or retry at the next boundary. Late cancellation cannot undo a committed switch. |
| `InvalidOperationException` when entering deterministic mode | A live actor is bound to lane 2 or higher | Ask the owning process to release its binding if safe. In Erlang, `erlang:process_flag(scheduler, 0)` affects the caller. Preserve the previous binding if it must be restored later. |
| `InvalidOperationException` during a topology change | An online count request or a native barrier is pending | Wait for the conflicting operation to finish. Use a bounded retry and a fresh deadline. |
| Erlang `badarg` while deterministic | A bind, spawn binding or online count requests a lane above 1 | Leave deterministic mode first if the scenario needs several lanes. |
| `ObjectDisposedException` | Shutdown has started | Stop issuing requests. Handle this before the more general `InvalidOperationException`. |
| `ArgumentOutOfRangeException` | Unknown strategy value | Validate configuration before sending another request. |

## Decide with measurements

Run the [comparison harness](../tools/Runtime/Erlang.SchedulerBench/README.md) with one requested lane and again with the production lane count. Keep the code, input size, power settings and machine load comparable. A deterministic run always has one online normal lane. Each benchmark sample starts a new runtime. These results measure steady workloads after warmup. They do **not** measure the cost of a live switch.

The [recorded six-round experiment](../tools/Runtime/Erlang.SchedulerBench/results/README.md) predates hot switching. With four requested lanes, median spawns per second rose from 6,874 to 8,243 under Optimized, while selective receives fell from 37,666 to 33,868. Echo throughput was similar at 16,699 versus 16,435 round trips per second. Memory pressure and overlapping ranges limit what can be inferred. These observations justify trying a batch experiment and retaining a rollback path.

### Worked decision for a mixed service

Suppose a nightly import shares a runtime with an API. Its **illustrative** latency budget is 50 ms at p99. The team measures 120 seconds per import under Compatible and 100 seconds under Optimized. In a representative rehearsal, the two transitions plus recovery cost 2 seconds. The expected saving is 18 seconds per batch. If the API stays within its budget, try switching at the next batch boundary and restore the old mode in `finally`. If p99 rises to 80 ms, restore the service policy even if the import finishes sooner.

Measure that cost by timing each awaited switch under load and tracking the time until the oldest queued request returns to its baseline age. Compare complete batches with and without switching. Include the pause, recovery and any retries once in the total. If the difference falls within run-to-run variation, keep one policy.

Avoid switching per message, on a single CPU spike or every time the queue crosses a threshold. If automation is necessary, require repeated observations, use different entry and exit criteria, and allow a settling period after each change. Set these values from the service's latency budget and measured recovery time. Keep deterministic mode an explicit test or diagnostic decision.

## Implementation and verification

- [Public API and runtime construction](../src/Runtime/Erlang.Runtime.Core/Processes/Context/ProcessRuntime.cs)
- [Transition, cancellation and restoration](../src/Runtime/Erlang.Runtime.Core/Scheduling/RuntimeActorDispatcher.Strategy.cs)
- [Actor placement, priority queues and stealing](../src/Runtime/Erlang.Runtime.Core/Scheduling/RuntimeActorDispatcher.cs)
- [Executable live transition checks](../tools/Runtime/Erlang.SchedulerBench/SchedulerSwitchChecks.cs)
