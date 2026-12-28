# Part 2741 - External kill with queued shared binaries

## Reproduction

Run at the checkout root on Windows x64 with a Release test directory, .NET 10 host and OTP 29.2.1 escript. The worker count must be even. Each invocation exercises both queue modes on four schedulers.

```powershell
py -3 docs/validation/part-2741/run.py $release $dotnet 256 32 $escript
py -3 docs/validation/part-2741/run.py $release $dotnet 16 512 $escript
```

[Kill.cs](Kill.cs) and [kill.escript](kill.escript) set trap_exit, configure message_queue_data and install two independent monitors per worker. Each worker selectively consumes a trailing marker, forces a collection, verifies its unread depth and waits for an unmatched message. The sender kills the workers in two groups and checks the 64 KiB binary after partial and complete termination. Both engines validate the killed reason, PID and reference of every DOWN, reject duplicate notifications and check that demonitor with info reports an inactive monitor. The runner compares summary rows after these assertions. It does not require a particular notification ordering.

## Observations

[Raw managed output](results.txt) on runtime ff8a8e965 matched the four OTP summaries.

| Queue mode | Workers | Unread per worker | DOWN | Native references before kill / halfway / after |
|---|---:|---:|---:|---|
| on_heap | 256 | 32 | 512 | 16,385 / 8,193 / 1 |
| off_heap | 256 | 32 | 512 | 16,386 / 8,193 / 1 |
| on_heap | 16 | 512 | 32 | 16,386 / 8,193 / 1 |
| off_heap | 16 | 512 | 32 | 16,386 / 8,193 / 1 |

Each case starts with one native reference owned by the sender. The first probe compared host wrappers, but the public receive callback can expose a portable value. The final probe imports a sender-owned binary through a process frame, checks payload equality in the callback and reads the native reference count on the original backing. The pre-kill count varies by one across observations. The probe checks growth, partial release and return to the exact starting count. Internal reference counts are managed-runtime diagnostics only.

After sender exit the probe awaits physical backing retirement before forcing CLR collection. Weak references to the shared backing and each worker context, mailbox and heap must clear while the runtime is still alive. Across both invocations the managed side terminated 544 workers with 32,768 queued messages and verified 1,088 monitor notifications. No retained tracked object was observed. These runs do not cover concurrent publication during kill, remote nodes or a sustained soak. The full suite was not rerun.
