# Part 2748 follow-up for PR 175

The [Windows DETS job](https://github.com/develmax/Erlang.Net/actions/runs/52158152151/job/161284544766) on [bb733c63](https://github.com/develmax/Erlang.Net/commit/bb733c63bc11169ee519e3896cd4de8f8d10c068) stopped at the assertion `pread preserves cursor`. Both paths below run on the .NET runtime. The OTP executable supplies a separate reference.

## File positions

The [oracle](cursor.escript) opens the same three-byte payload on a raw descriptor and through the file server. Positions start at 3, after reading the full payload. [The observed Windows values](platform.json) agree with the following expectations in the [platform runner](../../../../tools/Validation/Erlang.DetsPlatform/DetsPlatformRunner.cs).

| Interface | Read at 0 | Read at 8, EOF | Write at 1 | Next sequential read |
| --- | ---: | ---: | ---: | --- |
| Raw, Windows | 1 | 1 | 2 | byte 255 |
| Raw, Unix, source expectation | 3 | 3 | 3 | EOF |
| File server | 1 | 8 | 2 | byte 255 |

On Windows, the raw read updates the position after a successful transfer. EOF without a transfer leaves it alone. Unix uses positioned operations. The file server seeks before the read, including at EOF. See [Windows](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/nifs/win32/win_prim_file.c#L708-L724), [Unix](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/nifs/unix/unix_prim_file.c#L393-L424) and [the server](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/kernel/src/file_io_server.erl#L254-L280). Server reads reach `net_kernel:dflag_unicode_io/1`. Only this image receives permission for the declared `crypto` import outside Foundation. The probe never starts crypto.

The [old POSIX helper](prior-posix/Program.cs) returned an empty binary for every zero-byte read before consulting the descriptor. [The correction](../../../../src/Runtime/Erlang.Runtime.Core/Services/FileSystem/PrimFilePosixOperations.cs) lets the OS report an error or zero bytes. [The OTP NIF](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/nifs/common/prim_file_nif.c#L740-L742) maps a zero-byte result to EOF. A buffered sequential read of size zero still succeeds. The platform checks cover sequential, positioned and vector reads, both kinds of descriptors, offsets inside and beyond the data, subsequent writes, truncation and close. The prior fast path was invoked on Windows before any OS call. Only a real Unix run can validate that platform.

For sparse `ram_file` data, the previous binary reply overflowed at 268,435,456 bytes. The [driver](../../../../src/Runtime/Erlang.Runtime.Core/Services/FileSystem/RamFilePortProcess.cs) checks the actual clipped result before reading the pages. The representable maximum is 268,435,455 bytes with the current signed bit count. The managed and linked regressions require `enomem` from larger binary replies and verify cursor preservation, recovery and bounded reads. [OTP](bounds.escript) confirms clipping, sparse access, argument rejection and position on small results. The [large oracle run](large.escript) used a 268,435,456-byte file. OTP returned all bytes for get_file/1, pread/3 and read/2. It preserved positions 0 and 0 for the first two and advanced the last to 268,435,456. [The result](large.json) records sizes, boundary bytes and cursors. It retains no large payload. All three signatures remain open in the [register](../../../remaining-work/divergences.json).

## Runtime and memory

Two [allocation profiles and initial timings](timing.json) preserve the failure after fixing just the cursor assertion. Binary handle discovery and distributed name observation repeatedly walked list prefixes. Immutable local cons and tuple trees now keep a positive witness for an actual inline binary. Only the owning heap with its gate held may use the proof. A mixed list resumes traversal at its first unproved tail. Each distinct lease retains the real inline sentinel. The collector still visits physical cells and transfers live references. A two-item tuple snapshots both children before traversal.

* In 32 retentions of the mixed 1,024-element list, visits fell from 32,928 to 160 and thread allocations from 6,829,568 to 64,512 bytes with the same three handles. Compare [published](leases/published.json) and [current](leases/final.json) results. [Prior](leases/prior.json) and [intermediate](leases/next.json) observations preserve development history. Timing is a local measurement.
* [Mixed tails](tails/final.json) at depths 1, 32 and 257 exercise failed adoption, rollback, stale access and final retirement. The fixture uses the existing managed resource controls.
* A nonmoving full sweep under a 233-word warning policy could keep a live former promotion slab labelled `old_heap`. After hibernation this stale label rejected another promotion. The [arena](../../../../src/Runtime/Erlang.Runtime.Core/Storage/Memory/NativeAllocationArena.cs) reclassifies the exact allocation under its lock, retaining the address and byte count. It also restores ordinary ownership if the subsequent young allocation fails after a committed shrink or binary relocation.
* The [comparison](repromotion/comparison.json) uses four sets of [inputs](repromotion/inputs.json). The published and current distributions completed 4/8 and 8/8 direct controls, 8/16 and 16/16 real message wakeups, and 0/4 and 4/4 forced allocation failures. The same difference appears when switching only the runtime with a common Terms assembly. The new runtime requires the matching inline accessor, so an earlier attempt against the old Terms assembly failed before promotion. The fault controller temporarily sets an invalid minimum at the allocation boundary and restores it in a finally block. It does not exhaust host memory. All [24 invalid owner, address, length and kind requests](repromotion/guard.json) were rejected.
* The [final Debug trial](platform.json) on three logical processors completed in 253.425 seconds. Managed DETS passed 123 checks and original BEAM passed 124. Each worker retains its five-minute limit. The three file formats, both sets of 21 whole primary scenarios and the portable deletion check passed. Earlier timeouts, including under parallel build load, remain visible.

## Integration

The [source census](gate/census.json) records 5,269 compilation files. [The updated references](gate/updates.json) contain 677 adjustments including 526 stale sealed byte counts. Four workflow files change digest pins only. [Verification](gate/bindings.json) covers 31,158 references across 6,959 files. The [initial census](census.json), [first focused tests](focused.json) and [11,132 successful cases](gate/initial-coverage.json) describe the earlier correction. The [current focus](gate/focused.json) covers 50 cases.

The [direct module replay](gate/direct.json) ran after switching PowerShell locations with a relative output path. Both path lookups now use the active provider. All 117 generated files including the manifest matched the tree. The previous 111 module bodies and all 16 original inputs matched. All 128 selected host tests passed. Managed, original BEAM and isolated C# each matched 32,792 generated calls and 8,441 exception stacks with the specified atom order. With ambient order the three results were 3,247, 3,252 and 3,247 of 3,297. The same 14 graph functions remain open. The full debug suite image was prepared only.

The [new inventory](gate/inventory.json) changes assembly identities only. It preserves 190 direct C# module providers and 3,120 of 43,369 ordinary exports. The original 24 ledger differences remain open. The supplementary register contains 29 bounded fixes and ten open signatures including the three large replies. Both hibernation signatures still require their other observations.

## Complete Release catalog

The [first run](gate/history.json) identified six missing-fixture failures in one partition of a clean worktree. The regex case searches ancestors of the test assembly for the official OTP provider record. Five port cases start a separate Debug probe at the repository-relative path. Restoring the verified provider metadata and building that project corrected the [regex](gate/regex.json) and [port](gate/port.json) cases on the original Release DLLs. The history preserves failure messages and frames with local checkout prefixes removed.

The whole platform partition then passed 8,119 cases. [Coverage](gate/coverage.json) combines that run with the original 1,718 terms and 1,298 tooling cases in the original catalog order. All 29 DLL hashes were stable. The [11,135 results](gate/full.json) contain every earlier case in order and four new entries. The isolated controls contribute no extra catalog credit.

## Reproduction

Use a clean Windows x64 worktree and the versions from the [integration guide](../INTEGRATION.md). Run from the checkout root in PowerShell 7.4 or later with the SDK, OTP installation and pinned source paths set as in that guide. Keep the test assembly below this checkout so that provider lookup finds its inputs. Use fresh output directories. The documented provider preparation verifies the pinned Windows archive.

```powershell
$part = 'docs/validation/part-2748'
$check = "$part/ci-windows"
$out = "$pwd/artifacts/verify-175"
$release = "$out/tests"
$env:DOTNET_ROOT = Split-Path $dotnet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_DefaultStackSize = '2000000'
New-Item -ItemType Directory "$out/oracle" -ErrorAction Stop | Out-Null
& "$otp/bin/escript.exe" "$check/cursor.escript" "$out/oracle"
& "$otp/bin/escript.exe" "$check/bounds.escript" "$out/oracle"
# Reserve memory for a 256 MiB file and a reply of the same size.
& "$otp/bin/escript.exe" "$check/large.escript" "$out/oracle"
& ./tools/prepare-regex-provider.ps1 -Repository $pwd.Path
& $dotnet build tools/Native/Erlang.PortProbe -c Debug -m:1
& $dotnet build tests/Erlang.Tests -c Release -m:1 --artifacts-path "$out/apps" -o $release -p:UseSharedCompilation=false -p:NuGetAudit=false -p:BuildInParallel=false
py -3 -B docs/validation/part-2744/catalog.py $release $dotnet "$out/regression"
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py "$out/regression/full.json"
py -3 -B "$check/verify.py" --parent
py -3 -B "$check/verify.py" --source
```

Run the two [platform workflow](../../../../.github/workflows/dets-platform.yml) commands after their Debug builds. Replay the generator with a relative output path. The scripts refuse an existing output directory.

```powershell
foreach ($name in 'Erlang.DetsPlatform','Erlang.PrimFilePlatform') {
    & $dotnet build "tools/Validation/$name" -m:1 --artifacts-path "$out/platform"
}
& $dotnet "$out/platform/bin/Erlang.DetsPlatform/debug/Erlang.DetsPlatform.dll" . "$out/data"
& $dotnet "$out/platform/bin/Erlang.PrimFilePlatform/debug/Erlang.PrimFilePlatform.dll"
& "./$part/direct-otp/run.ps1" -OtpCheckout $otpSource -OracleBin "$otp/bin" -DotNet $dotnet -Output artifacts/direct-175 -WithTests -ObserveAtomOrder
```

For ownership comparisons, build the previous Release test project at `bb733c63` in a separate checkout. Set `$published` to the resulting directory in this shell. [The controller](repromotion/replay.py) runs the same executable for all four sets of assemblies and checks the original failures. The other probes use the current dependencies, except for the old POSIX shortcut.

```powershell
py -3 -B "$check/repromotion/replay.py" $dotnet $published $release --output $out
foreach ($case in 'repromotion/guard','leases','tails','prior-posix') {
    $deps = if ($case -eq 'prior-posix') { $published } else { $release }
    $build = "$out/$case"
    & $dotnet build "$check/$case/Probe.csproj" -c Release -m:1 --artifacts-path $build "-p:RuntimeAssemblies=$deps"
    $dll = "$build/bin/Probe/release/Probe.dll"
    if ($case -eq 'tails') {
        & $dotnet $dll "$release/Erlang.Tests.dll"
    } else {
        & $dotnet $dll
    }
}
```

The [checker](verify.py) validates archived results by default. `--parent` reads the original registry at `bb733c63` using Git and runs its historical 11,131-case checker on that snapshot. The live registry contains three additional open entries and is checked with the 11,135-case results. Use `--source` on the corresponding correction tree to verify live source identities and byte counts as well. Review GitHub checks against the current PR head separately.
