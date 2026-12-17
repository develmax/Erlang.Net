# Part 2231 — Tagged call continuations

Base 1938ec92c261780710bd87e5aea34dedce39f67e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a460dc794222eebe581f2d115b793bc6a66c65a32a45b0a9d0eacd822a427627. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 26.227 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 26.622 |
| [Controls](controls/byte-check.json) | 199 | 0 | 0 | 0 | 30.18 |

Selected controls had is_tagged_tuple, select_val and call_last in the previous 802 disassemblies up to 120000 diagnostic bytes. One candidate and two control jobs used separate output trees without compilation-result reuse. Direct byte checks confirm 226 of 247 files. No whole gains or losses. 1119 paths were outside the new measurement. See the separate [850-file measurement](previous/README.md) for the parent build.

[Normalized functions](delta.json) rose from 1242 to 1244 of 1649. megaco_messenger_misc:send_body/3 and send_message/3 now match. [Residuals](differences.tsv) and [groups](groups.json) cover all candidates.

The [parent regression](initial/parent-focused.json) failed. A restart interrupted the initial build before it produced a report. [Recovery](initial/recovery-build.log) exposed CS0119 due to a type name colliding with a method. Qualifying Erlang.Pattern.Literal fixed compilation. [Final tests](combined-tests.json) passed 431/431 including a producer with a third tag. Layout, source plan, admission and readiness passed.

[Windows ERTS](native/package-native.json) ran paired release and independent probes. A local transport stub uses only the process dictionary. The release exercises normal, retry and extra-argument callbacks. The independent fixture checks forwarded results, an unchanged failure pair and case_clause with an uncovered tag. [Exports](native/smoke.json) were compared after reload. Part 2129 remains the last complete regression. The connected gate and uncached acceptance remain open.
