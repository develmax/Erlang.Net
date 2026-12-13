# Part 2123 — Propagate finite pair tags through list recursion

Parent `a75700f2c1a74d31f7fc7141d1c2d2fc844b8f72`. Compiler SHA-256 `7CE4D4C37EAE7F52F4A49ABFBF7409EAF760DAD4476C9F874182D12A7FD1481D`, SDK 10.0.400. Pinned Windows OTP 29.1.1 `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| Fresh single-worker Erlang.BeamCorpus run | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Same twelve](sample/modules.txt) | 7 | 5 | 0 | 0 | 4.3901347 |
| [Controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 0.9167973 |

[Whole files](sample/byte-check.json) and [controls](controls/byte-check.json) gained snmp_app with no loss. [Only this image changed](final-physical-delta.json), from 5,856 to 5,548 bytes. SHA-256 `96236fb28abcbe47d044153155fd9b989dd592cc2db34c5336e19946c2828150` also matched [in isolation](paired/byte-check.json). Exit 1 reflects the five remaining files.

[Parent failure](parent-focused.log) identified a surviving unreachable fallback. The [domain-only build](single/check.log) removed that arm but still failed the layout assertions. The [final explicit tests](focused.log) passed 54/54. A third tag, exported entry, malformed cons or extra guard must keep the fallback. A private accumulator transports the finite domain through recursive calls and list reversal. Only helpers with no remaining references or exports are removed. The checked initial result survives subsequent effects, with a smaller frame on cleanup.

[Instructions](instructions/snmp_app.actual) rose from 12/17 to 17/17 and removed the extra error_msg/2. Overall 207 to 212 of 266, one extra, none missing. A diagnostic assertion rejected 57 TSV lines instead of 56. The [original list](instructions/prior-only.tsv) included a historical helper absent on both sides. The [current list](instructions/differences.tsv) compares only current and reference keys. The [cumulative delta](instructions/entry-delta.json) still tracks changes since Part 2109. Unchanged disassemblies were reused. [Ranking](final-rank.terms) is diagnostic.

[Windows ERTS](native/snmp_app.eval) in separate processes checked missing configurations, empty supervisor startup, duplicate registration, shutdown and wrong argument shape. [Reference](native/reference.log) and [candidate](native/candidate.log) agreed. No configured agent or manager was started. Source admission passed 13/13 and Resource529 passed 5,779 rows. [Readiness](readiness-result.json) retains Part 2071. Full project regression and the 1,366-image gate remain open.
