# Part 2339 — Independent tuple fields at tail calls

Base bf2ec321a78a6c8a996fdcbaf31396858b05b343. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1d0532bbe952e7e33c3802394d4b9b31630e98b48411c5fe171a28dde4cc2c04. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2338](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 21.381 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 23.553 |
| [Controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 5.412 |

43 of 51 whole files agree. No file gains or losses. The controls have adjacent tuple projections from different registers feeding tail calls in their reference disassembly. One candidate worker and two control workers. No compiled output reused for either measurement. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1477 to 1478 of 1649. Only diameter_capx common_security/2 changed and now agrees. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) shows the original increasing input order. The [first test run](initial/initial/focused-single.json) expected X0 before X1. The [pinned listing](native/stack/beam_single_trim_slots.S) retains both public tag checks but reads X1 before X0. The test checks the same complete instruction sequence in this order. Only [the affected test](repaired.json) was rerun. The [selected tests](combined-tests.json) passed 87/87 across these runs. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover seven projection variants including reordered arguments, independent indexes, distinct guards and a three-tuple case. [Public execution](native/stack/results.json) covers four recv_CEA/3 negotiations, pair/2 and invalid inputs. [Loading and exports](native/smoke.json) matched for diameter_capx. [Historical groups](historical-groups.json) rank the remaining 515 different files from the Part 2159 census by first instruction difference and function. These are diagnostic leads only. This does not cover every release function's behavior. Final regression and uncached acceptance remain pending.
