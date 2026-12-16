# Part 2142 — Guard selection, record construction and generator lifetimes

Base aead609f4feb72dca1e5de2e991627ce4a5da463. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 C4233452B7CF5D5049E145CE32740D7013CE65E69EA8EB80C49881E853ABF2A3. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-13.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2141 residual paths](branches/byte-check.json) | 12 | 47 | 0 | 0 | 14.274 |
| [Prior matches](controls/byte-check.json) | 76 | 0 | 0 | 0 | 11.035 |

New complete files include cerl_clauses, sys_core_prepare, dialyzer_clean_core, edoc_refs, megaco_flex_scanner, megaco_stats, os_sup, snmp_index, snmp_mini_mib, snmpa_get_lib, snmpa_svbl, erl_bits. The two manifests cover 135 different paths. 88 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 623/1237 normalized reference bodies against 521 on the parent and 0 losses within the 59 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

In the [index run](initial/index/report.json), megaco_flex_scanner agreed on all 22 reference bodies but retained an extra recursive helper. The [reach run](initial/reach/report.json) removed it but still lacked the lower bound from the first numeric comparison in the Type table. Both changes were required for file equality. In snmpa_svbl and megaco_stats the last projections must precede a sibling guard. The 13-path [products run](initial/products/report.json) still differed on core_lib.

## Execution and regression

[Windows ERTS](native/results.json) loaded and ran 16 pairs, covering the twelve new files, mnesia_snmp_hook and sasl_report with two additional matching bodies each, and two independent fixtures. The probes cover lookup and mutation, list and guard failure, Core clauses, receive lowering, wrong record tags, bounded integer units, open selectors and escaping fun references. These bounded paths leave the native scanner driver, OS service setup and network traffic unverified.

[Initial checks](initial/) include the parent failure of the new branch proof test and the corrected compiler result, the reserved maybe token in a test input and the CS8631 nullable array overload resolution failure. The fixture uses an ordinary atom and the compiler calls Enumerable.SequenceEqual explicitly. [Selected compiler checks](selected-tests.txt) passed 1214/1214. SDK layout, [source admission](source-admission.json), [resource](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. The workflow diff only refreshes pins. Part 2129 is the previous complete immutable regression for readiness. The connected package gate and uncached 1,366-file acceptance remain pending. The release inlining cost model remains approximate outside the measured cases.
