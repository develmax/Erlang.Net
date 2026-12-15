# Part 2383 — Prove finite choices and rejected alternatives before recursive retry calls

Base aa8fc5165fd5275bcde4e811b9401b0766b0062d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0c87446912a3a7b3e16149ab8c6d1ae072999a0fc2832d74a27742fbb0c623d8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 25.565 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 25.258 |
| [Focused controls](controls/byte-check.json) | 30 | 0 | 0 | 0 | 320.811 |

71 of 78 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list extraction with select_val, call_last, init_yregs and a nil test. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1558 to 1559 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:load/2 now agrees.

OutcomeRetry proves all normal local classifier outcomes before choosing a default arm. A literal terminal match and equivalent catch alternatives prove a single rejected tuple. Only a skip edge retains the original accumulator. Other edges clear the head and old result before the worker call.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 9/9 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent preserved an impossible case error and lost the constant negative result. The first implementation passed the plain fixture but gained no release function. The entry type gate excluded modules with on_load. Move the local proof to the outcome retry pass and add on_load to the permanent reproducer. The isolated compiler and test host linked the new files. Both files match the repository by SHA-256.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises skip, success, replacement, failed matches, an unknown classifier and an improper tail. The public path covers an empty list, a missing file, a non-certificate file and an empty directory. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
