# Part 2358 — Exclusive binary receive accumulators

Base 5852b558680d627a53c7741a49930c1782e21621. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e09b5f079e5cc3211981157e619108c51975b2d074f63a2f3b26f4d34fb78adc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2357](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 24.493 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 28.998 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 31.048 |

43 of 51 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1506 to 1508 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In pubkey_os_cacerts, run_cmd/2 and cmd_data/2 match. No previously matching function was lost. The received_chunks fixture isolates a local receive loop and the exported counterpart accepting an arbitrary accumulator. A second fixture ordered_packets includes an on_load handler and reverses the order of the two tags. In this fixture the private worker retains untyped key tests under on_load. The public mixed/2 fallback and announce/1 still have different instructions in both fixtures. See the independent [assembly](native/fixture-reference/received_chunks.S) and [direct output](native/package/received_chunks.gen).

The [parent failure](initial/parent-focused.json) reproduces a redundant spill and missing writable seed. Escaped or externally supplied buffers keep ordinary append semantics. The [selected tests](combined-tests.json) passed 31/31. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise ordered binary accumulation, skipped messages, exceptional results, invalid input, a visible prior effect and external buffers. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) check public error formatting. The private macOS branch was not executed on Windows. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
