# Part 2182 — Stateful callbacks and map iterators

Base 6de423a82011fc09ffc026c70cd3fee128a243f8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 AB3855A7E7BD206D5A6212557647E60BAC5C702D3D5369A493F0F37A91B3779F.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2181 parent](initial/baseline/report.json) | 7 | 41 | 0 | 0 | 24.343 |
| [Fresh candidates](package/byte-check.json) | 8 | 40 | 0 | 0 | 27.216 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 44.490 |

The 48 candidates are unchanged. zstd joins the seven earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The additional 150 controls come from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 293 equal and 40 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2181. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 824 to 838 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe loads each zstd image in a fresh VM with no existing zstd module. It exercises compression, decompression, options, a stream, flush, finish and close, including 280,000-byte input. Four fixtures check invalid generators, retained input, mixed tuple columns, recursive skip and retry, exception class and cleanup ordering. All exit codes and output bytes agree. Some independent helper layouts, frame widths and labels remain different. See the [diagnostics](initial/package/).

[First iteration](initial/a/report.json) matched 46/48 normalized functions. Preserve atom sort order independently of branch emission order, restore the source line after the previous branch and reverse sibling helpers before the shared lift reversal. [Second iteration](initial/b/report.json) matched 48/48 and all bytes. The [parent regression](initial/parent-focused.json) checks recursive callback frame size. [Selected tests](selected-tests.txt) passed 628/628. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
