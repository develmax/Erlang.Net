# Part 2257 — Binary offset scans and guarded path selection

Base a6f986c65f27767d371a19cee839fc66a3b49eeb. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 cd5fe93a5d8208a948654083d07617776512cbc2bb80f304934bf991acc5fe7e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 30 | 18 | 0 | 0 | 24.76 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 22.129 |
| [Selected controls](controls/byte-check.json) | 54 | 0 | 0 | 0 | 12.626 |
| [Other controls](remaining/byte-check.json) | 748 | 0 | 0 | 0 | 266.645 |

Fresh compilations with one candidate worker and two control workers. The candidate and first control intervals overlap. Direct byte checks confirm 833 of 850 distinct files. The only gain was xmerl_eventp.beam, 17712 bytes, SHA-256 f0907ed093dbf1607d68ad80bb1a381286500abcacb545462ffdadf3dc2304af. No losses. 516 release files outside this measurement. The prim_eval control uses its assembly input.

[Normalized functions](delta.json) rose from 1311 to 1315 of 1649. All 28 functions of xmerl_eventp now agree including cont2/7, fetch_URI/2, find_good_split/7, find_good_split/8. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on binary offset lowering. [Selected tests](combined-tests.json) passed 229/229, including repeated prefix keys, discarded literals and exposed scan inputs. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercised a 17415-byte XML document, a document with a DTD, cross-chunk delimiters, no delimiter, failing cleanup, conversion errors, three path choices, missing data and badrecord. The first [diagnostic](initial/trial-erts-diagnostic.log) rejected a malformed bs_match instruction. Corrected the list length to the sum of ensure, integer and tail command widths. The [next comparison](initial/paths/report.json) exposed ignored literals on both the main path and the fallback. Applied the existing discarded literal filter. Full regression and uncached release acceptance pending.
