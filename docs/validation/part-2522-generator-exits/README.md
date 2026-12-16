# Part 2522 — Eliminate unreachable failure blocks after list specialization

Base f855ec01e3bd91222e7add3a0d2052e530c79dfe. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4746bae1a4ae5caf108c91a852d584f8e2d1d9fa3c7c28b08804cc26b4bb2f6f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-exits/report.json) | 0 | 16 | 0 | 0 | 88.663 |
| [Candidates](package/byte-check.json) | 0 | 16 | 0 | 0 | 75.533 |
| [Focused controls](controls/byte-check.json) | 142 | 0 | 0 | 0 | 117.422 |

142 of 158 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a list comprehension helper with a cons test, put_list and a local call. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were compiled separately against the same installed inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 962 to 976 of 2280. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 14 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator.

Resolve proven list alternatives before final label ordering. Revisit reachability when a branch disappears and reuse the ordinary block and label rewrite for the surviving edges. Retain the late pass for additional opportunities exposed by frame changes. Leave reachable shared failures, open inputs and exceptional calls intact.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 64/64 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent removed the nil check after block cleanup and kept its unreachable bad_generator exit.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers two proper inputs and two public loops, empty and improper lists, non-list and arithmetic errors. The arithmetic frame allocation still differs. Nine other helper exits retain an unreferenced label, including the outer meta_subtrees loop. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
