# Part 2511 — Schedule dynamic tail permutations as parallel register copies

Base e242f452b8b2f5415848943d10b3c08b48707e53. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5c163095950af5f73fae8678961b54f2d4ad0892265235c08ce7678811550c22. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-apply/report.json) | 0 | 8 | 0 | 0 | 30.218 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 24.959 |
| [Focused controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 13.088 |

32 of 40 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects an apply_last instruction. One worker per list. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 329 to 348 of 896. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. route/3 now matches in the normalized comparison.

Reuse the straight-line outgoing value map. Require every live origin to survive exactly once, verify a single optional projection against a dominating tuple test and allow a trailing method atom only in its independent destination. Reuse the call argument cycle writer for both direct and dynamic calls. Keep the continuation allocation, line and apply_last but drop transient stack copies.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 28/28 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled the receiver into the frame and reloaded it for a pure cycle. The test retains an effectful argument as a negative control.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated guard and closure tests include two rotation lengths, a computed argument that can fail and an undefined module. All eight image pairs load and return module information in isolated ERTS VMs. The extra callback fixture checks arguments on public tls_socket, megaco and mnesia_index paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
