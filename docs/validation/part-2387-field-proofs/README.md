# Part 2387 — Prove projected list elements and protect record updates

Base 414f4ecaaff23b5a83b4d135f334d899e0656930. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5d985046614a1dec4f520741663cd1198ef037bec2866eace882287ac5f25615. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 21.806 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 21.033 |
| [Focused controls](controls/byte-check.json) | 48 | 0 | 0 | 0 | 285.717 |

90 of 96 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try_case with update_record or list deconstruction with equality, construction and an external tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1565 to 1567 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). Both cpc_list_rm/2 and cpc_handle_down/2 agree.

Follow private arguments and record field writes through constructors, local results, recursion and exception paths. Elide the nil test only for a proved reference list. Keep the original record for the caught reason and project the counter only after the list call returns.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 46/46 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The first report writer lacked its title variable. Verified the partial snapshot against the results before completing the journal. The first build reported CS0119 and CS8604 because the emitter method Pattern shadowed an unqualified type. Qualify the ignored pattern variable. The parent retained an unnecessary nil test and allocated five slots before the protected lookup.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks head and interior deletion, recovery on a missing key, and an exported function with a non-reference element and improper tail. The isolated preloaded module smoke covers a nonexistent module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
