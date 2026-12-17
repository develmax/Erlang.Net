# Part 2190 — Names of residual anonymous functions

Base 739c73ce0fc787c7dadbe7dfb6dc13cf298531ad. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 0FADA2E8F4BF883A44C4357AE7BD8C2A3B266D4CF2049AF8D9C408AEA5E6C5EF.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, same cohort](initial/baseline/report.json) | 12 | 36 | 0 | 0 | 23.761 |
| [Parent, related](initial/extra-parent/report.json) | 0 | 12 | 0 | 0 | 16.312 |
| [Final candidates](package/byte-check.json) | 12 | 36 | 0 | 0 | 23.894 |
| [Final related](additional/byte-check.json) | 0 | 12 | 0 | 0 | 19.295 |
| [Final controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 40.563 |

297 equal and 48 different on 345 distinct paths, zero gained and zero lost files. The 285 controls include ssl_server_session_cache, the 12 initial modules, 48 original scouts, 72 subsequent candidates and three early controls including assembly input prim_eval. Another 1,021 paths are outside this run. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler. Each final compilation used a fresh directory. Separate byte reads checked lengths and SHA-256. Only reference decoding was reused for rank-opcode-differences.eval.

[48 candidate instruction comparisons](delta.json) changed from 920 to 924 of 1649. [12 related](additional/delta.json) changed from 105 to 124 of 709. Zero previously equal functions lost. [Remaining differences](differences.tsv) and [ranked groups](groups.json) cover the 48 candidates, including extra definitions. The [first iteration](initial/a/report.json) left the source fun identity when the compiler ran both inliners. The [second iteration](initial/b/report.json) handles that combination. The [first package](initial/failures/controls/report.json) broke three whole-file controls and [two tests](initial/failures/focused-0.json) by assigning a destination across the fun_type annotation of a constrained callback. Reusing the forwarded argument pass limits that move to an unguarded identity exit with no captures. scheduler, systools_lib and dialyzer_dot match again. Initial files, compiler hashes and reports are retained.

[Windows ERTS](native/results.json) loads both images in isolated single-scheduler VMs. Four fixtures exercise automatic inlining, disabled inlining, explicit targets, and mixed options. They invoke nested closures, capture outer values, and test an invalid guard input. rec_env probes an empty environment and a fresh key. Other release probes check module_info only. Some synthetic function bodies and local function order still differ. [Parent failure](initial/parent-focused.json) reproduced on the nested fixture. [Selected tests](selected-tests.txt) passed 196/196. The [first binding check](initial/mfa.json) reported a stale CodeGeneration.cs digest after passing the automatic inliner flag to the emitter. The [recheck](mfa-corrected.json) covers 5,400 bindings after updating only that digest in the MFA ledger. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
