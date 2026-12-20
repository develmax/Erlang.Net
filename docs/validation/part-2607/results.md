# Interop local validation, 2026-12-20

Windows x64, .NET SDK 10.0.404, Visual Studio Community MSBuild 18.11.1. Run from [examples/Interop](../../../examples/Interop/README.md). The root SDK pin is unchanged. Used a writable temporary directory and DOTNET_PROCESSOR_COUNT=4.

```powershell
./verify.ps1
& 'C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/MSBuild.exe' Interop.slnx /m:1 /p:Configuration=Release /p:BuildInParallel=false /clp:ErrorsOnly /p:RoslynCompilerType=Core
dotnet App/bin/Release/net10.0/App.dll
$env:DOTNET_TieredCompilation=0
foreach ($i in 1..3) { dotnet Host/bin/Release/net10.0/Host.dll 154 }
```

Both build paths passed sequentially. CLI solution build had 0 errors and warnings. Pure output 6, 4, 6 including a check for checked overflow and empty input. Pure.deps.json listed only Pure. Equality probe passed. Unsupported self() produced expected PURE001 then the original query passed again. A separate temporary MSBuild project importing Interop.targets with absent.erl returned INTEROP002. SDK style check on the seven sample C# files reported zero changes needed.

App returned {locked,2}. Host verified add/read, receive timeout, quote and cancellation with saved message, answer 42, trusted service result, bad input and range, overflow, a second actor responding during async wait with actor concurrency one, cancellation, normal exit, abnormal exit and fresh PID/state, and three routing outcomes. An additional focused Host run with seed 155 returned 502 values summing to 519534.

## End-to-end comparison

Random.Next(-1000,1001), seed 154, 1024 items, filter positive and double. All four paths returned the same ordered 501 integers summing to 508656. Five warmups per path, then 1000 calls (runtime 10). Stopwatch elapsed per batch divided by count. GC.GetTotalAllocatedBytes(true) delta across the whole process divided by count, including background work. Sequence checks before and after measurement. Each column is one fresh process, microseconds per call and bytes per call.

| Path | 1 | 2 | 3 | Median µs | Median bytes |
|---|---:|---:|---:|---:|---:|
| C# loop | 1.49 / 4304 | 1.82 / 4304 | 4.01 / 4304 | 1.82 | 4304 |
| LINQ | 8.74 / 2216 | 9.81 / 2216 | 14.88 / 2216 | 9.81 | 2216 |
| Generated loop | 1.74 / 4304 | 2.44 / 4304 | 3.20 / 4304 | 2.44 | 4304 |
| Existing runtime | 23062.64 / 19029987 | 33410.15 / 19031678 | 25924.13 / 19029987 | 25924.13 | 19029987 |

Runtime includes List-to-Cons conversion, client spawn, module dispatch and execution, exit check and conversion back. Runtime startup and registration precede the measurement. These are consumer costs, not isolated dispatch or BEAM timings. Shared machine, short batches, visible variance. Default tiering in verify.ps1 gave 24.49, 69.63, 31.91 and 77929.80 µs respectively. No zero-overhead or general speedup claim.

## Failures during iteration

Parallel builds encountered restricted pipes and memory exhaustion. Retested serially. Desktop MSBuild originally failed to resolve CodeAnalysis from its tools directory. Using the selected SDK fixed resolution. Initial generator rejected the valid input with NonBacktracking in this environment. CultureInvariant matching passed. First combined probe reused stale output when switching AdditionalFiles. Probe-specific compiler constants now invalidate that build. Full repository checks, hosted CI, OTP oracle, IDE design-time diagnostics and interactive F5 were not run.
