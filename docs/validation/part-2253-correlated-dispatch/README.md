# Part 2253 — Projected calls, counted updates and correlated receives

Base cdd29c27a7e6e44de4d9d3f5f674b73bf4e1a4e0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 11546ea2016c1eb36184e83c3981a49cfd1fe27bfb2046f4d2a7760f3e158012. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 29 | 19 | 0 | 0 | 23.397 |
| [Candidates](package/byte-check.json) | 30 | 18 | 0 | 0 | 26.631 |
| [Selected controls](controls/byte-check.json) | 512 | 0 | 0 | 0 | 62.109 |
| [Other controls](remaining/byte-check.json) | 290 | 0 | 0 | 0 | 266.282 |

Fresh compilations with one candidate worker and two control workers. The candidate and first control intervals overlap. Direct byte checks confirm 832 of 850 distinct files. The only gain was diameter_sync.beam, 15860 bytes, SHA-256 83b003f74b16253edf2c8f71067ea8e399e286acaf6466a613d65b4f921f44cf. No losses. 516 release files outside this measurement. The prim_eval control uses its assembly input.

[Normalized functions](delta.json) rose from 1290 to 1297 of 1649. All 61 functions of diameter_sync now agree including call/3, foreach/3, from/1, handle_call/3, i/3, info/2, nq/7. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on dispatch layout. [Selected tests](combined-tests.json) passed 395/395, including repeated keys and exported callback inputs. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercised synchronous and asynchronous jobs, queue limits, cancellation, timeouts, delivery before monitor installation, unrelated messages, monitor death, failed projections, arithmetic errors and callback effects. [Exports](native/smoke.json) matched. Both images initially [returned computed](initial/receive-diameter_sync-original.log) directly. Corrected the harness expectation and kept the [failed script](initial/failed-reply.txt). A repeated fixture disassembly hit [exclusive output creation](initial/receive/fx-diagnose.log). Used fresh destinations and a local lookup wrapper to exercise a regular call instead of a map BIF. Full regression and uncached release acceptance pending.
