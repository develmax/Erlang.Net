# Suspended local calls and the apply wake path

Both native workers use OTP 29.2.1 with one dirty scheduler of each class. To reproduce with the matching checkout in `$Repo` and a writable temporary directory in `$Scratch`, run the following from this directory.

```powershell
py -3 verify.py $OTP2921 "$Repo/tests/Erlang.Tests/Resources/Beam" $Scratch
```

The script checks the exact source and image before invoking `erlc +deterministic hibernate_frames.erl` in a fresh private directory. It requires identical BEAM bytes, loads that rebuilt module, checks each process twice across an acknowledged GC and saves the whole ETF for `+S 1:1` and `+S 2:2`. The digest checks use SHA-256.

| Item | Digest |
| --- | --- |
| Source | `57A05C86D70767C42B22902BEEA721C4AD6A345A472EDCCBCE1ADF9FF4300698` |
| Image | `36BCEF968D603E4B39095F88B394586F281D2258ED96B9070E735F72E5DBBD8C` |
| Each 13-row native result | `0A334E769E04EAAD38849158843FF46FF1E346F433FECE83BF210625BE879084` |

## Native observations on Windows x64

| Case | Suspended stack | Live term words | Block and total | Resume |
| --- | ---: | ---: | ---: | --- |
| Minimal and held | 5 | 3 | 12 | exact reference |
| Tail, last, dynamic | 6 | 3 | 13 | exact reference |
| Throw | 6 | 3 | 13 | exact reference in caught tuple |
| 512 saved calls | 517 | 3 | 524 | exact reference |
| 1024 list cells | 8 | 2051 | 2063 | exact reference |
| Both | 520 | 2051 | 2575 | exact reference |
| Apply with minimum 233, 377, 987 or 15000 | 1 | 6 | 11 | 233, 610, 987 or 17731 |

## Ownership checks

The instrumented mixed actor runs one explicit BEAM fixture with the managed `erlang`, `lists` and `erts_internal` providers. The [instruction notes](../inline/README.md) describe the different effects of `hibernate/0` and `hibernate/3`.

The original interpreter retained a temporary loan on a four-word local function for the duration of every nested call. The minimal worker therefore kept a real 233-word nonmoving slab. The revised handoff requires the current actor, the exact prepared image and lambda label, unchanged arguments and captures, a published set of callee X roots and the precise native dispatch loan. The parent result slot remains active. The tests require the callee to return the same reference or throw it through the outer catch. Compiler targets, portable callbacks and substituted images have no matching handoff.

Two independent loans acquired on the same reference from separate frames must keep the original slab live. The test checks the protected buffer, releases one loan, acknowledges a remote collection without a second sweep, then releases the other loan during either wake or forced exit. Releasing both before hibernation must instead relocate the reference and retire the old buffer. Each path checks eventual retirement of the final storage.

The additional wake control uses [`apply_fun`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/beam_common.c#L1734-L1760) after [`hibernate/3`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/bif.c#L1366-L1420). The selected managed dispatcher can use the original inputs only on this exact suspended entry and with both caller frames still owning the same two values. The resulting BEAM function executes its first ordinary allocation under the configured minimum. The test compares the actual buffer, collection count and exact post-wake sizes for all four minima.

## Measured results before literal lambda work

The restored mixed assemblies produced **9/9 exact in-place frame observations** and all four exact post-apply sizes. The two live loans kept a 233-word slab through both the wake and forced-exit controls. The pre-released control shrank to 12 words. The ordinary direct host checks, each independent mixed case, and the before/after lease inspections use a separate .NET process from the paired native runs.

The unchanged [`hibernate_SUITE:min_heap_size/1`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/test/hibernate_SUITE.erl#L180-L206) now returned `ok` on both systems. Before the fix the mixed worker observed 13 then 246 and exited with `if_clause`. The mixed worker now observes 13 then 17731 and OTP observes 11 then 17731. The original check allows a sleeping heap of at most 20 words. The two-word difference is visible in all four small variants. [The loader](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/generators.tab#L86-L110) moves a per-image literal for an empty closure [when the table entry and count agree](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/generators.tab#L128-L149). At this stage the mixed implementation still uses a per-process function header and entry.

All five existing original-suite cases passed again, covering queued messages, BIF trapping, no free heap, invalid arguments and undefined MFA. The isolated Release catalogue listed 10,931 cases. The 49 selected hibernation, tracing and binary cases and 48 adjacent GC, callback, soft-purge and BEAM cases all passed.
