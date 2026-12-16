# Part 2513 — Allocate separate continuation frames after the shared tuple decision

Base eef6d161474b4a1c8aa51cb5de634a2cda05943a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 07446185cb2ea50ed9cecd0d86eff4f3825d4f185b061cb9b3ea1e2450a64efe. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-fields/report.json) | 0 | 6 | 0 | 0 | 46.028 |
| [Candidates](package/byte-check.json) | 0 | 6 | 0 | 0 | 40.912 |
| [Focused controls](controls/byte-check.json) | 117 | 0 | 0 | 0 | 17.948 |

117 of 123 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tag test, field read, trim, cons and local call in one function. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 448 to 463 of 1377. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 15 complete functions now agree across all six modules. Twelve generated-only keys are listed separately from the reference denominator.

Prove the tuple shape and literal discriminator before allocating a frame. Reuse the proven fields in X across the branch. Build the short list after one call with no saved values. On the other path preserve the second field and context, then retire the first slot and retain the first result until the list is constructed. Keep argument order and fold only a verified literal suffix.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 101/101 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored the tuple and context in a shared frame and re-read both fields in the other arm.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture checks the error edge, side effect order and extra literal arguments. All six text encoder pairs ran encode_message/2 with plain and port-qualified names, optional error text, preserved output bytes and a malformed message. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
