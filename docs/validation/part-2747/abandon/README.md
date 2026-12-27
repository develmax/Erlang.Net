# When a spawn request can be abandoned

The [local spawn and capacity implementation](../spawn/README.md) removes the pending entry for already-created local children. A local request now queues its ordinary success message while creation still holds the runtime lock. A suppressed success does not need a pending mailbox entry. The distributed pending table, its owner checks and teardown stay intact.

## Source and observed behavior

| State | OTP 29.2.1 observation | Source |
| --- | --- | --- |
| Local public or internal request, before any mailbox scan | The caller receives a reference after local creation. Abandonment returns `false`. A requested monitor can immediately be removed with `demonitor(Ref,[info])`. A priority monitor does not move the success reply ahead of an earlier ordinary sentinel. | [Local BIF](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L1074-L1162), [local creation](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L12956-L12977), [ordinary queue](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L13146-L13198) |
| Distributed request awaiting a reply | A foreign process returns `false`, the owner returns `true` once and `false` on repetition. The same pending rule applies with or without a link. | [Pending target created on the distributed path](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/dist.c#L6111-L6125), [pending monitor bit](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_monitor_link.c#L930-L949), [owner lookup](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L1166-L1208) |
| A linked remote creation succeeds after abandonment | The child receives `{'EXIT',Owner,abandoned}` if it has already installed `trap_exit`. The owner receives no reply or requested DOWN. The unlinked child can still run and communicate. | [Abandoned reply handling](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_proc_sig_queue.c#L5779-L5833) |
| Success delivered or failure complete | Abandonment returns `false`. The monitor on the completed remote success still reports normal termination. | [API and completed requests](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L11474-L11516) |

## Checks and original contract

The previous local tests treated every request as pending until the caller selected a mailbox item. They expected an immediate `demonitor(...,[info])` failure, successful abandonment and an abandoned exit for an already-created local child. Before the correction, the old six host checks passed and both managed and mixed BEAM probes failed on the first request. The original test executable with the corrected runtime passed four out of six. Its two exact failures are retained in `artifacts/hi-abandon-negative.json`. The unmodified test sources are in `artifacts/base-abandon` and the original positive run in `artifacts/hi-abandon-before.json`. The first local C# and BEAM observations are retained in `artifacts/abandon/first-difference`.

The corrected host checks require a local refusal, an exact success reply and surviving local link or monitor. The existing generated race case now requires the exact local reply followed by the matching DOWN. The new `runtime/connected-pending-spawn-abandoned-linked-child` case retains the positive branch on two .NET nodes. It holds a real encoded reply, checks the foreign caller and repeated calls, verifies the abandoned linked exit after `trap_exit` and proves a clean caller mailbox after the peer's independent DOWN. Both the public local check and the pending remote check execute 64 times. The original connected cleanup check still requires a non-trapping child to terminate with reason `abandoned`.

The focused Release catalogue passed 120 of 120. A separate 83 of 83 source fixtures compiled into C# and executed on .NET, including the exact abandonment case. The latter catalogue names start with `oracle/compiled-module/` and their test body runs the generated C# against its declared expectation. This is separate from the live OTP comparisons. The selection regular expressions were as follows.

```text
^runtime/(process-table-|.*spawn|ordinary-binary-move/|process-flag/heap-minima|copying-gc/|process-info-default-supported-subset-public-registration|resource-policy508/|spawn-resource540/|raw-header571/|native-magic576/|resource-bits(577|583)/|binary-owned512/|fullsweep-zero-real-major-collection|statistics-ordinary-refc-writable|statistics/(ordinary|owned)-(source|beam)-target-safe-collection-requests|atomics586/|counters596/(real-process|old-magic|foreign-before|guest-retirement|active-pin|host-custody|public-dictionary)|source511/composed-binary)|^HOST/internal-spawn429-|^runtime/connected-.*(reply|owner-death|abandon)|^mfa/erlang:spawn
^oracle/compiled-module/(erlang-spawn-request|internal-spawn429)
```

## Reproduction

Use the paths in [the integration guide](../INTEGRATION.md).

```powershell
py -3 "$modules/abandon/run.py" $hostPath $escript --strict
if ($LASTEXITCODE) { throw 'Local request comparison failed' }
$erl = Join-Path (Split-Path -Parent $escript) 'erl.exe'
foreach ($normal in 1,2) {
    py -3 "$modules/abandon/remote.py" $erl --count $normal --tries 4
    if ($LASTEXITCODE) { throw 'Isolated OTP pair failed' }
}
```

The first command runs 60 exact rows per .NET profile with one and two schedulers. The twelve option combinations include plain and linked creation, priority monitoring, a custom tag, three alias modes and reply suppression. It checks `spawn_request/2,3,4,5` and the internal `erts_internal:spawn_request/4` dispatch used by original imports. The internal hook is captured through the same private diagnostic API as the existing host test. It does not imply a new public export. All six Release profiles passed, including a build with no interpreter, original files or pinned runtime images. The matrix is `artifacts/hi/artifacts/abandon-local-li4vsiak/matrix.json` with SHA-256 `703C35DEF9B287E612457767B7FB96FBFF005B8A2D78AD97BCD966308C06539D`.

The second command starts two temporary OTP 29.2.1 nodes per trial. All listeners bind to 127.0.0.1. A private endpoint module replaces epmd, so no shared epmd is used. The temporary credentials stay in process memory. The Python harness forwards plain loopback test traffic unchanged and records only status lines. It pauses replies after the stock OTP connection succeeds, then resumes them once the child has enabled exit trapping and the owner has abandoned its pending request. Neither timing nor polling is used as proof of message absence. An independent monitor and the completed request establish the final signal barriers. Both VMs and the forwarding threads finish before the next trial.

The initial experiment held connection setup and suspended the owner. The scheduling of the child's trap installation remained uncontrolled. Each one and two scheduler run observed a successful abandoned exit followed by a trial that did not deliver the child's ready signal. Logs in `artifacts/abandon-loopback-qu1w7rv7` and `artifacts/abandon-loopback-73xgbu8g` retain this difference. Those observations alone do not establish which event killed the child. The explicit response barrier passed eight of eight independent pairs, recorded in `artifacts/abandon-loopback-_1_slqg6` and `artifacts/abandon-loopback-0suezw9e`. This covers the controlled pending and completed branches. It is not a general distribution timing guarantee.
