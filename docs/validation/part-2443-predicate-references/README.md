# Part 2443 — Keep projected inputs live through local function creation and return type predicates directly

Base 2ed951355e02d5c1ef6c851e268d567431e295b7. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1f6a249abacf15020b3ef611295619c21a5083ff4b39b7d8a5bed6e796943012. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 17.303 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 18.523 |
| [Focused controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 12.14 |

20 of 44 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short make_fun3 local tails or direct is_atom and is_list BIF returns. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 385 to 391 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). arg_descs/1 arg_name/1 arg_names/1 is_desc/1 is_name/1 range_desc/1 now match in the normalized comparison.

Use the existing tagged projection proof. Keep the original argument through the last failure edge. Run a possibly failing element before reserving the closure heap, mark X0 live, and place the local reference in X1 before constant suffix arguments. Return resolved atom and list type guards directly for total Boolean clauses.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 38/38 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained Y0 through make_fun3 and branched to two literal Boolean returns.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises projection, malformed tuples, repeated head variables, an improper list and a captured value. Both edoc_types images check names, descriptions, missing annotations and range failure classes. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
