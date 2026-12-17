# Part 2496 — Build non-failing list arguments before installing the catch frame

Base 58b001d3279932987fd3328385345b25c40cc75e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fc5934ba8976879738e2812a7675ca475e559a6c4bcefad8ac55d078ca7cadc6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 19.972 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.576 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 6.597 |

16 of 36 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects catch, catch_end, allocate_heap and cons. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 473 to 474 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. term_to_string/1 now matches in the normalized comparison.

Combine the heap reservation with allocation and construct the singleton from live X0 before catch. Keep the actual call protected and preserve the original root. Release the two slots only where the recovery call has already consumed its last payload. Omit the dead tag-slot copy on the independent unary tail.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 65/65 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent constructed the singleton from a spilled argument inside catch, retained the full frame across recovery and copied the result into a dead tag slot.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover successful formatting, a failed conversion followed by recovery, a binary fast arm and a surviving input on both exits. Public checks exercise the event filter. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
