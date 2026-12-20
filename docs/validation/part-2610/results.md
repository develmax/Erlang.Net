# Typed invoices and recursion, 2026-12-20

Windows x64, .NET SDK 10.0.404, Release. From [Interop](../../../examples/Interop/Pure/README.md):

```powershell
$env:DOTNET_PROCESSOR_COUNT=4
./verify.ps1
dotnet run --project Pure -c Release --no-build -- invoices 155
foreach ($i in 1..5) { dotnet Pure/bin/Release/net10.0/Pure.dll invoices 154 }
$env:DOTNET_TieredCompilation=0
foreach ($i in 1..5) { dotnet Pure/bin/Release/net10.0/Pure.dll invoices 154 }
```

[Raw results](runs.csv) for seed 154. The first five processes used normal tiering. The next five disabled tiering. Each cell below gives the median of five process means in microseconds per call and median managed bytes per call on the calling thread. Stopwatch and GC.GetAllocatedBytesForCurrentThread after 20 warmups. Fixed workload order, shared machine and short batches. Timing includes creating the output list and every object. Sum uses a prebuilt shared list. No compilation, input generation or verification cost in these timings. Pools can retain memory.

| Orders | Rates | Operation | Default µs / B | Tiering off µs / B |
|---:|---:|---|---:|---:|
|1024|5|Pure lines|67.45 / 22271|27.01 / 22268|
|1024|5|LINQ lines|197.76 / 102208|99.59 / 102208|
|1024|5|LINQ Join|108.81 / 35160|48.55 / 35160|
|1024|5|Pure sum|9.18 / 0|0.98 / 0|
|1024|5|LINQ sum|38.28 / 40|9.14 / 40|
|32768|5|Pure lines|2277.17 / 739439|1969.20 / 747085|
|32768|5|LINQ lines|6887.35 / 3250089|6433.66 / 3250088|
|32768|5|LINQ Join|2838.36 / 1110004|2845.49 / 1109936|
|32768|5|Pure sum|35.83 / 0|39.20 / 0|
|32768|5|LINQ sum|67.18 / 0|297.65 / 40|
|32768|128|Pure lines|6412.13 / 774409|4203.62 / 730696|
|32768|128|LINQ lines|15826.50 / 3250088|20560.80 / 3250088|
|32768|128|LINQ Join|1481.72 / 1123728|2446.25 / 1123728|
|32768|128|Pure sum|38.35 / 0|32.55 / 0|
|32768|128|LINQ sum|79.93 / 0|263.72 / 40|

[InvoiceChecks](../../../examples/Interop/Pure/InvoiceChecks.cs) compares ordered region/amount pairs including duplicates against Where + SelectMany (LINQ lines) and Join. Both create the same class. LINQ sum uses Sum with a selector. Pure sum walks the list via a tail-recursive helper emitted as an index loop. 1024 orders produced 555 invoice lines totaling 3968754. 32768 produced 18266 totaling 138435171. The larger rate table adds 123 nonmatching keys to keep output constant. With five rates Pure had the lowest median projection time. At 128 rates LINQ Join won by indexing keys instead of scanning each time. Do not infer a universal crossover. The repeated sum on identical large outputs illustrates run and JIT variability.

## Checks

- Release solution and verify.ps1 passed. Pure output contained no Erlang DLLs. App and Host passed. Unsupported self/0 triggered expected PURE001 and recovery succeeded.
- 40 seeded invoice cohorts plus the previous 40 order cohorts. Checked distinct object references, ordered duplicate matches, empty generators, dependent lists, three generators, private helpers, local fun references, guarded factorial, overflow, unmatched clauses, mutual recursion and simultaneous argument swapping. Sum and recursive list construction both completed on 200000 items.
- Desktop MSBuild 18.11.1 Interop.slnx /m:1 /p:Configuration=Release /p:BuildInParallel=false /p:RoslynCompilerType=Core passed. Seed 155 through dotnet run produced 18531 large rows totaling 139704654. SDK layout check on sample C# sources passed.
- An early build started before InvoiceChecks existed and failed with CS0103. Reran after completing the source set. No interactive F5, full repository CI or OTP differential run. The existing Erlang.Net parser supplies the AST. Typed semantics and restrictions are in the sample guide.
