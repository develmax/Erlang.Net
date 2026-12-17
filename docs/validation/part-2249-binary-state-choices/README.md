# Part 2249 — Binary choices and guarded state transitions

Base 6294df4f4884b21ce00fe77ad40d05a2afdf505d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f7494978aba9b939496981f676abc558deab8476241653d6e75ca83fa8469c8f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 21.448 |
| [Candidates](package/byte-check.json) | 29 | 19 | 0 | 0 | 24.791 |
| [Controls](controls/byte-check.json) | 66 | 0 | 0 | 0 | 16.128 |
| [Other controls](remaining/byte-check.json) | 736 | 0 | 0 | 0 | 281.298 |

Direct byte checks confirm 831 of 850 distinct images. Gained tls_record_1_3.beam, 29184 bytes, SHA-256 defb66f50a441423438e7793ebfdf04da8aa6f00e9723b9070f65755aa5ff519. No losses. The first 66 controls had bs_set_position or get_map_elements in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The three lists share the same compiler. As in [Part 2237](../part-2237-measured-products/README.md), prim_eval is assembled. The other 516 release paths are outside this measurement.

[Normalized functions](delta.json) rose from 1268 to 1269 of 1649. tls_record_1_3:decode_cipher_text/2 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on missing binary selection and shared map checks. The first build caught CS0119 on a pattern type hidden by a method. Qualifying the type resolved it, as shown in [the second build](initial/fixed-build.log). [Selected tests](combined-tests.json) passed 416/416. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) encode a data record, decode it with early data enabled and verify the updated sequence and remaining balance. A smaller budget produces the exact alert and deficit. The independent fixture covers binary retry, unrecognized tags, missing map keys, cached and constructed values, guarded tail calls and fallback paths. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
