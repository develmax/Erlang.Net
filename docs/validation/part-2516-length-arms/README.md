# Part 2516 — Allocate frames below bounded length decisions

Base 55791dff8f797079fe104cea05405f0a4704ee23. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1902300a5deef5406201475da7dcb5cb4b6417da5dc1e35e4b51519b61e4b3f1. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 156.976 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 165.426 |
| [Focused controls](controls/byte-check.json) | 41 | 0 | 0 | 0 | 180.495 |

41 of 44 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a length BIF, integer bound test and cons in one function. One candidate worker and two control workers. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 622 to 737 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 115 complete functions now agree across all three modules.

Emit length before branching. Convert strict upper bounds to inclusive integer tests only within the proven length domain. Carry the remaining range through the failure edge, build fixed-width integer segments before the arm call and save only the result prefix. Keep the two incoming values live during closure creation in the final tail branch.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 63/63 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained three slots through both guards and the tail transfer.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture uses different widths and bounds and checks the exceptional input. Both images of each release module encoded lists of sizes 0, 1, 127, 128, 16383 and 16384, including the closure fallback, and rejected an improper input. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
