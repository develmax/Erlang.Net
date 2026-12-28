# Part 2748 follow-up for tuple allocation and collection

The [predecessor](https://github.com/develmax/Erlang.Net/commit/a71e36aa397275b11ecf20310e341e68de235a11) fixed the Windows DETS failure in [PR 175](https://github.com/develmax/Erlang.Net/pull/175). The resulting [main merge](https://github.com/develmax/Erlang.Net/commit/51ea2b751997a50144fe4ec2835632d053891fd7) has the same Git tree as that head. Review of process heap accounting exposed a separate set of differences. This checkpoint exercises original Erlang workers on OTP 29.2.1 and the same BEAM on .NET with the managed `erlang` module. It includes [raw observations](observations.zip), their [comparison](matrix.json) and [run identities](run.json). The predecessor's [Windows report](../ci-windows/README.md) and its source checks retain their own scope.

## What changed

* [OTP bif.c](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/bif.c#L3006-L3077) allocates a nonempty `make_tuple/2,3` in one request and reuses the supplied terms. The guest path now retains box identity, including repeated replacement indices. A valid nonzero arity with a failing initializer still consumes cells before the error escapes. Empty tuples retain the runtime's canonical representation. The actor validates adjacent references to the same child once while holding its heap lock.
* [OTP call forms](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/jit/x86/ops.tab) and [light BIF execution](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/jit/x86/instr_bif.cpp) inform X liveness and continuation lifetime. A light BIF can need the caller's Y slots until its allocation check finishes. Tail `apply/3` must remove the calling frame before entering the target. The canonical dispatch path preserves guest arguments. The actual target still controls whether they cross an opaque host boundary.
* [OTP collection](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/erl_gc.c) drives the full-sweep size class, growth deferral and lifetime of new heap fragments at the light BIF boundary. Admission and copy planning now agree on the stack, reserved words and deferred growth. Immutable decoded line recipes stay with the code until the actor captures a location. Explicit frame locations and the prior lifetime checks remain active.
* The normal physical copy still reserves the source and destination peak. If that peak is unavailable, the collector can retain young segments, move an eligible fragment into reserved growth space or adopt a fully live fragment. A typed allocation transition requires the owning heap gate, exact address, size and kind. A smaller target can retire a wholly empty segment or compact a young slab and shrink its allocation. Moves update the real cell sequences, BinRef links and SubBits origins. A declined native resize preserves the old capacity and repairs links into the compacted prefix.
* A caller's explicit `kill=false` can admit a final commitment without a second copy within the host ceiling. It does not raise the copying allowance. Shared binary charges, mailbox and stack costs still count. The special path excludes promotion space, address pins and conflicting borrows. Uncovered layouts retain the existing safe fallback.

## Results and scope

| Observation | Unique cases | Different on a71e36aa | Different after correction |
|---|---:|---:|---:|
| Ordinary heap, total heap and stack | 6,682 | 3,514 | 0 |
| Limit sweep, 12 batches | 10,080 | 4,265 | 0 |
| Permanent limit selection | 660 | 335 | 0 |
| Limit union after removing 444 repeats | 10,296 | 4,408 | 0 |
| Ordinary plus limit union | 16,978 | 7,922 | 0 |

The unit is a complete worker observation. The same size and call under different spawn policies count separately. The [decoder](matrix.py) validates all options and the input order. It rejects inconsistent duplicates across batches. The ordinary profile retained 2,776 observations with distinct heap and total sizes, up from 547. The limit union had 3,701 size differences, 449 missed kills, 192 extra kills and 66 late kills. OTP terminated 3,450 workers before readiness and 41 after the parent resumed them. Both events must occur at the expected stage. A normal exit must also return the expected reply.

The [persistent tests](../../../../tests/Erlang.Tests/Runtime/Memory/TupleHeapChecks.cs) sample 708 ordinary and 660 limited workers, including 18 later kills. They inspect backing capacity independently for the measured normal exits. The identity test uses a pinned `erts_debug` image and verifies contents before and after collection. The predecessor failed the first size on each of three source forms. Each stopped on that failure. All 21 candidate calls passed.

The [disassembly](dispatch/disasm.txt) shows that OTP specializes the private `invoke/5` to the same direct import as the first case. The list form uses `erlang:apply/3`. Exporting only `invoke/5` in a second build retains `apply_last,3,0`. On that [image](dispatch/images.json) both [OTP](dispatch/otp.txt) and the [candidate](dispatch/candidate.txt) passed all 21 cases again. The [predecessor](dispatch/published.txt) still failed at size four. The extra run is excluded from the catalog.

For the stack test, a rejected intermediate build retained two tail frames too long. For park, tail, framed tail and ordinary call, it reported 2, 3, 6 and 3 stack words. The predecessor, OTP and the corrected build all reported 2, 2, 2 and 3.

[Storage checks](storage.txt) and [trim checks](trim.txt) add 78 host-side runs with both dedicated and pooled allocation. They validate real relocations, resource lifetimes, final binary slices, address protection, refused transitions and release of every span and carrier. Two BinRefs share one 512-byte payload. Their headers move left by four and nine words. Both links and the last slice survive collection. The shared-charge controls preserve 128 words even with two references to one payload. A strict 252-word allowance rejects the commitment allowed by the explicit warning policy.

An internal fragmentation limit remains visible. With 86 words free in runs of 73 and 13, the next single 80-word allocation needs its own fragment. The young heap stays at 376 words. Total capacity is 456 and the next planned peak is 832. The contiguous control has 376 and 752. An intermediate segmented implementation grew the young heap to 609. This comparison uses a forced allocator state, independent of the guest differential. The fragment path uses the current 833,026-word slab ceiling. This proof does not extend to every legal tuple arity. Wider heap policies, native resize failures, 32-bit storage and arbitrary schedules remain outside this proof.

A separate internal cancellation probe found a gap in promotion admission. With 226 occupied words, 100 already mature, three Y slots and a 500-word limit, a rejected minor plan of 835 words could still reserve an empty 376-word old slab. The actor occupied 612 physical words at cancellation. The reserve was returned on termination. This remains open at this checkpoint.

[Allocation samples](allocation.json) compare fresh processes with identical probe and runtime dependencies. The control uses the revised collector with just `ProcessTermFrame.Guest507.cs` from the predecessor. The predecessor alone fails the identity check at size four. At 2,048 elements median process-wide CLR allocations measured by `GC.GetTotalAllocatedBytes(true)` over the last direct worker were 214,566,760 bytes for per-cell validation and 43,488,208 for the revised walk in three alternating pairs. These figures include host overhead and cover this workload only.

## Release gates

The [local catalog](coverage.json) contains [11,141 passing results](full.json) from a single assembly set. The receipt retains both the original Windows digest (`RawReport`) and the digest of the committed LF copy (`Report`). All 11,135 earlier names remain in their original order, with six additions. The [focused run](focused.json) selected 170 cases. The independent native GC project passed `sourceLocation146`, including the earlier explicit locations and captured decoded locations. Both builds used SDK 10.0.400 and the host used .NET 10.0.11 on Windows x64.

The [Windows Debug run](windows.json) completed in 275.638 seconds with the existing per-worker deadlines. Managed DETS passed 123 checks and original BEAM passed 124. Both receipts include 21 whole primary scenarios. C# read the three original file types, and portable deletion passed.

The [source census](census.json) matched 5,270 Git blobs. [Source plans](bindings.json) cover 31,168 records in 6,960 distinct files. They include the new collector partial and current nested byte sizes. Five workflows change seven digest pins only. [Inventory](inventory.json) retains 190 registered modules, 3,120 ordinary exports and 184 modules accepted together at strict startup. Only assembly identities changed. The live inventory checker rejected 13 corrupted controls.

[Fresh generation and replay](direct.json) preserved 117 files including the manifest and the preceding 111 module bodies. Each of Managed, Beam and Isolated passed 32,792 generated calls, including 8,441 complete exception traces. This count excludes node monitors, list controls and connected consumers. The stripped driver contained no BEAM engine or image. The host selection passed 128 cases. Ambient graph order still differs on 50 Managed, 45 Beam and 50 Isolated inputs across 14 functions. The graph observations remain outside the ordered result.

[Core Erlang and SOFS](core.json) add 24,176 calls and 10,742 complete exception traces on each of the three routes. The six isolated production projects came from 4,359 indexed files and contain neither the interpreter nor the image tree. The helper selections include 115 cerl calls, four tree calls, 14 clause calls and 59 SOFS cases.

The [archived cerl input and two new captures](cerl.zip) differ in raw bytes. The [per-capture comparison](cerl.json) finds 96 and 90 changed bytes out of 3,193,036. All lie in the two unique identifiers and generated escript module name of three local functions in the literal-term inputs. The checker verifies the tuple of arities, indexes, empty environments and PID fields at those offsets. Each unmodified file independently passed 12,572 outcomes and 6,258 traces on each route. The repeated runs are excluded from the 24,176 count.

[I/O replay](io.json) exercised nine programs with the release libraries. Eight also ran against a separate source tree containing only six production projects. The stripped `zlib` and `rand` probes need five libraries and omit Kernel. The other six probes use all six libraries. The `rand-local` caller is intentionally linked. The [17 unmodified reports](io.zip) bind each run to its dependencies. The filelib worker records its live absolute path, so a new run can change its host digest. Every path was compared against the fresh OTP observation in the same directory. All 485 live results per route agreed. File effects, fixed cases and official suite requests matched the earlier captures.

The [register](../../../remaining-work/divergences.json) records the bounded `make_tuple/2,3` corrections. The broader `process_info/2` and `spawn_opt/4` contracts stay open. A working scenario does not certify an entire module or library.

## Reproduction

Use the pinned SDK, installed OTP and OTP source tag in the [integration guide](../INTEGRATION.md). Work from the repository root. Use a new output directory under the checkout. The tests need the prepared regex provider and Debug port executable. Do not mix DLLs from different builds.

```powershell
$part = "docs/validation/part-2748"
$heap = "$part/tuple-heap"
$out = "$pwd/artifacts/tuple-replay"
$env:DOTNET_ROOT = Split-Path $dotnet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_DefaultStackSize = "2000000"
$env:DOTNET_PROCESSOR_COUNT = "5"
$common = "-m:2", "-c", "Release", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false"
& ./tools/prepare-regex-provider.ps1 -Repository $pwd.Path
& $dotnet build tools/Native/Erlang.PortProbe -c Debug -m:1
& $dotnet build tests/Erlang.Tests @common --artifacts-path "$out/apps" -o "$out/tests"
py -3 -B docs/validation/part-2744/catalog.py "$out/tests" $dotnet "$out/regression"
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py "$out/regression/full.json"
& $dotnet build tests/Runtime/Erlang.NativeGc.Observations @common --artifacts-path "$out/gc-apps" -o "$out/gc"
& $dotnet "$out/gc/Erlang.Tests.dll" sourceLocation146
py -3 -B "$heap/replay.py" otp "$out/otp" --otp-bin "$otp/bin"
py -3 -B "$heap/replay.py" candidate "$out/current" --sdk $dotnet --release "$out/tests"
py -3 -B "$heap/verify.py" --source
```

The OTP mode recompiles three deterministic images, compares them to the fixtures, reruns the identity and stack checks, and re-creates every recorded ETF. The candidate mode runs all heap workers, three identity routes and the 78 physical checks. Use `controls` for just the latter. The four apply stack cases also run through the Release catalog. For the supplementary alias run, copy `tuple_alias.erl` to a fresh folder and replace `-export([run/3]).` with `-export([run/3,invoke/5]).` there. Run `erlc +deterministic tuple_alias.erl` from that folder. Check the digest against [the two images](dispatch/images.json) and confirm the instruction in `beam_disasm:file/1`. Copy the pinned `erts_debug.beam` from candidate mode into that folder. Run `escript identity.escript <folder>` using [the oracle](oracle/identity.escript), then invoke each release's `identity/bin/replay/Probe.dll <folder> direct dynamic list` with the pinned SDK. To reproduce the older failures, build the test project at `a71e36aa397275b11ecf20310e341e68de235a11` in a separate checkout. Use this revision's replay script and fixtures with that release directory.

```powershell
py -3 -B "$heap/replay.py" published "$out/before" --sdk $dotnet --release $published
& "./$part/direct-otp/run.ps1" -OtpCheckout $otpSource -OracleBin "$otp/bin" -DotNet $dotnet -Output "$out/direct" -WithTests -ObserveAtomOrder
```

For the CLR allocation experiment use the identity controller built by candidate mode. Set `TUPLE_ALLOCATION_PROFILE=1` and invoke `Probe.dll` with the current replay directory and `direct`. The fixture directory contains the two images. Use a fresh process for each run. For the control, replace only the runtime assembly in a copy of the controller directory with one built from the same source except for the single file named in [the measurement](allocation.json). Record the last column for each size and compare medians.

Use the three Core and SOFS replay commands from the [integration guide](../INTEGRATION.md#differential-replays) with `$mixed` set to the current Release output. Build the strict libraries from the six projects selected by `io/strip.py`. Run the [linked and pure I/O commands](../io/README.md) with the same inputs. For the extra cerl checks, pass each raw ETF from [the archive](cerl.zip) unchanged to the cerl driver in the Managed, Beam and Isolated invocations from [run.ps1](../cerl/run.ps1).

The [earlier reproduction guide](../ci-windows/README.md#reproduction) covers the two platform tools. Use the current output paths. Archived verification works without `--source` on later checkouts. A `--source` check always belongs to its own matching revision. GitHub status and review must be read independently on the current PR head.
