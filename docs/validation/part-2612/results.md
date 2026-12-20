# Part 2612 - Adaptive Pure joins

Local Windows Release measurements, Intel Core i5-12500H, SDK 10.0.404, .NET 10. From examples/Interop run

~~~powershell
$env:DOTNET_PROCESSOR_COUNT=4
dotnet build Interop.slnx -c Release -m:1 -p:BuildInParallel=false
py -3 measure-plans.py calibrate
py -3 measure-plans.py fit
py -3 measure-plans.py validate
~~~

The [runner](../../../examples/Interop/measure-plans.py) verifies generated code for forced scan, forced index and automatic builds, leaving auto active. Files land under Pure/obj/plans. Each plan runs in five fresh processes with rotating plan order and tiered compilation disabled. [PriceChecks](../../../examples/Interop/Pure/PriceChecks.cs) seeds Random with 154 + 1000 N + M for fitting and 155 + 1000 N + M for validation. Each row has a region string drawn from max(4, M / 2) regions, a tier in 0..2 and its position. Both queries return a materialized list of position pairs. Each run checks ordered equality against LINQ Join.ToList before timing. The benchmark uses generated data, not production traffic.

Stopwatch measures the median of five batches per process after doubling warmup until 1 ms or 65536 calls. Current-thread allocated bytes are averaged over those batches. Index construction and materialization are included. Input creation and verification are excluded. Pooled buffers can retain memory. [Initial validation](initial.csv) allowed one call for long batches. [Final validation](validate.csv) requires at least eight, with the same fitted weights. [Summary](summary.csv) uses medians across five processes per cell and LINQ from the auto processes. Units are ns and allocated bytes per call.

## Fit and independent check

For nonempty outer N and inner M, use an index when N M >= a M + b N. The [calibration](calibrate.csv) compares forced plans on 64 size pairs per width. For each integer pair a,b in 1..64, minimize the equally weighted mean of chosen forced time divided by best forced time minus one. Allocation is reported separately.

| Key | a | b | Training excess | Faster forced plan selected on new sizes | Within 10% | Mean excess | Median LINQ time / auto time |
|---|---:|---:|---:|---:|---:|---:|---:|
| Region | 6 | 3 | 0.76% | 27/35 | 29/35 | 6.48% | 2.36 |
| Region and tier | 9 | 7 | 0.77% | 31/35 | 33/35 | 2.65% | 2.10 |

Auto took less median time and allocated fewer bytes than LINQ in 70/70 measured cells. Sample composite results follow.

| N x M | Matches | Plan | Scan ns | Index ns | Auto ns | Auto B | LINQ ns | LINQ B |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| 24 x 5 | 8 | scan | 935.5 | 2473.4 | 1120.1 | 120 | 3676 | 1048 |
| 96 x 12 | 71 | index | 8510.9 | 12881.6 | 8948.4 | 1440 | 17243.8 | 3872 |
| 1024 x 128 | 676 | index | 1057812.5 | 141062.5 | 136593.8 | 10848 | 190875 | 30376 |
| 32768 x 128 | 21805 | index | 51967637.5 | 4945012.5 | 6088000 | 202965 | 6442300 | 539128 |

Worst forced-plan ratios were 1.89 at 96 x 5 for one key and 1.51 at 96 x 12 for two. Both picked the index. Auto timings are independent measurements of different generated code and can differ from the forced timings. The policy sees counts before filters. Key skew, hash cost, CPU contention, GC and runtime settings can shift the crossover. Wider keys reuse the two-field rule. Triple equality was checked for correctness only. No universal speedup is implied.

## Regression checks

An early build during editing reported CS0103 before JoinPolicy was present. The complete solution then built successfully. From examples/Interop, ./verify.ps1 passed Pure, App and Host checks including the expected PURE001 rejection of self/0 and a successful recovery build. Visual Studio Community MSBuild 18.11.1 built Interop.slnx /m:1 /p:Configuration=Release /p:BuildInParallel=false /clp:ErrorsOnly /p:RoslynCompilerType=Core. The subsequent dotnet run --project Pure -c Release --no-build -- joins 154 passed the original invoice scenarios and composite checks. F5, hosted CI and the full repository suite were not exercised.
