# Ordered process dictionaries

OTP 29.2.1 enumerates occupied buckets and prepends entries. The relevant code is in [erl_process_dict.c](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/erl_process_dict.c#L508-L625). An Erlang BIF called by a hosted actor previously enumerated the public dictionary. The guest and process inspection paths already used the bucket view. The BIF snapshot now uses the same bucket traversal under the dictionary lock and exports portable copies after releasing it. Public .NET enumeration keeps insertion order.

## What changed

The [original replay](../../part-2748/process/dictionary/run.py) recorded the following differences on each build. Each row counts calls within one stream. No sorting is applied.

| Function | Before | After |
| --- | ---: | ---: |
| `get/0` | 204 | 0 |
| `get_keys/0` | 204 | 0 |
| `get_keys/1` | 195 | 0 |
| `erase/0` | 7 | 0 |

[History](history.json) separates the initial run, the host fix and the subsequent collision corrections. After the host fix, a collision followed by a replacement still displaced an immediate value if a private pair could no longer be mutated in place. In a three-key chain (0, 8, 16), collecting and replacing a float under 0 with integer 1 gave `[8,16,0]` in this case. OTP returns `[0,8,16]`. Replace an immediate in the existing position even when allocating a fresh pair. Reinsert a boxed value at the head. The storage check still protects shared pairs. Local and external identifiers contribute different cases.

The bucket used for an atom depends on its ordinal **in the target runtime**. A host writing from a different runtime can have registered the same names in the opposite order. The regression reverses registration order and checks every slot. [The OTP control](source/atoms.escript) allocates eight fresh atoms and tries both insertion orders against integers 0 through 7. Its [one-scheduler](atom-homes-1.txt) and [two-scheduler](atom-homes-2.txt) runs check the low three bits of each fresh ordinal. No numeric OTP atom index is hardcoded into the runtime.

## Verification

| Script | Operations | Self snapshots | External snapshots | Differences after host fix | Final differences |
| --- | ---: | ---: | ---: | ---: | ---: |
| Canonical | 1,635 | 314 | 0 | 0 | 0 |
| Canonical with inspector | 1,635 | 314 | 314 | 0 | 0 |
| 297 replacement vectors | 4,753 | 1,188 | 0 | 300 plus 120 snapshots | 0 |
| 108 identifier vectors | 1,729 | 432 | 0 | 170 plus 68 snapshots | 0 |

The actor waits for the external inspector's reply before the next operation. The two canonical profiles repeat the same calls. Each extended vector includes 16 calls, with an initial clear outside the loop. [Saved ETF](streams.zip) contains the inputs and unmodified outputs. Independent OTP captures on one and two schedulers agreed. The [mixed](mixed/report.json) and [stripped](stripped/report.json) reports identify the six runtime DLLs. The latter ran in strict mode with zero pinned images. The [25 focused tests](dictionary-selected.report.json) are part of the full suite.

The additional `proc_lib` observer went from 0/18 to 18/18. All 18 earlier guest streams retained their prior bytes across the dictionary changes. For example, the dynamic original BEAM caller matches 138/138 records while the managed and strict callers match 46/138. Remaining heap differences stay open. Atom order across unrelated module histories remains an input.

## Replay

In the repository root, set absolute paths as in [the package instructions](../README.md). Use the ordinary Release tests directory for `$mixed` and the directory of the independently compiled isolated language runner for `$stripped`. Supply a fresh output path.

```powershell
& "$part/dictionary/run.ps1" -DotNet $dotnet -Otp $otp -Mixed $mixed -Stripped $stripped -Tests $mixed -Repo $pwd.Path -Output "$out/dictionary"
& "$otp/bin/escript.exe" "$part/dictionary/source/atoms.escript" "$out/dictionary"
```
