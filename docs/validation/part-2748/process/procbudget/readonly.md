# Readonly binary hibernation

## Oracle and the reported total

These checks target OTP 29.2.1 on a 64-bit runtime with a freshly allocated 512-byte binary retained in a process dictionary. The binary contributes 64 words to `include_shared_binaries`. There is one live BinRef for this payload in the logger tests.

The [ordinary major collector](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1880-L1915) checks the projected total before commitment. The [minor collector](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1437-L1465) adds the old and young destination reserves to the live source and may reject both without committing either. [The limiter and reporter](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L3738-L3802) add binary overhead to a local variable used in the comparison. The notice receives the original total. The monitor and message checks below exercise that distinction.

| Operation | First accepted without overhead | First accepted with overhead | Logged total | Queue | Heap block | Old block |
|---|---:|---:|---:|---:|---:|---:|
| Explicit ordinary major | 466 | 530 | 466 | 0 | 466 | 0 |
| Minor in `proc_lib:wake_up/3` | 303 | 367 | 303 | 1 | 257 | 51 |

The tuple below is one line from `readonly.escript` on the pinned VM. The selector is `{Kill,Log,Shared,Limit}`. The observed value contains the sleeping and active `{heap_size,total_heap_size,minor_gcs}` triples, monitor reason and four notice fields. The lower row crosses the limit solely due to shared overhead. In the next row the same total and overhead exactly fit.

```erlang
{{true,true,true,366},{{24,24,0},none,killed,{303,1,257,51}}}
{{true,true,true,367},{{24,24,0},{233,284,1},normal,none}}
```

The original failed hypothesis that 367 would be logged is retained in the first raw capture. Its ETF is identical to the successful replay. The updated check requires 303 exactly. The same rule was independently checked outside hibernation at 529 and 530.

In this directory, use the pinned OTP bin path in `$bin` and a fresh output directory in `$out`. Repeat in a second directory with `+S 2:2`. Each escript installs its own temporary logger, verifies every record and restores the prior logger.

```powershell
$env:ERL_FLAGS = '+S 1:1 +SDcpu 1:1 +SDio 1 +A 1'
New-Item -ItemType Directory -Path $out | Out-Null
& "$bin/erlc.exe" -o $out ./policy/proc_budget.erl ./policy/proc_log.erl
& "$bin/escript.exe" ./policy/notices.escript $out "$out/notices.etf"
& "$bin/escript.exe" ./policy/ordinary.escript $out "$out/ordinary.etf"
& "$bin/escript.exe" ./policy/readonly.escript $out "$out/readonly.etf"
Get-FileHash "$out/*.etf"
```

| Script | Cases per profile | SHA-256 on one and two normal schedulers |
|---|---:|---|
| `notices` | 96 | `231A39FE3B7070F61EB06B85D65D86BD8D314E158851A7630AA741AE7A04E4C9` |
| `ordinary` | 24 | `923AE2EBC08FEF5634A1420D36DC441B13D586FDB979A30001BE1C44045810E8` |
| `readonly` | 72 | `8424521B27F48D385967BBF141801955119B898479188161B7E95EA8835627D1` |

The readonly matrix uses limits 232, 233, 234, 302, 303, 304, 366, 367 and 368 crossed with both settings of kill, logging and shared overhead. The 232 cases require `badarg` at spawn. Four accepted 233 warning-only workers are interrupted after reaching the awake barrier. Every other survivor is released normally. The ordinary matrix uses 465, 466, 467, 529, 530 and 531 with both killing and shared settings and logging enabled.

## Physical model and guards

[OTP hibernation](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1012-L1135) first copies into a temporary area and then into an exact-size heap with the reserved words and stack. OTP explicitly documents its reason for avoiding a final shrinking realloc. The .NET path uses a different allocator strategy for limited processes. It preserves the independent source-plus-destination limit on ordinary copying. A validated single native slab can instead be compacted to a prefix and contracted before the saved continuation is installed. Only successful physical shrink permits the smaller size to replace the pre-sweep total at the hibernation check. Failure preserves the prior capacity and live links. The shared charge is still applied. This is a claim about real process slab words and native links. Process RSS and allocator-internal fragmentation are outside these checks.

A typed move validates every reservation and raw kind against the slab, every owning block, the off-heap linked list, the SubBits descriptors and their origin headers. Permitted nonbinary layouts are rooted cells and the validated private dictionary tuple. Raw addresses, borrowed frames, NIF resource headers, writable bindings, mutable flags, unexpected layouts, multiple slabs and active BEAM stack words prevent this contraction. During movement the heap gate remains held. Ascending leftward copies preserve handles. The origin and next pointers are rewritten even if native resize declines. The payload address and reference counts do not change during relocation.

On the first minor after waking, an early shared-overhead rejection requires a root trace proving that all charged headers survive. A provisional import header cannot establish that proof. A nonmoving fallback can promote the compact source only if every remaining block is old and the actual old destination fits beside the entire live source. The original slab is retired before acquiring the minimum young slab. A final warning-only overrun additionally requires explicit per-process `kill=false` and is bounded by the host maximum including outside charges.

