# Part 2398 — Allocate append intermediates by the last use of projected tuples

Base 7beff969d8f0a6c16bb21d9136bdb482349a315a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a9be4af5fbb801039df48103311f097b067445dc056617cccdf8fa80ca7613ee. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 18.36 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 17.894 |
| [Focused controls](controls/byte-check.json) | 83 | 0 | 0 | 0 | 63.079 |

126 of 131 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple extraction with cons construction, trim and either swap or an arity test. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1582 to 1583 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). display_date/1 now agrees.

Keep the integer guard fact for remainder and division, then allocate after the arithmetic. Check nested tuple shapes before calling any consumer. Release each tuple on its last projection, place the previous result in the lowest free logical slot and reverse the slot numbers. Build the append chain from right to left after evaluating all dynamic operands from left to right.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 46/46 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent entered a larger frame before the quotient and copied every tuple element to the stack.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks a negative remainder, a malformed nested tuple, a conversion failure with prior effects and a failed guard. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
