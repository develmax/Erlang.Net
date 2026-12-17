# Part 2396 — Branch on missing map keys and preserve the nested alias through lookup

Base 22f1e7e78721eea3fecf467e6c1854d8ea93c7a0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9cf8b82565dfad83c46173dd8b48ff2edb2929b08a680a80d93446228b3b60d4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 18.42 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 17.775 |
| [Focused controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 10.997 |

70 of 75 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects map extraction with key presence, send or map association. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1580 to 1581 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). do_log/1 now agrees.

Use the presence test shared with receive dispatch. Keep only the input and its nested alias across lookup. Share the default branch with a missing key. Compute the nested map before populating the outer map in key order.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 11/11 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent framed both rows before projection and materialized the default.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks a missing and a registered destination, a nonboolean selector, suppression, nested key failures, fallback delivery and the final send. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