The two-header alias control retains a slice and two independent BinRefs referencing one native binary. It requires two 64-word charges. The protected copy peak is 26 + 51 words. The test rejects 76, rejects a final overrun with killing enabled, rejects an exhausted host allowance, and requires real promotion at 77 with explicit warning-only policy. The alias remains readable after the other roots disappear. The no-alias control also checks that the dead header cannot authorize early rejection. The pin and borrow controls must keep the original 233-word allocation. Separate mailbox controls hold prepared recipient graphs until registration disappears for both message placement modes. They check the increments and retirement of the native leases before and after the unpublished message is disposed.

## Physical replay

Use the [unchanged 288-case physical profile](README.md#physical-sampling). After the original `physical.py` gate, run the extra verifier on each emitted JSON report.

```powershell
py -3 ./physical.py "$work/managed-n1.stderr" "$work/managed-n1.json"
py -3 ./binary_physical.py "$work/managed-n1.json" "$work/managed-n1-binary.json"
```

The independent assertion covers all 12 sampled 512-byte rows. During sleep it requires the seven contiguous blocks, ten roots, three headers, six numeric words, one saved continuation and four free words in a 24-word slab. Held minor survivors must retain a real 51-word old slab with four roots, three headers, six numeric words and 38 free words. Their young slab must have 233 words. The raw physical sum includes any separately recorded BEAM source locations. The active and retained samples give a lower bound on the duration of simultaneous allocation. Killed rows must have no active sample. Every lane must retire the worker to zero capacity.

## Results from the mixed Release build

The initial run passed 42 of 44 catalogue cases. Two new reflection helpers called `TryGetResourceBinaryNode577` without the required heap gate. The runtime rejected both inspections. The test helper now takes the actual owner gate, including when the destination belongs to a different heap. The production guard remains in force. The subsequent Release build reported zero warnings and zero errors and listed 10,923 cases. All 44 selected cases passed, including all existing hibernation tests, process trace defaults and ordinary binary relocation. The dedicated managed-only policy case covers 36 combinations with logging enabled, one crash through a direct `erlang:hibernate/3` wake and the warning-only explicit kill path. Full native oracle logging coverage includes the corresponding cases with logging disabled.

The original `hibwarn` captures remain as negative controls. On the same 36 selected ETF rows C# had matched 30 and the guest BEAM worker 24. The additional physical checker rejected both historical captures. It reported 58 and 179 individual failed predicates respectively, with multiple predicates per row.

Both workers now matched all 36 sampled result terms against the original 288-row oracle. Their selected 36-row ETF files both had SHA-256 `ECCF549FBA76AA13236C818DF3B7EFAAE31A8ACCDD412C2F2A83675CBC0C5CAF`. Both passed the unchanged physical gate, with 27 surviving samples, and the new 12-row binary layout check. Of the binary workers nine reached the active and retained barriers. The other three had a matching killed outcome. Worker capacity reached zero after every monitor result.

| Worker | Held binary interval range | Shared, kill=false, limit 233 | Old / young words | Additional source metadata at this barrier |
|---|---:|---:|---:|---:|
| C# in mixed build | 40.2279–150.8761 ms | 69.9626 ms | 51 / 233 | 0 |
| Guest BEAM in mixed build | 44.8766–71.2217 ms | 49.4891 ms | 51 / 233 | 233 |

These intervals describe the sampled execution on the local machine. The two mixed lanes share the same managed `proc_lib` implementation. They differ in the worker executing the code before and after hibernation.

## Wider controls and the global GC counter

The unchanged 40-row budget and 40-row detail probes matched in both mixed workers. Their respective reference and output ETF digests were `85A0798131561456DDB2FA71779C960BB9EF4F8A51006AAC51B77F8F45992C33` and `9B0FBD4738F9C52ED3F596F17BF0EDC0D26A727F6302A7A5C317539E3F41C5B4`.

The original `policy` reference with SHA-256 `DA78A1FAF98053F56A303D140A555E07E4E48D0D0B6B7B5E320EA90A20F20FE3` still fails two of 288 exact comparisons in each worker. In `{erlang,233,245,24,false,false,0}` and `{erlang,233,246,24,false,false,0}` both workers observed `{0,0}` for the change in VM-wide GC statistics during sleep. OTP recorded `{1,163}` and `{1,290}` respectively. Every other field, including the worker's own GC and heap snapshot, matched. Both full failing receipts remain available.

On immediate replay with one scheduler, OTP attributed `{2,453}` to the `{erlang,376,376,0,true,true,0}` interval. With two schedulers it recorded `{1,163}` at `{erlang,233,258,24,true,false,0}` and `{1,290}` at `{erlang,233,233,24,false,true,0}`. Thus the same 453 words occur in different windows on successive OTP runs. These are real global counts and this evidence does not identify the collecting process.

The separate `settled` control differs only by a 1500 ms wait after loading the fixture in the reference VM. No fields or cases are omitted. Both scheduler configurations and both mixed workers matched all 288 rows with ETF SHA-256 `52FAC5CDF95D07585E319BD45C6DA11CF3B91766DB03D776E8C4A76A00DA2DB1`. Keep the original and settled controls separate when reporting or repeating results.
