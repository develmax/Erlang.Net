# Part 2120 — Delay record reads and isolate frames across sibling trims

Parent `8fe73355ea3ef4620acba03adfb7486b1f58201d`. SDK 10.0.400. Compiler SHA-256 `D41BF921925498693A73E595E10926F7D2B900637FEDE6A6416977A532A964F7`. Windows OTP 29.1.1 pinned at `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| Fresh direct compilation with one worker | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Same twelve modules](sample/modules.txt) | 4 | 8 | 0 | 0 | 6.2352446 |
| [Other controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 1.6357301 |

[Whole-file comparison](sample/byte-check.json) and [controls](controls/byte-check.json) show one gain and no losses. [Only xmerl_sax_old_dom changed](final-physical-delta.json), from 10,504 to 10,512 bytes. Its SHA-256 is `c8bfef24c28cecd94de969b6903342904a5685f5ef9cc282e50c5818930bf401`. The [isolated run](combined/report.json) and cohort agree.

[Parent failure](parent-focused.log) reproduced premature field extraction. The [first implementation](instructions/check.log) shortened the nested fold arm but its trim prevented compaction in independent arms. The ownership walk distinguishes allocations from subsequent trim regions. It can now compact unrelated untrimmed branches while preserving the original slots in trimmed regions. The constructor plan retains checked input tuples through calls, evaluates a closed predicate and uses declared record defaults. The fold delays allocation until both list prefixes and record tags have succeeded. An unmatched element retains its diagnostic field across append calls.

[43 focused cases](focused.log) and [12 additional frame cases](frames.log) passed. [Windows ERTS](native/xml.eval) exercised nested elements, text, namespace mapping and a mismatched end tag. [Reference](native/reference.log) and [direct output](native/candidate.log) agree. Compare [previous](instructions/generators.parent), [new](instructions/generators.actual) and [reference](instructions/generators.ref) disassembly. [Normalized matches](instructions/entry-delta.json) rose from 198 to 199 of 266 including all 12 functions here. [67 differing entries and two extras](instructions/differences.tsv) remain. Unchanged images use their existing listings.

[Source admission](source-admission.json), [Resource529](source-resource.json) and [layout](style-check.log) passed. [Readiness](readiness-result.json) uses the historical Part 2071 baseline. Full regression and uncached 1,366-file acceptance remain open.
