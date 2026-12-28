# Live heap minima and ordinary binary movement

## Replay

The run checks the minimum flags and ordinary binary movement together. Keep the sibling `managed/NoOriginal.targets` for the strict comparison. See [integration and replay](../INTEGRATION.md).

Run from the source root. Set `$hostPath` to the checked SDK host, `$escript` to the pinned OTP 29.2.1 executable and `$modules` to the parent of this folder.

```powershell
py -3 "$modules/minflags/run.py" $hostPath $escript
if ($LASTEXITCODE) { throw 'Live minima comparison failed' }
py -3 "$modules/minflags/run.py" $hostPath $escript --strict
if ($LASTEXITCODE) { throw 'Strict live minima comparison failed' }
```

Use `--root <path>` to select a different source checkout and `--debug` for Debug. Each run builds into an isolated folder, records hashes and executes the same test at one and two normal schedulers. Each exact result is compared first in .NET, then by decoding both ETF files on ERTS.

## Changes and source evidence

OTP 29.2.1 [bif.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L2114-L2147) checks nonnegative native smalls, rounds each minimum up to a heap class and applies the VM floor at the time of the call. The process keeps its own overrides across VM default changes. A single immutable policy snapshot is published to both the actor and its collector. Repeated `process_info` selectors and `garbage_collection` read the same pair of minima.

[erl_gc.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1887-L1913) charges the existing source allocation and the requested new destination when checking the maximum. A larger minimum changes the target of the next collection. Existing capacity remains observable until then. The probe starts a process with a 233-word heap and raises its minimum to 4,185. A 3,000-word cap kills the child on the next full collection. An 8,000-word cap permits the collection. Counting the new floor as existing allocation would wrongly kill both.

The initial binary limits come from the spawn policy in [erl_process.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L12563-L12608). [Minor](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1820-L1822) and [major](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L2055-L2057) collections resize binary limits only while sweeping an off-heap chain. [The growth and shrink decision](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L2923-L2968) uses the actual previous block size before applying the new floor. [Full collection](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L3288-L3297) also resizes the old binary limit from the previous young pressure. Tests retain a 4,096-byte payload, promote it with 512 virtual words, reduce the minima, drop the last root and check both limits through later empty sweeps.

The binary movement delta admits an entire private, read-only process chain only when no live borrow or explicitly published address can hold the links. It moves real BinRef cells, preserves binary data leases and rewrites the chain head, links, address index and each retained SubBits origin under the heap gate. A raw address capture always pins the block. Resource, magic, writable, unpublished, literal and detached chains retain their existing address restrictions. A managed test uses the repository's NIF resource test provider with a real allocated payload and a null destructor. It checks the payload pointer, unchanged linked addresses, byte reads after the initial native owner releases its interest, and final retirement. No external NIF library ran.

## Observed results

The Release test subset passed 58 of 58 on `23118385 + mr15 + minflags + binmove`. Seven new cases cover the process, snapshot, limit and movement paths. Include the following case pattern when selecting the permanent harness checks.

```text
^runtime/(ordinary-binary-move/|process-flag/heap-minima|copying-gc/|process-info-default-supported-subset-public-registration|resource-policy508/|spawn-resource540/|raw-header571/|native-magic576/|resource-bits(577|583)/|binary-owned512/|fullsweep-zero-real-major-collection|statistics-ordinary-refc-writable|statistics/(ordinary|owned)-(source|beam)-target-safe-collection-requests|atomics586/|counters596/(real-process|old-magic|foreign-before|guest-retirement|active-pin|host-custody|public-dictionary)|source511/composed-binary)
```

The comparison observes 71 live steps, 12 complete invalid-argument stacks and two monitored maximum-heap outcomes per profile. Live steps include every return term, both minima, physical heap size, the young and old binary block sizes and pressure, and promoted heap occupancy. A local payload comes from `binary:copy/2`. Explicit collections isolate the destination and virtual-heap rules from the automatic collection threshold after invalid calls.

| Source snapshot | Release profiles | Evidence matrix | SHA-256 |
| --- | ---: | --- | --- |
| `23118385 + mr15 + minflags + binmove` | 4/4 | `artifacts/hp/artifacts/heap-minima-uk6cv3dy/matrix.json` | `F1BDCD99AF7A7FCCB876310349BE8808A86CBC871D5F0EEB3D7FBDCE6C62B5E9` |
| `9cf8cb17 + merged2` | 6/6 | `artifacts/hi/artifacts/heap-minima-3udrd0is/matrix.json` | `15B5179A5C60C72EFE7363D44C9CB65CBDA81AE8C9A70AF27CF460D34CCA2D07` |

The second matrix includes two guarded profiles built without the interpreter, any BEAM input file or the embedded OTP helpers. The other profiles execute a selected managed worker or the newly compiled original worker on .NET. The BEAM worker uses the registered managed binary module. No original worker runs on a guarded profile. The matrix records actual runtime assembly hashes.

## Open observations

Preserve the initial 69-step sequence via the following separate command. A mismatch produces a nonzero exit after collecting each profile.

```powershell
py -3 "$modules/minflags/run.py" $hostPath $escript --strict --uncontrolled
```

The raw version sends a 4,096-byte portable binary, stores it in the receiving process dictionary and runs consecutive invalid changes without intermediate full collections. In the first comparison the published BinRef kept the 2,586-word slab alive even after the minimum returned to 233. Both .NET paths match on those five steps after binary movement. Two further differences were observed before the explicit checkpoints. The host C# receive and dictionary boundary can charge a second BinRef until the next full sweep. A run of four bad arguments triggers automatic collection earlier on ERTS. The initial input, source and failing observations remain in `artifacts/minflags/first-difference`. This package makes no equivalence claim for those triggers, for handoff of externally held pointers, or for large segmented heaps beyond the current packing limit.

On the `merged2` snapshot, the separate command failed all six profiles. There were 11 differing live steps in each BEAM profile and 22 in each managed and strict profile. Every exception stack and peak outcome matched. The preserved matrix `artifacts/hi/artifacts/heap-minima-1i3w15ut/matrix.json` has SHA-256 `94F40C5132D7E878C048477BF78CE4A57BB9DC1521FC3F9848898F851D23E0B2`. This is an independent failure record. It remains distinct from the 71-step scenario with explicit GC points.
