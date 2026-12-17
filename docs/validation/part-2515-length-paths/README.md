# Part 2515 — Carry successful length facts into generator continuations

Base 905a62068df703420fa89df2ae5a50f48b881618. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 84a8b1fb07af83915361cb5e3a51bdf1db981acbf3a32cd29eb5e081276aaaaf. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-length/report.json) | 0 | 3 | 0 | 0 | 193.693 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 156.976 |
| [Focused controls](controls/byte-check.json) | 143 | 0 | 0 | 0 | 128.063 |

143 of 146 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a list comprehension with a cons test and list construction. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 418 to 622 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 204 complete functions now agree across all three modules.

The input of a completed length/1 call is a proper list. Propagate this fact from a dominating expression to each conditional branch, call argument, list element and list tail. Isolate siblings and keep the generator failure arm on unproven paths. No change to evaluation order or argument validation.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 64/64 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a redundant nil test and bad_generator edge. The first fixture used the reserved word maybe as a function name. Renaming that test function allowed the OTP comparison. A report-generation quoting error produced an unexpected closing parenthesis before staging. The corrected assertion checks descriptor helpers without a substitution metacharacter.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers two conditional tails, a generator inside a call argument, badarg at length and bad_generator on a sibling without a successful length. Both images of each release module encoded empty, one, 127 and 128 item lists and rejected an improper input. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
