# Hibernation under a process heap limit

The original 40 rows compare `erlang:hibernate/3` and `proc_lib:hibernate/3` at limits 0, 233, 234, 239, 240, 245, 246, 250, 251, 252, 253, 254, 257, 258, 300, 450, 465, 466, 467 and 512. Both use a minimum of 233 words and a monitored child. The test supplies `kill => true` and `error_logger => false`. It observes actual sleep before sending a wake-up, holds every surviving worker for a release signal, checks the monitor reference, PID and exact exit reason, and compares both heap selectors and VM collection deltas. The native worker's `wake/1` executes `allocate 0,1`. The disassembly gate checks that shape before any measurement.

## Source and limits

The pinned [OTP 29.2.1 collector](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c) uses a dedicated `garbage_collect_hibernate` at lines 1012–1136. Its exact allocation includes live data, stack and `S_RESERVED`. The ordinary completion counters at lines 925–938 are outside that path. The first normal allocation can require a minor collection. Its check at lines 1438–1465 includes young usage, a prospective promotion heap and the new young heap. When a kill is required the early return at lines 872–894 precedes statistics publication.

The direct worker sleeps in seven words. The protected `proc_lib:wake_up/3` call first sleeps in thirteen and then requires eight high-water words, twelve promotion words and a 233-word destination. OTP therefore wakes normally at 253 and exits with `killed` on the first allocation at 252. The 239/240 and 245/246 pairs exercise a different limit in this runtime. They distinguish a second physical native allocator slab from an attempt to reduce the existing slab. The 257/258 pair covers the peak for 13 source words, 12 promotion words and 233 young words. The 465/466 pair records the previous ordinary two-minimum calculation.

## Preserved observations

The native oracle on one and two normal schedulers produced the same ETF with SHA-256 `85A0798131561456DDB2FA71779C960BB9EF4F8A51006AAC51B77F8F45992C33`. At the `hiblazy` checkpoint, both workers differed on all 40 observations. For each function, sixteen bounded inputs from 233 to 465 killed the process before it could sleep. Both counted the hibernation sweep as an ordinary collection. On the BEAM worker the three remaining bounded inputs also retained a 233-word slab. Its physical line-table metadata prevented a second full allocation. The preserved .NET ETF hashes were `2DAE5E15571B06CBD5F6C863EE2F73211ADB186B4E459481CC493722C6529FC7` for the C# worker and `AC5A25303DFA7CE94047A3BB0A016E0984C5161A583C44E93206A94015B264F0` for BEAM.

