# Scheduler examples

These four .NET 10 console projects run against the runtime in this checkout. Open `Erlang.Net.slnx` and choose a startup project under **examples / Schedulers**, or run the commands below from the repository root. Each project checks its result and exits with a nonzero status on failure.

| Project | Question | Observable result |
| --- | --- | --- |
| [Inventory](Inventory/Program.cs) | How can a single actor protect stock? | A rejected order leaves stock unchanged. |
| [LogAnalysis](LogAnalysis/Program.cs) | How can independent workers split a batch? | Four input shards produce one verified HTTP error count. |
| [LastSeat](LastSeat/Program.cs) | Can the same contenders arrive in a different order? | Two fresh runs with the same seed agree on a winner and waitlist. |
| [LiveImport](LiveImport/Program.cs) | Can a ledger stay alive across a policy change? | Its PID survives and the closing balance is 1540. |

## 1. Accept reservations on the default scheduler

~~~powershell
dotnet run --project examples/Schedulers/Inventory -c Release
dotnet run --project examples/Schedulers/Inventory -c Release -- 6 6 1
~~~

1. Start one warehouse actor with ten units. It owns the stock counter.
2. Send each quantity as an Erlang integer to the same PID. A final stop atom ends the loop.
3. Check the decisions. The default requests are 3, 8, 4 and 3. The second request is declined and the stock reaches zero. The custom sequence leaves three units.

Compatible is a useful baseline here. Adding workers cannot parallelize a single owner's turns. Partition by warehouse if different locations can reserve independently.

## 2. Count HTTP failures across log shards

~~~powershell
dotnet run --project examples/Schedulers/LogAnalysis -c Release
dotnet run --project examples/Schedulers/LogAnalysis -c Release -- examples/Schedulers/LogAnalysis/Logs/node-1.log
~~~

1. The host reads the [small fixture files](LogAnalysis/Logs) or the supplied paths. Use one request per line with a numeric HTTP status followed by a space, for example `503 GET /orders/1`.
2. Optimized distributes unbound workers across the online lanes. Each worker counts 500–599 responses, charges reductions and writes only its own result slot.
3. Wait for every worker and sum the results. Expect 5 failures in 12 requests, or 1 in 3 for the first shard.

The example loads the files in memory and uses one worker per file. For larger datasets, bound the batch size and stream input. The fixtures demonstrate placement and aggregation. Use the [benchmark harness](../../tools/Runtime/Erlang.SchedulerBench/README.md) for timing.

## 3. Replay the race for the last seat

~~~powershell
dotnet run --project examples/Schedulers/LastSeat -c Release -- 0
dotnet run --project examples/Schedulers/LastSeat -c Release -- 1
~~~

1. A single scheduled parent creates all eight contenders before yielding. The contenders send their IDs to the booking owner.
2. The first arrival wins. The remaining IDs form the waitlist. All eight IDs must occur exactly once.
3. Run the same scenario in a fresh runtime with the same seed and compare the entire arrival order. Try a different seed to explore another order.

Seed zero uses ordinary admission order here. A nonzero seed can vary the order of newly admitted peers. External I/O and timers are outside this replay model.

## 4. Switch a running ledger into batch mode and back

~~~powershell
dotnet run --project examples/Schedulers/LiveImport -c Release
~~~

1. Wait until the ledger has captured its PID and opened with 1000 units.
2. Switch the live runtime to Optimized **before** creating four invoice workers. They send 120, 75, 300 and 45 to the ledger.
3. Await producer completion and restore the previous policy in `finally`. Both transitions have independent timeouts.
4. Send the close command to the original PID. The ledger validates its identity and balance before exiting normally.

Expected output on the four-lane configuration follows.

~~~text
OptimizedScheduler | online 4
CompatibleScheduler | online 4
Same ledger | closing balance 1540
~~~

The transition is runtime-wide. A real service should measure the impact on foreground requests before enabling it. The ledger is in memory and assumes one local delivery per invoice. Persistence and idempotent retries are outside this example.

See the [scheduler guide](../../docs/scheduler-strategies.md) for all six transitions, cancellation, binding conflicts and rollback. Run `dotnet run --project tools/Runtime/Erlang.SchedulerBench -c Release -- 4 0` to exercise the shared semantic and live-switch checks without timing rounds.
