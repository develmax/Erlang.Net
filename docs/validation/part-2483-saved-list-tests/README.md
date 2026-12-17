# Part 2483 — Prefer live register copies in list tests

Base 6574b5b4f8050f51ebab789ab3f38e0db95bb389. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8d99d0106311481e6155168e2bb2b7773363e25460ae0635a3355bf0952ecc56. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.602 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.692 |
| [Focused controls](controls/byte-check.json) | 370 | 0 | 0 | 0 | 260.473 |

374 of 394 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects nil or nonempty list tests with an X to Y spill. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 456 to 457 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). insert_notifs/2 now matches in the normalized comparison.

Carry the X source of an immediate stack spill into the nil or nonempty test. Run after the frame and trim decisions and re-encode the input with its original type index. Stop at any intervening instruction and keep the original spill on both edges.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 79/79 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent read the typed list back from the stack immediately after saving it. The first implementation used the early projection pass. It hid stack uses during frame planning, failing VerifyProductFrames (76/77) and losing five controls (365/370) including mnesia_sup, yeccscan, erl_kernel_errors and both SAX DOM modules. See the [original failed run](initial/early-schedule/controls/report.json) and [fixture](initial/early-schedule/focused-0.json). Delay the change to final register scheduling. A binding check also required a fresh output path. Retain the old report and run the check again in an empty location.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises nil and nonempty outcomes, intervening calls and a bad generator. The SNMP probe compares independently generated headers from the installed SNMPv2 MIB including notifications. Other public calls exercise isolated callbacks, dispatch and errors. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
