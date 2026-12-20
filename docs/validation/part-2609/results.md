# Typed list comparison, 2026-12-20

Windows x64, SDK 10.0.404, Release. From [Interop](../../../examples/Interop/README.md):

```powershell
$env:DOTNET_PROCESSOR_COUNT=2
$env:DOTNET_gcServer=0
$env:DOTNET_TieredCompilation=0
foreach ($i in 1..5) { dotnet Pure/bin/Release/net10.0/Pure.dll bench 154 }
```

[OrderChecks](../../../examples/Interop/Pure/OrderChecks.cs) generates fresh Order instances at run time. Both implementations use the same input per trial. Amounts compares a comprehension with Where/Select/ToList. Revenue compares a fused filter/map/foldl with Where/Select/Aggregate. Checked products, minimum 3, seed accumulator 17. Compared ordered output and totals before timing. For 1024 orders, 293 amounts and 843899 revenue. For 32768 orders, 9474 amounts and 28674569 revenue.

Each row lists five process means in microseconds per call and their median, followed by median managed bytes per call on the current thread. Twenty warmups, 1953 small or 61 large calls per timed batch. Inputs, correctness checks and delegate construction excluded. Pooled buffers can be retained across calls. Fixed test order, shared machine and short runs limit precision. No statistical significance or universal ranking implied.

| Count | Path | Five trials, µs | Median µs | B/op |
|---:|---|---|---:|---:|
|1024|Pure amounts|5.33, 10.98, 6.87, 7.22, 5.86|6.87|2400|
|1024|LINQ amounts|12.46, 10.89, 11.33, 13.25, 10.91|11.33|2552|
|1024|Pure revenue|2.97, 2.73, 3.10, 3.58, 2.77|2.97|0|
|1024|LINQ revenue|23.36, 26.17, 21.87, 29.83, 22.91|23.36|152|
|32768|Pure amounts|692.77, 535.97, 899.32, 586.74, 576.70|586.74|79610|
|32768|LINQ amounts|575.73, 556.80, 598.45, 666.55, 614.54|598.45|76000|
|32768|Pure revenue|588.55, 412.17, 419.01, 468.69, 439.01|439.01|0|
|32768|LINQ revenue|1099.57, 1145.62, 1077.70, 973.56, 1091.65|1091.65|152|

Large-list projection varied enough for the winner to change. LINQ allocated less for that case. The first growing-list prototype allocated 262456 bytes per large projection and 8384 per small projection in one exploratory run. With pooled scratch space, large Pure projection ranged from 79610 to 80080 B/op. Timing with default tiering can differ substantially. For example a separate seed 155 run selected 9678 of 32768 and returned 29075634, taking 1082.35 vs 804.46 µs for projection and 462.85 vs 969.25 µs for revenue (Pure vs LINQ).

## Validation scope

Ran ./verify.ps1 from examples/Interop, including 40 input cohorts, generic strings and integers, object identity and order, tuple patterns, case, division by zero in a guard, both fold directions, overflow, equality build, PURE001 for self/0 and recovery. App and Host also ran. Checked the Pure output for Erlang DLLs. Desktop MSBuild 18.11.1 used Interop.slnx /m:1 /p:Configuration=Release /p:BuildInParallel=false /p:RoslynCompilerType=Core. No interactive F5, OTP differential, full repository regression or hosted CI.

Initial full build overlapped generator edits and failed on a missing source type. A transient memory mapping failure interrupted another run. Retested serially. Native runtime files initially propagated to the consumer. Set Private=false and checked output. Cleaning only Pure and Generator exposed CS8785 because the analyzer dependency glob ran before assembly copy. Explicit managed dependency paths fixed it. Repeated dotnet clean for each of those projects with -c Release -m:1 -p:BuildProjectReferences=false, checked that the generator compiler DLL was absent, then ran dotnet build Pure -c Release -m:1 -p:BuildInParallel=false and executed Pure successfully.

After the dependency path fix, the desktop build and dotnet run --project Pure -c Release --no-build -- bench 154 with default tiering also passed. At 32768 items that single run took 577.93 vs 441.06 microseconds for projection and 485.22 vs 814.30 for revenue (Pure vs LINQ). This is a separate trial from the five fixed-JIT processes above.
