# Part 2426 — Sink projections and reuse record inputs across call joins

Base 44b73a2767644a44ba0d4dce3de0084e2baefeac. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 941d754dab25edbcfd48d9958482757bff5a0a2ee4817c5495b0e7f2226421da. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 46 | 2 | 0 | 0 | 17.63 |
| [Candidates](package/byte-check.json) | 46 | 2 | 0 | 0 | 17.394 |
| [Focused controls](controls/byte-check.json) | 18 | 0 | 0 | 0 | 11.062 |

64 of 66 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects dynamic call, trim, swap and tuple projection. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1626 to 1629 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). build_CEA/5 rCEA/3 rCER/3 now matches in the normalized comparison.

Delay extraction when the owner survives the first call. Exchange dying inputs with call results and compact the remaining record slots before the final invocation. Separate a zero-frame dynamic tail from a list-valued continuation only when all normal exits prove a proper list.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. Early projection and common frame placement extended slot lifetimes. The parent test failed on frame sizes.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. A second record arity tests both lifetime shapes and a result longer than one item, plus invalid input, empty and singleton paths. Exercise both dictionary representations through build_CER/2. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
