# Part 2189 — Protected entry values

Base 57255ac97dce4bde182244606b0850c33bdbf776. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 50D08DCAE7F6B0B47E607F9F3A8A70CCC05748770ADCFCD015D3D49FA2CFD931.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, same cohort](initial/baseline/report.json) | 12 | 36 | 0 | 0 | 23.205 |
| [Parent, related and one control](initial/extra-parent/report.json) | 1 | 12 | 0 | 0 | 42.563 |
| [Final candidates](package/byte-check.json) | 12 | 36 | 0 | 0 | 23.761 |
| [Final related](additional/byte-check.json) | 0 | 12 | 0 | 0 | 47.140 |
| [Final controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 40.640 |

297 equal and 48 different on 345 distinct paths, zero gained and zero lost files. The 285 controls include ssl_server_session_cache, the 12 initial modules, 48 original scouts, 72 subsequent candidates and three early controls including assembly input prim_eval. Another 1,021 paths are outside this run. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler. Each final compilation used a fresh directory. Separate byte reads checked lengths and SHA-256. Only reference decoding was reused for rank-opcode-differences.eval.

[48 candidate instruction comparisons](delta.json) changed from 916 to 920 of 1649. [12 related](additional/delta.json) changed from 366 to 384 of 1185. Zero previously equal functions lost. [Remaining differences](differences.tsv) and [ranked groups](groups.json) cover the 48 candidates, including extra definitions. The [first iteration](initial/a/report.json) still spilled constant bindings and protected clock inputs. [Two affected files](initial/b/report.json) were checked after correcting both. A diagnostic parser probe for gen_tcp_socket could not resolve socket_int.hrl with its abbreviated include list. The corpus used its full release inputs.

[Windows ERTS](native/results.json) loads both images in isolated single-scheduler VMs. The independent fixture exercises success values, tagged outcomes, mismatched reasons, unhandled classes, an identity handler, a repeated input, a retained argument, literal prefixes and time unit errors. pg checks missing group reads. The other release probes check module_info only. Synthetic instructions still differ in collision/2 and convert/2. [Parent failure](initial/parent-focused.json) reproduced before correction. [Selected tests](selected-tests.txt) passed 603/603. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
