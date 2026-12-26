# Part 2740 - Actor teardown and worker cache retention

## Reproduction

Run from the checkout root on Windows x64 with a Release Erlang.Tests directory and a .NET 10 host. The validation programs use internal runtime metadata via reflection and have no production dependencies.

```powershell
foreach ($mode in 'actors','mixed','threads') {
    py -3 docs/validation/part-2740/run.py $release $dotnet $mode
    if ($LASTEXITCODE) { throw $mode }
}
```

## Process lifetime

[Actors.cs](Actors.cs) uses four schedulers and runs 16 waves of 1,024 simultaneous processes per invocation. Each process imports a 64-cell list, forces a moving collection and checks source disposal and value equality. A barrier keeps all frames live until the runtime reports the full population. Each worker rechecks its list after suspension. The mixed variant requests an explicit exit with reason probe_stop for alternate workers using ProcessContext.Exit. Completion reasons must match individually.

The harness retains strong references to the destination buffer wrappers until every native buffer has been disposed and the process count returns to baseline. This rules out finalizer-only release. It then drops the references, forces CLR collections and checks weak references to each context, heap, list head and buffer wrapper. Samples are cleared between waves to avoid accumulating observer memory. The final row (wave zero) measures host memory after runtime disposal. It contains no actor samples.

| Mode | Normal | Explicit exit | Surviving tracked objects | Managed bytes after first / last wave |
|---|---:|---:|---:|---:|
| [Normal](actors.txt) | 16,384 | 0 | 0 | 2,614,400 / 2,486,760 |
| [Mixed](mixed.txt) | 8,192 | 8,192 | 0 | 2,622,544 / 2,461,208 |

All 32 waves used four distinct collector threads cumulatively per run. The observed working set includes CLR and host allocations. Its fluctuations alone cannot establish an object leak. Forced collections make these retention checks unsuitable for throughput measurements.

## Thread storage

[Threads.cs](Threads.cs) isolates the scratch allocator on 16 dedicated threads. It requests mark sets and move capacity for 10,000 entries per thread. A second lease grows the marked set to at least 50,000 entries, triggering the existing capacity rejection. Each thread checks the cache slot before and after rejection and repopulates it before exiting. Synchronized measurements use GC.GetTotalMemory(true).

[Observed managed bytes](threads.txt) rose from 288,592 to 9,348,656 with populated caches and dropped to 297,016 after rejection. The difference estimates 565,727 bytes per populated worker for this specific size. After all threads exited the measured total was 294,584 bytes. This synthetic test does not measure the maximum retained capacity or the memory of an individual Erlang process.

No tracked leak was reproduced on runtime ff8a8e965. These checks exclude forced external kills, long-lived message queues and a sustained production soak. No runtime code changed. The entire suite was not rerun.
