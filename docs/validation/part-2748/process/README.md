# Process lifetime, hibernation and physical storage

The [integrated receipts](results/) supersede intermediate results in the individual investigation notes. All native comparisons use the OTP 29.2.1 Windows x64 distribution. Mixed Release provides both managed dispatch and original BEAM execution on .NET. Strict Release contains no original images or BEAM execution assembly. The compiler and escript processes below only prepare guest inputs, run native reference calls or compare results.

## Reproduce

Supply a .NET 10 host, the OTP installation root, a Git repository with tag `OTP-29.2.1`, the two freshly built assembly directories and an unused output path. Use the repository root as the working directory. The launcher checks the version, lane composition, fingerprints of assemblies under test and the six requested worker profiles.

```powershell
$modules = "docs/validation/part-2748/process"
$env:DOTNET_DefaultStackSize = "2000000"
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/lifetime" hibbeam proclife prochib queue-0 queue-1
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/limits" procbudget detail settled physical
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/suite" inline otphib min_heap_size
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/original" procqueue
```

Keep the final command separate. It returns a failing status for the original unannotated managed callback. A control that matches with an explicit frame does not turn that result into a pass. The independent raw dictionary profiles are `source`, `metadata` and `dynamic`. The [dictionary investigation](prochib/README.md) describes why inserts and literal ownership matter for those profiles.

## Startup differences

The first comparison contained 289 cases. The second added 34 cases without changing the earlier reference results. The [archived changes](results/start-before.json) identify the 90 original and 20 newly exposed mismatches by entry point. Those two sets of row indices are disjoint. Each before-file stores the single common byte stream observed on both managed and BEAM workers at that point in development. The [reference](proclife/expected.etf) is the exact 323-case native output. Set `$events` to the work path printed for `proclife`. This command compares the integrated result with all 323 expectations and prints the 110 historical differences with zero-based row indices.

```powershell
& "$otp/bin/escript.exe" "$modules/proclife/compare.escript" "$events/isolated/strict-n1/strict.etf"
```

## Comparisons

Each row below is per implementation and worker count. We compared the complete serialized term against OTP with one and two workers on each of managed dispatch, original modules running on .NET and the strict build. The two annotated controls have different inputs. They are separate from the original case. The expanded budget profiles also share cases.

| Probe | Exact per configuration | Observations |
| --- | ---: | --- |
| [Startup and exit](results/proclife.json) | 323/323 | Acknowledgements, rejection, premature exit, monitors, timeouts and exception propagation |
| [Controlled hibernation](results/prochib.json) | 161/161 | Sleep, wake, caller state, retained values and control signals |
| [Zero saved locals](results/queue-0.json) | 192/192 | Queued messages, collections and wake |
| [One saved local](results/queue-1.json) | 192/192 | Same protocol with an explicit slot |
| [Maximum heap](results/procbudget.json) | 40/40 | Two hibernation entry paths at 20 limits |
| [Detailed maximum heap](results/detail.json) | 40/40 | Additional observations near the limits |
| [Settled state](results/settled.json) | 288/288 | Live processes after the entry transition |
| [Physical state](results/physical.json) | 288/288 | Retained data, binaries and collection boundaries |

The [original callback](results/procqueue.json) matched 192/192 on the BEAM path and 144/192 in each managed configuration. The latter complete ETF matches the zero-slot control. OTP saves one local. The [unaltered comparison](procqueue/compare.escript) locates every difference after the delayed direct `erlang:hibernate/3` wake. All `proc_lib` entries, all already queued deliveries and the preceding snapshots match. Keep the original discrepancy open until the callback has equivalent compiler-supplied liveness information.

### Physical samples

Use the work path printed for the `physical` run as `$capture`. Keep the side channel separate from the guest ETF.

```powershell
foreach ($lane in "managed", "beam", "strict") {
    foreach ($n in 1, 2) {
        $id = "$lane-n$n"
        py -3 "$modules/procbudget/physical.py" "$capture/$id.stderr" "$out/$id.json"
        if ($LASTEXITCODE) { throw $id }
        py -3 "$modules/procbudget/binary_physical.py" "$out/$id.json" "$out/$id-binary.json"
        if ($LASTEXITCODE) { throw $id }
    }
}
```

