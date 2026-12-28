# Queued hibernation, saved locals and process generations

[beam_common.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/beam_common.c#L1580-L1603) first fetches signals. If there is already a message, the hibernation BIF schedules out and runs the requested MFA with the existing process heaps. [erts_proc_sig_fetch](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_proc_sig_queue.h#L1997-L2027) returns the number of messages. Control requests alone do not count as messages.

When a process does sleep, [garbage_collect_hibernate](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1012-L1136) calls [full_sweep_heaps](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1971-L2057) directly. It retires the old generation and keeps the previous minor count. The [ordinary major path](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1917-L1961) resets that count. The .NET changes preserve the policy and physical generation counters together without suppressing actual root tracing or off-heap retirement.

The ordinary wake path depends on the first real instruction requiring more space. [proc_lib:wake_up/3](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L342-L347) has a protected apply. Disassembly of the installed OTP 29.2.1 image shows `allocate 2,3`. The original worker saves the parent across receives, compiling to `allocate 1,1`. A second worker sends its only reply immediately and compiles to `allocate 0,1`. Disassembly of every fresh worker and the proc_lib image is enforced by `verify.escript`.

## Differential controls

The original 192 cases cross both `erlang:hibernate/3` and `proc_lib:hibernate/3`, a pre-existing two-message queue or a later wake-up, an empty or retained dictionary, zero, one or three explicit minor requests, process minimums 233 and 4,185, full-sweep thresholds 1 and 24, and both message queue modes. Each process announces readiness and waits for a start signal. The parent holds it at each sampling boundary. The child selectively receives release while wake and sentinel are still pending, verifies their order, returns its surviving dictionary item and terminates normally. For each phase the exact ordered `garbage_collection` list, `heap_size`, `total_heap_size` and `messages` are compared. Separate controls check links, monitors, status, the sleeping current function, retained data and termination. A native OTP verifier checks complete ETF equality, case uniqueness and the per-case promotion, threshold and capacity invariants.

Every original startup snapshot matched. Before the pending-message and counter corrections both .NET workers differed on 128 of 192 complete rows. For example, with a retained pair, minimum 4,185 and three successful minors, a queued proc_lib call returned `minor_gcs=0` and total capacity 4,185. OTP kept 3 and 4,197. On a later wake-up the same OTP child kept 3 while sleeping in 19 words, then reached 4 and 4,236 at the first allocation. .NET reported 0 while asleep, then 0 and 4,185. Both original output ETFs had SHA-256 `1A3E17F830800C38D58B4C2C7B37DD6984A57A625E913E5B1B3B7319F5136581`. The OTP reference had `5249F5E4B2112B11B5F2AE1E7F409F2D6E3469C8E7B09600905B7809909867FC`.

The initial worker is unchanged. Extra standalone fixtures under `frames` declare the actual saved-register requirement of their C# bodies with the existing internal frame and allocation interfaces. Both versions verify retained dictionary state directly while the child is held. The one-register version also sends the original final acknowledgement and its native ETF is identical to the initial reference. The zero-register native ETF has SHA-256 `92E192B19CEC24EF62475E94B8D8965D8F6D05D91288BC8050A5A5B7E828473B`. Native runs with one and two normal schedulers passed all 192 checks in each of the three variants.

After the queue correction all 31 hibernation catalogue tests passed. The .NET workers matched the 96/96 queued cases and every startup and sleeping snapshot in the remaining 96. Only their post-wake samples differed. Both intermediate ETFs had SHA-256 `A524F1766816D5EC3678F3D2DBA335FD60423F9D5349F4C72D157D8BBF6F968D`. The actor test independently verifies that the queued branch performs no physical collection and that the sleeping branch performs exactly one before wake.

## Deferring the first allocation

The OTP implementation of `hibernate/3` keeps the compact allocation until an actual instruction needs more space. For the managed `proc_lib:wake_up/3` that instruction is `allocate 2,3` after the guards. The runtime now releases the sleeping continuation without eagerly adding the ordinary heap minimum. The protected call makes its usual allocation check and, if necessary, performs an ordinary generational collection.

With deferred growth a Release build and the 31 selected hibernation tests passed. The 161 controlled lifetime rows remained exact with both the C# and BEAM worker. In the original queue comparison the BEAM worker matched 192/192. The C# host callback still differs in 48/192 rows, all for a cold `erlang:hibernate/3` followed by a callback without a declared saved register. Its full ETF matches the zero-local native control byte for byte. The original check keeps reporting this difference. A host delegate does not expose its CLR locals as BEAM Y registers.

Separate controls with a declared frame cover both register counts. The managed declaration is part of those fixtures only. A native disassembly gate checks the exact first allocation. The direct C# and original BEAM versions retain the dictionary, messages, saved parent for the second acknowledgement where applicable, and exact monitor and exit sequence. Their output includes complete, ordered `garbage_collection`, `heap_size`, `total_heap_size` and `messages` samples.

Both C# and BEAM workers matched all 192 rows in each explicit-frame control at `DOTNET_PROCESSOR_COUNT=1` on the mixed Release build. In each control all three ETF hashes matched. The native reference with one saved local remains byte-identical to the original reference.

## Replay

From the integrated checkout run these independently, with `$controlled` set to the successful controlled directory from [the preceding hibernation matrix](../prochib/README.md). Omit `--reuse` to rebuild from the current sources. Additional `--otp-only` runs require neither `--strict` nor `--reuse` and compare no .NET implementation.

```powershell
py -3 "$modules/procqueue/run.py" $hostPath $escript --strict --reuse $controlled
py -3 "$modules/procqueue/run.py" $hostPath $escript --strict --frame 0 --reuse $controlled
py -3 "$modules/procqueue/run.py" $hostPath $escript --strict --frame 1 --reuse $controlled
```
