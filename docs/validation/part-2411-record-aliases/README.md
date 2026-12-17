# Part 2411 — Propagate nested record aliases through conditional updates

Base 9483c1b2f56fdf1142f84ac1cde46348c6d8ce94. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 adcc353fd39edbf5fe258c094679688e5ee41fd511bc740970b195699c23ff84. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.319 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.935 |
| [Focused controls](controls/byte-check.json) | 206 | 0 | 0 | 0 | 299.601 |

251 of 254 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects record updates or a tagged tuple test with field extraction and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1603 to 1605 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). Both record enrichment functions now agree.

Follow aliases through successful tuple and list heads. Test the record tag on open inputs. On a proven call edge, project the discriminant before allocating a frame and defer the lookup key until the consuming branch. Keep the original result live until the singleton match has completed.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 43/43 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled a record, field and replacement across tail calls and projected a lookup key even when the field test failed.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. A synthetic module exercises a fresh record, an aliased record, wrong input tags, a missing key, a hit and an invalid lookup response. Public handle_event calls check ETS hit, miss, malformed tuple and bypass. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
