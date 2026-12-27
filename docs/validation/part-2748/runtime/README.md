# Process memory and allocator checks

## Backed storage

The runtime ties the thresholds to live storage. The [focused catalog](physical.json) includes 31 passing cases. The external observations also run with an original caller on .NET and in a build from which the BEAM engine and pinned resources were removed.

* Binary pattern compilation rents temporary words from the runtime's `temp_alloc` arena. Suffix and queue buffers return their spans on both success and failure.
* A global search owns a `binary_find` block under `sl_alloc`. Its first allocation holds ten hits. Growth acquires replacement storage before copying and retiring the old block. A single hit stays inline. Tests cover cancellation, malformed input, result construction and retirement.
* Each pending timer owns its duration and monotonic origin in a 16-byte `fix_alloc` record. The schedule remains live through the callback handoff. Construction failure, cancellation and runtime shutdown retire the record separately from its payload.
* Adjacent checks cover ETS, atomics, counters, persistent storage, native spans, binary leases, transferred terms, hibernation, fragment ownership, promotion, cancellation, concurrent reuse and process shutdown.

The 48 threshold rows previously had 27 differences. Eighteen remained after the first changes. The final [comparison](allocation.json) finds zero on both routes. The other 25 previously open rows now also match. The full 423-row program passes its semantic comparison at each scheduler count and route, including 276 expected errors. Its ordinary serialized bytes still vary with atom order. Keep the two native digests and observed digests. Three supplementary groups of 96, 20 and 11 rows match the native bytes. These results measure the tested allocator controls. They do not establish physical equivalence with every ERTS carrier.

See [process checks](../process/README.md) for hibernation and real slab retirement. The [20 additional checks](focused-ci3.json) exercise counters, lifetime and process state on this Release. The [append comparison](append-cross.json) links the earlier Linux workflow to the recorded local check after the three observer fixes. The two append ownership profiles preserved the same 164 results. The successful [parent job](https://github.com/develmax/Erlang.Net/actions/runs/52147040602) belongs to Part 2747.

## Allocation measurements

The [recorded inputs](development/captures.json) identify intermediate experiments on Windows. Each comparison uses the assembly names and test scope in its own record. Wall time depends on machine load. The percentages below have distinct baselines and must not be added.

| Change | Measurement | Limit |
| --- | --- | --- |
| [Literal children](development/literal-children/profile-comparison.json) | Median managed bytes per warm round fell from 2,225,803,192 to 1,922,279,260 (13.64%) | See the [first and repeated selections](development/literal-children/results.json) for the two earlier timeouts |
| [Leaf discovery](development/leaf-discovery/results.json) | Warm allocation median fell 3.536% across four paired processes | Elapsed time changed by less than 1% in the median |
| [Inner graph discovery](development/inner-discovery/summary.json) | Eight processes, 24 rounds of 366 operations, 8.988% fewer bytes in the warm median | All four warm pairs allocated less. Timing varied in both directions |
| [Random state](development/rand-owned/results.json) | The repeated implicit-state path fell from 13,030.5 to 4,166.5 ms in a fresh actor and from 16,315.5 to 5,173 ms in a reused actor | The unrelated list control slowed down. This workload cannot predict general throughput |

The [path observations](development/paths-observation/results.json) exercise short and long paths separately. They do not reproduce a full 10,000-worker callback. The literal changes preserve root discovery for compound and opaque inputs. See the [inner graph controls](../../../../tests/Runtime/Erlang.NativeGc.Observations/Control826/InnerGraphChecks.cs) and [literal capture tests](../../../../tests/Runtime/Erlang.NativeGc.Observations/Control826/LiteralCaptureChecks.cs).

## Reproduce

Use the SDK, OTP and output variables in the [integration instructions](../INTEGRATION.md). The assertions use the recorded case names. Output directories must be new.

```powershell
$checks = (Get-Content "$part/runtime/physical.json" -Raw | ConvertFrom-Json).ExactCases
$selection = foreach ($case in $checks) { "--case"; $case }
& $dotnet exec --fx-version 10.0.11 "$mixed/Erlang.Tests.dll" @selection --report "$out/physical.json"
if ($LASTEXITCODE) { throw "physical" }
py -3 -B docs/validation/part-2747/replay.py $dotnet "$otp/bin/escript.exe" $otpSource $mixed $stripped "$out/owners" flagaudit-owners
```
