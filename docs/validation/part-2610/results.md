# Indexed Pure joins on the invoice workload, 2026-12-20

Windows x64, SDK 10.0.404, Release, DOTNET_PROCESSOR_COUNT=4. From [Interop](../../../examples/Interop/Pure/README.md) run `py -3 compare-joins.py` and `py -3 compare-joins.py --short`.

The [runner](../../../examples/Interop/compare-joins.py) builds the same sources with PureIndexJoins false and true. It checks generated plans and leaves indexing enabled. Five fresh processes per plan per JIT mode, alternating plan order. Times include building the index, creating InvoiceLine objects and materializing the list. Identical seed 154, orders, five rates and 123 extra unmatched keys as [part 2609](../part-2609/results.md). Join is measured in both processes. Tables use Join from the indexed process.

1024 orders give 555 lines totaling 3968754. Both larger groups give 18266 lines totaling 138435171. Before timing, ordered results including duplicates are checked against SelectMany and Join. Distinct object references and recursive totals are verified. Input creation, checks and delegate construction are outside the timers.

Cells show median of five process means in microseconds per call and median allocated managed bytes per call on the current thread. The latter includes pool misses and excludes retained pool capacity. Fixed means DOTNET_TieredCompilation=0. Shared machine, fixed ordering within each process and no general speedup guarantee.

## Extended run

[Raw batches](runs.csv). 3906 small or 160 large calls per measurement. Paired warmups (976 small or 100 large calls each) followed by 20 warmups per operation.

| JIT | Orders | Rates | Pure scan µs / B | Pure index µs / B | LINQ Join µs / B |
|---|---:|---:|---:|---:|---:|
|default|1024|5|38.80 / 22256|35.89 / 22632|78.37 / 35160|
|default|32768|5|1510.57 / 747307|1518.47 / 751046|2020.16 / 1109952|
|default|32768|128|4112.43 / 750815|1456.65 / 754422|2130.33 / 1123729|
|fixed|1024|5|15.61 / 22256|17.70 / 22632|40.26 / 35160|
|fixed|32768|5|1690.43 / 747495|1596.77 / 747436|2466.32 / 1109962|
|fixed|32768|128|3615.65 / 751425|1525.29 / 749830|2245.07 / 1123730|

## Original short protocol

[Raw batches](short.csv). Original invoices workload including SelectMany and sums. Only 20 warmups and 976, 30 or 6 timed calls. The extended series changes warmup, batch size and operation mix, so it does not isolate the reason for the ranking change.

| JIT | Orders | Rates | Pure scan µs / B | Pure index µs / B | LINQ Join µs / B |
|---|---:|---:|---:|---:|---:|
|default|1024|5|41.04 / 22270|35.18 / 22646|84.54 / 35160|
|default|32768|5|1981.69 / 747084|1825.49 / 744184|2766.35 / 1109980|
|default|32768|128|2975.53 / 733433|3215.68 / 800590|1230.83 / 1123728|
|fixed|1024|5|18.80 / 22270|22.12 / 22646|39.39 / 35160|
|fixed|32768|5|1448.69 / 743807|1347.94 / 744184|2208.22 / 1109936|
|fixed|32768|128|3655.77 / 730696|1726.97 / 778745|1927.20 / 1123730|

With 128 rates the extended default-JIT run showed a 2.82x speedup over the scan and 1.46x over Join. Pure allocated about 33% fewer bytes than Join. With five rates and 32768 orders the Pure times are within 1% and scanning uses fewer bytes. In the short default-JIT run with 128 rates, Join won and the index lost to the scan.

## Validation

- [KeyCases](../../../examples/Interop/Pure/KeyCases.cs) covers duplicates on both sides, 40 generated pairs, empty inputs, mutation between calls, null strings, property patterns, foldr order, shadowing, prior filters and mixed types. Null matching follows Pure equality. LINQ Join skips null keys, so this case has its own expected sequence.
- verify.ps1 passed including the solution, apps and negative PURE001 probe. Early build started before KeyCases existed and failed with CS0103. Rebuilding the completed set passed. Sample SDK style check passed.
- Desktop MSBuild 18.11.1 built Interop.slnx with /m:1 /p:Configuration=Release /p:BuildInParallel=false /p:RoslynCompilerType=Core. Running dotnet run --project Pure -c Release --no-build -- invoices 155 confirmed 18531 large rows totaling 139704654.
- No full repository suite, hosted CI, OTP differential or interactive F5 run. No runtime dependency or BEAM changes.
