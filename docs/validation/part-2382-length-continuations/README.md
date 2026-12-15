# Part 2382 — Prove width ranges and keep list operands live across measured calls

Base dd39f17405812df1a8854e0828738ebd1dfdcb07. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 cc4b95f47b4544431ebfa6f531d29e2cd6b34df7fe6b5d08ad0a034238797c46. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 22.961 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 25.565 |
| [Focused controls](controls/byte-check.json) | 24 | 0 | 0 | 0 | 365.337 |

65 of 72 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects length arithmetic or a bounded subtraction followed by a tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1555 to 1558 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). ct_conn_log_h:pad0/2, pad_char_end/3 and logger_simple_h:pad/2 now agree.

ArithmeticListEntry checks the local callers of a length continuation and the arguments forwarded by recursive calls. It uses proven integer intervals for length arithmetic. Integer conversion has a one-slot frame on its guarded path. A failed length guard reaches the expansion arm. The ordinary length call for a suffix keeps its original failure behavior.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 20/20 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The isolated compiler and test host linked the new files during the preceding control run. Their hashes match the repository sources exactly. The parent saved inputs across a conversion before the guard and reserved extra stack slots across measured appends.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers prefix and suffix placement, equal lengths, integer conversion, excess width and a negative repeat count. The two public checks exercise logger handler startup and cleanup plus connection termination and file closing. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
