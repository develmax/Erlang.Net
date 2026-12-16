# Part 2520 — Reuse consumed list fields on both guard continuations

Base c83013ff5a9d0e47b4a5183042a98a3d29f69364. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 179879ae540f4203f6a0e1f96ac96bbb21f14ece08e5c9bc20a587459856ba33. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 8 | 0 | 0 | 50.968 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 42.944 |
| [Focused controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 115.022 |

20 of 28 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects get_list, is_nil, a tuple projection, a tagged test and badrecord in one function. One candidate worker and two control workers. Source and output directories were separate. The parent report and disassembly were reused from Part 2519 with identical compiler and inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 593 to 610 of 1248. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 17 complete functions now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator.

Allocate a distinct head while the projected list is live. Once the tail consumes the cell, reuse the lower register only when the source is dead on all guard exits and the temporary tail has no other use. Preserve heap roots, typed operands and all failure labels. Share the existing projection control flow and sibling projection scan.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 126/126 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a fresh X register for the tail after the projected list had expired.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers both positions, record fallback, wrong list length, improper tails, alias retention, repeated variables and badrecord. The two field reads match after removing filename metadata. The alias and open-list controls retain different frame sizes but agree in execution. All eight module pairs executed module_info/1. Four also exercised annotation and range fields, syntax export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