The [six captures](results/slabs.json) each contain 36 checks of actual slab state. Each capture has 27 live holds including nine in the 12-row binary subset. All 36 workers retired to zero capacity in each profile. Both checkers reported zero errors across the 216 samples. The sampling durations depend on host scheduling. These probes cannot exclude leaks in other paths.

### Original modules and callbacks

* [Recompiling the guest](results/hibbeam.json) produced the same BEAM bytes and repeatable inspection and purge observations on OTP.
* [In-place hibernation](results/inline.json) passed all ten case assertions on each worker. Eight complete ETF results matched. The ordinary waiting peer holding `lists:seq(1,1024)` in `data` and `both` still has different heap and total heap sizes. Keep those two full comparisons open.
* Five unchanged [hibernate_SUITE callbacks](results/otphib.json) produced the expected results on OTP and mixed Release. The separate [min_heap_size](results/min_heap_size.json) callback now reaches hibernation and returns `ok` in both engines. While asleep the process holds 11 words on OTP and 13 on .NET. Both report 17,731 after wake. Return equality leaves the two-word difference open.
* The original suite calls run directly without a Common Test controller. The strict and mixed startup matrices above test their own programs. They do not establish a strict port of the entire suite.

The [startup](proclife/README.md), [queue](procqueue/README.md), [heap limits](procbudget/README.md), [register handoff](hibbeam/README.md), [transfer](prochib/TRANSFER.md), [inline](inline/README.md) and [suite](otphib/README.md) notes retain earlier failures and source analysis.

### Raw observations

Each [raw matrix](results/raw.json) compares 138 rows before running a dictionary check. At one and two workers, both managed builds and the BEAM path matched 41 rows with source literals and 46 with dynamic payloads and literal metadata. With dynamic metadata, the two managed builds matched 46 rows and the BEAM path matched all 138. The four-word difference affects 92 managed startup rows. See the [native atom-history control](prochib/README.md) before attributing a difference to hibernation.

The subsequent observer runs via a host callback in every configuration. Reversing the insertion of keys 8 and each integer from 0 through 7 changes the result of `get_keys/0` in all eight pairs. Only key 0 should collide with key 8. The trace repeat reports the same six guest ETFs and retains the failing observer. None of the raw matrices passes as a whole.

The upstream [long cycles](results/long-cycles.json) call `erts_debug` and need an explicit `io:format/2` import in the test host. After admission, OTP completed 100 wakes per callback. The 30-second guard expired after 15 wakes in `basic` and 18 in `dynamic_call` on .NET. Both slept at 13 words. OTP woke at 233 words, .NET at 246. Before the next sleep OTP reported 4,185 and .NET 6,772. Preserve the measurements and timeouts separately.

Run the following from the repository root. The trace command checks [four native traces](results/trace.json) with one and two schedulers. The last two commands reproduce open cases and return failure on this revision.

```powershell
py -3 -B "$modules/trace.py" $otp "$out/trace"
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/raw" source metadata dynamic
py -3 -B "$modules/replay.py" $dotnet $otp $otpSource $mixed $stripped "$out/cycles" basic dynamic_call
```

### Host dictionary calls

The [host program](dictionary/Program.cs) submits the same [1,635 calls](dictionary/input.etf) to each Release build. A fresh OTP worker generates the input and [reference](dictionary/expected.etf). The program covers both insertion orders, equal and colliding keys, forward and reverse insertion of 40 keys, 40 colliding keys, exact integer and float filters, compound values, replacement, collection, shrinkage and clearing. There are [610 differences](results/dictionary.json) in each build. Both produced the same [actual terms](dictionary/actual.etf).

| Entry point | Mismatches |
| --- | ---: |
| `get/0` | 204 |
| `get_keys/0` | 204 |
| `get_keys/1` | 195 |
| `erase/0` | 7 |

Each of the 314 additional `process_info(self(), dictionary)` checks agrees with the OTP dictionary at that point. Those controls and the guest bucket-order test show why the host BIF dispatch path needs separate coverage. This command preserves the per-signature results and exits with failure on Part 2748.

```powershell
py -3 -B "$modules/dictionary/run.py" $dotnet $otp $mixed $stripped "$out/dictionary"
```
