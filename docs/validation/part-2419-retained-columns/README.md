# Part 2419 — Keep typed replies live through nested tuple choices

Base 1453ed47fdac059dc97c8a42f63b569c1c127494. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e5023ef3eaffd24b7ddaa06c9dce2289cb51a74b8cc43a3cc597d2a9d3569835. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.098 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.499 |
| [Focused controls](controls/byte-check.json) | 5 | 0 | 0 | 0 | 5.62 |

50 of 53 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects arity six, projection, local calls, trim, cons and frame initialization. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1613 to 1614 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). write_report_with_header/6 now matches in the normalized comparison.

Follow normal exits of local calls to prove a fixed width and a literal atom column. Test the nil guard only after conversion. Retain the reply for the final projection and compact dead slots in two steps while preserving call order.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reserved ten slots, kept redundant exception paths and constructed its arguments across an oversized frame.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers early exits, both nil guards, nonempty and empty payloads, both format alternatives and malformed input. Public events exercise the IO destinations and ordered header output. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