A second set of 40 rows captures both the collection count and reclaimed words, including after a rejected allocation and its monitor report. OTP on one scheduler had SHA-256 `9B0FBD4738F9C52ED3F596F17BF0EDC0D26A727F6302A7A5C317539E3F41C5B4`. A rejected minor contributes `{0,0}`. A successful protected call contributes `{1,6}`. Before the entry-root change the unlimited call contributed `{1,8}` on both .NET workers. This isolated the missing retained `[Parent]` from the six dead words of the argument list. The preserved .NET hashes are `EE59F7A4A4190CB3DB27B59EA8744F2E4C04ECC2F6685750D51A8AD82A55D3CC` (C#) and `812A8EF1C2AF6A66936A4F3AE258C300D52EA97F6B30C611BAD0B8E81915F33F` (BEAM).

The `policy` fixture retains 288 rows. There are 192 plain calls with both modules, 233 and 376 word minima, `fullsweep_after` values 0 and 24, both kill settings, both shared-binary settings and six limits for each minimum. Another 96 retain a 512-byte binary under integer key 0, exercise both flag pairs and compare twelve limits. Each successful worker is held for an awake snapshot as well. Complete ordered garbage-collection fields and both generation capacities stay in the observations. On the initial one-scheduler reference two ordinary direct calls at 245 and 246 observed global GC deltas `{1,163}` and `{1,290}` despite the worker having no allocating wake path. The raw reference is `DA78A1FAF98053F56A303D140A555E07E4E48D0D0B6B7B5E320EA90A20F20FE3`. No assertion ignores these differences. A separate `settled` fixture delays the first spawn by 1.5 seconds and uses the same 288 checks.

The initial mixed policy runs differed in all 288 rows for both workers. The retained C# hash is `2043144DE653D23B1A7ED91F4FE39FCAFF6D92A153B645002F3BCEBB30F46298`. The BEAM hash is `7DA701F1E997882D0E7BE66945A5519CA619D187A882FC03C3A9FBFF5B209BA9`.

## Physical hibernation and live entry arguments

The `hiblimit` change applies the normal copy preflight to all source and destination slabs, including source metadata. A single unpinned, root-only source may be compacted in its own allocation after a nonmoving sweep. Both the moving and the in-place routes keep the physical counters. The hibernation sweep is separate from the ordinary scheduler counters. The 24 permanent direct controls hold each process for real observations at the limit pairs. Six guards cover identity, movement and refusal to relocate published, raw or borrowed addresses. Two aliases must keep pointing to the same object and the borrow must survive owner retirement until its own release.

The `hibentry` change keeps the selected managed entry's X arguments alive through its entry allocation. In both mixed 40-row fixtures the C# worker matched the native oracle. The BEAM worker matched 38/40 in each. At 253 and 254 the BEAM worker exited with `killed` before `awake`. Its preserved hashes are `CF12E773BDFC69F1F8CF4F988F5A630AF01D9D1C21DFB38D44D2A1BFC40A22F8` and `374C0EF1DAF7AE38EEBA377793CFFF2A7D35E481FC3B346E6BB62CD84F9D6D56`. A separate compiled guest with an independent monitor reproduced the same failure at 253. The exact assertions and the earlier failing observations remain. The 33 catalogue tests selected with `hibern` passed against `hibentry`. Their success excludes the later compiled-guest regression.

The policy probe tracks stricter facts than the plain workers. A successful heap-size comparison alone does not prove old-generation placement, the time at which both generations exist, or a warning-only continuation after a rejected copy. These are separate checks.

## Physical sampling

Run `py -3 run.py <dotnet> <escript> --root <checkout> --profile physical --strict`. This retains all 288 ETF assertions from `settled`. In 36 of those cases it also records the actual slab list, block offsets, capacities, free cells, raw headers, borrowed frames and root counts under the owning heap lock. Each surviving child waits for an explicit second release. Two samples separated by a requested 35 ms record the live old and young slabs together. Their timestamps establish a lower bound on the observed overlap. They do not measure the exact allocation time or the entire lifetime. The monitor exit precedes the final check for zero capacity. A killed process has no active sample.

Run `py -3 physical.py <work>/managed-n1.stderr <work>/managed-n1.json` and repeat for the other lanes. The report keeps every sampled slab and each mismatch, including the upper and lower killing controls. The timer frequency comes from `Stopwatch.Frequency` on the host. The elapsed times are descriptive and are excluded from exact OTP term comparison.

## Suspended X registers at the public entry

The previous managed import path copied `[Parent]` before selecting the managed callback. A compiled worker then yielded `{'DOWN',Ref,process,Pid,killed}` instead of `awake` at 253. With `hibbinding` the wrapper serves its public bridge directly from the short-lived local registers only on the actor's owning turn, after checking the current delegate, the source argument objects and absence of a nested invocation. The bridge retains its own roots and still exports portable values for host code.

The generated regression keeps the original 252/253/254/255 thresholds and adds a separate unlimited control. It identifies the suspended two-cell cons using the parent PID, checks the block's identity and contents under the heap lock after the minor, and checks that retirement denies all further reads. The unlimited case checks movement into an actual old slab and disposal of the previous buffer. The controlled build reported 34/34 hibernation tests passed.

## Warning-only limits

`policy/notices.escript` uses a private OTP VM and a temporary system logger restored in `after`. It exercises 96 combinations of the limit, collection type, both logging settings, both killing settings, both shared-binary settings, spawn-time installation and later `process_flag` installation. It inspects the real heap while sleeping and awake. Four surviving children are deliberately killed while waiting after resumption. The compared message fields retain the collector's projected total, mailbox length, projected young block and projected old block. Metadata, including the absolute timestamp, is outside those four checks.

| Collection | First surviving limit with kill enabled | Reported words | Queue | Heap block | Old block |
|---|---:|---:|---:|---:|---:|
| Major | 246 | 246 | 1 | 246 | 0 |
| Minor | 253 | 253 | 1 | 246 | 12 |

For an isolated native replay, choose a fresh directory for `$out`, set `$bin` to the pinned OTP 29.2.1 bin directory and run these commands in `procbudget`.

```powershell
$env:ERL_FLAGS = '+S 1:1 +SDcpu 1:1 +SDio 1 +A 1'
New-Item -ItemType Directory -Path $out | Out-Null
& "$bin/erlc.exe" -o $out ./policy/proc_budget.erl
& "$bin/escript.exe" ./policy/notices.escript $out "$out/notices.etf"
```

On the `hibentry` C# worker, a warning-only minor at limit 233 retained just 13 young and 12 old words. The old reserve was empty. The measured capacities were identical when held for another 93.1300 ms. At limit 253 with killing enabled, 233 young and 12 old words had the same defect. The live two-cell cons remained in the young slab throughout an observed 133.5606 ms interval. The old BEAM worker at 253 was already dead. These findings are independent of the public total-heap equality check.

The `hibwarn` change uses the contracted, fully validated single source as the real old generation. It shrinks 13 words to 12, keeps two rooted cells in that same slab and obtains a separate 233-word young generation only after the move. No new simultaneous source and destination copy is allowed above the measured arena limit. A final commitment above the guest threshold is available only after an explicit `kill => false` in that process's options or its process flag. The original host ceiling, mailbox and stack debits, shared-binary accounting, warning policy and killing controls remain in force. An inherited warning default cannot silently opt in. The branch declines published addresses, borrows, raw headers, shared binary descriptors and other unvalidated storage.

The one-scheduler OTP run of the 96 cases gave SHA-256 `231A39FE3B7070F61EB06B85D65D86BD8D314E158851A7630AA741AE7A04E4C9`. The 35 hibernation catalogue cases passed, including exact notice fields for the 96 combinations and a separate provenance test. The 36-case physical probe on the mixed build retained every original ETF check. Both workers matched the 24 plain rows and every corresponding physical check. For the 233-word warning-only minor, old and young were observed together for 39.1889 ms in C# and 75.2327 ms in the guest worker. Both showed two old rooted cells and ten free old words. BEAM also owned a 233-word source metadata slab at the awake sample. Every monitored worker retired to zero capacity.

The 12 binary rows are a separate unresolved boundary. With a 512-byte retained binary, six of those terms matched in C# and zero matched on BEAM. Overall the captured subsets measured 30/36 and 24/36. The earlier 36-row hashes were `D7F6C6E938EE32A6859A7F1446544FD6FF7053CAE9DDD37FC023A329FA667E90` and `8C25A5B382BDEB0F4D804BD571D267A152E4B4972790E890D34CF5B41CD51083`. With `hibwarn` they were `50BEB42D540616737541F407B156CB5D73CD5F6923F6D91DC1D4F10F5F4B0546` and `7ACF71457F8A31C739991E5AFC7E1F6C70AF113D2AE6DCB20A357FFCFFECC913`. The larger 288-row profile and independent strict builds remain distinct checks.
