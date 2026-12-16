# Part 2487 — Project directly into the outgoing register after a unary spill

Base f2150519b97fe6903d73613bcbaa86cf864d9df2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 abe48755aa3c9610553be257ee0ef9d7da3b0a54fce36a49c46639c28eb0d3db. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.109 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.645 |
| [Focused controls](controls/byte-check.json) | 213 | 0 | 0 | 0 | 229.526 |

217 of 237 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple extraction and register moves with a one-slot frame and two live X inputs. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 460 to 461 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-handle_info/2-lc$^0/1-0-'/1 now matches in the normalized comparison.

Keep the tuple rooted in the original live prefix, save X0 first and project into the outgoing register. Require a unary call consuming that register immediately, so no later instruction can observe the old temporary.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 118/118 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent extracted the field into the source register before allocation and copied it again after spilling X0. Fixture preparation initially detected an existing test name. Kept the existing case and assigned a separate name to this regression.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises a local and an external call, a second live field, skipped rows and improper input. Windows ERTS checks code change and invalid input without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
