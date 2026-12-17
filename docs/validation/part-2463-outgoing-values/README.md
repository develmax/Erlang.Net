# Part 2463 — Prepare additional tail arguments without spilling incoming X registers

Base d36a0c7a612b2aa9d8e7e104d245d0ca65a83baa. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fea87230197ee3f959ad5e04d5d5ab7caad5e75540f7d2f8ae5b9a9e84de6109. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.84 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 22.087 |
| [Focused controls](controls/byte-check.json) | 19 | 0 | 0 | 0 | 11.986 |

21 of 43 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with named fun construction, swaps and external tail calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 415 to 419 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). aes_decrypt/3, aes_encrypt/4, parse_config/1, clauses/2 now match in the normalized comparison.

Use a fresh X register for a named fun or a tuple containing self and constants. Project proven record fields in field order, consume the input on its last read and pass all moves through the parallel move planner. Require a closed local caller proof before omitting a match failure.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled live parameters around non-clobbering operations and materialized unnecessary match continuations. The [first pass](initial/initial-package/delta.json) gained three functions but missed the implicit record defaults. Expanding the construction before planning fixes that omission.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers a named fun between forwarded parameters, a process-owned tuple, retained and consumed records, a mismatched tag and a non-tuple. Public probes run in isolated VMs. The manager probe checks existing counters and malformed input. Private argument order is exercised by the fixture. The other public probes check process ownership, rejection of malformed options and an abstract syntax tree with a nested case. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
