# Part 2750 · Managed providers, process dictionaries and reduction accounting

The Windows reference is [OTP 29.2.1](https://github.com/erlang/otp/tree/6c3c93a67d57d665c2fe204fcf587cb22eaf328f) with ERTS 17.1.4. The build used .NET SDK 10.0.400 and host 10.0.11. The parent is [Part 2749](../part-2749/README.md).

## Execution routes

The [per-module comparison](modules.md) shows the change for each registered module. The [inventory receipt](inventory.json) records 223 modules with at least one C# registration across 25 of 34 image-bearing applications. This adds 33 modules and 560 distinct exports. Of the 223 modules, 133 have generated implementations for 706 exports. There are 206 complete export sets and 17 partial sets. The remaining 1,098 modules have only BEAM at the module boundary. Of 43,369 public exports excluding metadata, 39,689 have no direct registration. No whole module or application is certified. The compatibility ledger still has 24 inherited open contracts.

The six profiles exercise different dependency selections. Ordinary startup includes 206 modules. The local scan, archive, disk, kernel and language profiles select 28, 50, 54, 56 and 55 respectively. There is overlap. The union has 219 explicit modules and 221 choices. The inventory includes host components separately.

* [Generation receipts](generation.zip) preserve 119 reports. Across 17 groups the checks cover 132 modules and 704 distinct exports. Including the two fread exports, each of the managed, original and isolated routes returned 66,286 observations including 13,390 exception traces. See [the generator checks](verify_generation.py) for the separate annotation, transport and language counts. [Language reproduction](language/README.md) covers 2,298 release and 2,450 test-feature rows per route.
* Ordinary compiler wire input passed all 3,297 calls per route. Deterministic encoding left 45 ordering differences per route. The 14 graph signatures remain under observation. An ambient beam_types:limit_depth/1 error also changed a caller between lists:foldl/3 and lists:foldl_1/3 on the managed and isolated routes. Both wire forms passed all 3,924 type controls per route. Keep the ambient observations separate.
* The [local filter selection](local-levels/capture.escript) previously failed startup because logger_filters required logger:compare_levels/2. The linked and managed tests each pass 1,231 level checks including 171 exceptions. The [file message comparison](file-messages/capture.escript) previously had 18 differences in source frames shared by erl_posix_msg:message/1 and file:format_error/1. Both selections now pass all 324 rows.
* [Disk and kernel services](services/README.md) passed 713 observations in each managed selection and 548 in the original subset. The stripped route uses six independently built libraries without the BEAM runtime. The linked route uses seven Release libraries. The controller capture waits for a state reply after client termination before checking rollback. An earlier comparison raced the cleanup. Table read_concurrency metadata remains a separate open issue.

## Runtime results

The [process dictionary report](dictionary/README.md) tracks 610 different observations across four hosted BIFs down to zero. The 314 inspection controls also pass. The target runtime determines atom ordinals. Host enumeration retains insertion order.

[Sequence and integer comparisons](SEQUENCE.md) cover 14 default profiles. The original 1,024-element waiting process now reports 1,598 young and 4,184 total words. All ten inline hibernation cases agree. Separate [cold and unreserved profiles](DIAGNOSTICS.md) still fail on both list providers. The [actual deltas](site-evidence.json) include the initial and final worker states. Neither lists:seq/2 nor lists:seq/3 is closed.

The [ETS replay](ETS.md) includes two attempts with guest deadlines before the complete unpinned run. All 15,366 final rows agreed on values and charges. A further 7,749 arithmetic rows agreed. [Raw reductions](reductions.zip), [sequence data](sequence.zip) and [negative controls](diagnostics.zip) preserve independent OTP schedules. The verifier compares every stored three-way reduction stream. These BEAM callers exercise managed exports. They do not establish standalone closure.

## Reproduction

Use an unused output directory and the [Windows prerequisites](../part-2748/INTEGRATION.md). Follow the individual reports for the OTP captures. Run the catalog from the repository root.

~~~powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_DefaultStackSize = '2000000'
& $dotnet build tools/Native/Erlang.PortProbe -c Debug -m:1
& $dotnet build tests/Erlang.Tests -c Release -m:2 -p:NuGetAudit=false -p:UseSharedCompilation=false --artifacts-path "$out/apps" -o "$out/tests"
py -3 -B docs/validation/part-2744/catalog.py "$out/tests" $dotnet "$out/regression"
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py "$out/regression/full.json"
py -3 -B docs/validation/part-2750/verify.py --source
~~~

The [first run](initial.json) failed two tests. The structural compiler check passed an obsolete number of arguments to ReadAtoms through reflection. Supplying the optional atom table explicitly restored the intended instruction check. The ETS test expected immediate growth after releasing fixation. The [OTP probe](fixation.escript) gave the [same extents](fixation.txt) with one and two schedulers. Unfix and replacement retain 260 buckets. Eleven new keys grow the table by five slots per key until it catches up at 311. The revised assertion checks each exact extent. The [seven focused tests](retest.json) pass. Only Erlang.Tests.dll changed between runs. [Release coverage](coverage.json) and [individual results](full.json) cover the complete rerun. The verifier checks all 11,143 earlier cases and 265 additions. The source option also verifies [23 source plans](bindings.json), their 32,587 references to 7,222 inputs and the live registry. Omit that option at later revisions.

Upstream Common Test, other operating systems and full-library equivalence are outside this local run. No claim is made about untested allocator sizes, every process interleaving or all native dependencies.
