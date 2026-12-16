# Part 2465 — Narrow integer identity guards on literal dispatch defaults

Base e6b302fb6d077af3dc3963826719c39855e72eb9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b1f4b14097548be488ace7e63f463eeb1da92d28f4b3c41486c7b795cc29b4b5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 22.946 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 22.337 |
| [Focused controls](controls/byte-check.json) | 9 | 0 | 0 | 0 | 7.256 |

11 of 33 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with value dispatch and integer and range checks. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 420 to 422 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). decode_error_code/1, encode_error_code/1 now match in the normalized comparison.

Join widths from unsigned fields dominating every direct local call. Reject exported, escaped, shadowed, native and mixed inputs for this proof. Emit only the checks still required on the default edge. Preserve the difference between case failure and an explicit throw.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 17/17 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a fallible guard for a proven unsigned field and reversed the final comparison over an unshared return.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks every byte, a wider input, open calls, strict integer checks and both failure edges. Paired Windows ERTS calls round-trip known codes, unknown codes and the maximum through the public message functions and check exceptions for invalid terms. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
